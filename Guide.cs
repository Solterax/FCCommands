using Lumina.Excel;
using Lumina.Excel.Sheets;

using System.Text;
using System.Text.RegularExpressions;

namespace FCCommands;

internal sealed record GuideHit(string Name, string Kind, string Detail, uint Id)
{
    internal string Key { get; } = Guide.Key(Name);
}

internal sealed class Guide
{
    internal static string Key(string value) => Regex.Replace(value.Normalize(NormalizationForm.FormKC)
        .Replace('’', '\'').ToLowerInvariant(), @"[^\p{L}\p{N}]+", " ").Trim();

    internal readonly List<GuideHit> Items = [];
    private readonly Dictionary<uint, HashSet<string>> uses = [];
    private readonly Dictionary<uint, string> names = [];

    internal IEnumerable<string> Uses(uint id) => uses.TryGetValue(id, out var set)
        ? set.Order(StringComparer.OrdinalIgnoreCase) : [];

    internal GuideHit[] Search(string query)
    {
        var key = Key(query);
        if (key.Length == 0) return [];
        if (uint.TryParse(key, out var id)) return Items.Where(x => x.Id == id).ToArray();
        var found = Items.Where(x => x.Key.Contains(key, StringComparison.Ordinal))
            .OrderBy(x => x.Key == key ? 0 : x.Key.StartsWith(key, StringComparison.Ordinal) ? 1 : 2)
            .ThenBy(x => x.Name.Length).ThenBy(x => x.Name).ThenBy(x => x.Kind).ToArray();
        return found.Length > 0 && found[0].Key == key ? found.TakeWhile(x => x.Key == key).ToArray() : found;
    }

    private void Use(uint id, string text)
    {
        if (!names.ContainsKey(id)) return;
        if (!uses.TryGetValue(id, out var rows)) uses[id] = rows = new();
        rows.Add(text);
    }

    private readonly Dictionary<string, Trader[]> destinations = new();
    internal Trader[] Traders(string offer) => destinations.GetValueOrDefault(offer) ?? [];
    internal int MappedOffers => destinations.Count;
    internal Guide(Lumina.GameData game, CancellationToken stop)
    {
        ExcelSheet<T> Sheet<T>() where T : struct, IExcelRow<T> => game.Excel.GetSheet<T>(Lumina.Data.Language.English);
        var items = Sheet<Item>();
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
                Use(item.RowId, $"Mount · Unlocks {mount.Singular.ExtractText()}");
            }
        }

        foreach (var recipe in Sheet<Recipe>())
        {
            stop.ThrowIfCancellationRequested();
            if (!names.TryGetValue(recipe.ItemResult.RowId, out var output)) continue;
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
        var traders = TraderIndex.Build(game, stop);
        foreach (var shop in Sheet<SpecialShop>())
        {
            stop.ThrowIfCancellationRequested();
            var title = shop.Name.ExtractText();
            if (title.Contains("Test") || title.Contains("Items in Development")) continue;
            var locations = traders.GetValueOrDefault(shop.RowId)?.DistinctBy(t => t.Label)
                .OrderBy(t => t.Zone).ThenBy(t => t.Name).ToArray() ?? [];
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
                    var offer = $"Exchange · {output} x{reward.ReceiveCount} · {price}{where}";
                    foreach (var cost in costs) Use(cost.Id, offer);
                    if (locations.Length == 0) continue;
                    if (!destinations.TryAdd(offer, locations))
                        destinations[offer] = destinations[offer].Concat(locations).DistinctBy(t => t.Label)
                            .OrderBy(t => t.Zone).ThenBy(t => t.Name).ToArray();
                }
            }
        }
        names.Clear();
    }
}
