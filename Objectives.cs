using System.Numerics;
using Dalamud.Bindings.ImGui;
using FFXIVClientStructs.FFXIV.Client.Game;
using QuestMap = FFXIVClientStructs.FFXIV.Client.Game.UI.Map;
using Lumina.Excel.Sheets;

namespace FCCommands;

public sealed unsafe partial class Plugin
{
    private readonly List<(Vector3 Position,string Name,bool Area)> objectives = [];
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
            RefreshObjectives(zone);
            activity.Record("Quest marker scans", timer, true);
        }

        labelPositions.Clear();
        var draw = ImGui.GetBackgroundDrawList();
        var unit = Unit;
        foreach (var (position,name,area) in objectives)
        {
            var distance = Vector3.Distance(me.Position,position);
            if (distance > config.ObjectiveRange || !gui.WorldToScreen(position+Vector3.UnitY*2.3f,out var point)) continue;
            var colour = ImGui.GetColorU32(Palette[area ? Tone.Heading : Tone.Reward]);
            var dark = ImGui.GetColorU32(Palette[Tone.Surface]);
            draw.AddCircleFilled(point, unit*.38f,dark);
            draw.AddCircleFilled(point, unit*.24f,colour);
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

    private void RefreshObjectives(uint zone)
    {
        var map = QuestMap.Instance();
        var quests = QuestManager.Instance();
        if (zone == 0 || map == null || quests == null) return;
        var levels = data.GetExcelSheet<Level>();
        var loaded = objects.Where(o => o.BaseId != 0 && o.IsTargetable)
            .ToLookup(o => o.BaseId, o => o.Position);
        var markers = map->QuestMarkers;
        var normal = quests->NormalQuests;
        for (int i = 0; i < Math.Min(normal.Length,markers.Length); i++)
        {
            ref var info = ref markers[i];
            if (normal[i].QuestId == 0 || normal[i].IsHidden || config.TrackedOnly && !info.ShouldRender) continue;
            var label = new Lumina.Text.ReadOnly.ReadOnlySeStringSpan(info.Label.AsSpan()).ExtractText();
            foreach (var marker in info.MarkerData)
            {
                var level = levels.GetRowOrDefault(marker.LevelId);
                var territory = marker.TerritoryTypeId != 0 ? marker.TerritoryTypeId : level?.Territory.RowId;
                if (territory != zone || !float.IsFinite(marker.Position.LengthSquared())) continue;
                var pos = marker.Position;
                if (pos == Vector3.Zero && level is { } location) pos = new(location.X,location.Y,location.Z);
                var id = level?.Object.RowId ?? 0;
                var found = false;
                if (id != 0)
                {
                    var radius = Math.Max(8,marker.Radius);
                    foreach (var position in loaded[id])
                    {
                        if (Vector3.DistanceSquared(position,pos) > radius*radius) continue;
                        objectives.Add((position,label,false));
                        found = true;
                    }
                }
                if (!found && pos != Vector3.Zero) objectives.Add((pos,label,marker.Radius > 0));
            }
        }
    }
}
