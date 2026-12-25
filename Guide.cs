using Lumina.Excel;
using Lumina.Excel.Sheets;

using System.Text;
using System.Text.RegularExpressions;

namespace FCCommands;

internal sealed record GuideHit(string Name, string Kind, string Detail, uint Id = 0)
{
    internal string Key { get; } = Guide.Key(Name);
}

internal sealed class Guide
{
    internal static string Key(string value) => Regex.Replace(value.Normalize(NormalizationForm.FormKC)
        .Replace('’', '\'').ToLowerInvariant(), @"[^\p{L}\p{N}]+", " ").Trim();

    internal readonly List<GuideHit> Unlocks = [];
    internal readonly List<GuideHit> Items = [];
    private readonly Dictionary<uint, HashSet<string>> uses = [];
    private readonly Dictionary<uint, string> names = [];
    private readonly Dictionary<uint, List<string>> sources = [];
    private readonly Dictionary<uint, string> starts = [];
    private readonly HashSet<string> unique = [];

    internal IEnumerable<string> Uses(uint id) => uses.TryGetValue(id, out var set)
        ? set.Order(StringComparer.OrdinalIgnoreCase) : [];

    internal GuideHit[] Search(bool items, string query)
    {
        var key = Key(query);
        if (key.Length == 0) return [];
        if (items && uint.TryParse(key, out var id)) return Items.Where(x => x.Id == id).ToArray();
        var pool = items ? Items : Unlocks;
        var found = pool.Where(x => x.Key.Contains(key, StringComparison.Ordinal))
            .OrderBy(x => x.Key == key ? 0 : x.Key.StartsWith(key, StringComparison.Ordinal) ? 1 : 2)
            .ThenBy(x => x.Kind == "Feature" ? 0 : 1).ThenBy(x => x.Name.Length).ThenBy(x => x.Name).ThenBy(x => x.Kind).ToArray();
        return found.Length > 0 && found[0].Key == key ? found.TakeWhile(x => x.Key == key).ToArray() : found;
    }

    private void Use(uint id, string text)
    {
        if (!names.ContainsKey(id)) return;
        if (!uses.TryGetValue(id, out var rows)) uses[id] = rows = new();
        rows.Add(text);
    }

    private void Source(uint id, string text)
    {
        if (id == 0) return;
        if (!sources.TryGetValue(id, out var rows)) sources[id] = rows = [];
        if (!rows.Contains(text)) rows.Add(text);
    }

    private void Unlock(string title, string kind, string detail)
    {
        if (!string.IsNullOrWhiteSpace(title) && detail.Length > 0 && unique.Add($"{title}|{kind}|{detail}"))
            Unlocks.Add(new(title, kind, detail));
    }

    private static string Start(Quest q, ExcelSheet<ENpcResident> npcs)
    {
        var name = q.Name.ExtractText();
        if (name.Length == 0 || q.IssuerLocation.ValueNullable is not { } l || l.RowId == 0) return "";
        var npc = npcs.GetRowOrDefault(q.IssuerStart.RowId)?.Singular.ExtractText() ?? "";
        var map = l.Map.ValueNullable;
        var zone = map?.PlaceName.ValueNullable?.Name.ExtractText();
        if (string.IsNullOrWhiteSpace(zone)) zone = l.Territory.ValueNullable?.PlaceName.ValueNullable?.Name.ExtractText();
        var pos = "";
        if (map is { SizeFactor: > 0 } m)
        {
            double Coord(float p, int offset) => 1 + 20.5 * (100.0 / m.SizeFactor + (p + offset) / 1024.0);
            pos = FormattableString.Invariant($" (X:{Coord(l.X,m.OffsetX):0.0} Y:{Coord(l.Z,m.OffsetY):0.0})");
        }
        var level = q.ClassJobLevel[0];
        return $"{name}" + (level > 0 ? $" (Lv. {level})" : "") +
            (npc.Length > 0 ? $" · {npc}" : "") + (string.IsNullOrWhiteSpace(zone) ? "" : $" · {zone}{pos}");
    }

