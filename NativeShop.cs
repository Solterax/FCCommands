using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Item = Lumina.Excel.Sheets.Item;

namespace FCCommands;

public sealed unsafe partial class Plugin
{
    // Shop.uld: list 16 uses renderer 1016, whose fourth node is numeric input 1007.
    // The buyback list (17) and sell prompts are separate controls.
    private readonly Dictionary<nint, QuantityEdit> quantityEdits = [];
    private const int ExtraQuantityWidth = 22;
    private const ushort QuantityWidth = 70 + ExtraQuantityWidth;
    private const int QuantityX = 277 - ExtraQuantityWidth;
    private const ushort ItemNameWidth = 250 - ExtraQuantityWidth;
    private readonly record struct QuantityEdit(int Digits, int Max, bool Widened);
    private nint editedShop;
    private Purchase? observed;

    private void NativeQuantities(AtkUnitBase* addon, bool enable)
    {
        if (editedShop != (nint)addon)
        {
            // Renderer addresses are only keys. Never follow one after the addon closes.
            quantityEdits.Clear();
            observed = null;
            editedShop = (nint)addon;
        }
        if (addon == null || (!enable && quantityEdits.Count == 0)) return;
        var node = addon->GetNodeById(16);
        if (node == null) return;
        var list = node->GetAsAtkComponentList();
        if (list == null || list->ItemRendererList == null || list->ListLength is <= 0 or > 1000) return;
        var shop = GilShop(addon);
        int rows = enable && shop != null ? RowCount(addon,false) : 0;
        var items = data.GetExcelSheet<Item>();
        for (int i = 0; i < list->ListLength; i++)
        {
            var renderer = list->GetItemRenderer(i);
            if (renderer == null) continue;
            var field = renderer->GetNodeById(4);
            if (field == null) continue;
            var input = field->GetAsAtkComponentNumericInput();
            if (input == null) continue;

            var key = (nint)input;
            bool patched = quantityEdits.TryGetValue(key,out var edit);
            int nativeMax = patched && input->Data.Max == edit.Max ? 99 : input->Data.Max;
            int limit = nativeMax;
            if (i < rows && nativeMax == 99)
            {
                int index = shop->VisibleItems[i];
                if (index >= 0 && index < shop->ItemsCount && index < shop->Items.Length)
                {
                    ref var item = ref shop->Items[index];
                    if (item.PriceBuy > 0 && !item.IsUnique && items.GetRowOrDefault(item.ItemId) is { } info)
                        limit = Purchase.NativeLimit(nativeMax,(int)info.StackSize,info.IsUnique || info.IsCollectable);
                }
            }

            var label = renderer->GetNodeById(3);
            if (limit > nativeMax)
            {
                if (!patched)
                {
                    // Give the third digit space on the left, keeping +/- and price aligned.
                    bool widen = label != null && label->Width == 250 && field->Width == 70 && field->X == 277;
                    edit = new(input->Digits,limit,widen);
                    if (widen)
                    {
                        label->SetWidth(ItemNameWidth);
                        field->SetXFloat(QuantityX);
                        field->SetWidth(QuantityWidth);
                    }
                }
                if (!patched || edit.Max != limit) quantityEdits[key] = edit with { Max = limit };
                if (input->Data.Max != limit) input->Data.Max = limit;
                if (input->Digits < 3) input->Digits = 3;
            }
            else if (patched)
            {
                quantityEdits.Remove(key);
                if (input->Data.Max == edit.Max) input->Data.Max = 99;
                if (input->Digits == 3) input->Digits = edit.Digits;
                if (input->Value > input->Data.Max) input->SetValue(input->Data.Max);
                if (edit.Widened && field->Width == QuantityWidth && field->X == QuantityX)
                {
                    field->SetWidth(70);
                    field->SetXFloat(277);
                    if (label != null && label->Width == ItemNameWidth) label->SetWidth(250);
                }
            }
        }
        if (rows > 0 && order == null) ObserveNativePurchase(addon,rows);
        else observed = null;
    }

    // Only the game buys and confirms native orders. Count an outcome when both
    // the item increase and gil debit match the transaction we observed.
    private void ObserveNativePurchase(AtkUnitBase* addon, int rows)
    {
        var shop = GilShop(addon);
        long now = Environment.TickCount64;
        if (observed is { } p)
        {
            if (player.ContentId != p.Offer.Owner || now >= p.Deadline) observed = null;
            else if (ReadStock(p.Offer) is { } after && p.Matches(after,p.Quantity))
            {
                activity.Bought(p.Offer.Name,"gil",p.Quantity,p.Cost);
                observed = null;
                return;
            }
            else if (shop->TransactionItemId == p.Offer.Item && shop->TransactionItemCount == p.Quantity) return;
            else observed = null;
        }
        if (shop->TransactionType != 1 || shop->TransactionItemCount is < 100 or > 999 ||
            Visible("SelectYesno") == null) return;
        for (int i = 0; i < rows; i++)
        {
            int index = shop->VisibleItems[i];
            if (index < 0 || index >= shop->ItemsCount || index >= shop->Items.Length ||
                shop->Items[index].ItemId != shop->TransactionItemId) continue;
            if (ReadOffer(addon,false,i) is { } offer && ReadStock(offer) is { } before)
                observed = new(offer,before,shop->TransactionItemCount,false,999) { Deadline = now + 30000 };
            return;
        }
    }
}
