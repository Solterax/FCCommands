using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Event;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Item = Lumina.Excel.Sheets.Item;

namespace FCCommands;

public sealed unsafe partial class Plugin
{
    private ushort purchaseSeen;

    private void ConfirmNpcPurchase()
    {
        var window = Visible("SelectYesno");
        if (window == null || !window->IsReady) { purchaseSeen = 0; return; }
        if (purchaseSeen == window->Id || loading || cinematic || pending != null || objects.LocalPlayer == null) return;
        var addon = Visible("Shop");
        if (addon == null || !addon->IsReady || Visible("ItemSearchResult") != null) return;
        var rows = RowCount(addon);
        if (rows == 0) return;
        var shop = GilShop(addon);
        if (shop == null || shop->TransactionType != 1 || shop->TransactionItemId == 0 ||
            shop->TransactionItemCount is < 1 or > 999) return;
        var dialog = (FFXIVClientStructs.FFXIV.Client.UI.AddonSelectYesno*)window;
        var yes = dialog->YesButton;
        var box = dialog->ConfirmCheckBox;
        if (yes == null || yes->OwnerNode == null || !yes->OwnerNode->IsVisible() || !yes->IsEnabled ||
            (box != null && box->OwnerNode != null && box->OwnerNode->IsVisible())) return;
        var prompt = NodeText(dialog->PromptText);
        if (!prompt.StartsWith("Purchase ",StringComparison.Ordinal)) return;
        var timer = WorkSample.Start();
        for (int i = 0; i < rows; i++)
        {
            int index = shop->VisibleItems[i];
            if (index < 0 || index >= shop->ItemsCount || index >= shop->Items.Length) continue;
            ref var item = ref shop->Items[index];
            if (item.ItemId != shop->TransactionItemId || item.IsHQ ||
                data.GetExcelSheet<Item>().GetRowOrDefault(item.ItemId) is not { } info) continue;
            int quantity = shop->TransactionItemCount;
            string name = (quantity == 1 ? info.Singular : info.Plural).ExtractText();
            if (!ExtraRules.GilPurchase(prompt,quantity,item.PriceBuy,name)) continue;
            purchaseSeen = window->Id;
            window->FireCallbackInt(0);
            activity.Record("NPC purchase confirmation clicks",timer,true);
            return;
        }
    }

    private bool dismissed;
    private nint lastShop;

    private static ShopEventHandler* GilShop(AtkUnitBase* addon)
    {
        var proxy = ShopEventHandler.AgentProxy.Instance();
        return proxy != null && proxy->AddonId == addon->Id ? proxy->Handler : null;
    }

    private static int RowCount(AtkUnitBase* addon)
    {
        var shop = GilShop(addon);
        return shop == null || shop->CurrentMode != 1 || shop->BuybackTabActive || shop->IsTradingWithRetainer
            ? 0 : Math.Min(shop->VisibleItemsCount,shop->VisibleItems.Length);
    }

    private Offer? ReadOffer(ShopEventHandler* shop, int row)
    {
        int i = shop->VisibleItems[row];
        if (i < 0 || i >= shop->ItemsCount || i >= shop->Items.Length) return null;
        ref var item = ref shop->Items[i];
        if (item.IsHQ || item.IsUnique || item.PriceBuy <= 0 || item.ItemId <= 19 ||
            data.GetExcelSheet<Item>().GetRowOrDefault(item.ItemId) is not { } info ||
            info.StackSize is <= 1 or > 9999 || info.IsUnique || info.IsCollectable) return null;
        var name = info.Name.ExtractText();
        return name.Length == 0 ? null : new Offer(player.ContentId,item.ItemId,item.PriceBuy,name);
    }

    private static Stock? ReadStock(Offer offer)
    {
        var inv = InventoryManager.Instance();
        if (inv == null) return null;
        int held = 0;
        for (int page = 0; page < 4; page++)
        {
            var bag = inv->GetInventoryContainer((InventoryType)((int)InventoryType.Inventory1 + page));
            if (bag == null || !bag->IsLoaded || bag->Size is <= 0 or > 140) return null;
            for (int i = 0; i < bag->Size; i++)
            {
                var slot = bag->GetInventorySlot(i);
                if (slot == null) return null;
                if (slot->ItemId == offer.Item && !slot->IsCollectable()) held += slot->Quantity;
            }
        }
        return new(held,inv->GetGil());
    }

    private void UpdateShopping()
    {
        if (!config.ShopTools && maximumHook == null && quantityEdits.Count == 0)
        {
            dismissed = false;
            lastShop = editedShop = 0;
            observed = null;
            return;
        }
        try
        {
            var addon = Visible("Shop");
            if ((nint)addon != lastShop)
            {
                lastShop = (nint)addon;
                dismissed = false;
            }
            if (addon == null && editedShop == 0 && maximumHook == null) return;
            if (dismissed && config.ShopTools) return;
            bool enable = config.ShopTools && player.ContentId != 0 && objects.LocalPlayer != null &&
                Visible("ShopExchangeItem") == null;
            var timer = WorkSample.Start();
            NativeQuantities(addon,enable);
            if (enable && addon != null) activity.Record("Shop row updates",timer,quantityEdits.Count > 0);
        }
        catch (Exception ex)
        {
            dismissed = true;
            Warn("Shop unavailable. " + ex.GetType().Name);
        }
    }
}
