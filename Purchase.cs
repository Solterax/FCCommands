namespace FCCommands;

internal readonly record struct Offer(ulong Owner, uint Item, int Price, string Name);
internal readonly record struct Stock(int Held, long Money);

internal sealed record Purchase(Offer Offer, Stock Start, int Quantity, long Deadline)
{
    internal long Cost => (long)Quantity * Offer.Price;
    internal bool Matches(Stock now) => now.Held == Start.Held + Quantity && now.Money == Start.Money - Cost;

    internal const uint TankId = 10155;
    internal static int TankLimit(uint item, int native, uint credits, uint price) =>
        item == TankId && native == 99 && price > 0 ? (int)Math.Min(999u,credits/price) : 0;

    internal static int NativeLimit(int maximum, int stack, bool restricted) =>
        maximum == 99 && !restricted && stack > maximum ? Math.Min(999,stack) : maximum;

    internal static int RefreshLimit(int requested, int limit, uint trackedItem, uint currentItem) =>
        requested == 99 && trackedItem != 0 && trackedItem == currentItem && limit is > 99 and <= 999 ? limit : requested;
}
