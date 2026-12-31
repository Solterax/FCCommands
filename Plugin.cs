using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.System.String;
using Dalamud.Bindings.ImGui;
using Dalamud.Configuration;
using Dalamud.Game.Command;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Client.UI.Info;
using FFXIVClientStructs.FFXIV.Component.GUI;
using GameObject = FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject;

namespace FCCommands;

[Serializable]
public sealed partial class Config : IPluginConfiguration
{
    public int Version { get; set; } = 1;
    public Dictionary<ulong, string> Characters { get; set; } = new();
}

public sealed unsafe partial class Plugin : IDalamudPlugin
{
    private readonly IDalamudPluginInterface pi;
    private readonly ICommandManager commands;
    private readonly IObjectTable objects;
    private readonly IPlayerState player;
    private readonly IChatGui chat;
    private readonly IGameGui gui;
    private readonly IFramework framework;
    private readonly IContextMenu contextMenu;
    private readonly IDataManager data;
    private readonly Config config;
    private readonly XLUpdate.Commands updates;
    private bool open;
    private ulong leaveCandidate;
    private record Request(ulong Owner, ulong Company, uint? Target, long Deadline,
        string? SearchName = null, ushort World = 0, ulong ResultId = 0, long ClickTime = 0, bool Prompted = false, bool AwaitingLeaveDialog = false,
        nint DialogAddress = 0, ushort DialogId = 0, bool AwaitingInviteDialog = false, bool InfoRequested = false);
    private Request? pending;
    private Rules.JoinWait? joining;
    private readonly List<string> registered = new();

    public Plugin(IDalamudPluginInterface pi, ICommandManager commands, IObjectTable objects,
        IPlayerState player, IChatGui chat, IGameGui gui, IFramework framework, IDataManager data, IContextMenu contextMenu,
        IGameInteropProvider interop, IClientState client, ICondition conditions, ISigScanner scanner, IAddonLifecycle addonLifecycle, ITextureProvider textures, IPluginLog log)
    {
        this.pi = pi;
        this.textures = textures;
        this.sceneLog = log;
        this.commands = commands;
        this.objects = objects;
        this.player = player;
        this.chat = chat;
        this.gui = gui;
        this.framework = framework;
        this.contextMenu = contextMenu;
        this.data = data;
        this.interop = interop;
        this.client = client;
        this.conditions = conditions;
        this.scanner = scanner;
        this.addonLifecycle = addonLifecycle;
        config = Config.ForInstall(pi.GetPluginConfig() as Config, descriptions.Keys);
        config.Characters ??= new();
        appearance = new(config, () => pi.SavePluginConfig(config));
        activity = new(pi.ConfigDirectory.FullName);
        updates = new(chat, framework, "FCCommands");
        foreach (var command in descriptions.Keys) RefreshCommand(command);
        contextMenu.OnMenuOpened += OnItemMenu;
        pi.UiBuilder.OpenConfigUi += Open;
        pi.UiBuilder.OpenMainUi += Open;
        pi.UiBuilder.Draw += Draw;
        addonLifecycle.RegisterListener(Dalamud.Game.Addon.Lifecycle.AddonEvent.PreHide,RetainerAddons,TransferWindowClosing);
        addonLifecycle.RegisterListener(Dalamud.Game.Addon.Lifecycle.AddonEvent.PreFinalize,RetainerAddons,TransferWindowClosing);
        framework.Update += Update;
        if (config.BetterCommandInput) SetCommandInput(true);
        addonLifecycle.RegisterListener(Dalamud.Game.Addon.Lifecycle.AddonEvent.PreRequestedUpdate,"FriendList",RefreshFriendFilter);
        addonLifecycle.RegisterListener(Dalamud.Game.Addon.Lifecycle.AddonEvent.PostRequestedUpdate,"FriendList",RefreshFriendFilter);
        if (config.FriendSearch) SetFriendSearch(true);
        SyncSceneHooks();
        bulkBuyLimit = pi.GetIpcProvider<uint, int, uint, int>("UtilityBelt.BulkBuyLimit");
        bulkBuyLimit.RegisterFunc(GetBulkBuyLimit);
    }

