using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Item = Lumina.Excel.Sheets.Item;

namespace FCCommands;

public sealed unsafe partial class Plugin
{
    // Shop.uld: list 16 uses renderer 1016, whose fourth node is numeric input 1007.
    // The buyback list (17) and sell prompts are separate controls.
    private readonly Dictionary<nint, QuantityEdit> quantityEdits = [];
    private readonly record struct QuantityEdit(int Digits, int Max, QuantityLayout? Layout);

    // Keep the right edge anchored. Resizing the outer component alone can
    // leave its text, background and mouse target at their two-digit widths.
    private sealed class QuantityLayout
    {
        private const int Extra = 32;
        private readonly float left;
        private readonly ushort width, nameWidth;
        private readonly List<(uint Id, ushort Width, float X)> parts = [];

        internal QuantityLayout(AtkResNode* field, AtkResNode* label, AtkComponentNumericInput* input)
        {
            left = field->X;
            width = field->Width;
            nameWidth = label == null ? (ushort)0 : label->Width;
            for (uint id = 4; id <= 9; id++)
            {
                var node = input->GetNodeById(id);
                if (node == null || node == field) continue;
                parts.Add((id,node->Width,node->X));
            }
        }

        internal void Apply(AtkResNode* field, AtkResNode* label, AtkComponentNumericInput* input, bool expanded)
        {
            int extra = expanded ? Extra : 0;
            if (label != null && nameWidth > 0)
                Width(label,expanded ? Math.Min(nameWidth,Math.Max(1,(int)(left-extra-label->X))) : nameWidth);
            Move(field,left-extra);
            Width(field,width+extra);
            foreach (var part in parts)
            {
                var node = input->GetNodeById(part.Id);
                if (node == null || node == field) continue;
                if (part.Id is 6 or 7)
                {
                    Width(node,part.Width);
                    Move(node,part.X+extra);
                }
                else Width(node,part.Width+extra);
            }

            static void Width(AtkResNode* node, int value)
            {
                if (node->Width != value) node->SetWidth((ushort)value);
            }
            static void Move(AtkResNode* node, float x)
            {
                if (node->X != x) node->SetXFloat(x);
            }
        }
    }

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
                if (!patched) edit = new(input->Digits,limit,null);
                if (edit.Layout == null && field->Width is >= 60 and <= 85 && field->X > 200)
                {
                    edit = edit with { Layout = new QuantityLayout(field,label,input) };
                    quantityEdits[key] = edit;
                }
                edit.Layout?.Apply(field,label,input,true);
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
                edit.Layout?.Apply(field,label,input,false);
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
                observed = new(offer,before,shop->TransactionItemCount,999) { Deadline = now + 30000 };
            return;
        }
    }
}
