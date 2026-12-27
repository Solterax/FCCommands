using FFXIVClientStructs.FFXIV.Component.GUI;
using Lumina.Excel.Sheets;

namespace FCCommands;

public sealed unsafe partial class Plugin
{
    private const string CreditShop = "FreeCompanyCreditShop";
    private sealed record TankEdit(nint Window, ushort Id, nint Input, int Digits, float RankX,
        ushort LabelWidth, QuantityLayout Layout)
    {
        public int Limit;
        public Purchase? Pending;
    }
    private TankEdit? tankEdit;

    private void UpdateTanks(bool enable)
    {
        if (!enable && tankEdit == null) return;
        var addon = (AtkUnitBase*)gui.GetAddonByName(CreditShop).Address;
        if (addon == null || !addon->IsReady || addon->AtkValues == null || addon->AtkValuesCount != 170)
        {
            tankEdit = null;
            return;
        }

        // The workshop sells a single item. Other FC exchanges use the
        // same window, so neither the window name nor row zero alone suffices.
        var values = addon->AtkValues;
        if (values[9].UInt != 1 || values[30].UInt != Purchase.TankId ||
            values[110].Type != AtkValueType.Int || values[130].UInt == 0)
        {
            tankEdit = null;
            return;
        }
        var node = addon->GetNodeById(27);
        var list = node == null ? null : node->GetAsAtkComponentList();
        if (list == null || list->ItemRendererList == null || list->ListLength != 1) return;
        var row = list->GetItemRenderer(0);
        if (row == null) return;
        var field = row->GetNodeById(5);
        var input = field == null ? null : field->GetAsAtkComponentNumericInput();
        var rank = row->GetNodeById(4);
        var label = row->GetNodeById(3);
        if (input == null || rank == null || label == null || rank->Type != NodeType.Text || label->Type != NodeType.Text) return;
        if (tankEdit is { } previous && (previous.Window != (nint)addon || previous.Id != addon->Id ||
            previous.Input != (nint)input)) tankEdit = null;

        var timer = WorkSample.Start();
        var stock = new Stock((int)values[90].UInt,values[3].UInt);
        var now = Environment.TickCount64;
        if (tankEdit?.Pending is { } p)
        {
            if (p.Offer.Owner != player.ContentId || now >= p.Deadline) tankEdit.Pending = null;
            else if (p.Matches(stock))
            {
                activity.Bought(p.Offer.Name,"FC credits",p.Quantity,p.Cost);
                tankEdit.Pending = null;
            }
        }
        int cap = values[110].Int;
        bool ours = tankEdit != null && cap == tankEdit.Limit;
        int limit = enable && addon->IsVisible && player.ContentId != 0 && !loading
            ? Purchase.TankLimit(values[30].UInt,ours ? 99 : cap,values[3].UInt,values[130].UInt)
            : 0;
        if (limit <= 99)
        {
            if (tankEdit is not { } old) return;
            tankEdit = null;
            if (ours) values[110].Int = 99;
            if (input->Data.Max == old.Limit) input->Data.Max = ours ? 99 : Math.Clamp(cap,1,99);
            if (input->Digits == 3) input->Digits = old.Digits;
            old.Layout.Apply(field,null,input,false);
            rank->SetXFloat(old.RankX);
            label->SetWidth(old.LabelWidth);
            if (input->Value > input->Data.Max && addon->IsVisible) input->SetValue(input->Data.Max);
            return;
        }

        if (tankEdit == null)
        {
            if (input->Data.Max != 99 || field->Width is < 60 or > 85 ||
                data.GetExcelSheet<Item>().GetRowOrDefault(Purchase.TankId) is not { StackSize: 999 }) return;
            tankEdit = new((nint)addon,addon->Id,(nint)input,input->Digits,rank->X,label->Width,new QuantityLayout(null,input));
        }
        var edit = tankEdit;
        // The row renderer clamps the quantity against slot 110 before
        // updating the numeric control. Keep both limits in sync.
        edit.Limit = limit;
        values[110].Int = limit;
        input->Data.Max = limit;
        input->Digits = 3;
        if (input->Value > limit) input->SetValue(limit);
        edit.Layout.Apply(field,null,input,true);
        var rankLeft = edit.RankX - QuantityLayout.Extra;
        if (rank->X != rankLeft) rank->SetXFloat(rankLeft);
        var nameWidth = (ushort)Math.Clamp((int)(rankLeft-label->X),1,edit.LabelWidth);
        if (label->Width != nameWidth) label->SetWidth(nameWidth);

        if (edit.Pending == null && input->Value is > 99 and <= 999 && Visible("SelectYesno") != null)
        {
            var offer = new Offer(player.ContentId,Purchase.TankId,(int)values[130].UInt,NodeText((AtkTextNode*)label));
            edit.Pending = new(offer,stock,input->Value,now+30000);
        }
        activity.Record("Credit Exchange updates",timer,true);
    }
}