    private static readonly Dictionary<string,string> descriptions = new()
    {
        ["/utility"] = "Open Utility Belt.",
        ["/utilitybelt"] = "Open Utility Belt.",
        ["/extracommands"] = "Compatibility shortcut for /utilitybelt.",
        ["/xlcheck"] = "Preview available plugin updates.",
        ["/xlupdate"] = "Install eligible updates except Utility Belt.",
        ["/resetin"] = "Show time until the standard daily and weekly resets.",
        ["/itemuses"] = "Search item uses by English name or item ID.",
        ["/xlwhich"] = "Identify the plugin that registered a command. Example: /xlwhich /li",
        ["/xlcommands"] = "List commands registered by a loaded plugin.",
        ["/xlrepo"] = "Show the installation repository of an installed plugin.",
        ["/xlfind"] = "Open settings for an installed plugin by name.",
        ["/xlpluginversion"] = "Show the installed version of a plugin by name.",
        ["/fcaccept"] = "Accept the pending Free Company invitation, then run /li fc after joining.",
        ["/fcsettings"] = "Open tweaks and manage leave permissions.",
        ["/fcinvite"] = "First Last[@HomeWorld] - invite a player on your home world to your FC.",
        ["/fcleave"] = "Leave your FC and automatically click Yes if allowed in /fcsettings.",
    };

    private void RefreshCommand(string command)
    {
        if (registered.Remove(command)) commands.RemoveHandler(command);
        if (!Enabled(command)) return;
        if (commands.AddHandler(command, new CommandInfo(Run) { HelpMessage = descriptions[command], ShowInHelp = config.ShowCommand(command) }))
            registered.Add(command);
        else Warn($"Another plugin already owns {command}.");
    }

    private void Warn(string message) => chat.PrintError("[Utility Belt] " + message);
    private void Open()
    {
        leaveCandidate = 0;
        requestedCategory = "All";
        open = true;
        focusSettings = true;
    }
    private static string Label(IPlayerCharacter p) => $"{p.Name.TextValue}@{p.HomeWorld.Value.Name}";
    private void DrawPermissions()
    {
        var id = player.ContentId;
        if (objects.LocalPlayer is { } me && id != 0)
        {
            ImGui.TextUnformatted($"Playing as {Label(me)}");
            if (!Rules.Allowed(id, config.Characters))
            {
                var checkedForMe = leaveCandidate == id;
                if (ImGui.Checkbox("Allow this character to leave", ref checkedForMe))
                    leaveCandidate = checkedForMe ? id : 0;
                if (checkedForMe)
                {
                    ImGui.TextUnformatted("Permission is not saved yet. Hold Ctrl and click Confirm.");
                    var ctrl = ImGui.GetIO().KeyCtrl;
                    ImGui.BeginDisabled(!ctrl);
                    var clicked = ImGui.Button("Confirm leave permission") && ImGui.IsMouseReleased(ImGuiMouseButton.Left);
                    ImGui.EndDisabled();
                    if (open && Rules.CanGrantLeave(id, leaveCandidate, ctrl, clicked))
                    {
                        leaveCandidate = 0;
                        config.Characters[id] = Label(me);
                        pi.SavePluginConfig(config);
                    }
                }
            }
            else ImGui.TextDisabled("This character is allowed to use /fcleave.");
        }
        else ImGui.TextDisabled("Log in to add a character.");
        ImGui.Separator();
        if (config.Characters.Count == 0) ImGui.TextDisabled("Nobody can use /fcleave.");
        foreach (var entry in config.Characters.ToArray())
        {
            if (ImGui.SmallButton($"Remove##{entry.Key}"))
            {
                config.Characters.Remove(entry.Key);
                pi.SavePluginConfig(config);
            }
            ImGui.SameLine();
            ImGui.TextUnformatted(entry.Value);
        }
    }

