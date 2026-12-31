using FFXIVClientStructs.FFXIV.Client.Game;

using FFXIVClientStructs.FFXIV.Client.UI.Misc;

namespace FCCommands;

internal readonly unsafe record struct TransferSlot(InventoryType Container, ushort Index, uint ItemId,
    InventoryItem.ItemFlags Flags, int Quantity, ushort Condition, ushort Spiritbond, ulong Crafter, uint Glamour)
{
    internal bool IsCrystal => Container is InventoryType.Crystals or InventoryType.RetainerCrystals;

    internal static TransferSlot Read(InventoryType type, ushort index, InventoryItem* item) =>
        new(type, index, item->ItemId, item->Flags, item->Quantity, item->Condition,
            item->SpiritbondOrCollectability, item->CrafterContentId, item->GlamourId);

    internal bool Matches(InventoryItem* item) =>
        !item->IsSymbolic && (Read(Container, Index, item) with { Quantity = Quantity }) == this;
}

internal sealed unsafe class TransferRun
{
    private static readonly InventoryType[] PlayerPages =
        [InventoryType.Inventory1, InventoryType.Inventory2, InventoryType.Inventory3, InventoryType.Inventory4];
    private static readonly InventoryType[] RetainerPages =
        [InventoryType.RetainerPage1, InventoryType.RetainerPage2, InventoryType.RetainerPage3,
         InventoryType.RetainerPage4, InventoryType.RetainerPage5, InventoryType.RetainerPage6, InventoryType.RetainerPage7];
    private static readonly InventoryType[] PlayerContainers = [.. PlayerPages, InventoryType.Crystals];
    private static readonly InventoryType[] RetainerContainers = [.. RetainerPages, InventoryType.RetainerCrystals];

    private readonly List<TransferSlot> slots = [];
    private int position;

    internal TransferRun(InventoryManager* inventory, bool deposit, bool includeCrystals, nint window, ulong retainerId, ulong owner, uint zone, long nextMoveAt)
    {
        Owner = owner;
        Zone = zone;
        Deposit = deposit;
        IncludeCrystals = includeCrystals;
        Window = window;
        RetainerId = retainerId;
        NextMoveAt = nextMoveAt;

        Sorting = deposit;
        Deadline = Environment.TickCount64 + 8000;
        if (!deposit) Snapshot(inventory,GetRetainerContainers(includeCrystals));
    }

    internal ulong Owner { get; }
    internal uint Zone { get; }
    internal bool Sorting { get; private set; }
    internal bool SortStarted { get; set; }
    internal Counter Cost { get; set; }
    internal bool SawSort { get; set; }
    internal int[] PreviousSlots { get; } = new int[140];
    internal int Total => slots.Count;
    internal int Processed => position;

    // Sorting changes display order, not the physical slot addresses used by the agent.
    internal bool ReadSortedBags(InventoryManager* inventory,ItemOrderModuleSorter* sorter)
    {
        if (sorter->ItemsPerPage != 35 || sorter->Items.LongCount != 140) return false;
        Span<bool> seen = stackalloc bool[140];
        seen.Clear();
        foreach (var pointer in sorter->Items)
        {
            var entry = pointer.Value;
            if (entry == null) return false;
            int index = ExtraRules.BagIndex(entry->Page,entry->Slot);
            if (index < 0) return false;
            if (seen[index]) return false;
            seen[index] = true;
            var type = PlayerPages[entry->Page];
            var item = inventory->GetInventorySlot(type,entry->Slot);
            if (item == null) return false;
            if (!item->IsSymbolic && item->ItemId != 0 && item->Quantity > 0)
                slots.Add(TransferSlot.Read(type,entry->Slot,item));
        }
        if (IncludeCrystals) Snapshot(inventory,[InventoryType.Crystals]);
        Sorting = false;
        return true;
    }

    private void Snapshot(InventoryManager* inventory,InventoryType[] types)
    {
        foreach (var type in types)
        {
            var container = inventory->GetInventoryContainer(type);
            for (ushort index = 0; index < container->Size; index++)
            {
                var item = container->GetInventorySlot(index);
                if (item != null && !item->IsSymbolic && item->ItemId != 0 && item->Quantity > 0)
                    slots.Add(TransferSlot.Read(type, index, item));
            }
        }
    }

    internal bool Deposit { get; }
    internal bool IncludeCrystals { get; }
    internal nint Window { get; }
    internal ulong RetainerId { get; }
    internal ReadOnlySpan<InventoryType> DestinationPages => Deposit ? RetainerPages : PlayerPages;
    internal int Count => slots.Count - position;
    internal TransferSlot Next => slots[position];
    internal int Moved { get; private set; }
    internal int Skipped { get; private set; }
    internal bool WaitingForMove { get; set; }
    internal long NextMoveAt { get; set; }
    internal long Deadline { get; set; }
    internal nint QuantityDialog { get; set; }
    internal int RequestedQuantity { get; set; }
    internal bool ConfirmedQuantity { get; set; }

    internal static bool InventoriesLoaded(InventoryManager* inventory, bool includeCrystals) =>
        AreLoaded(inventory, GetPlayerContainers(includeCrystals)) && AreLoaded(inventory, GetRetainerContainers(includeCrystals));

    private static InventoryType[] GetPlayerContainers(bool includeCrystals) =>
        includeCrystals ? PlayerContainers : PlayerPages;

    private static InventoryType[] GetRetainerContainers(bool includeCrystals) =>
        includeCrystals ? RetainerContainers : RetainerPages;

    private static bool AreLoaded(InventoryManager* inventory, InventoryType[] types)
    {
        foreach (var type in types)
        {
            var container = inventory->GetInventoryContainer(type);
            if (container == null || !container->IsLoaded || container->Size <= 0 ||
                container->Size > ushort.MaxValue || container->Items == null || container->Type != type)
                return false;
        }

        return true;
    }

    internal void Advance(bool moved)
    {
        position++;
        if (moved)
            Moved++;
        else
            Skipped++;

        ResetWaiting();
    }

    internal void RecordPartialMove(int quantity)
    {
        slots[position] = Next with { Quantity = quantity };
        ResetWaiting();
    }

    private void ResetWaiting()
    {
        WaitingForMove = false;
        QuantityDialog = 0;
        ConfirmedQuantity = false;
    }
}
