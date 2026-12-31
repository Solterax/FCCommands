using Dalamud.Bindings.ImGui;

namespace FCCommands;

public sealed partial class Config
{
    internal static bool IsSettings(string name) =>
        name is "/fcsettings" or "/utility" or "/utilitybelt" or "/extracommands";

    // Keep an existing empty Disabled set intact. It means every command was enabled.
    internal static Config ForInstall(Config? saved, IEnumerable<string> commands)
    {
        if (saved == null)
            return new Config { Disabled = commands.Where(name => !IsSettings(name)).ToHashSet() };
        // Older versions had a separate switch for fixed quantities.
        saved.ShopTools &= saved.Multiple;
        saved.Multiple = true;
        return saved;
    }

    public HashSet<string> Disabled { get; set; } = [];
    // The installer and Dalamud help share a visibility flag, separate from registration.
    public HashSet<string> ListedCommands { get; set; } = [];
    internal bool ShowCommand(string name) =>
        name is "/utility" or "/utilitybelt" || ListedCommands.Contains(name);
    public HashSet<string> Exact { get; set; } = [];
    public bool Travel { get; set; } = true;
    public int SearchDelay { get; set; } = 1000;
    public bool RetainerTransfer { get; set; }
    public bool? TransferCrystals { get; set; }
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
}

public sealed unsafe partial class Plugin
{
    private string detail = "", tweakFilter = "";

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

    private static readonly string[] Categories = ["All", "Enabled", "Game", "NPC shops", "Plugin lookup", "Plugin updates", "Social", "Settings"];
    private void TweakList(string category)
    {
        ImGui.BeginChild("rows" + category, System.Numerics.Vector2.Zero);
        try { TweakRows(category); }
        finally { ImGui.EndChild(); }
    }