    private static ulong Company()
    {
        var fc = InfoProxyFreeCompany.Instance();
        return fc == null ? 0 : fc->Id;
    }

    private AtkUnitBase* Visible(string name)
    {
        var addon = (AtkUnitBase*)gui.GetAddonByName(name).Address;
        return addon != null && addon->IsVisible ? addon : null;
    }

    private void Run(string command, string args)
    {
        if (!Enabled(command)) return;
        if (command is "/xlcheck" or "/xlupdate") { updates.Handle(command,args); return; }
        if (command is "/utility" or "/utilitybelt" or "/extracommands") { Open(); return; }
        if (command == "/resetin") { ShowResets(args); return; }
        if (command == "/itemuses") { SearchGuide(args); return; }
        if (command == "/xlwhich") { Which(args); return; }
        if (command is "/xlfind" or "/xlpluginversion" or "/xlcommands" or "/xlrepo") { Lookup(command, args); return; }
        if (command == "/fcsettings") { Open(); detail = "/fcleave"; tweakFilter = ""; requestedCategory = "Social"; return; }
        var id = player.ContentId;
        if (joining != null) { Warn("Still waiting for FC membership."); return; }
        if (command == "/fcaccept") { Accept(args, id); return; }
        if (command == "/fcleave" && !Rules.Allowed(id, config.Characters))
        {
            Warn("Leave blocked. This character is not allowed to use /fcleave. See /fcsettings.");
            return;
        }
        if (objects.LocalPlayer is not { } me || id == 0 || Company() == 0)
        {
            Warn("No active Free Company found.");
            return;
        }
        if (pending != null || Visible("SelectYesno") != null || Visible("ContextMenu") != null)
        {
            Warn("Finish the current request or close the open menu first.");
            return;
        }
        var request = new Request(id, Company(), null, Environment.TickCount64 + 4000);
        if (command == "/fcleave")
        {
            if (!string.IsNullOrWhiteSpace(args)) { Warn("Usage: /fcleave"); return; }
            var agent = AgentFreeCompany.Instance();
            if (agent == null) { Warn("FC window unavailable."); return; }
            if (Visible("FreeCompany") == null) agent->Show();
            pending = request with { Deadline = Environment.TickCount64 + 8000 };
            return;
        }
        if (string.IsNullOrWhiteSpace(args)) { Warn("Usage: /fcinvite First Last[@HomeWorld]"); return; }
        var search = Rules.SearchCommand(args, me.HomeWorld.Value.Name.ToString(), out var name);
        if (search == null || name.Equals(me.Name.TextValue, StringComparison.OrdinalIgnoreCase))
        {
            Warn("Enter another character's full name on your home world. Use /fcinvite First Last.");
            return;
        }
        var found = objects.OfType<IPlayerCharacter>().Where(p => p.IsTargetable &&
            p.HomeWorld.RowId == me.HomeWorld.RowId && p.EntityId != me.EntityId && Rules.Matches(args, p.Name.TextValue, p.HomeWorld.Value.Name.ToString()))
            .DistinctBy(p => p.EntityId).Take(2).ToArray();
        if (found.Length == 0)
        {
            var ui = UIModule.Instance();
            if (ui == null || InfoProxySearch.Instance() == null) { Warn("Player Search unavailable."); return; }
            var line = new Utf8String(search);
            try { ui->ProcessChatBoxEntry(&line, 0, false); }
            finally { line.Dtor(); }
            pending = request with { SearchName = name, World = (ushort)me.HomeWorld.RowId,
                Deadline = Environment.TickCount64 + 15000 };
            chat.Print($"[Utility Belt] Searching for {name}...");
            return;
        }
        if (found.Length > 1) { Warn("Multiple matches. Invite cancelled."); return; }
        var hud = AgentHUD.Instance();
        if (hud == null) { Warn("Player menu unavailable."); return; }
        pending = request with { Target = found[0].EntityId, SearchName = found[0].Name.TextValue };
        hud->OpenContextMenuFromTarget((GameObject*)found[0].Address);
    }

