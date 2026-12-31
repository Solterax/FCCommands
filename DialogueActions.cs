using Dalamud.Game.ClientState.Conditions;
using Dalamud.Hooking;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using FFXIVClientStructs.FFXIV.Client.Game.Event;
using FFXIVClientStructs.FFXIV.Client.System.Scheduler;
using Kind = Dalamud.Game.ClientState.Objects.Enums.ObjectKind;

namespace FCCommands;

public sealed unsafe partial class Plugin
{
    private const string ActionWait = "48 89 5C 24 08 57 48 83 EC 20 0F B7 51 20 49 8D B8 30 0A 00 00 48 8B D9 45 33 C0 48 8B CF E8";
    private Hook<ActionTimelineSequencer.Delegates.PlayTimeline>? dialoguePlayback;
    private HashSet<ushort> gestures = [];
    private (ulong Player, ulong Npc, uint Zone) conversation;
    private long talkSeen;

    private void SyncDialogueActions(bool enabled)
    {
        conversation = default;
        if (!enabled)
        {
            dialoguePlayback?.Dispose();
            dialoguePlayback = null;
            return;
        }
        if (dialoguePlayback != null) return;
        try
        {
            gestures = data.GetExcelSheet<Lumina.Excel.Sheets.ActionTimeline>()
                .Where(row => row.RowId is > 0 and < ushort.MaxValue && ExtraRules.Gesture(row.Key.ExtractText()))
                .Select(row => (ushort)row.RowId).ToHashSet();
            Hook<ActionTimelineSequencer.Delegates.PlayTimeline>? hook = null;
            dialoguePlayback = hook = interop.HookFromAddress<ActionTimelineSequencer.Delegates.PlayTimeline>(
                (nint)ActionTimelineSequencer.MemberFunctionPointers.PlayTimeline,(self,id,args) =>
                {
                    if (!SuppressGesture(self,id)) hook!.Original(self,id,args);
                });
            dialoguePlayback.Enable();
        }
        catch (Exception ex)
        {
            dialoguePlayback?.Dispose();
            dialoguePlayback = null;
            sceneLog.Warning(ex,"Dialogue playback hook unavailable. Only wait checks remain active.");
        }
    }

    // Sample independently of the bounded diagnostic trace. Never bind a new
    // selected target while Talk is hidden between lines.
    private void TrackConversation()
    {
        if (!config.SkipEmote && !config.SkipPlayerAnimations) return;
        if (!conditions[ConditionFlag.OccupiedInEvent] && !conditions[ConditionFlag.OccupiedInQuestEvent])
        {
            conversation = default;
            return;
        }
        try { DialogueNpc(true); }
        catch { conversation = default; }
    }

    private nint DialogueNpc(bool sampling)
    {
        var events = EventFramework.Instance();
        var scheduler = ScheduleManagement.Instance();
        if (objects.LocalPlayer is not { } me || scheduler == null || events == null ||
            conditions[ConditionFlag.InCombat] || ExtraRules.SkipBlock(true,
                conditions[ConditionFlag.OccupiedInEvent] || conditions[ConditionFlag.OccupiedInQuestEvent],
                cinematic,loading,scheduler->IsCutScenePlaying()) != null)
        {
            conversation = default;
            return 0;
        }
        foreach (var pair in events->EventSceneModule.TaskManager.Tasks)
        {
            if (pair.Value == null || pair.Value->Type is not (EventSceneTaskType.WaitForAction or
                EventSceneTaskType.WaitForTime or EventSceneTaskType.WaitForTurn or
                EventSceneTaskType.WaitForLookAt or EventSceneTaskType.WaitForEmote))
            {
                conversation = default;
                return 0;
            }
        }
        var scene = objects.SearchById(events->SceneGameObjectId.Id);
        var npc = scene ?? me.TargetObject;
        if (npc?.ObjectKind != Kind.EventNpc || npc.Address == 0)
        {
            conversation = default;
            return 0;
        }
        var current = (me.GameObjectId,npc.GameObjectId,client.TerritoryType);
        long now = Environment.TickCount64;
        bool talk = Visible("Talk") != null;
        bool same = conversation == current;
        if (!same && conversation != default && scene == null)
        {
            // A retarget during the same interaction cannot claim the previous line.
            talkSeen = -10000;
            return 0;
        }
        if (!same) conversation = default;
        if (talk && (sampling || scene != null))
        {
            conversation = current;
            talkSeen = now;
            same = true;
        }
        return ExtraRules.RecentDialogue(same,now-talkSeen) ? npc.Address : 0;
    }

    private bool GestureActor(nint source,bool sequencer,out bool player)
    {
        player = false;
        var npc = DialogueNpc(false);
        if (npc == 0 || source == 0 || objects.LocalPlayer is not { } me) return false;
        nint Address(nint actor) => sequencer ? (nint)(&((Character*)actor)->Timeline.TimelineSequencer) : actor;
        player = source == Address(me.Address);
        return player ? config.ShowCaution && config.SkipPlayerAnimations : config.SkipEmote && source == Address(npc);
    }

    private bool SuppressGesture(ActionTimelineSequencer* self,ushort id)
    {
        try
        {
            if (gestures.Contains(id) && framework.IsInFrameworkUpdateThread &&
                GestureActor((nint)self,true,out bool player))
            {
                RecordGesture(player,id,"playback");
                return true;
            }
        }
        catch (Exception) { /* Fall back to the original playback. */ }
        return false;
    }

    private void RecordGesture(bool player,ushort id,string kind)
    {
        var timer = WorkSample.Start();
        string actor = player ? "Player" : "NPC";
        sceneLog.Information("Dialogue skip: {Actor} {Kind} timeline={Id} territory={Zone}",actor,kind,id,client.TerritoryType);
        activity.Record($"{actor} dialogue {kind} skipped",timer,true);
    }
}
