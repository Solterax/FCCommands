namespace FCCommands;

internal readonly record struct Offer(ulong Owner, nint Window, uint Addon, int Row, uint Item, uint Currency, int Price, int Stack, string Name, string Payment)
{
    internal bool Exchange => Currency != 1;
}

internal readonly record struct Stock(int Held, int Room, long Money);

internal sealed record Purchase(Offer Offer, Stock Start, int Quantity, int Limit)
{
    internal int Done;
    internal int Pending;
    internal long Next, Deadline;
    internal bool Confirmed;
    internal long Cost => (long)Quantity * Offer.Price;
    internal int Batch => Math.Min(Quantity - Done,Math.Clamp(Limit,1,99));
    internal bool Matches(Stock now,int count) => now.Held == Start.Held + count &&
        now.Money == Start.Money - (long)Offer.Price * count;

    internal static int NativeLimit(int maximum, int stack, bool restricted) =>
        maximum == 99 && !restricted && stack > maximum ? Math.Min(999,stack) : maximum;

    internal static int RefreshLimit(int requested, int limit, uint trackedItem, uint currentItem) =>
        requested == 99 && trackedItem != 0 && trackedItem == currentItem && limit is > 99 and <= 999 ? limit : requested;

    internal static bool IsGilPrompt(string template, string prompt, long cost)
    {
        // Addon 3406 places the price after the item. Match the complete amount,
        // including the localized thousands separators, before clicking Yes.
        string amount = cost.ToString("N0",System.Globalization.CultureInfo.InvariantCulture);
        string text = prompt.Replace('\u00a0',' ').Replace('\u202f',' ').Replace("\r","");
        if (template.StartsWith("Purchase ",StringComparison.Ordinal))
            return text.StartsWith("Purchase ",StringComparison.Ordinal) &&
                text.EndsWith($" for {amount} gil?",StringComparison.Ordinal);
        if (template.StartsWith("Acheter ",StringComparison.Ordinal))
            return text.StartsWith("Acheter ",StringComparison.Ordinal) &&
                text.EndsWith($" pour {amount.Replace(',',' ')} gil{(cost == 1 ? "" : "s")} ?",StringComparison.Ordinal);
        if (template.Contains("Gil kaufen?",StringComparison.Ordinal))
            return text.EndsWith($" für {amount.Replace(',','.')} Gil kaufen?",StringComparison.Ordinal);
        return template.Contains("で購入します",StringComparison.Ordinal) &&
            text.EndsWith($"を、{amount}\uE049で購入します。\nよろしいですか？",StringComparison.Ordinal);
    }

    internal static string? Check(int quantity, Stock stock, int price)
    {
        if (quantity <= 0 || price <= 0) return "Enter a positive quantity.";
        if (quantity > stock.Room) return "Not enough inventory space for the full order.";
        if ((long)quantity * price > stock.Money) return "Not enough currency for the full order.";
        return null;
    }
}