    // API 15 exposes the FC response method but leaves its two invitation strings unnamed.
    // Bind by field name so a layout change cannot silently redirect a fixed offset.
    [System.Runtime.CompilerServices.UnsafeAccessor(System.Runtime.CompilerServices.UnsafeAccessorKind.Field, Name = "UnkString0")]
    private static extern ref Utf8String FirstInviteText(ref InfoProxyFreeCompanyInvite proxy);

    [System.Runtime.CompilerServices.UnsafeAccessor(System.Runtime.CompilerServices.UnsafeAccessorKind.Field, Name = "UnkString1")]
    private static extern ref Utf8String SecondInviteText(ref InfoProxyFreeCompanyInvite proxy);

    private void Accept(string args, ulong id)
    {
        if (!string.IsNullOrWhiteSpace(args)) { Warn("Usage: /fcaccept"); return; }
        if (id == 0 || objects.LocalPlayer == null || InfoProxyFreeCompany.Instance() == null)
        {
            Warn("Wait until your character has loaded.");
            return;
        }
        if (pending != null) { Warn("Finish the current FC request first."); return; }
        if (Company() != 0) { Warn("You already belong to a Free Company."); return; }
        var invite = InfoProxyFreeCompanyInvite.Instance();
        if (invite == null) { Warn("FC invitations are unavailable."); return; }
        string? inviter;
        try
        {
            var first = new Lumina.Text.ReadOnly.ReadOnlySeStringSpan(FirstInviteText(ref *invite).AsSpan()).ExtractText();
            var second = new Lumina.Text.ReadOnly.ReadOnlySeStringSpan(SecondInviteText(ref *invite).AsSpan()).ExtractText();
            inviter = Rules.Inviter(first, second);
        }
        catch (MissingFieldException)
        {
            Warn("This game version does not expose the expected FC invitation fields.");
            return;
        }
        if (inviter == null) { Warn("No pending FC invitation found."); return; }
        if (!invite->RespondToInvitation(inviter, true))
        {
            Warn("The game did not accept the FC invitation. It may have expired.");
            return;
        }
        if (!config.Travel) return;
        joining = new Rules.JoinWait(id, Environment.TickCount64);
        chat.Print("[Utility Belt] Waiting for FC membership before running /li fc.");
    }

    private void Update(IFramework _)
    {
        activity.Tick();
        UpdateTransfer();
        UpdateShopping();
        UpdateExtras();
        TrackConversation();
        ObserveDialogue();
        if (joining is { } wait)
        {
            var action = wait.Poll(objects.LocalPlayer == null ? 0 : player.ContentId,
                Company(), Environment.TickCount64);
            if (action == Rules.JoinAction.Wait) return;
            joining = null;
            if (action == Rules.JoinAction.Cancel)
                Warn("FC membership was not confirmed for this character. Skipped /li fc.");
            else if (config.Travel && !commands.ProcessCommand("/li fc"))
                Warn("Joined the FC, but /li fc was unavailable. Check that Lifestream is enabled.");
            return;
        }
        if (pending is not { } request) return;
        if (Environment.TickCount64 >= request.Deadline || objects.LocalPlayer == null ||
            player.ContentId != request.Owner || Company() != request.Company || (!request.AwaitingLeaveDialog && !request.AwaitingInviteDialog && Visible("SelectYesno") != null))
        {
            pending = null;
            Warn(request.AwaitingInviteDialog ? "Invite confirmation timed out or the character or FC changed. No confirmation sent." :
                request.AwaitingLeaveDialog ? "Automatic leave stopped. No confirmation sent." :
                request.SearchName != null && request.Target == null ? "Search invite cancelled. Check that the player is online and visible in Player Search." : request.Target == null ? "Leave cancelled before confirmation. The FC window was unavailable or the request changed." : "Invite cancelled.");
            return;
        }
        if (request.AwaitingInviteDialog) ConfirmInvite(request);
        else if (request.Target.HasValue) Invite(request);
        else if (request.SearchName != null) SearchResult(request);
        else if (!Rules.Allowed(request.Owner, config.Characters))
        {
            pending = null;
            Warn("Leave blocked. Permission removed.");
        }
        else if (request.AwaitingLeaveDialog) CheckLeaveDialog(request);
        else Leave(request);
    }

