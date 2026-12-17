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
public sealed class Config : IPluginConfiguration
{
    public int Version { get; set; } = 1;
    public Dictionary<ulong, string> Characters { get; set; } = new();
}

public sealed unsafe class Plugin : IDalamudPlugin
{
    private readonly IDalamudPluginInterface pi;
    private readonly ICommandManager commands;
    private readonly IObjectTable objects;
    private readonly IPlayerState player;
    private readonly IChatGui chat;
    private readonly IGameGui gui;
    private readonly IFramework framework;
    private readonly IDataManager data;
    private readonly Config config;
    private bool open;
    private record Request(ulong Owner, ulong Company, uint? Target, long Deadline);
    private Request? pending;
    private readonly List<string> registered = new();

    public Plugin(IDalamudPluginInterface pi, ICommandManager commands, IObjectTable objects,
        IPlayerState player, IChatGui chat, IGameGui gui, IFramework framework, IDataManager data)
    {
        this.pi = pi;
        this.commands = commands;
        this.objects = objects;
        this.player = player;
        this.chat = chat;
        this.gui = gui;
        this.framework = framework;
        this.data = data;
        config = pi.GetPluginConfig() as Config ?? new();
        config.Characters ??= new();
        Register("/fcsettings", "Manage characters allowed to use /fcleave.");
        Register("/fcinvite", "First Last[@HomeWorld] - invite a nearby player to your FC.");
        Register("/fcleave", "Request to leave your FC if allowed in /fcsettings.");
        pi.UiBuilder.OpenConfigUi += Open;
        pi.UiBuilder.OpenMainUi += Open;
        pi.UiBuilder.Draw += Draw;
        framework.Update += Update;
    }

    private void Register(string command, string help)
    {
        if (commands.AddHandler(command, new CommandInfo(Run) { HelpMessage = help }))
            registered.Add(command);
        else Warn($"Another plugin already owns {command}.");
    }

    private void Warn(string message) => chat.PrintError("[FC Commands] " + message);
    private void Open() => open = true;
    private static string Label(IPlayerCharacter p) => $"{p.Name.TextValue}@{p.HomeWorld.Value.Name}";
    private void Draw()
    {
        if (!open) return;
        if (ImGui.Begin("FC Commands###FCCommands", ref open, ImGuiWindowFlags.AlwaysAutoResize))
        {
            ImGui.TextUnformatted("Characters allowed to use /fcleave");
            ImGui.TextDisabled("Use /fcinvite First Last on any character with invite rights.");
            ImGui.Separator();
            var id = player.ContentId;
            if (objects.LocalPlayer is { } me && id != 0)
            {
                ImGui.TextUnformatted($"Playing as {Label(me)}");
                if (!Rules.Allowed(id, config.Characters) && ImGui.Button("Allow this character to leave"))
                {
                    config.Characters[id] = Label(me);
                    pi.SavePluginConfig(config);
                }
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
        ImGui.End();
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
        if (command == "/fcsettings") { Open(); return; }
        var id = player.ContentId;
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
            pending = request;
            return;
        }
        if (string.IsNullOrWhiteSpace(args)) { Warn("Usage: /fcinvite First Last[@HomeWorld]"); return; }
        var found = objects.OfType<IPlayerCharacter>().Where(p => p.IsTargetable &&
            p.EntityId != me.EntityId && Rules.Matches(args, p.Name.TextValue, p.HomeWorld.Value.Name.ToString()))
            .DistinctBy(p => p.EntityId).Take(2).ToArray();
        if (found.Length != 1)
        {
            Warn(found.Length == 0 ? "No nearby player matches that name." : "Multiple matches. Use First Last@HomeWorld.");
            return;
        }
        var hud = AgentHUD.Instance();
        if (hud == null) { Warn("Player menu unavailable."); return; }
        pending = request with { Target = found[0].EntityId };
        hud->OpenContextMenuFromTarget((GameObject*)found[0].Address);
    }

    private void Update(IFramework _)
    {
        if (pending is not { } request) return;
        if (Environment.TickCount64 >= request.Deadline || objects.LocalPlayer == null ||
            player.ContentId != request.Owner || Company() != request.Company || Visible("SelectYesno") != null)
        {
            pending = null;
            Warn(request.Target == null ? "Leave cancelled. Open the FC Info tab and retry." : "Invite cancelled.");
            return;
        }
        if (request.Target is uint target) Invite(target);
        else if (!Rules.Allowed(request.Owner, config.Characters))
        {
            pending = null;
            Warn("Leave blocked. Permission removed.");
        }
        else Leave();
    }

    private string Text(uint row) => data.GetExcelSheet<Lumina.Excel.Sheets.Addon>().GetRow(row).Text.ExtractText();

    private void Invite(uint target)
    {
        var menu = Visible("ContextMenu");
        if (menu == null || !menu->IsReady) return;
        pending = null;
        var agent = AgentContext.Instance();
        if (agent == null || agent->TargetObjectId.ObjectId != target)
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
                menu->FireCallback(5, args, true);
                return;
            }
        }
        Warn("Invite to Company unavailable. Check your FC rights and the player's eligibility.");
    }

    private void Leave()
    {
        var status = Visible("FreeCompanyStatus");
        if (status == null || !status->IsReady) return;
        var node = status->GetNodeById(64);
        if (node == null || !node->IsVisible()) return;
        var button = node->GetAsAtkComponentButton();
        if (button == null || !button->IsEnabled || button->ButtonTextNode == null) return;
        var label = Text(2587);
        if (label.Length == 0 || button->ButtonTextNode->NodeText.ToString() != label) return;
        // Only replay the registered Leave Company click. Never answer a Yes/No dialog.
        for (var e = node->AtkEventManager.Event; e != null; e = e->NextEvent)
        {
            if (e->State.EventType != AtkEventType.ButtonClick || e->Listener != (AtkEventListener*)status) continue;
            pending = null;
            var copy = *e;
            AtkEventData eventData = default;
            status->ReceiveEvent(AtkEventType.ButtonClick, (int)e->Param, &copy, &eventData);
            return;
        }
    }

    public void Dispose()
    {
        framework.Update -= Update;
        pi.UiBuilder.Draw -= Draw;
        pi.UiBuilder.OpenConfigUi -= Open;
        pi.UiBuilder.OpenMainUi -= Open;
        foreach (var command in registered) commands.RemoveHandler(command);
    }
}

