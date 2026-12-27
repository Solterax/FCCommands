using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using System.Numerics;

namespace FCCommands;

public sealed unsafe partial class Plugin
{
    private bool? shopCollapse;
    private void DrawShopping()
    {
        if (!shopVisible && order == null) return;
        var viewport = ImGui.GetMainViewport();
        var size = Vector2.Min(viewport.WorkSize*.96f,new Vector2(26,22)*Unit);
        ImGui.SetNextWindowPos(viewport.WorkPos + new Vector2(viewport.WorkSize.X-size.X-Unit,Unit*4),ImGuiCond.FirstUseEver);
        ImGui.SetNextWindowSize(size,ImGuiCond.FirstUseEver);
        ImGui.SetNextWindowSizeConstraints(Vector2.Min(size,new Vector2(21,14)*Unit),viewport.WorkSize);
        if (shopCollapse.HasValue) ImGui.SetNextWindowCollapsed(shopCollapse.Value);
        shopCollapse = null;
        bool shown = true;
        bool body = ImGui.Begin("NPC shopping###ExtraShop",ref shown);
        try
        {
            TitleCollapse(ref shopCollapse);
            if (!shown)
            {
                StopShopping("Panel closed.");
                dismissed = true;
                shopVisible = false;
                return;
            }
            if (!body) return;
            if (Tool(FontAwesomeIcon.Cog,"NPC shopping settings",0)) { detail = "shop"; showShops = true; tweakFilter = ""; }
            ImGui.SameLine();
            Tool(FontAwesomeIcon.History,"Activity history and performance",1);
            ImGui.SameLine();
            ImGui.TextColored(Palette[Tone.Heading],order != null ? "Buying" : review != null ? "Review order" : "Bulk Buy");
            ImGui.Separator();
            if (order is { } p)
            {
                Wrapped(p.Offer.Name);
                Wrapped($"{p.Done:N0} / {p.Quantity:N0} confirmed");
                CommandStyle.Progress(Palette,(float)p.Done/p.Quantity,new(-1,Unit*.65f));
                if (CommandStyle.Button(Palette,"Cancel remaining batches")) StopShopping("Cancelled.");
                Wrapped("A batch already submitted may still complete.");
                return;
            }
            if (review is { } quote)
            {
                Wrapped($"Buy {quote.Quantity:N0} × {quote.Offer.Name} for {quote.Cost:N0} {quote.Offer.Payment}?");
                Wrapped($"Bags after purchase: {quote.Start.Held+quote.Quantity:N0}");
                Wrapped($"{(quote.Quantity+quote.Limit-1)/quote.Limit:N0} batches · automatic confirmation");
                if (CommandStyle.Button(Palette,"Confirm purchase"))
                {
                    order = quote;
                    review = null;
                    order.Deadline = Environment.TickCount64 + 10000;
                    return;
                }
                ImGui.SameLine();
                if (CommandStyle.Button(Palette,"Back")) review = null;
                return;
            }
            if (!config.Multiple) until = true;
            if (!config.Until) until = false;
            if (config.Multiple && ImGui.RadioButton("Buy Multiple",!until)) until = false;
            if (config.Multiple && config.Until) ImGui.SameLine();
            if (config.Until && ImGui.RadioButton("Buy Until",until)) until = true;
            ImGui.SetNextItemWidth(-1);
            if (ImGui.BeginCombo("##item",choice?.Name ?? "Choose a shop item"))
            {
                try
                {
                    ImGui.SetNextItemWidth(-1);
                    ImGui.InputTextWithHint("##shopFilter","Find an item",ref shopFilter,80);
                    foreach (var o in offers)
                    {
                        if (!o.Name.Contains(shopFilter.Trim(),StringComparison.OrdinalIgnoreCase)) continue;
                        if (ImGui.Selectable($"{o.Name} · {o.Price:N0} {o.Payment}##{o.Row}",choice == o))
                        {
                            choice = o;
                            shopMessage = "";
                        }
                    }
                }
                finally { ImGui.EndCombo(); }
            }
            if (choice is not { } item || ReadStock(item) is not { } stock) return;
            Wrapped($"In bags: {stock.Held:N0} · Room: {stock.Room:N0}");
            Tooltip("Buy Until counts normal and high quality in the four main bags.");
            Wrapped($"{item.Price:N0} {item.Payment} each · Balance: {stock.Money:N0}");
            ImGui.SetNextItemWidth(Unit*9);
            ImGui.InputInt(until ? "Target total" : "Quantity to buy",ref requested);
            var error = Purchase.Check(requested,until,stock,item.Price,out int amount);
            if (error == null)
            {
                Wrapped($"Buy {amount:N0} for {(long)amount*item.Price:N0} {item.Payment}");
                if (CommandStyle.Button(Palette,"Review purchase"))
                    review = new(item,stock,amount,until,Math.Clamp(config.BatchSize,1,99));
            }
            else Wrapped(error);
            if (shopMessage.Length > 0) Wrapped(shopMessage);
        }
        finally { ImGui.End(); }
    }
}