    private string Text(uint row) => data.GetExcelSheet<Lumina.Excel.Sheets.Addon>().GetRow(row).Text.ExtractText();

    private void SearchResult(Request request)
    {
        var search = InfoProxySearch.Instance();
        if (search == null || search->EntryCount is 0 or > 200 || search->CharData == null) return;
        var index = -1;
        ulong cid = 0;
        for (uint i = 0; i < search->EntryCount; i++)
        {
            var row = search->GetEntry(i);
            if (row == null || row->HomeWorld != request.World || row->ContentId == 0 ||
                !row->NameString.Equals(request.SearchName, StringComparison.OrdinalIgnoreCase)) continue;
            if (index >= 0) { pending = null; Warn("Multiple search matches. Invite cancelled."); return; }
            index = (int)i;
            cid = row->ContentId;
        }
        if (index < 0 || cid == request.Owner) return;
        if (request.ResultId != 0 && request.ResultId != cid)
        {
            pending = null;
            Warn("Search result changed. Invite cancelled.");
            return;
        }
        var now = Environment.TickCount64;
        if (request.ResultId == 0)
        {
            // Cached search entries can exist before the new window is visible.
            if (SearchWindow() == null && Visible("ContextMenu") == null) return;
            // Let the Company column refresh after a recent FC departure.
            pending = request with { ResultId = cid, ClickTime = now + Math.Clamp(config.SearchDelay, Rules.SearchDelayMs, 5000), Deadline = now + 15000 };
            return;
        }
        if (now < request.ClickTime) return;
        if (Visible("ContextMenu") != null)
        {
            Invite(request);
            return;
        }
        if (request.Prompted) return;
        if (request.ClickTime != 0 && OpenSearchRow(index, search->EntryCount))
        {
            pending = request with { ClickTime = 0 };
            return;
        }
        if (request.Deadline - now > 13000) return;
        pending = request with { Prompted = true };
        chat.Print($"[Utility Belt] Right-click {request.SearchName} in Player Search to continue the invite.");
    }

    private static AtkUnitBase* SearchWindow()
    {
        var module = AgentModule.Instance();
        var units = RaptureAtkUnitManager.Instance();
        if (module == null || units == null) return null;
        var agent = module->GetAgentByInternalId(AgentId.Search);
        if (agent == null || !agent->IsAgentActive() || agent->GetAddonId() == 0) return null;
        var addon = units->GetAddonById((ushort)agent->GetAddonId());
        return addon != null && addon->IsVisible && addon->IsReady ? addon : null;
    }

