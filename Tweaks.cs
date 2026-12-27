using Dalamud.Bindings.ImGui;

namespace FCCommands;

public sealed partial class Config
{
    internal static bool IsSettings(string name) =>
        name is "/fcsettings" or "/utility" or "/utilitybelt" or "/extracommands";

    // Keep an existing empty Disabled set intact. It means every command was enabled.
    internal static Config ForInstall(Config? saved, IEnumerable<string> commands) => saved ?? new Config
    {
        Disabled = commands.Where(name => !IsSettings(name)).ToHashSet(),
        ShopTools = false,
        Multiple = false,
        Until = false,
    };

    public HashSet<string> Disabled { get; set; } = [];
    public HashSet<string> Hidden { get; set; } = [];
    public HashSet<string> Exact { get; set; } = [];
    public bool Travel { get; set; } = true;
    public int SearchDelay { get; set; } = 1000;
    public bool CopyItemName { get; set; }
    public bool CopyNotice { get; set; }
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
    private string detail = "shop", tweakFilter = "";

    private bool Enabled(string name) => Config.IsSettings(name) || !config.Disabled.Contains(name);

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
        if (ImGui.InputTextWithHint("##findTweak","Search commands and tweaks",ref tweakFilter,80))
            requestedCategory = "All";
        if (!ImGui.BeginTabBar("categories", ImGuiTabBarFlags.FittingPolicyScroll)) return;
        try
        {
            foreach (var category in Categories)
            {
                var flags = category == "Settings" ? ImGuiTabItemFlags.Trailing : ImGuiTabItemFlags.None;
                if (requestedCategory == category) flags |= ImGuiTabItemFlags.SetSelected;
                if (!ImGui.BeginTabItem(category, flags)) continue;
                try
                {
                    if (requestedCategory == category) requestedCategory = null;
                    if (category == "Settings") DrawSettings();
                    else TweakList(category);
                }
                finally { ImGui.EndTabItem(); }
            }
        }
        finally { ImGui.EndTabBar(); }
    }

    private static readonly string[] Categories = ["All", "Enabled", "NPC shops", "Game", "Free Company", "Plugin lookup", "Plugin updates", "Settings"];
    private void TweakList(string category)
    {
        ImGui.BeginChild("rows" + category, System.Numerics.Vector2.Zero);
        try { TweakRows(category); }
        finally { ImGui.EndChild(); }
    }

    private static string HoverDescription(string key) => key switch
    {
        "copy" => "Copy the plain item name from its right-click menu.",
        "shop" => "Buy up to 999 in gil shops or top up to a target quantity.",
        "input" => "Fix command capitalization and full-width characters.",
        "/itemuses" => "Find recipes, exchanges and traders for an item.",
        "/resetin" => "Show time until daily and weekly resets.",
        "/fcinvite" => "Invite a player on your home world to your FC.",
        "/fcaccept" => "Accept a pending FC invite and optionally travel to the estate.",
        "/fcleave" => "Leave the FC automatically on an approved character.",
        "/xlwhich" => "Find which plugin owns a command.",
        "/xlcommands" => "List a plugin’s registered commands.",
        "/xlfind" => "Open a plugin’s settings by name.",
        "/xlpluginversion" => "Check a plugin’s installed version.",
        "/xlrepo" => "Show which repository a plugin came from.",
        "/xlcheck" => "Preview available plugin updates.",
        "/xlupdate" => "Install eligible updates except Utility Belt.",
        _ => descriptions[key],
    };

    private bool Row(string key, string title, bool enabled, Action<bool> toggle)
    {
        Option("##enable"+key,enabled,toggle);
        var hint = HoverDescription(key);
        Tooltip(hint);
        ImGui.SameLine();
        ImGui.SetNextItemOpen(detail == key);
        var expanded = ImGui.CollapsingHeader(title+"###details"+key);
        Tooltip(hint);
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
        var query = tweakFilter.Trim();
        bool Match(string title, string text, bool enabled) =>
            (category == "All" || category == title || (category == "Enabled" && enabled)) &&
            (query.Length == 0 || (title+" "+text).Contains(query,StringComparison.OrdinalIgnoreCase));
        if (Match("NPC shops","Bulk Buy Buy Multiple Buy Until",config.ShopTools))
        {
            count++;
            Heading("NPC shops");
            if (Row("shop","Bulk Buy and Buy Until",config.ShopTools,v => config.ShopTools = v))
            {
                Option("Bulk Buy · up to 999 in the shop quantity box",config.Multiple,v => config.Multiple = v);
                Wrapped("Enter the amount in the normal gil shop row and confirm in game. The stack limit still applies.");
                Option("Buy Until · reach a total in your bags",config.Until,v => config.Until = v);
                if (config.Multiple && config.Until)
                    Option("Start special orders in Buy Until mode",config.PreferUntil,v => config.PreferUntil = v);
                if (config.ShopTools && (config.Multiple || config.Until)) DrawSpecialOrders();
            }
        }
        if (Match("Game","Better Command Input chat capitalization case full-width slash leading spaces",config.BetterCommandInput))
        {
            count++;
            Heading("Chat");
            if (Row("input","Better Command Input",config.BetterCommandInput,SetCommandInput))
            {
                Wrapped("Correct capitalization and full-width characters in game and plugin commands. Arguments stay unchanged.");
                Option("Remove leading spaces before commands",config.TrimCommandSpaces,v => config.TrimCommandSpaces = v);
                Tooltip("A recognized command after spaces will run instead of being sent as chat.");
            }
        }
        if (Match("Game","Copy Item Name right-click context menu clipboard",config.CopyItemName))
        {
            count++;
            Heading("Items");
            if (Row("copy","Copy Item Name",config.CopyItemName,v => config.CopyItemName = v))
            {
                Wrapped("Right-click an item to copy its name in your game language, without quality icons.");
                Option("Confirm copies in chat",config.CopyNotice,v => config.CopyNotice = v);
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
