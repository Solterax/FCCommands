using Dalamud.Bindings.ImGui;

namespace FCCommands;

public sealed partial class Config
{
    public HashSet<string> Disabled { get; set; } = [];
    public HashSet<string> Hidden { get; set; } = [];
    public HashSet<string> Exact { get; set; } = [];
    public bool Travel { get; set; } = true;
    public int SearchDelay { get; set; } = 1000;
    public bool ItemMenu { get; set; } = true;
    public bool MapsOnly { get; set; }
    public bool Utc { get; set; }
    public bool OwnerId { get; set; }
    public int GroupSize { get; set; } = 10;
    public bool MainFallback { get; set; } = true;
    public bool ShopTools { get; set; }
    public bool Multiple { get; set; } = true;
    public bool Until { get; set; } = true;
    public bool PreferUntil { get; set; }
    public int BatchSize { get; set; } = 99;
}

public sealed unsafe partial class Plugin
{
    private readonly Dictionary<string,string> descriptions = [];
    private string detail = "shop", tweakFilter = "";
    private bool scrollLeave;

    private bool Enabled(string name) => name is "/fcsettings" or "/utilitybelt" or "/extracommands" || !config.Disabled.Contains(name);

    private void Save() => pi.SavePluginConfig(config);
    private void Option(string label, bool value, Action<bool> set)
    {
        if (!ImGui.Checkbox(label,ref value)) return;
        set(value);
        Save();
    }

    private void Slider(string label, int value, int min, int max, Action<int> set)
    {
        ImGui.SetNextItemWidth(Unit * 10);
        if (ImGui.SliderInt(label,ref value,min,max)) set(Math.Clamp(value,min,max));
        if (ImGui.IsItemDeactivatedAfterEdit()) Save();
    }

    private void Toggle(string name, bool on)
    {
        if (on) config.Disabled.Remove(name);
        else
        {
            config.Disabled.Add(name);
            if (name == "/itemuses") guideOpen = false;
            if (name == "/fcaccept") joining = null;
            if (name == "/fcleave") leaveCandidate = 0;
            if (pending != null && name == (pending.SearchName == null ? "/fcleave" : "/fcinvite")) pending = null;
        }
        RefreshCommand(name);
    }

    private void DrawTweaks()
    {
        ImGui.SetNextItemWidth(-1);
        ImGui.InputTextWithHint("##findTweak","Search commands and tweaks",ref tweakFilter,80);
        if (tweakFilter.Trim().Length != 0) { TweakList("Search"); return; }
        if (!ImGui.BeginTabBar("categories", ImGuiTabBarFlags.FittingPolicyScroll)) return;
        try
        {
            foreach (var category in Categories)
            {
                bool select = scrollLeave && category == "Free Company" || showShops && category == "NPC shops";
                if (!ImGui.BeginTabItem(category, select ? ImGuiTabItemFlags.SetSelected : ImGuiTabItemFlags.None)) continue;
                try
                {
                    if (select) scrollLeave = showShops = false;
                    TweakList(category);
                }
                finally { ImGui.EndTabItem(); }
            }
        }
        finally { ImGui.EndTabBar(); }
    }

    private static readonly string[] Categories = ["All", "Enabled", "NPC shops", "Game", "Free Company", "Plugin lookup", "Plugin updates"];
    private bool showShops;
    private void TweakList(string category)
    {
        ImGui.BeginChild("rows" + category, System.Numerics.Vector2.Zero);
        try { TweakRows(category); }
        finally { ImGui.EndChild(); }
    }

    private bool Row(string key, string title, bool enabled, Action<bool> toggle)
    {
        Option("##enable"+key,enabled,toggle);
        Tooltip(enabled ? "Disable " + title : "Enable " + title);
        ImGui.SameLine();
        ImGui.SetNextItemOpen(detail == key);
        var expanded = ImGui.CollapsingHeader(title+"###details"+key);
        if (expanded != (detail == key))
        {
            detail = expanded ? key : "";
            leaveCandidate = 0;
        }
        return expanded;
    }