    private static bool OpenSearchRow(int index, uint count)
    {
        var addon = SearchWindow();
        if (addon == null) return false;
        // The SocialList layout uses node 14 for its player list.
        var node = addon->GetNodeById(14);
        if (node == null || !node->IsVisible()) return false;
        var list = node->GetAsAtkComponentList();
        if (list == null || list->GetItemCount() != count) return false;
        var renderer = list->GetItemRenderer(index);
        if (renderer == null) return false;
        for (var e = node->AtkEventManager.Event; e != null; e = e->NextEvent)
        {
            if (e->State.EventType != AtkEventType.ListItemClick || e->Listener != (AtkEventListener*)addon) continue;
            var copy = *e;
            AtkEventData data = default;
            data.ListItemData.ListItemRenderer = renderer;
            data.ListItemData.SelectedIndex = index;
            data.ListItemData.HoveredItemIndex3 = (short)index;
            data.ListItemData.MouseButtonId = 1;
            addon->ReceiveEvent(AtkEventType.ListItemClick, (int)e->Param, &copy, &data);
            return true;
        }
        return false;
    }

    private void Invite(Request request)
    {
        var menu = Visible("ContextMenu");
        if (menu == null || !menu->IsReady) return;
        pending = null;
        var agent = AgentContext.Instance();
        if (agent == null || (request.Target.HasValue ? agent->TargetObjectId.ObjectId != request.Target.Value
            : request.ResultId == 0 || agent->TargetContentId != request.ResultId))
        {
            Warn("Player menu target changed. Invite cancelled.");
            return;
        }
        // The native menu has eight header values, then labels and optional disabled flags.
        var values = menu->AtkValues;
        if (menu->AtkValuesCount < 9 || values == null) { Warn("Menu unavailable."); return; }
        var count = (int)values[0].UInt;
        var label = Text(2802);
        if (count is > 0 and <= 64 && menu->AtkValuesCount >= 8 + count && label.Length > 0)
        {
            for (var i = 0; i < count; ++i)
            {
                if (values[8+i].GetValueAsString() != label) continue;
                if (menu->AtkValuesCount > 8+count &&
                    (menu->AtkValuesCount < 8+2*count || values[8+count+i].Int != 0)) break;
                var args = stackalloc AtkValue[5];
                for (var j = 0; j < 5; j++)
                {
                    args[j] = default;
                    args[j].SetInt(j == 1 ? i : 0);
                }
                pending = request with { AwaitingInviteDialog = true, Deadline = Environment.TickCount64 + 5000 };
                menu->FireCallback(5, args, true);
                return;
            }
        }
        Warn("Invite to Company unavailable. Check your FC rights and the player's eligibility.");
    }

    private void ConfirmInvite(Request request)
    {
        var addon = Visible("SelectYesno");
        if (addon == null || !addon->IsReady) return;
        var dialog = (AddonSelectYesno*)addon;
        var prompt = NodeText(dialog->PromptText);
        if (string.IsNullOrWhiteSpace(prompt)) return;

        // Addon 2872 embeds the target name in its first conditional SeString payload.
        var template = data.GetExcelSheet<Lumina.Excel.Sheets.Addon>().GetRow(2872).Text;
        var raw = template.Data.Span;
        var slot = raw.IndexOf((byte)2);
        var prefix = slot < 0 ? "" : System.Text.Encoding.UTF8.GetString(raw[..slot]);
        if (slot < 0 || !Rules.IsInvitePrompt(prompt, request.SearchName, template.ExtractText(), prefix))
        {
            pending = null;
            Warn("The confirmation did not match the requested FC invite. No confirmation sent.");
            return;
        }
        var yes = dialog->YesButton;
        if (yes == null || yes->OwnerNode == null || !yes->OwnerNode->IsVisible() || !yes->IsEnabled) return;
        pending = null;
        addon->FireCallbackInt(0);
    }

    private void SelectInfo(Request request)
    {
        if (request.InfoRequested) return;
        SelectTab(Rules.InfoNode, Rules.InfoText, () =>
            pending = request with { InfoRequested = true, Deadline = Environment.TickCount64 + 6000 });
    }

