using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Addon.Lifecycle;
using Dalamud.Game.Addon.Lifecycle.AddonArgTypes;
using Dalamud.Game.NativeWrapper;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Component.GUI;
using AtkValueType = FFXIVClientStructs.FFXIV.Component.GUI.AtkValueType;
using Lumina.Excel.Sheets;

using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Misc;
using FFXIVClientStructs.FFXIV.Client.System.String;

namespace FCCommands;

public sealed unsafe partial class Plugin
{
    private static readonly string[] RetainerAddons = ["InventoryRetainer", "InventoryRetainerLarge"];
    private static readonly string[] OtherDialogs = ["ContextMenu", "SelectYesno", "RetainerItemTransferList"];
    private const int MoveIntervalMs = 350;
    private const int MoveTimeoutMs = 2500;

    private TransferRun? transfer;
    private long nextStartAt;
    private long nextConflictCheck;
    private bool standaloneLoaded;

    private bool StandaloneTransfer(bool refresh = false)
    {
        if (refresh || Environment.TickCount64 >= nextConflictCheck)
        {
            standaloneLoaded = pi.InstalledPlugins.Any(p => p.InternalName == "RetainerTransfer" && p.IsLoaded);
            nextConflictCheck = Environment.TickCount64 + 1000;
        }
        return standaloneLoaded;
    }

    private void EnableTransfer(bool enabled)
    {
        config.RetainerTransfer = enabled;
        if (!enabled) { StopTransfer("Disabled"); return; }
        if (StandaloneTransfer(true)) Warn("Disable the standalone Retainer Transfer in /xlplugins to use Utility Belt's controls.");
        if (config.TransferCrystals.HasValue) return;
        try
        {
            var file = Path.Combine(pi.ConfigDirectory.Parent!.FullName,"RetainerTransfer.json");
            if (File.Exists(file))
            {
                using var settings = System.Text.Json.JsonDocument.Parse(File.ReadAllText(file));
                config.TransferCrystals = settings.RootElement.GetProperty("IncludeCrystals").GetBoolean();
            }
            else config.TransferCrystals = true;
        }
        catch (Exception ex)
        {
            config.TransferCrystals = false;
            sceneLog.Warning(ex,"Could not import Retainer Transfer settings");
            Warn("Could not read the previous crystal setting. Crystals are excluded.");
        }
    }

    private void TransferOptions()
    {
        if (StandaloneTransfer()) Wrapped("Disable the standalone Retainer Transfer in /xlplugins to show these controls.");
        ImGui.BeginDisabled(transfer != null);
        Option("Include crystals",config.TransferCrystals == true,v => config.TransferCrystals = v);
        ImGui.EndDisabled();
        Wrapped("Open Entrust or withdraw items. Deposit all sorts your four inventory pages first. Withdraw all leaves your inventory order alone.");
    }

    private AtkUnitBasePtr TransferWindow()
    {
        if (!client.IsLoggedIn || gui.GameUiHidden)
            return default;

        foreach (var name in RetainerAddons)
        {
            var addon = gui.GetAddonByName(name);
            if (addon.IsVisible && addon.IsReady)
                return addon;
        }

        return default;
    }