    private static string HoverDescription(string key) => key switch
    {
        "friends" => "Filter the Friends List by character name and home world.",
        "banners" => "Show your debuffs with sparkling countdown lines, stacks and descriptions. Customise gradients, frosted glass and placement.",
        "objectives" => "Highlight nearby quest targets, including interactable items inside search areas.",
        "easy" => "Select Very Easy when the game offers it. You still start the battle.",
        "purchase" => "Automatically click OK on verified English NPC gil purchases, including Bulk Buy. This spends gil.",
        "mismatch" => "Automatically confirm temporary job and level warnings in NPC shops. This can complete the purchase.",
        "transfer" => "Ctrl-click to sort and deposit your bags or withdraw from the open retainer. Click Pause to stop.",
        "emotes" => "Skip NPC dialogue gestures and emote waits. Excludes cinematics and general timers.",
        "playerAnimations" => "Skip your dialogue gestures, emote waits, turns and gaze delays when talking to NPCs. Excludes cinematics.",
        "fade" => "Stop waiting for NPC transparency changes outside cinematics. Dialogue may overlap.",
        "turn" => "Stop waiting for NPC turns and gaze changes outside cinematics. Dialogue may overlap.",
        "copy" => "Copy the plain item name from its right-click menu.",
        "shop" => "Enter up to 999 in the gil shop quantity box, within the item’s stack limit.",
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
        string? lastGroup = null;
        void BeginRow(string group)
        {
            if (group != lastGroup && category != group) Heading(group);
            lastGroup = group;
            count++;
        }
        if (Match("Game","Better Command Input chat capitalization case full-width slash leading spaces",config.BetterCommandInput))
        {
            BeginRow("Game");
            if (Row("input","Better Command Input",config.BetterCommandInput,SetCommandInput))
            {
                Wrapped("Correct capitalization and full-width characters in game and plugin commands. Arguments stay unchanged.");
                Option("Remove leading spaces before commands",config.TrimCommandSpaces,v => config.TrimCommandSpaces = v);
                Tooltip("A recognized command after spaces will run instead of being sent as chat.");
            }
        }
        if (Match("Game","Copy Item Name right-click context menu clipboard",config.CopyItemName))
        {
            BeginRow("Game");
            if (Row("copy","Copy Item Name",config.CopyItemName,v => config.CopyItemName = v))
            {
                Wrapped("Right-click an item to copy its name in your game language, without quality icons.");
                Option("Confirm copies in chat",config.CopyNotice,v => config.CopyNotice = v);
            }
        }
        void Extra(string group, string key, string title, bool enabled, Action<bool> toggle, Action? options = null)
        {
            if (!Match(group,title+" "+HoverDescription(key),enabled)) return;
            BeginRow(group);
            if (!Row(key,title,enabled,toggle)) return;
            Wrapped(HoverDescription(key));
            options?.Invoke();
        }
        Extra("Game","banners","Debuff Banners",config.Banners,v => config.Banners = v,BannerOptions);
        Extra("Game","objectives","Highlight Quest Objectives",config.Objectives,v => config.Objectives = v,() =>
        {
            Slider("Range (yalms)",config.ObjectiveRange,5,150,v => config.ObjectiveRange = v);
            Option("Show quest and object names",config.ObjectiveNames,v => config.ObjectiveNames = v);
            Option("Show distance",config.ObjectiveDistance,v => config.ObjectiveDistance = v);
            Option("Only tracked quests",config.TrackedOnly,v => config.TrackedOnly = v);
        });
        Group("Game", "/itemuses","/resetin");
        Extra("Game","transfer","Retainer Transfer",config.RetainerTransfer,EnableTransfer,TransferOptions);
        Extra("Game","emotes","Skip NPC Emotes",config.SkipEmote,v => { config.SkipEmote = v; SyncSceneHooks(); });
        if (config.ShowCaution)
        {
            Extra("Game","fade","Skip NPC Fade Delays",config.SkipFade,v => { config.SkipFade = v; SyncSceneHooks(); });
            Extra("Game","turn","Skip NPC Turning and Gaze Delays",config.SkipTurn,v => { config.SkipTurn = v; SyncSceneHooks(); });
            Extra("Game","playerAnimations","Skip Player Animations in NPC Dialogue",config.SkipPlayerAnimations,
                v => { config.SkipPlayerAnimations = v; SyncSceneHooks(); });
        }
        Extra("Game","easy","Very Easy Solo Quest Battles",config.VeryEasy,v => config.VeryEasy = v);
        var showBulk = Match("NPC shops","Bulk Buy "+HoverDescription("shop"),config.ShopTools);
        var showWarnings = Match("NPC shops","Skip Job and Level Mismatch Warnings "+HoverDescription("mismatch"),config.Mismatch);
        var showPurchase = Match("NPC shops","Skip NPC Purchase Confirmations "+HoverDescription("purchase"),config.SkipNpcPurchases);
        if (showBulk)
        {
            BeginRow("NPC shops");
            if (Row("shop","Bulk Buy",config.ShopTools,v => config.ShopTools = v))
                Wrapped("Enter up to 999 or use + and - in the shop. The item’s stack limit still applies.");
        }
        if (showWarnings)
        {
            BeginRow("NPC shops");
            if (Row("mismatch","Skip Job and Level Mismatch Warnings",config.Mismatch,v => config.Mismatch = v))
                Wrapped("Ticks the purchase checkbox when shown and confirms the purchase. This can spend currency. Permanent restrictions still require confirmation.");
        }
        if (showPurchase)
        {
            BeginRow("NPC shops");
            if (Row("purchase","Skip NPC Purchase Confirmations",config.SkipNpcPurchases,v => config.SkipNpcPurchases = v))
                Wrapped("Spends gil without asking when the item, quantity and total match the shop. Market board and other currencies still require confirmation.");
        }
        Group("Plugin lookup", "/xlcommands","/xlfind","/xlpluginversion","/xlrepo","/xlwhich");
        Group("Plugin updates", "/xlcheck","/xlupdate");
        Group("Social", "/fcaccept","/fcinvite","/fcleave");
        Extra("Social","friends","Friends List Search",config.FriendSearch,SetFriendSearch,() =>
            Wrapped("Type part of a name, a world or both. Clear the field to restore your selected group."));
        if (count == 0) ImGui.TextDisabled("No matching tweaks.");
        void Group(string title, params string[] names)
        {
            foreach (var name in names)
            {
                if (!Match(title,name+" "+descriptions[name]+(title == "Social" ? " Free Company" : ""),Enabled(name))) continue;
                BeginRow(title);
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
                    Option("Show in installer and Dalamud help",config.ShowCommand(name),v =>
                    {
                        if (v) config.ListedCommands.Add(name); else config.ListedCommands.Remove(name);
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