    private void TweakRows(string category)
    {
        var count = 0;
        bool Match(string title, string text, bool enabled) => category switch
        {
            "Search" => (title+" "+text).Contains(tweakFilter.Trim(),StringComparison.OrdinalIgnoreCase),
            "All" => true,
            "Enabled" => enabled,
            _ => category == title
        };
        if (Match("NPC shops","Bulk Buy Buy Multiple Buy Until",config.ShopTools))
        {
            count++;
            Heading("NPC shops");
            if (Row("shop","Bulk Buy and Buy Until",config.ShopTools,v => config.ShopTools = v))
            {
                Wrapped("Open a gil shop or supported item exchange to review purchases. Only stackable items are listed.");
                Option("Buy Multiple · buy an additional quantity",config.Multiple,v => config.Multiple = v);
                Option("Buy Until · reach a total in your bags",config.Until,v => config.Until = v);
                if (config.Multiple && config.Until)
                    Option("Start in Buy Until mode",config.PreferUntil,v => config.PreferUntil = v);
                if (!config.Multiple && !config.Until) Wrapped("Enable a buying mode to show the shop panel.");
                Slider("Maximum per batch",config.BatchSize,1,99,v => config.BatchSize = v);
                Wrapped("Confirm once to approve all batches. Cancel stops further purchases.");
            }
        }
        Group("Game", "/itemuses","/resetin");
        Group("Free Company", "/fcinvite","/fcaccept","/fcleave");
        Group("Plugin lookup", "/xlwhich","/xlcommands","/xlfind","/xlpluginversion","/xlrepo");
        Group("Plugin updates", "/xlcheck","/xlupdate");
        if (count == 0) ImGui.TextDisabled("No matching tweaks.");
        void Group(string title, params string[] names)
        {
            bool shown = false;
            foreach (var name in names)
            {
                if (!Match(title,name+" "+descriptions[name],Enabled(name))) continue;
                count++;
                if (!shown) Heading(title);
                shown = true;
                ImGui.PushID(name);
                try
                {
                    var expanded = Row(name,name,Enabled(name),on => Toggle(name,on));
                    Tooltip(descriptions[name]);
                    if (Enabled(name) && !registered.Contains(name))
                    {
                        if (CommandStyle.Button(Palette,"Conflict · retry")) RefreshCommand(name);
                    }
                    if (!expanded) continue;
                    Wrapped(descriptions[name]);
                    Option("Show in Dalamud help",!config.Hidden.Contains(name),v =>
                    {
                        if (v) config.Hidden.Remove(name); else config.Hidden.Add(name);
                        RefreshCommand(name);
                    });
                    if (name is "/xlfind" or "/xlcommands" or "/xlrepo" or "/xlpluginversion")
                        Option("Require an exact plugin name or ID",config.Exact.Contains(name),v =>
                        {
                            if (v) config.Exact.Add(name); else config.Exact.Remove(name);
                        });
                    switch (name)
                    {
                        case "/itemuses":
                            Option("Inventory right-click menu",config.ItemMenu,v => config.ItemMenu = v);
                            Option("Start with Maps only",config.MapsOnly,v => config.MapsOnly = v);
                            break;
                        case "/resetin": Option("Show UTC instead of local time",config.Utc,v => config.Utc = v); break;
                        case "/fcaccept": Option("Run /li fc after joining",config.Travel,v => config.Travel = v); break;
                        case "/fcinvite": Slider("Search delay (ms)",config.SearchDelay,1000,5000,v => config.SearchDelay = v); break;
                        case "/fcleave": DrawPermissions(); break;
                        case "/xlfind": Option("Fall back to the main window",config.MainFallback,v => config.MainFallback = v); break;
                        case "/xlwhich": Option("Include internal ID",config.OwnerId,v => config.OwnerId = v); break;
                        case "/xlcommands": Slider("Commands per line",config.GroupSize,1,15,v => config.GroupSize = v); break;
                        case "/xlupdate": Wrapped("Includes third-party plugins. Update Utility Belt separately via /xlplugins."); break;
                    }
                    ImGui.Separator();
                }
                finally { ImGui.PopID(); }
            }
        }
    }
}