    private void DrawTransfer()
    {
        var addon = TransferWindow();
        if (addon.Address == 0 || StandaloneTransfer())
            return;

        using var scope = new CommandStyle(Palette);
        var style = ImGui.GetStyle();
        var buttonWidth = MathF.Max(ImGui.CalcTextSize("Deposit all").X, ImGui.CalcTextSize("Withdraw all").X)
            + 2 * style.FramePadding.X + Unit;
        const string crystalLabel = "Include crystals";
        var checkboxWidth = ImGui.GetFrameHeight() + style.ItemInnerSpacing.X + ImGui.CalcTextSize(crystalLabel).X;
        var width = 2 * (buttonWidth + style.WindowPadding.X + style.ItemSpacing.X) + checkboxWidth;
        var height = ImGui.GetFrameHeight() + 2 * style.WindowPadding.Y;
        if (transfer != null) height += ImGui.GetFrameHeight() + style.ItemSpacing.Y;
        var viewport = ImGui.GetMainViewport();
        var origin = viewport.WorkPos;
        var edge = origin + viewport.WorkSize;
        var x = viewport.Pos.X + addon.Position.X + (addon.ScaledWidth - width) / 2;
        var y = viewport.Pos.Y + addon.Position.Y + addon.ScaledHeight;

        ImGui.SetNextWindowPos(new Vector2(
            Math.Clamp(x, origin.X, MathF.Max(origin.X, edge.X - width)),
            Math.Clamp(y, origin.Y, MathF.Max(origin.Y, edge.Y - height))));
        ImGui.SetNextWindowSize(new Vector2(width, height));
        var visible = ImGui.Begin("Retainer Transfer###UtilityBeltTransfer",
            ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoMove |
            ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav | ImGuiWindowFlags.NoDocking);
        try
        {
            if (!visible) return;
            TransferButton(addon, true, "Deposit all", buttonWidth);
            ImGui.SameLine();
            TransferButton(addon, false, "Withdraw all", buttonWidth);
            ImGui.SameLine();
            ImGui.BeginDisabled(transfer != null);
            Option(crystalLabel,config.TransferCrystals == true,v => config.TransferCrystals = v);
            ImGui.EndDisabled();
            if (transfer is { } current)
            {
                if (current.Sorting) ImGui.TextUnformatted("Sorting inventory...");
                else
                {
                    ImGui.TextUnformatted($"{current.Processed}/{current.Total} stacks");
                    ImGui.SameLine();
                    CommandStyle.Progress(Palette,(float)current.Processed/Math.Max(1,current.Total),new(-1,Unit*.65f));
                }
            }
        }
        finally { ImGui.End(); }
    }

