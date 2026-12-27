using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Objects.Enums;
using FFXIVClientStructs.FFXIV.Client.Game;
using QuestMap = FFXIVClientStructs.FFXIV.Client.Game.UI.Map;
using Lumina.Excel.Sheets;

namespace FCCommands;

public sealed unsafe partial class Plugin
{
    private readonly record struct Objective(Vector3 Position,string Name,bool Area,bool Interactive = false);
    private readonly List<Objective> objectives = [];
    private readonly List<Vector2> labelPositions = [];
    private long nextObjectives;
    private uint objectiveZone;

    private void DrawObjectives()
    {
        if (!config.Objectives || objects.LocalPlayer is not { } me || loading || cinematic)
        {
            objectives.Clear();
            nextObjectives = 0;
            return;
        }
        var zone = client.TerritoryType;
        if (objectiveZone != zone || Environment.TickCount64 >= nextObjectives)
        {
            var timer = WorkSample.Start();
            nextObjectives = Environment.TickCount64 + 300;
            objectiveZone = zone;
            objectives.Clear();
            RefreshObjectives(zone,me.Position);
            activity.Record("Quest marker scans", timer, true);
        }

        labelPositions.Clear();
        var draw = ImGui.GetBackgroundDrawList();
        var unit = Unit;
        foreach (var (position,name,area,interactive) in objectives)
        {
            var distance = Vector3.Distance(me.Position,position);
            if (distance > config.ObjectiveRange || !gui.WorldToScreen(position+Vector3.UnitY*(interactive ? .2f : 2.3f),out var point)) continue;
            var colour = ImGui.GetColorU32(Palette[area ? Tone.Heading : Tone.Reward]);
            var dark = ImGui.GetColorU32(Palette[Tone.Surface]);
            if (interactive)
            {
                // Leave the object visible and clickable through the ring.
                draw.AddCircle(point,unit*.85f,dark,32,unit*.28f);
                draw.AddCircle(point,unit*.85f,colour,32,unit*.15f);
                point.Y -= unit*1.25f;
                draw.AddTriangleFilled(point,point+new Vector2(-.4f,-.5f)*unit,point+new Vector2(.4f,-.5f)*unit,colour);
            }
            else
            {
                draw.AddCircleFilled(point, unit*.38f,dark);
                draw.AddCircleFilled(point, unit*.24f,colour);
            }
            var overlaps = false;
            foreach (var p in labelPositions)
                if (Math.Abs(p.X-point.X) < unit*13 && Math.Abs(p.Y-point.Y) < unit*1.6f) { overlaps = true; break; }
            if (overlaps) continue;
            var text = config.ObjectiveNames ? name : "";
            if (config.ObjectiveDistance) text += (text.Length > 0 ? "  " : "") + $"{distance:F0}y";
            if (text.Length == 0) continue;
            var size = ImGui.CalcTextSize(text);
            var pos = point - new Vector2(size.X/2,size.Y+unit*.8f);
            draw.AddRectFilled(pos-new Vector2(unit*.4f,unit*.15f),pos+size+new Vector2(unit*.4f,unit*.15f),dark,unit*.3f);
            draw.AddText(pos,colour,text);
            labelPositions.Add(point);
        }
    }