    private void SelectTab(uint nodeId, uint textId, Action onClick)
    {
        var window = Visible("FreeCompany");
        if (window == null || !window->IsReady) return;

        // Verify the localized label before sending the registered tab click.
        var node = window->GetNodeById(nodeId);
        if (node == null || !node->IsVisible()) return;
        var tab = node->GetAsAtkComponentRadioButton();
        if (tab == null || !tab->IsEnabled || tab->IsSelected) return;
        if (!Rules.IsTabLabel(NodeText(tab->ButtonTextNode), Text(textId))) return;

        for (var e = node->AtkEventManager.Event; e != null; e = e->NextEvent)
        {
            if (e->State.EventType != AtkEventType.ButtonClick || e->Listener != (AtkEventListener*)window) continue;
            var copy = *e;
            AtkEventData eventData = default;
            onClick();
            tab->SetChecked(true);
            window->ReceiveEvent(AtkEventType.ButtonClick, (int)copy.Param, &copy, &eventData);
            return;
        }
    }

    private void Leave(Request request)
    {
        var status = Visible("FreeCompanyStatus");
        if (status == null || !status->IsReady)
        {
            SelectInfo(request);
            return;
        }
        var node = status->GetNodeById(64);
        if (node == null || !node->IsVisible()) return;
        var button = node->GetAsAtkComponentButton();
        if (button == null || !button->IsEnabled || button->ButtonTextNode == null) return;
        var label = Text(2587);
        if (label.Length == 0 || button->ButtonTextNode->NodeText.ToString() != label) return;
        // Only this registered Leave Company click can arm automatic confirmation.
        for (var e = node->AtkEventManager.Event; e != null; e = e->NextEvent)
        {
            if (e->State.EventType != AtkEventType.ButtonClick || e->Listener != (AtkEventListener*)status) continue;
            pending = request with { AwaitingLeaveDialog = true, Deadline = Environment.TickCount64 + 3000 };
            var copy = *e;
            AtkEventData eventData = default;
            status->ReceiveEvent(AtkEventType.ButtonClick, (int)e->Param, &copy, &eventData);
            return;
        }
    }

    private void CheckLeaveDialog(Request request)
    {
        var addon = Visible("SelectYesno");
        if (request.DialogAddress != 0 && (addon == null || (nint)addon != request.DialogAddress ||
            addon->Id != request.DialogId || !addon->IsReady))
        {
            pending = null;
            return;
        }
        if (addon == null || !addon->IsReady) return;
        var dialog = (AddonSelectYesno*)addon;
        var box = dialog->ConfirmCheckBox;
        if (dialog->PromptText == null || box == null || box->OwnerNode == null ||
            !box->OwnerNode->IsVisible() || !box->IsEnabled) return;

        var expectedPrompt = Text(2853);
        var expectedLabel = Text(2909);
        var prompt = NodeText(dialog->PromptText);
        var texts = ConfirmationTexts(addon, prompt);
        if (!Rules.IsLeaveDialog(texts, expectedPrompt, expectedLabel) ||
            !Rules.ContainsText(new[] { prompt }, expectedPrompt))
        {
            // The addon can be visible before its labels have been populated.
            if (request.DialogAddress == 0 && request.Deadline - Environment.TickCount64 > 2000) return;
            pending = null;
            var missing = Rules.ContainsText(new[] { prompt }, expectedPrompt) ? "checkbox label" : "leave prompt";
            Warn($"Could not verify the {missing}. No confirmation sent.");
            return;
        }
        if (request.DialogAddress != 0)
        {
            // Update has rechecked the character, allowlist, company and deadline this frame.
            var yes = dialog->YesButton;
            if (!box->IsChecked) { pending = null; Warn("Leave checkbox is clear. No confirmation sent."); return; }
            if (yes == null || yes->OwnerNode == null ||
                !Rules.CanConfirm(request.DialogAddress, request.DialogId, (nint)addon, addon->Id,
                    box->IsChecked, yes->OwnerNode->IsVisible(), yes->IsEnabled)) return;
            pending = null;
            // SelectYesno callback 0 is Yes. Never retry a potentially successful submission.
            addon->FireCallbackInt(0);
            return;
        }

        // Wait at least one framework update for the game to enable Yes.
        pending = request with { DialogAddress = (nint)addon, DialogId = addon->Id };
        TickConfirmation(addon);
    }