    private void TransferButton(AtkUnitBasePtr addon, bool deposit, string label, float width)
    {
        var active = transfer?.Deposit == deposit;
        var ctrlHeld = ImGui.GetIO().KeyCtrl;
        ImGui.BeginDisabled(!active && (!ctrlHeld || transfer != null || Environment.TickCount64 < nextStartAt));
        var clicked = CommandStyle.Button(Palette,
            (active ? "Pause" : label) + (deposit ? "###Deposit" : "###Withdraw"), new Vector2(width, 0));
        ImGui.EndDisabled();

        if (active && clicked)
            StopTransfer("Paused");
        else if (clicked && ctrlHeld && transfer == null)
            StartTransfer(addon, deposit);
        else if (!ctrlHeld && transfer == null && ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            ImGui.SetTooltip(deposit ? "Ctrl-click to sort your bags, then deposit all." : "Ctrl-click to withdraw all.");
    }

    private void StartTransfer(AtkUnitBasePtr addon, bool deposit)
    {
        var retainer = RetainerManager.Instance();
        var inventory = InventoryManager.Instance();
        var numeric = gui.GetAddonByName("InputNumeric");
        if (player.ContentId == 0 || StandaloneTransfer(true) || loading || retainer == null || retainer->LastSelectedRetainerId == 0 || inventory == null ||
            !TransferRun.InventoriesLoaded(inventory, config.TransferCrystals == true) || HasOtherDialog() || numeric.IsVisible)
        {
            Print("Retainer Transfer: Wait for the inventories to load and close any open inventory dialogs.");
            return;
        }

        var request = new TransferRun(inventory, deposit, config.TransferCrystals == true, addon.Address, retainer->LastSelectedRetainerId,player.ContentId,client.TerritoryType,
            Environment.TickCount64 + MoveIntervalMs);
        if (!deposit && request.Count == 0)
        {
            Print("Retainer Transfer: The source inventory is empty.");
            return;
        }

        transfer = request;
    }

    private void TransferWindowClosing(AddonEvent eventType, AddonArgs args)
    {
        if (transfer?.Window == args.Addon.Address)
            StopTransfer("Retainer window closed");
    }

    private void UpdateTransfer()
    {
        if (transfer is not { } current)
            return;

        try
        {
            TickTransfer(current);
        }
        catch (Exception exception)
        {
            sceneLog.Error(exception, "Retainer transfer failed");
            StopTransfer("Transfer failed");
        }
    }

    private void TickTransfer(TransferRun current)
    {
        var addon = TransferWindow();
        var retainer = RetainerManager.Instance();
        var inventory = InventoryManager.Instance();
        if (!config.RetainerTransfer || loading || current.Owner != player.ContentId || current.Zone != client.TerritoryType ||
            StandaloneTransfer() || addon.Address != current.Window || retainer == null || retainer->LastSelectedRetainerId != current.RetainerId ||
            inventory == null || !TransferRun.InventoriesLoaded(inventory, current.IncludeCrystals))
        {
            StopTransfer("Retainer inventory closed or changed");
            return;
        }

        var now = Environment.TickCount64;
        var numeric = gui.GetAddonByName("InputNumeric");
        if (HasOtherDialog() || (numeric.IsVisible && numeric.Address != current.QuantityDialog))
        {
            StopTransfer("An inventory dialog opened");
            return;
        }

        if (current.Sorting)
        {
            SortForDeposit(current,inventory,now);
            return;
        }
        if (now < current.NextMoveAt)
            return;

        if (current.Count == 0)
        {
            StopTransfer("Finished");
            return;
        }

        var slot = current.Next;
        var item = inventory->GetInventorySlot(slot.Container, slot.Index);
        if (item == null)
        {
            StopTransfer("A source inventory slot became unavailable");
            return;
        }

        if (current.WaitingForMove)
        {
            if (numeric.IsVisible && current.QuantityDialog != 0 && !current.ConfirmedQuantity)
            {
                if (!slot.Matches(item) || item->Quantity != slot.Quantity)
                {
                    StopTransfer("The source stack changed");
                    return;
                }

                if (TryConfirmQuantity(numeric, current.RequestedQuantity))
                {
                    current.ConfirmedQuantity = true;
                    current.NextMoveAt = now + MoveIntervalMs;
                    current.Deadline = now + MoveTimeoutMs;
                    return;
                }
            }

            // Wait for the game to acknowledge this stack before issuing another command.
            if (!numeric.IsVisible && (item->ItemId == 0 || item->Quantity <= 0))
            {
                RecordTransfer(current,slot.Quantity);
                current.Advance(moved: true);
            }
            else if (!numeric.IsVisible && slot.Matches(item) && item->Quantity > 0 && item->Quantity < slot.Quantity)
            {
                RecordTransfer(current,slot.Quantity-item->Quantity);
                current.RecordPartialMove(item->Quantity);
            }
            else if (now >= current.Deadline)
            {
                if (numeric.IsVisible)
                    StopTransfer("The quantity dialog stayed open");
                else
                {
                    RecordTransfer(current,0);
                    current.Advance(moved: false);
                }
            }

            return;
        }

        if (!slot.Matches(item) || item->Quantity != slot.Quantity)
        {
            current.Advance(moved: false);
            return;
        }

        var quantity = GetTransferQuantity(inventory, current, slot);
        if (quantity == 0)
        {
            current.Advance(moved: false);
            return;
        }

        var agent = AgentRetainer.Instance();
        if (agent == null || !agent->IsAgentActive())
        {
            StopTransfer("Retainer transfer controls unavailable");
            return;
        }

        var sample = WorkSample.Start();
        current.WaitingForMove = true;
        current.NextMoveAt = now + MoveIntervalMs;
        current.Deadline = now + MoveTimeoutMs;
        current.RequestedQuantity = quantity;
        var partial = quantity < slot.Quantity && !slot.IsCrystal;
        // The native crystal commands always prompt. Ordinary stacks prompt only for a partial move.
        var command = current.Deposit ? (partial ? 4UL : 1UL) : (partial ? 3UL : 0UL);
        agent->InventoryContextEvent.HandleCallback(slot.Index, slot.Container, 0, command);
        current.Cost = sample.Measure(false);
        if (slot.IsCrystal || partial)
        {
            // Only accept a quantity dialog opened by this call.
            var prompt = gui.GetAddonByName("InputNumeric");
            if (prompt.IsVisible)
                current.QuantityDialog = prompt.Address;
        }
    }

    private void RecordTransfer(TransferRun current,int moved)
    {
        var id = current.Next.ItemId;
        string? name = moved > 0 ? data.GetExcelSheet<Item>().GetRowOrDefault(id)?.Name.ExtractText() ?? $"Item {id}" : null;
        activity.RecordCost(current.Deposit ? "Retainer deposit" : "Retainer withdrawal",
            current.Cost with { Confirmed = moved > 0 ? 1 : 0 },name,moved);
    }

    private void SortForDeposit(TransferRun current,InventoryManager* inventory,long now)
    {
        var order = ItemOrderModule.Instance();
        var ui = UIModule.Instance();
        if (now >= current.Deadline)
        {
            StopTransfer("Inventory sort could not be confirmed. Deposit cancelled");
            return;
        }
        if (order == null || ui == null || order->InventorySorter == null) return;
        var sorter = order->InventorySorter;
        if (!current.SortStarted)
        {
            if (sorter->SortFunctionIndex >= 0) return;
            if (sorter->Items.LongCount != 140) return;
            for (int i=0;i<140;i++)
            {
                var entry = sorter->Items[i].Value;
                if (entry == null) return;
                current.PreviousSlots[i] = ExtraRules.BagIndex(entry->Page,entry->Slot);
            }
            var sample = WorkSample.Start();
            if (sorter->SortFunctions.LongCount == 0) SendSort(ui,"/itemsort condition inventory id asc");
            SendSort(ui,"/itemsort execute inventory");
            current.Cost = sample.Measure(false);
            current.SortStarted = true;
            current.NextMoveAt = now + 500;
        }
        // A previous sort can leave 100% in the UI even if this command was declined.
        if (sorter->SortFunctionIndex >= 0) current.SawSort = true;
        if (!current.SawSort && sorter->Items.LongCount == 140)
        {
            for (int i=0;i<140;i++)
            {
                var entry = sorter->Items[i].Value;
                if (entry == null) return;
                if (current.PreviousSlots[i] == ExtraRules.BagIndex(entry->Page,entry->Slot)) continue;
                current.SawSort = true;
                break;
            }
        }
        if (!ExtraRules.SortReady(current.SawSort,now,current.NextMoveAt,sorter->SortFunctionIndex,sorter->PercentComplete)) return;
        if (!current.ReadSortedBags(inventory,sorter))
        {
            StopTransfer("Sorted bag order unavailable");
            return;
        }
        activity.RecordCost("Inventory sort",current.Cost with { Confirmed = 1 });
        if (current.Count == 0) StopTransfer("The source inventory is empty");
    }

    private static void SendSort(UIModule* ui,string command)
    {
        var text = new Utf8String(command);
        try { ui->ProcessChatBoxEntry(&text,0,false); }
        finally { text.Dtor(); }
    }

    private int GetTransferQuantity(InventoryManager* inventory, TransferRun current, TransferSlot slot)
    {
        if (!data.GetExcelSheet<Item>().TryGetRow(slot.ItemId, out var item))
            return slot.Quantity;

        var stackSize = Math.Max(1, (int)item.StackSize);
        if (slot.IsCrystal)
        {
            var destination = current.Deposit ? InventoryType.RetainerCrystals : InventoryType.Crystals;
            var other = inventory->GetInventorySlot(destination, slot.Index);
            return other == null ? 0 : Math.Clamp(stackSize - other->Quantity, 0, slot.Quantity);
        }

        var capacity = 0;
        foreach (var type in current.DestinationPages)
        {
            var bag = inventory->GetInventoryContainer(type);
            for (var index = 0; index < bag->Size; index++)
            {
                var other = bag->GetInventorySlot(index);
                if (other == null || other->IsSymbolic)
                    continue;

                if (other->ItemId == 0)
                    return slot.Quantity;

                if (stackSize > 1 && other->ItemId == slot.ItemId && other->Flags == slot.Flags)
                {
                    capacity += Math.Max(0, stackSize - other->Quantity);
                    if (capacity >= slot.Quantity)
                        return slot.Quantity;
                }
            }
        }

        return capacity;
    }

    private static bool TryConfirmQuantity(AtkUnitBasePtr prompt, int available)
    {
        if (!prompt.IsReady)
            return false;

        var addon = (AtkUnitBase*)prompt.Address;
        if (addon->AtkValuesCount < 4 || addon->AtkValues == null)
            return false;

        var min = addon->AtkValues[2];
        var max = addon->AtkValues[3];
        if (min.Type != AtkValueType.UInt || max.Type != AtkValueType.UInt)
            return false;

        var quantity = Math.Min((uint)available, max.UInt);
        if (quantity == 0 || quantity < min.UInt)
            return false;

        var value = new AtkValue { Type = AtkValueType.Int, Int = (int)quantity };
        addon->FireCallback(1, &value, true);
        return true;
    }

    private bool HasOtherDialog()
    {
        foreach (var name in OtherDialogs)
        {
            if (gui.GetAddonByName(name).IsVisible)
                return true;
        }

        return false;
    }

    private void StopTransfer(string reason)
    {
        if (transfer is not { } current)
            return;

        transfer = null;
        nextStartAt = current.WaitingForMove ? current.Deadline : 0;
        var unchanged = current.Skipped + current.Count;
        var remaining = unchanged == 0 ? "" : $" {unchanged} source stack(s) left or skipped.";
        Print($"Retainer Transfer: {reason}. Cleared {current.Moved} source stack(s).{remaining}");
    }
}
