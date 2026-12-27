using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Event;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Item = Lumina.Excel.Sheets.Item;

namespace FCCommands;

public sealed unsafe partial class Plugin
{
    private readonly List<Offer> offers = [];
    private Purchase? order, review;
    private Offer? choice;
    private bool shopVisible, until, dismissed;
    private int requested = 1;
    private long scanAt;
    private nint shopAddress;
    private string shopMessage = "", shopFilter = "";

    private static ShopEventHandler* GilShop(AtkUnitBase* addon)
    {
        var proxy = ShopEventHandler.AgentProxy.Instance();
        return proxy != null && proxy->AddonId == addon->Id ? proxy->Handler : null;
    }

    private static int RowCount(AtkUnitBase* addon, bool exchange)
    {
        if (exchange)
        {
            var a = AgentShop.Instance();
            if (a == null || !a->IsAgentActive() || !a->IsAddonReady() ||
                a->ItemReceiveCount is <= 0 or > 1000 || a->ItemCostCount < a->ItemReceiveCount ||
                a->ItemCostCount > a->ItemReceiveCount * 3 || a->ItemCostCount % a->ItemReceiveCount != 0 ||
                a->ItemReceive == null || a->ItemCost == null) return 0;
            return a->ItemReceiveSpan.Length;
        }
        var shop = GilShop(addon);
        return shop == null || shop->CurrentMode != 1 || shop->BuybackTabActive || shop->IsTradingWithRetainer
            ? 0 : Math.Min(shop->VisibleItemsCount,shop->VisibleItems.Length);
    }

    private Offer? ReadOffer(AtkUnitBase* addon, bool exchange, int row)
    {
        uint id, currency = 1;
        string payment = "gil";
        int price;
        if (exchange)
        {
            var a = AgentShop.Instance();
            var rewards = a->ItemReceiveSpan;
            var reward = rewards[row];
            if (reward.ItemCount != 1) return null;
            id = reward.ItemId;
            var costs = a->ItemCostSpan;
            int width = costs.Length / rewards.Length;
            currency = 0;
            price = 0;
            foreach (var c in costs.Slice(row*width,width))
            {
                if (c.ItemId == 0 && c.ItemCount == 0) continue;
                if (currency != 0 || c.ItemId <= 19 || c.ItemId == id || c.ItemCount is 0 or > int.MaxValue) return null;
                currency = c.ItemId;
                price = (int)c.ItemCount;
            }
            if (currency == 0 || data.GetExcelSheet<Item>().GetRowOrDefault(currency) is not { } cost) return null;
            payment = cost.Name.ExtractText();
            if (payment.Length == 0) return null;
        }
        else
        {
            var shop = GilShop(addon);
            int i = shop->VisibleItems[row];
            if (i < 0 || i >= shop->ItemsCount || i >= shop->Items.Length) return null;
            ref var item = ref shop->Items[i];
            if (item.IsHQ || item.IsUnique) return null;
            price = item.PriceBuy;
            id = item.ItemId;
        }
        if (price <= 0 || id <= 19 || data.GetExcelSheet<Item>().GetRowOrDefault(id) is not { } info ||
            info.StackSize is <= 1 or > 9999 || info.IsUnique || info.IsCollectable) return null;
        var name = info.Name.ExtractText();
        return name.Length == 0 ? null : new Offer(player.ContentId,(nint)addon,addon->Id,row,id,currency,price,(int)info.StackSize,name,payment);
    }

    private static Stock? ReadStock(Offer offer)
    {
        var inv = InventoryManager.Instance();
        if (inv == null) return null;
        int held = 0, room = 0;
        for (int page = 0; page < 4; page++)
        {
            var bag = inv->GetInventoryContainer((InventoryType)((int)InventoryType.Inventory1 + page));
            if (bag == null || !bag->IsLoaded || bag->Size is <= 0 or > 140) return null;
            for (int i = 0; i < bag->Size; i++)
            {
                var slot = bag->GetInventorySlot(i);
                if (slot == null) return null;
                if (slot->ItemId == 0) room += offer.Stack;
                else if (slot->ItemId == offer.Item && !slot->IsCollectable())
                {
                    held += slot->Quantity;
                    if (slot->Flags == 0) room += Math.Max(0,offer.Stack-slot->Quantity);
                }
            }
        }
        long money = offer.Exchange ? inv->GetInventoryItemCount(offer.Currency,false,false,false) : inv->GetGil();
        return new(held,room,money);
    }

    private void StopShopping(string reason)
    {
        shopMessage = reason;
        if (order is { } p)
        {
            shopMessage = $"{reason} Confirmed {p.Done:N0}/{p.Quantity:N0} {p.Offer.Name}.";
            if (p.Pending > 0) shopMessage += " Check the last batch before ordering again.";
            Print(shopMessage);
        }
        review = order = null;
        scanAt = 0;
    }

    private void UpdateShopping()
    {
        if (!config.ShopTools && quantityEdits.Count == 0 && order == null && shopAddress == 0) return;
        try { ShopTick(); }
        catch (Exception ex)
        {
            dismissed = true;
            shopVisible = false;
            StopShopping("Stopped after a shop error.");
            Warn("Shop unavailable. " + ex.GetType().Name);
        }
    }

