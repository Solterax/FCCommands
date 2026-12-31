using System.Runtime.InteropServices;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Hooking;
using FFXIVClientStructs.FFXIV.Client.Game.Event;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using FFXIVClientStructs.FFXIV.Client.System.Scheduler;

namespace FCCommands;

public sealed unsafe partial class Plugin
{
    // Only the actor-specific completion predicates, never the scene queue,
    // movement tasks, camera effects or player control flags.
    private delegate int WaitCheck(EventSceneTaskInterface* task, nint scene, GameObject* actor);
    private delegate void EndEmote(EventSceneTaskInterface* task, nint scene, GameObject* actor);
    private readonly Dalamud.Plugin.Services.IPluginLog sceneLog;
    private EndEmote? endEmote;
    private readonly Dictionary<EventSceneTaskType,Hook<WaitCheck>> sceneHooks = [];
    private const string EmoteEnd = "4D 85 C0 74 0D 49 8B 00 49 8B C8 48 FF A0 90 05 00 00 C3";
    private const string EmoteWait = "40 53 48 83 EC 20 0F B7 41 20 49 8B D8 66 41 39 80 44 06 00 00 75 21 49 8D";
    private const string FadeWait = "F3 41 0F 10 88 20 23 00 00 0F 57 C0 0F 2E C8 7A 08 75 06 B8 01 00 00 00";
    private const string TurnWait = "40 53 48 83 EC 20 49 8B 00 49 8B C8 49 8B D8 FF 90 58 01 00 00 84 C0 75 0C 0F B6 C0 83 F0 01";
    private const string GazeWait = "40 53 48 83 EC 20 49 8D 98 80 0D 00 00 BA FF FF FF FF 48 8B CB";

    private void SyncSceneHooks()
    {
        if (!config.ShowCaution) config.SkipPlayerAnimations = config.SkipFade = config.SkipTurn = false;
        // Player and NPC options share the same hooks, but each actor is gated separately.
        bool player = config.SkipPlayerAnimations;
        bool emote = Sync(EventSceneTaskType.WaitForEmote,EmoteWait,config.SkipEmote || player);
        config.SkipFade = Sync(EventSceneTaskType.WaitForTransparency,FadeWait,config.SkipFade);
        bool turn = Sync(EventSceneTaskType.WaitForTurn,TurnWait,config.SkipTurn || player);
        bool gaze = Sync(EventSceneTaskType.WaitForLookAt,GazeWait,turn);
        config.SkipEmote &= emote;
        config.SkipTurn &= turn && gaze;
        config.SkipPlayerAnimations &= emote && turn && gaze;
        if (!config.SkipPlayerAnimations)
        {
            if (!config.SkipEmote) Sync(EventSceneTaskType.WaitForEmote,EmoteWait,false);
            if (!config.SkipTurn)
            {
                Sync(EventSceneTaskType.WaitForTurn,TurnWait,false);
                Sync(EventSceneTaskType.WaitForLookAt,GazeWait,false);
            }
        }

        bool Sync(EventSceneTaskType type, string signature, bool enabled)
        {
            if (!enabled)
            {
                if (sceneHooks.Remove(type,out var old)) old.Dispose();
                return false;
            }
            if (sceneHooks.ContainsKey(type)) return true;
            Hook<WaitCheck>? hook = null;
            try
            {
                if (type == EventSceneTaskType.WaitForEmote)
                    endEmote = Marshal.GetDelegateForFunctionPointer<EndEmote>(scanner.ScanText(EmoteEnd));
                hook = interop.HookFromAddress<WaitCheck>(scanner.ScanText(signature), (task,scene,actor) =>
                {
                    int result = hook!.Original(task,scene,actor);
                    if (result != 0 || task == null || task->Type != type || actor == null || scene == 0) return result;
                    try { return ShortenWait(type,task,scene,actor) ? 1 : result; }
                    catch { return result; }
                });
                hook.Enable();
                sceneHooks.Add(type,hook);
                return true;
            }
            catch (Exception ex)
            {
                hook?.Dispose();
                Warn($"Disabled {type}. No compatible scene handler ({ex.GetType().Name}).");
                return false;
            }
        }
    }

    private bool ShortenWait(EventSceneTaskType type,EventSceneTaskInterface* task,nint scene,GameObject* actor)
    {
        if (!framework.IsInFrameworkUpdateThread || objects.LocalPlayer is not { } me) return false;
        var scheduler = ScheduleManagement.Instance();
        var events = EventFramework.Instance();
        if (scheduler == null || events == null) return false;
        bool local = (nint)actor == me.Address;
        bool eligible;
        if (local)
        {
            if (!config.ShowCaution || !config.SkipPlayerAnimations) return false;
            var target = objects.SearchById(events->SceneGameObjectId.Id);
            eligible = ExtraRules.PlayerDialogue(config.SkipPlayerAnimations,local,
                target?.ObjectKind == Dalamud.Game.ClientState.Objects.Enums.ObjectKind.EventNpc,
                conditions[ConditionFlag.InCombat],
                type is EventSceneTaskType.WaitForEmote or EventSceneTaskType.WaitForTurn or EventSceneTaskType.WaitForLookAt);
        }
        else
        {
            eligible = actor->ObjectKind == ObjectKind.EventNpc && (type switch
            {
                EventSceneTaskType.WaitForEmote => config.SkipEmote,
                EventSceneTaskType.WaitForTransparency => config.ShowCaution && config.SkipFade,
                EventSceneTaskType.WaitForTurn or EventSceneTaskType.WaitForLookAt => config.ShowCaution && config.SkipTurn,
                _ => false
            });
        }
        if (!ExtraRules.CanSkip(eligible,
            conditions[ConditionFlag.OccupiedInEvent] || conditions[ConditionFlag.OccupiedInQuestEvent],
            cinematic,loading,scheduler->IsCutScenePlaying())) return false;
        foreach (var other in events->EventSceneModule.TaskManager.Tasks)
        {
            var queued = other.Value;
            if (queued != null && queued->Type is EventSceneTaskType.PrepareCutScene or EventSceneTaskType.PlayCutScene or
                EventSceneTaskType.PostCutScene or EventSceneTaskType.PlayStaffRoll or EventSceneTaskType.WaitForCameraPan or
                EventSceneTaskType.WaitForCameraDolly or EventSceneTaskType.WaitForCameraOrbit or EventSceneTaskType.WaitForCameraZoom or
                EventSceneTaskType.WaitForCameraGyro) return false;
        }
        var timer = WorkSample.Start();
        if (type == EventSceneTaskType.WaitForEmote)
        {
            if (endEmote == null) return false;
            endEmote(task,scene,actor);
        }
        activity.Record(local
            ? type == EventSceneTaskType.WaitForEmote ? "Player dialogue emotes ended" : "Player dialogue turn and gaze waits skipped"
            : type switch
        {
            EventSceneTaskType.WaitForEmote => "NPC emotes ended",
            EventSceneTaskType.WaitForTransparency => "NPC fade waits skipped",
            _ => "NPC turn and gaze waits skipped"
        },timer,true);
        sceneLog.Information("Dialogue skip: {Actor} {Wait} in territory {Territory}",
            local ? "local player" : "NPC", type, client.TerritoryType);
        return true;
    }

    private void DisposeSceneHooks()
    {
        foreach (var hook in sceneHooks.Values) hook.Dispose();
        sceneHooks.Clear();
    }
}