    private void RefreshObjectives(uint zone, Vector3 playerPosition)
    {
        var map = QuestMap.Instance();
        var quests = QuestManager.Instance();
        if (zone == 0 || map == null || quests == null) return;
        var levels = data.GetExcelSheet<Level>();
        var questSheet = data.GetExcelSheet<Quest>();
        var eventNames = data.GetExcelSheet<EObjName>();
        var eventObjects = data.GetExcelSheet<EObj>();
        var loaded = objects.Where(o => o.BaseId != 0 && o.IsTargetable).ToArray();
        var byId = loaded.ToLookup(o => o.BaseId, o => o.Position);
        var rangeSquared = config.ObjectiveRange * config.ObjectiveRange;
        var interactables = loaded.Where(o => o.ObjectKind == ObjectKind.EventObj &&
                Vector3.DistanceSquared(o.Position,playerPosition) <= rangeSquared)
            .Select(o => (Object:o, Owner:eventObjects.GetRowOrDefault(o.BaseId)?.Data.RowId ?? 0)).ToArray();
        var marked = new HashSet<ushort>();
        var checkedAreas = new HashSet<uint>();
        var markers = map->QuestMarkers;
        var normal = quests->NormalQuests;
        for (int i = 0; i < Math.Min(normal.Length,markers.Length); i++)
        {
            ref var info = ref markers[i];
            if (normal[i].QuestId == 0 || normal[i].IsHidden || config.TrackedOnly && !info.ShouldRender) continue;
            var label = new Lumina.Text.ReadOnly.ReadOnlySeStringSpan(info.Label.AsSpan()).ExtractText();
            var sequence = normal[i].Sequence;
            var quest = questSheet.GetRowOrDefault(AreaTargets.QuestRow(normal[i].QuestId));
            if (label.Length == 0 && quest is { } named) label = named.Name.ExtractText();
            checkedAreas.Clear();

            bool HighlightArea(Vector3 center, float radius)
            {
                if (quest is not { } q) return false;
                bool matched = false;
                foreach (var (obj,owner) in interactables)
                {
                    uint id = obj.BaseId;
                    if (!AreaTargets.Matches(q,sequence,id,owner,obj.Position,center,radius)) continue;
                    matched = true;
                    if (!marked.Add(obj.ObjectIndex)) continue;
                    string item = obj.Name.TextValue;
                    if (string.IsNullOrWhiteSpace(item)) item = eventNames.GetRowOrDefault(id)?.Singular.ExtractText() ?? "";
                    if (string.IsNullOrWhiteSpace(item)) item = label;
                    else if (label.Length != 0 && label != item) item += " · " + label;
                    objectives.Add(new(obj.Position,item,false,true));
                }
                return matched;
            }

            foreach (var marker in info.MarkerData)
            {
                var level = levels.GetRowOrDefault(marker.LevelId);
                var territory = marker.TerritoryTypeId != 0 ? marker.TerritoryTypeId : level?.Territory.RowId;
                if (territory != zone || !float.IsFinite(marker.Position.LengthSquared())) continue;
                var pos = marker.Position;
                if (pos == Vector3.Zero && level is { } location) pos = new(location.X,location.Y,location.Z);
                var id = level?.Object.RowId ?? 0;
                var found = false;
                if (id != 0 && level?.Type != 51)
                {
                    var radius = Math.Max(8,marker.Radius);
                    foreach (var position in byId[id])
                    {
                        if (Vector3.DistanceSquared(position,pos) > radius*radius) continue;
                        objectives.Add(new(position,label,false));
                        found = true;
                    }
                }
                var areaRadius = Math.Max(marker.Radius,level?.Radius ?? 0);
                if (!found && areaRadius > 0)
                {
                    if (level?.Type == 51) checkedAreas.Add(marker.LevelId);
                    found = HighlightArea(pos,areaRadius);
                }
                if (!found && pos != Vector3.Zero) objectives.Add(new(pos,label,marker.Radius > 0));
            }

            // Some active objectives have no populated map marker until tracked.
            if (quest is not { } active || interactables.Length == 0) continue;
            foreach (var todo in active.TodoParams)
            {
                if (todo.ToDoCompleteSeq != sequence || sequence == 0) continue;
                foreach (var link in todo.ToDoLocation)
                {
                    if (link.RowId == 0 || !checkedAreas.Add(link.RowId) ||
                        levels.GetRowOrDefault(link.RowId) is not { Type: 51 } area || area.Territory.RowId != zone) continue;
                    HighlightArea(new(area.X,area.Y,area.Z),area.Radius);
                }
            }
        }
        objectives.Sort((a,b) => b.Interactive.CompareTo(a.Interactive));
    }
}