    internal Guide(ExcelModule excel, CancellationToken stop)
    {
        ExcelSheet<T> Sheet<T>() where T : struct, IExcelRow<T> => excel.GetSheet<T>(Lumina.Data.Language.English);
        var items = Sheet<Item>();
        var mounts = new Dictionary<uint,string>();
        foreach (var item in items)
        {
            stop.ThrowIfCancellationRequested();
            var name = item.Name.ExtractText();
            if (name.Length == 0 || item.RowId == 0) continue;
            names[item.RowId] = name;
            var type = item.ItemUICategory.ValueNullable?.Name.ExtractText() ?? "";
            Items.Add(new(name, type, item.Description.ExtractText(), item.RowId));
            if (item.Desynth > 0) Use(item.RowId, "Desynthesis · " + item.ClassJobRepair.ValueNullable?.Name.ExtractText());
            if (item.ItemAction.ValueNullable is { } act && act.Action.RowId == 1322 &&
                Sheet<Mount>().GetRowOrDefault(act.Data[0]) is { } mount)
            {
                mounts[item.RowId] = mount.Singular.ExtractText();
                Use(item.RowId, $"Mount · Unlocks {mount.Singular.ExtractText()}");
            }
        }

        foreach (var recipe in Sheet<Recipe>())
        {
            stop.ThrowIfCancellationRequested();
            if (!names.TryGetValue(recipe.ItemResult.RowId, out var output)) continue;
            if (mounts.ContainsKey(recipe.ItemResult.RowId))
                Source(recipe.ItemResult.RowId, $"Crafting · {recipe.CraftType.Value.Name.ExtractText()}");
            for (var i = 0; i < recipe.Ingredient.Count; i++)
            {
                var id = recipe.Ingredient[i].RowId;
                if (id != 0 && recipe.AmountIngredient[i] > 0)
                    Use(id, $"Recipe · {output} (x{recipe.AmountResult}) · {recipe.CraftType.Value.Name.ExtractText()} · needs {recipe.AmountIngredient[i]}");
            }
        }
        foreach (var project in Sheet<CompanyCraftSequence>())
        {
            if (!names.TryGetValue(project.ResultItem.RowId, out var output)) continue;
            var totals = new Dictionary<uint,int>();
            foreach (var part in project.CompanyCraftPart)
            {
                if (part.RowId == 0 || part.ValueNullable is not { } piece) continue;
                foreach (var phase in piece.CompanyCraftProcess)
                {
                    if (phase.RowId == 0 || phase.ValueNullable is not { } step) continue;
                    for (int i = 0; i < step.SupplyItem.Count; i++)
                    {
                        var id = step.SupplyItem[i].ValueNullable?.Item.RowId ?? 0;
                        var qty = step.SetQuantity[i] * step.SetsRequired[i];
                        if (id > 0 && qty > 0) totals[id] = totals.GetValueOrDefault(id) + qty;
                    }
                }
            }
            foreach (var (id, amount) in totals) Use(id, $"Workshop · {output} · {amount} total");
        }

        var tomes = Sheet<TomestonesItem>().Where(t => t.Tomestones.RowId > 0)
            .ToDictionary(t => t.Tomestones.RowId, t => t.Item.RowId);
        foreach (var shop in Sheet<SpecialShop>())
        {
            stop.ThrowIfCancellationRequested();
            var title = shop.Name.ExtractText();
            if (title.Contains("Test") || title.Contains("Items in Development")) continue;
            foreach (var trade in shop.Item)
            {
                if (trade.ReceiveItems[0].Item.RowId == 0) continue;
                // Old exchange rows can use the same currency slot as a newer expansion.
                if (title.Contains("White Scrip") || title.Contains("White Crafter") ||
                    title.Contains("White Gatherer")) continue;
                var costs = new List<(uint Id, uint Qty)>();
                foreach (var cost in trade.ItemCosts)
                {
                    if (cost.CurrencyCost == 0) continue;
                    var token = cost.ItemCost.RowId;
                    uint id = cost.CostType switch
                    {
                        2 => tomes.GetValueOrDefault(token),
                        3 => token switch { 2 => 33913u, 4 => 33914u, 6 => 41784u, 7 => 41785u, _ => 0u },
                        _ => token
                    };
                    if (cost.CostType == 2 && title.Contains("Tomestones of ") &&
                        names.TryGetValue(id, out var tome) && !title.Contains(tome.Split(' ')[^1]))
                    {
                        costs.Clear();
                        break;
                    }
                    if (names.ContainsKey(id)) costs.Add((id,cost.CurrencyCost));
                }
                if (costs.Count == 0) continue;
                var price = string.Join(" + ", costs.Select(c => $"{c.Qty} {names[c.Id]}"));
                var where = title.Length == 0 ? "" : " · " + title;
                foreach (var reward in trade.ReceiveItems)
                {
                    if (!names.TryGetValue(reward.Item.RowId, out var output)) continue;
                    foreach (var cost in costs) Use(cost.Id, $"Exchange · {output} x{reward.ReceiveCount} · {price}{where}");
                    if (mounts.ContainsKey(reward.Item.RowId)) Source(reward.Item.RowId, $"Exchange · {price}{where}");
                }
            }
        }

        var duties = Sheet<ContentFinderCondition>().Where(d => d.ContentLinkType == 1 && d.Content.RowId != 0)
            .GroupBy(d => d.Content.RowId).ToDictionary(g => g.Key, g => g.First().Name.ExtractText());
        var leads = new Dictionary<uint,(int rank, string text)>();
        var npcs = Sheet<ENpcResident>();
        foreach (var q in Sheet<Quest>())
        {
            stop.ThrowIfCancellationRequested();
            var info = Start(q,npcs);
            if (info.Length == 0) continue;
            starts[q.RowId] = info;
            Unlock(q.Name.ExtractText(), "Quest", info);
            void Link(uint id, int rank)
            {
                if (id > 0 && duties.ContainsKey(id) && (!leads.TryGetValue(id, out var prior) || rank < prior.rank))
                    leads[id] = (rank, info);
            }
            Link(q.InstanceContentUnlock.RowId, 0);
            foreach (var param in q.QuestParams)
            {
                if (param.ScriptArg == 0 || !duties.ContainsKey(param.ScriptArg)) continue;
                var op = param.ScriptInstruction.ExtractText();
                if (op == "INSTANCEDUNGEON0") Link(param.ScriptArg, 1);
                else if (op.StartsWith("INSTANCEDUNGEON", StringComparison.Ordinal)) Link(param.ScriptArg, 2);
            }
            foreach (var reward in q.Reward)
                if (mounts.ContainsKey(reward.RowId)) Source(reward.RowId,info);
            if (q.EmoteReward.RowId > 0) Unlock(q.EmoteReward.ValueNullable?.Name.ExtractText() ?? "", "Emote", info);
            if (q.ActionReward.RowId > 0) Unlock(q.ActionReward.ValueNullable?.Name.ExtractText() ?? "", "Action", info);
            foreach (var reward in q.GeneralActionReward)
                if (reward.RowId > 0) Unlock(reward.ValueNullable?.Name.ExtractText() ?? "", "Action", info);
            if (q.OtherReward.RowId > 0) Unlock(q.OtherReward.ValueNullable?.Name.ExtractText() ?? "", "Feature", info);
        }
        foreach (var (id,lead) in leads)
            Unlock(duties[id], lead.rank == 0 ? "Duty" : "Duty quest lead", lead.text);
        foreach (var job in Sheet<ClassJob>())
            if (starts.TryGetValue(job.UnlockQuest.RowId,out var start))
            {
                Unlock(job.Name.ExtractText(),"Job",start);
                Unlock(job.Abbreviation.ExtractText(),"Job",start);
            }
        foreach (var achievement in Sheet<Achievement>())
            if (mounts.ContainsKey(achievement.Item.RowId))
                Source(achievement.Item.RowId, $"Achievement · {achievement.Name.ExtractText()} · {achievement.Description.ExtractText()}");
        foreach (var (id, mount) in mounts)
        {
            var details = sources.TryGetValue(id,out var rows) ? string.Join("\n", rows) : "Acquisition location unavailable in game data.";
            Unlock(mount,"Mount",$"Use {names[id]}. {details}");
        }
        void Feature(string name, params uint[] ids)
        {
            foreach (var id in ids) if (starts.TryGetValue(id,out var info)) Unlock(name,"Feature",info);
        }
        Feature("Gold Saucer",65970);
        Feature("Eureka",68614);
        Feature("Heaven-on-High",68667);
        Feature("Crystal Tower",67245);
        Feature("The Hunt",67099,67100,67101);
        Feature("Chocobo Racing",65972);
        Feature("Collectables",67631);
        Feature("Treasure Maps",66747);
        Feature("Sightseeing Log",65698);
        Feature("Bozja",69370);
        Feature("Flying in ARR",70058);
        Feature("Ocean Fishing",69379);
        Feature("Hunt Board",67099,67100,67101);
        Feature("Glamour",68553);
        Feature("Dyes",66235);
        Feature("Challenge Log",66967);
        Feature("Retainer Ventures",66968,66969,66970);
        Feature("Palace of the Dead",67092);
        Feature("Wondrous Tails",67928);
        Feature("Island Sanctuary",70179);
        Feature("Desynthesis",65688);
        Feature("Aesthetician",66746);
        Feature("Company Chocobo",66236,66237,66238);
        Feature("PvP",66640,66641,66642);
        sources.Clear();
        starts.Clear();
        unique.Clear();
        names.Clear();
    }
}
