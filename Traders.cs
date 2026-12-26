using System.Numerics;
using Lumina.Excel;
using Lumina.Excel.Sheets;

namespace FCCommands;

internal sealed record Trader(string Name, string Zone, uint Territory, uint MapId, Vector3 Position, string Coordinates)
{
    internal string Label => $"{Name} · {Zone} {Coordinates}";
}

internal static class TraderIndex
{
    internal static Dictionary<uint, HashSet<Trader>> Build(Lumina.GameData game, CancellationToken stop)
    {
        ExcelSheet<T> Rows<T>() where T : struct, IExcelRow<T> => game.Excel.GetSheet<T>(Lumina.Data.Language.English);
        var shops = Rows<SpecialShop>().Select(s => s.RowId).ToHashSet();
        // NPCs can point at shops directly or through dialogue and nested shop menus.
        var links = new Dictionary<uint, HashSet<uint>>();
        void Link(uint parent, uint child)
        {
            if (parent == 0 || child == 0 || child == parent) return;
            if (!links.TryGetValue(parent, out var set)) links[parent] = set = [];
            set.Add(child);
        }
        foreach (var t in Rows<TopicSelect>()) foreach (var s in t.Shop) Link(t.RowId, s.RowId);
        foreach (var p in Rows<PreHandler>()) Link(p.RowId, p.Target.RowId);
        foreach (var shop in Rows<InclusionShop>())
        foreach (var cat in shop.Category)
        {
            if (cat.RowId == 0 || cat.ValueNullable?.InclusionShopSeries.ValueNullable is not { } series) continue;
            foreach (var entry in series) Link(shop.RowId, entry.SpecialShop.RowId);
        }
        foreach (var t in Rows<CustomTalk>())
        {
            Link(t.RowId, t.SpecialLinks.RowId);
            foreach (var script in t.Script)
                if (shops.Contains(script.ScriptArg) || links.ContainsKey(script.ScriptArg))
                    Link(t.RowId, script.ScriptArg);
        }

        var vendors = new Dictionary<uint, HashSet<uint>>();
        foreach (var npc in Rows<ENpcBase>())
        {
            stop.ThrowIfCancellationRequested();
            HashSet<uint>? visited = null;
            void Visit(uint id)
            {
                if (shops.Contains(id))
                {
                    if (!vendors.TryGetValue(npc.RowId, out var set)) vendors[npc.RowId] = set = [];
                    set.Add(id);
                }
                else if (links.TryGetValue(id, out var children) && (visited ??= []).Add(id))
                    foreach (var child in children) Visit(child);
            }
            foreach (var data in npc.ENpcData) if (data.RowId != 0) Visit(data.RowId);
        }

        // FATE shops are keyed by resident ID, not ENpcData. Older zones use
        // shared CustomTalk 721479/721480 instead of rows in the FateShop sheet.
        foreach (var fate in Rows<FateShop>())
        foreach (var offer in fate.SpecialShop)
        {
            if (fate.RowId == 0 || !shops.Contains(offer.RowId)) continue;
            if (!vendors.TryGetValue(fate.RowId,out var group)) vendors[fate.RowId] = group = [];
            group.Add(offer.RowId);
        }
        (uint npc, uint shop)[] legacy =
        [
            (1027998,1769957), (1027538,1769958), (1027385,1769959), (1027497,1769960),
            (1027892,1769961), (1027665,1769962), (1027709,1769963), (1027766,1769964)
        ];
        foreach (var (npc,shop) in legacy)
        {
            if (Rows<ENpcBase>().GetRowOrDefault(npc) is not { } entry ||
                !entry.ENpcData.Any(x => x.RowId is 721479 or 721480) ||
                Rows<SpecialShop>().GetRowOrDefault(shop) is not { } store ||
                !store.Item.Any(x => x.ItemCosts[0].ItemCost.RowId == 26807)) continue;
            if (!vendors.TryGetValue(npc, out var group)) vendors[npc] = group = [];
            group.Add(shop);
        }

        var result = new Dictionary<uint, HashSet<Trader>>();
        var residents = Rows<ENpcResident>();
        var located = new HashSet<uint>();
        void Add(uint npcId, TerritoryType area, Map m, Vector3 position)
        {
            if (!vendors.TryGetValue(npcId, out var offers) || area.RowId == 0 || !area.IsInUse ||
                m.SizeFactor == 0 || m.RowId == 0 ||
                (m.TerritoryType.RowId != 0 && m.TerritoryType.RowId != area.RowId)) return;
            var name = residents.GetRowOrDefault(npcId)?.Singular.ExtractText();
            var zone = area.PlaceName.ValueNullable?.Name.ExtractText();
            if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(zone)) return;
            double Coord(float p, int offset) => 1 + 20.5 * (100.0 / m.SizeFactor + (p + offset) / 1024.0);
            located.Add(npcId);
            var xy = FormattableString.Invariant($"({Coord(position.X,m.OffsetX):0.0}, {Coord(position.Z,m.OffsetY):0.0})");
            var trader = new Trader(name,zone,area.RowId,m.RowId,position,xy);
            foreach (var shop in offers)
            {
                if (!result.TryGetValue(shop,out var targets)) result[shop] = targets = [];
                targets.Add(trader);
            }
        }
        foreach (var level in Rows<Level>())
        {
            stop.ThrowIfCancellationRequested();
            if (level.Type != 8 || !vendors.ContainsKey(level.Object.RowId) ||
                level.Territory.ValueNullable is not { } area) continue;
            var map = level.Map.RowId != 0 ? level.Map.ValueNullable : area.Map.ValueNullable;
            if (map is { } m) Add(level.Object.RowId, area, m, new(level.X,level.Y,level.Z));
        }
        // Some permanent merchants never appear in a quest Level row.
        var fromLevels = located.ToHashSet();
        foreach (var area in Rows<TerritoryType>())
        {
            stop.ThrowIfCancellationRequested();
            if (!area.IsInUse || area.TerritoryIntendedUse.RowId is not (0 or 1 or 21 or 23) ||
                area.Map.ValueNullable is not { } map || map.RowId == 0) continue;
            var bg = area.Bg.ExtractText();
            int split = bg.LastIndexOf('/');
            if (split <= 0) continue;
            Lumina.Data.Files.LgbFile? file;
            try { file = game.GetFile<Lumina.Data.Files.LgbFile>($"bg/{bg[..split]}/planevent.lgb"); }
            catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException) { continue; }
            if (file?.Layers == null) continue;
            foreach (var layer in file.Layers)
            foreach (var obj in layer.InstanceObjects)
            {
                if (obj.Object is not Lumina.Data.Parsing.Layer.LayerCommon.ENPCInstanceObject npc) continue;
                var id = npc.ParentData.ParentData.BaseId;
                if (fromLevels.Contains(id) || !vendors.ContainsKey(id)) continue;
                var pos = obj.Transform.Translation;
                Add(id, area, map, new(pos.X,pos.Y,pos.Z));
            }
        }
        return result;
    }
}