    private void ShopTick()
    {
        var addon = Visible("ShopExchangeItem");
        bool exchange = addon != null;
        if (!exchange) addon = Visible("Shop");
        var gil = exchange ? null : addon;
        if (!config.ShopTools || !(config.Multiple || config.Until) || player.ContentId == 0 || objects.LocalPlayer == null)
            addon = null;
        if (shopAddress != (nint)addon)
        {
            StopShopping("Shop changed.");
            shopAddress = (nint)addon;
            offers.Clear();
            dismissed = shopVisible = false;
            shopMessage = shopFilter = "";
            choice = null;
            requested = 1;
            until = config.Until && (config.PreferUntil || !config.Multiple);
        }
        if (!dismissed && (quantityEdits.Count > 0 || (gil != null && config.ShopTools && config.Multiple)))
        {
            var timer = WorkSample.Start();
            NativeQuantities(gil,addon != null && config.Multiple);
            activity.Record("Shop row updates",timer,quantityEdits.Count > 0);
        }
        if (gil == null && editedShop != 0) NativeQuantities(null,false);
        if (addon == null || dismissed) return;
        if (!open || !specialOrdersVisible)
        {
            if (order != null || review != null) StopShopping("Special orders closed.");
            return;
        }
        if (review is { } preview && !(preview.Until ? config.Until : config.Multiple)) review = null;
        long now = Environment.TickCount64;
        if (order is { } active)
        {
            if (!(active.Until ? config.Until : config.Multiple)) { StopShopping("Mode disabled."); return; }
            if (now < active.Next) return;
            var sample = WorkSample.Start();
            try { Advance(addon,exchange,active,now); }
            finally { activity.Record("Shop checks",sample,true); }
            return;
        }
        if (now < scanAt) return;
        scanAt = now + 500;
        var start = WorkSample.Start();
        int rows = RowCount(addon,exchange);
        offers.Clear();
        for (int i = 0; i < rows; i++)
            if (ReadOffer(addon,exchange,i) is { } offer) offers.Add(offer);
        if (choice is { } selected && !offers.Contains(selected)) { choice = null; review = null; }
        shopVisible = offers.Count > 0;
        activity.Record("Shop scans",start,shopVisible);
    }

    private void Advance(AtkUnitBase* addon, bool exchange, Purchase p, long now)
    {
        var o = p.Offer;
        if (now >= p.Deadline || o.Exchange != exchange || o.Row >= RowCount(addon,exchange) ||
            ReadOffer(addon,exchange,o.Row) != o || ReadStock(o) is not { } stock ||
            pending != null || joining != null || Visible("SelectOk") != null)
        {
            StopShopping("Shop changed, busy or timed out.");
            return;
        }
        p.Next = now + 75;
        var yes = Visible("SelectYesno");
        var dialog = Visible("ShopExchangeItemDialog");
        if (p.Pending > 0)
        {
            if (p.Matches(stock,p.Done+p.Pending))
            {
                activity.Bought(o.Name,o.Payment,p.Pending,(long)o.Price*p.Pending);
                p.Done += p.Pending;
                p.Pending = 0;
                p.Next = now + 450;
                p.Deadline = now + 10000;
                if (p.Done == p.Quantity) StopShopping("Finished.");
                return;
            }
            // Inventory and currency can arrive in separate updates. Never resubmit.
            if (p.Confirmed || !p.Matches(stock,p.Done) || stock.Room < p.Pending) return;
            if (exchange && dialog != null && yes == null)
            {
                var a = AgentShop.Instance();
                if ((a->DialogAddonId != dialog->Id && dialog->ParentId != addon->Id && dialog->HostId != addon->Id) ||
                    a->SelectedItemIndex != o.Row || a->SelectedItemStackSize != p.Pending) return;
                p.Confirmed = true;
                var ok = new AtkValue { Type = AtkValueType.Int, Int = 0 };
                dialog->FireCallback(1,&ok,true);
            }
            if (!exchange && yes != null && dialog == null)
            {
                var shop = GilShop(addon);
                var prompt = (AddonSelectYesno*)yes;
                var button = prompt->YesButton;
                if (shop->TransactionType != 1 || shop->TransactionItemId != o.Item || shop->TransactionItemCount != p.Pending ||
                    button == null || button->OwnerNode == null || !button->OwnerNode->IsVisible() || !button->IsEnabled ||
                    !Purchase.IsGilPrompt(Text(3406),NodeText(prompt->PromptText),(long)p.Pending*o.Price)) return;
                p.Confirmed = true;
                yes->FireCallbackInt(0);
            }
            return;
        }
        if (!p.Matches(stock,p.Done) || stock.Room < p.Quantity-p.Done || yes != null || dialog != null)
        {
            StopShopping("Inventory, balance or dialog changed.");
            return;
        }
        if (!exchange)
        {
            var shop = GilShop(addon);
            if (shop->StartingBuy || shop->WaitingForTransactionToFinish) return;
        }
        p.Pending = p.Batch;
        p.Confirmed = false;
        p.Deadline = now + 10000;
        AtkValue* args = stackalloc AtkValue[]
        {
            new() { Type = AtkValueType.Int, Int = 0 },
            new() { Type = AtkValueType.Int, Int = o.Row },
            new() { Type = AtkValueType.Int, Int = p.Pending },
            default
        };
        addon->FireCallback(exchange ? 3u : 4u,args,exchange);
    }
}