    private static List<string> ConfirmationTexts(AtkUnitBase* addon, string prompt)
    {
        var dialog = (AddonSelectYesno*)addon;
        var box = dialog->ConfirmCheckBox;
        var label = NodeText(box->ButtonTextNode);
        var separateLabel = NodeText(dialog->AtkTextNode298);
        var texts = new List<string> { prompt, label, separateLabel };
        // SelectYesno can supply the caption separately from the checkbox component.
        // Only inspect text values belonging to this dialog.
        for (var i = 0; addon->AtkValues != null && i < addon->AtkValuesCount; i++)
        {
            var value = addon->AtkValues + i;
            if (value->Type is AtkValueType.String or AtkValueType.ManagedString or AtkValueType.ConstString
                && value->String.Value != null)
                texts.Add(new Lumina.Text.ReadOnly.ReadOnlySeStringSpan(value->String.AsSpan()).ExtractText());
        }
        AddVisibleText(&addon->UldManager, texts);
        AddVisibleText(&box->UldManager, texts);
        return texts;
    }

    private static void TickConfirmation(AtkUnitBase* addon)
    {
        var box = ((AddonSelectYesno*)addon)->ConfirmCheckBox;
        if (box->IsChecked) return;

        for (var e = box->OwnerNode->AtkEventManager.Event; e != null; e = e->NextEvent)
        {
            if (e->State.EventType != AtkEventType.ButtonClick || e->Listener != (AtkEventListener*)addon) continue;
            var copy = *e;
            AtkEventData eventData = default;
            box->SetChecked(true);
            addon->ReceiveEvent(AtkEventType.ButtonClick, (int)copy.Param, &copy, &eventData);
            return;
        }
        // Some client layouts poll the checkbox state without a registered click listener.
        box->SetChecked(true);
    }

    private static string NodeText(AtkTextNode* node) => node == null ? "" :
        new Lumina.Text.ReadOnly.ReadOnlySeStringSpan(node->NodeText.AsSpan()).ExtractText();

    private static void AddVisibleText(AtkUldManager* manager, List<string> texts)
    {
        if (manager->NodeList == null) return;
        for (var i = 0; i < manager->NodeListCount; i++)
        {
            var node = manager->NodeList[i];
            if (node == null || !node->IsVisible() || node->Type != NodeType.Text) continue;
            texts.Add(NodeText((AtkTextNode*)node));
        }
    }

    public void Dispose()
    {
        bulkBuyLimit.UnregisterFunc();
        addonLifecycle.UnregisterListener(TransferWindowClosing);
        transfer = null;
        DisposeSceneHooks();
        addonLifecycle.UnregisterListener(RefreshFriendFilter);
        ClearFriendFilter();
        friendHook?.Dispose();
        inputHook?.Dispose();
        if (maximumHook != null || quantityEdits.Count > 0) NativeQuantities(Visible("Shop"),false);
        contextMenu.OnMenuOpened -= OnItemMenu;
        guideStop.Cancel();
        if (guideTask != null && !guideTask.IsCompleted)
        {
            try { guideTask.GetAwaiter().GetResult(); }
            catch (OperationCanceledException) { }
            catch (Exception ex) { Warn(ex.Message); }
        }
        guideStop.Dispose();
        activity.Dispose();
        if (activity.Error != null) Warn("Unable to save statistics: " + activity.Error);
        updates.Dispose();
        framework.Update -= Update;
        pi.UiBuilder.Draw -= Draw;
        pi.UiBuilder.OpenConfigUi -= Open;
        pi.UiBuilder.OpenMainUi -= Open;
        foreach (var command in registered) commands.RemoveHandler(command);
    }
}
