using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Types;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.Game.Event;
using FFXIVClientStructs.FFXIV.Client.System.Scheduler;
using Kind = Dalamud.Game.ClientState.Objects.Enums.ObjectKind;

namespace FCCommands;

public sealed unsafe partial class Plugin
{
    // Observe the two actors only during an interaction. Never retain object pointers
    // or record character names, dialogue text or player identifiers.
    private readonly PlaybackState playerPlayback = new(), npcPlayback = new();
    private readonly Dictionary<(EventSceneTaskType,string,string),long> recentDecisions = [];
    private int traceNumber, traceLines;
    private bool tracing, traceFault;
    private uint traceZone;
    private ulong lastQueue;
    private string? previousTarget;
    private bool? previousTalk;
    private bool previousCut, previousOccupied;
    private long nextOutsideTrace, nextTalkCheck;

    private sealed class PlaybackState
    {
        internal ushort[] Slots = [];
        internal ushort Emote;
        internal ushort Index;
        internal bool Ready;
    }

    private void TraceLine(string message)
    {
        if (traceLines >= ExtraRules.TraceLimit) return;
        sceneLog.Information("Dialogue trace {Number}: {Detail}",traceNumber,message);
        if (++traceLines == ExtraRules.TraceLimit)
            sceneLog.Information("Dialogue trace {Number}: detail limit reached",traceNumber);
    }

    private void TraceDecision(EventSceneTaskType type,string actor,string reason)
    {
        // A callback can run before the first occupied frame or after the last.
        // Never access game objects or mutable trace state on a worker thread.
        if (!framework.IsInFrameworkUpdateThread)
        {
            long now = Environment.TickCount64;
            if (now >= Interlocked.Read(ref nextOutsideTrace))
            {
                Interlocked.Exchange(ref nextOutsideTrace,now+5000);
                sceneLog.Information("Dialogue wait {Wait}: off framework thread",type);
            }
            return;
        }
        var time = Environment.TickCount64;
        var key = (type,actor,reason);
        if (recentDecisions.TryGetValue(key,out var last) && !ExtraRules.RepeatTrace(time,last)) return;
        if (recentDecisions.Count >= 64) recentDecisions.Clear();
        recentDecisions[key] = time;
        if (tracing) TraceLine($"wait={type} actor={actor} result={reason}");
        else sceneLog.Debug("Dialogue wait outside sample: {Wait} actor={Actor} result={Reason}",type,actor,reason);
    }

    private void TraceActor(IGameObject actor,PlaybackState state,string label)
    {
        if (actor.Address == 0) return;
        var character = (Character*)actor.Address;
        var slots = character->Timeline.TimelineSequencer.TimelineIds;
        ushort emote = character->EmoteController.EmoteId;
        bool initial = !state.Ready || state.Index != actor.ObjectIndex;
        if (!ExtraRules.PlaybackChanged(initial,state.Emote,emote,state.Slots,slots)) return;
        if (state.Slots.Length != slots.Length) state.Slots = new ushort[slots.Length];
        slots.CopyTo(state.Slots);
        state.Ready = true;
        state.Emote = emote;
        state.Index = actor.ObjectIndex;
        var active = new List<string>();
        var sheet = data.GetExcelSheet<Lumina.Excel.Sheets.ActionTimeline>();
        for (int i=0;i<slots.Length;i++)
        {
            uint id = state.Slots[i];
            if (id is 0 or ushort.MaxValue) continue;
            var key = sheet.GetRowOrDefault(id)?.Key.ExtractText();
            active.Add($"{i}={id}({key})");
        }
        TraceLine($"{label} {(initial ? "initial" : "changed")} emote={emote} slots=[{string.Join(", ",active)}]");
    }

    private void EndDialogueTrace()
    {
        if (!tracing) return;
        tracing = false;
        sceneLog.Information("Dialogue trace {Number}: end",traceNumber);
    }

    private void ObserveDialogue()
    {
        if (traceFault || sceneHooks.Count == 0) { EndDialogueTrace(); return; }
        try
        {
            bool interaction = conditions[ConditionFlag.OccupiedInEvent] || conditions[ConditionFlag.OccupiedInQuestEvent];
            if (!interaction && !tracing)
            {
                long time = Environment.TickCount64;
                if (time < nextTalkCheck) return;
                nextTalkCheck = time+100;
            }
            if (loading || objects.LocalPlayer is not { } me)
            {
                EndDialogueTrace();
                return;
            }
            bool talk = Visible("Talk") != null;
            if (!interaction && !talk) { EndDialogueTrace(); return; }
            var events = EventFramework.Instance();
            var scheduler = ScheduleManagement.Instance();
            if (events == null || scheduler == null) { EndDialogueTrace(); return; }
            if (traceZone != client.TerritoryType) EndDialogueTrace();
            if (!tracing)
            {
                tracing = true;
                traceZone = client.TerritoryType;
                traceNumber++;
                traceLines = 0;
                previousTalk = null;
                previousTarget = null;
                lastQueue = ulong.MaxValue;
                playerPlayback.Ready = npcPlayback.Ready = false;
                recentDecisions.Clear();
                TraceLine($"start zone={traceZone} player={config.SkipPlayerAnimations} NPC emote={config.SkipEmote} turn={config.SkipTurn} fade={config.SkipFade}");
            }
            if (traceLines >= ExtraRules.TraceLimit) return;
            bool cut = cinematic || scheduler->IsCutScenePlaying();
            if (previousTalk != talk || previousCut != cut || previousOccupied != interaction)
            {
                previousTalk = talk;
                previousOccupied = interaction;
                previousCut = cut;
                TraceLine($"talk={talk} occupied={interaction} cinematic={cinematic} scheduledCutscene={scheduler->IsCutScenePlaying()} combat={conditions[ConditionFlag.InCombat]}");
            }
            ulong queue = 0;
            foreach (var pair in events->EventSceneModule.TaskManager.Tasks)
                if (pair.Value != null && (uint)pair.Value->Type < 64) queue |= 1UL << (int)pair.Value->Type;
            if (lastQueue != queue)
            {
                lastQueue = queue;
                var names = new List<string>();
                for (int i=0;i<64;i++) if ((queue & (1UL << i)) != 0) names.Add(((EventSceneTaskType)i).ToString());
                TraceLine($"queued=[{string.Join(", ",names)}]");
            }
            if (cut || !config.SkipPlayerAnimations && !config.SkipEmote) return;
            var target = objects.SearchById(events->SceneGameObjectId.Id);
            var npc = target?.ObjectKind == Kind.EventNpc ? target : me.TargetObject;
            if (npc?.ObjectKind != Kind.EventNpc) npc = null;
            string source = target?.ObjectKind == Kind.EventNpc ? "scene NPC" :
                npc != null ? "selected NPC only" : target == null ? "unresolved" : "non-NPC";
            if (previousTarget != source || npcPlayback.Ready && npc?.ObjectIndex != npcPlayback.Index)
            {
                previousTarget = source;
                npcPlayback.Ready = false;
                TraceLine($"source={source} sceneKind={target?.ObjectKind} npcBase={npc?.BaseId}");
            }
            TraceActor(me,playerPlayback,"player");
            if (npc != null) TraceActor(npc,npcPlayback,"NPC");
        }
        catch (Exception ex)
        {
            traceFault = true;
            EndDialogueTrace();
            sceneLog.Warning(ex,"Dialogue playback diagnostics suspended. Wait handling unchanged.");
        }
    }

}
