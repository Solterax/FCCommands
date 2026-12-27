using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;

namespace FCCommands;

internal sealed class AppearanceEditor(Config config, Action save)
{
    private static float Unit => ImGui.GetFontSize();
    private Theme? draft;
    private Theme SavedTheme => config.SavedPalette;
    private static readonly Theme EditorStyle = new();
    private static readonly string[] Groups = ["Window", "Text", "Progress"];
    private static readonly int[] Boundaries = [0, (int)Tone.Text, (int)Tone.Track, Theme.Labels.Length];
    private int group;
    private int previewProgress = 50;
    private static readonly string[] Samples = ["Item uses", "Performance", "Plugin lookup"];
    private int sample;

    internal void Cancel() { draft = null; config.PreviewPalette = null; }

    internal void Draw()
    {
        if (draft == null)
        {
            draft = new Theme(SavedTheme.Export());
            config.PreviewPalette = draft;
            library = new(config.CustomThemes, StringComparer.OrdinalIgnoreCase);
            selectedTheme = config.ActiveThemeName is { } name && library.ContainsKey(name) ? name : null;
            themeName = selectedTheme ?? "";
            libraryChanged = false;
            themeMessage = "";
        }
        var edit = draft;
        using var neutral = new CommandStyle(EditorStyle);
        ImGui.BeginGroup();
        DrawEditor(edit);
        ImGui.EndGroup();
        if (ImGui.GetContentRegionAvail().X > Unit * 50) ImGui.SameLine(0, Unit);
        else ImGui.Separator();
        ImGui.BeginGroup();
        DrawSample(edit);
        ImGui.EndGroup();
    }

    private static bool ActionButton(string name, bool enabled)
    {
        ImGui.BeginDisabled(!enabled);
        var hit = ImGui.Button(name);
        ImGui.EndDisabled();
        return enabled && hit;
    }

    private void DrawEditor(Theme edit)
    {
        var s = Unit;
        var x = ImGui.GetCursorPosX();
        DrawThemeLibrary(edit);
        ImGui.Spacing();
        for (int i = 0; i < Groups.Length; i++)
        {
            if (i > 0) ImGui.SameLine();
            var changed = 0;
            for (int k = Boundaries[i]; k < Boundaries[i + 1]; k++)
                if (edit.Changed((Tone)k)) changed++;
            var label = Groups[i] + (changed > 0 ? $" ({changed})" : "");
            if (group == i) ImGui.PushStyleColor(ImGuiCol.Button, EditorStyle[Tone.Bar]);
            bool clicked = ImGui.Button($"{label}##group{i}", new Vector2(s * 8, 0));
            if (group == i) ImGui.PopStyleColor();
            if (clicked) group = i;
        }
        ImGui.Spacing();
        for (int i = Boundaries[group]; i < Boundaries[group + 1]; i++)
        {
            var tone = (Tone)i;
            ImGui.PushID(i);
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted(Theme.Labels[i]);
            ImGui.SameLine(x + s * 11);
            var col = edit[tone];
            var rgb = new Vector3(col.X, col.Y, col.Z);
            ImGui.SetNextItemWidth(s * 8.7f);
            if (ImGui.ColorEdit3("##rgb", ref rgb, ImGuiColorEditFlags.DisplayHex |
                ImGuiColorEditFlags.NoOptions | ImGuiColorEditFlags.NoLabel))
                edit[tone] = new Vector4(rgb, 1);
            ImGui.SameLine(x + s * 20.25f);
            if (ActionButton("Reset", edit.Changed(tone))) edit.Reset(tone);
            ImGui.PopID();
        }
        for (int i = Boundaries[group + 1] - Boundaries[group]; i < 7; i++)
            ImGui.Dummy(new Vector2(1, ImGui.GetFrameHeight()));
        ImGui.Spacing();
        if (ActionButton("Reset theme", edit.Changes > 0)) edit.Apply(0);
        ImGui.SameLine();
        ImGui.TextDisabled(edit.Changes == 0 ? "Default colours" : $"{edit.Changes} changed");
        ImGui.Spacing();
        bool dirty = libraryChanged || selectedTheme != config.ActiveThemeName || !edit.Same(SavedTheme);
        if (ActionButton("Save", dirty))
        {
            if (selectedTheme != null) library[selectedTheme] = edit.Export();
            config.StoreTheme(edit, selectedTheme, library);
            save();
            draft = null;
        }
        ImGui.SameLine();
        if (ActionButton("Cancel", dirty))
        {
            config.PreviewPalette = null;
            draft = null;
        }
        ImGui.SameLine();
        ImGui.TextDisabled(dirty ? "Unsaved changes" : "Saved");
    }

    private void DrawSample(Theme edit)
    {
        float s = Unit;
        float width = s * 23;
        ImGui.SetNextItemWidth(width);
        ImGui.Combo("##sample", ref sample, Samples, Samples.Length);
        using (var style = new CommandStyle(edit))
        using (var child = ImRaii.Child("##ThemeSample", new Vector2(width, s * 18)))
        {
            if (child.Success)
            {
                CommandStyle.Button(edit, "Utility Belt##preview", new Vector2(-1, 0));
                ImGui.Indent(s * .75f);
                ImGui.Spacing();
                ImGui.TextColored(edit[Tone.Heading], Samples[sample].ToUpperInvariant());
                ImGui.TextColored(edit[Tone.Reward], sample == 0 ? "Allagan Tomestone of Poetics" : sample == 1 ? "Session" : "Lifestream");
                ImGui.TextDisabled(sample == 0 ? "Exchange · Ironworks gear" : sample == 1 ? "Map requests" : "Plugin status");
                ImGui.Separator();
                ImGui.TextColored(edit[Tone.Streak], $"{previewProgress} / 100 lookups");
                CommandStyle.Progress(edit, previewProgress / 100f, new Vector2(s * 21, s * .55f));
                ImGui.Spacing();
                ImGui.TextColored(edit[Tone.Met], "Map opened");
                ImGui.TextColored(edit[Tone.Remaining], "Location unavailable");
                ImGui.Spacing();
                CommandStyle.Button(edit, sample == 0 ? "Map · Auriana" : sample == 1 ? "Copy report" : "Settings");
                ImGui.TextDisabled(sample == 0 ? "Mor Dhona (22.7, 6.7)" : "Preview only");
                ImGui.Unindent(s * .75f);
            }
        }
        ImGui.TextUnformatted("Preview progress");
        ImGui.SetNextItemWidth(width);
        ImGui.SliderInt("##progress", ref previewProgress, 0, 100, "%d%%", ImGuiSliderFlags.AlwaysClamp);
    }

    private Dictionary<string, Dictionary<string, int>> library = new(StringComparer.OrdinalIgnoreCase);
    private string? selectedTheme;
    private string themeName = "", themeMessage = "";
    private bool libraryChanged;

    private void KeepThemeEdits(Theme edit)
    {
        if (selectedTheme == null || edit.Same(new Theme(library[selectedTheme]))) return;
        library[selectedTheme] = edit.Export();
        libraryChanged = true;
    }

    private bool NameTaken(string name) =>
        library.ContainsKey(name) || Theme.Names.Contains(name, StringComparer.OrdinalIgnoreCase);

    private void DrawThemeLibrary(Theme edit)
    {
        int preset = edit.PresetIndex;
        var label = selectedTheme ?? (preset < 0 ? "Custom" : Theme.Names[preset]);
        ImGui.SetNextItemWidth(Unit * 24);
        if (ImGui.BeginCombo("##theme", label))
        {
            for (int i = 0; i < Theme.Names.Length; i++)
            {
                if (!ImGui.Selectable(Theme.Names[i], selectedTheme == null && preset == i)) continue;
                KeepThemeEdits(edit);
                edit.Apply(i);
                selectedTheme = null;
                themeName = themeMessage = "";
            }
            foreach (var name in library.Keys.Order(StringComparer.OrdinalIgnoreCase).ToArray())
            {
                if (!ImGui.Selectable(name, name == selectedTheme)) continue;
                KeepThemeEdits(edit);
                edit.Load(library[name]);
                selectedTheme = themeName = name;
                themeMessage = "";
            }
            ImGui.EndCombo();
        }
        ImGui.SetNextItemWidth(Unit * 24);
        ImGui.InputTextWithHint("##themeName", "Custom theme name", ref themeName, 193);
        var proposed = themeName.Trim();
        bool available = SharedTheme.ValidName(proposed) && !NameTaken(proposed);
        if (ActionButton("Save as new", available))
        {
            library[proposed] = edit.Export();
            selectedTheme = themeName = proposed;
            libraryChanged = true;
            themeMessage = "";
        }
        ImGui.SameLine();
        bool caseChange = selectedTheme != proposed && string.Equals(selectedTheme, proposed, StringComparison.OrdinalIgnoreCase);
        if (ActionButton("Rename", selectedTheme != null && (available || caseChange)))
        {
            library.Remove(selectedTheme!);
            library[proposed] = edit.Export();
            selectedTheme = themeName = proposed;
            libraryChanged = true;
            themeMessage = "";
        }
        ImGui.SameLine();
        if (ActionButton("Delete", selectedTheme != null))
        {
            library.Remove(selectedTheme!);
            selectedTheme = null;
            themeName = themeMessage = "";
            libraryChanged = true;
        }
        if (ImGui.Button("Export to clipboard"))
        {
            ImGui.SetClipboardText(SharedTheme.Encode(selectedTheme ?? (available ? proposed : label), edit));
            themeMessage = "Copied for Workshoppa and CC Daily Goal.";
        }
        ImGui.SameLine();
        if (ImGui.Button("Import from clipboard"))
        {
            var incoming = SharedTheme.Decode(ImGui.GetClipboardText());
            if (incoming == null) themeMessage = "Copy a Workshoppa or CC Daily Goal theme first.";
            else
            {
                KeepThemeEdits(edit);
                string name = SharedTheme.AvailableName(incoming.Name, NameTaken);
                library[name] = incoming.Colours;
                edit.Load(incoming.Colours);
                selectedTheme = themeName = name;
                libraryChanged = true;
                themeMessage = "Imported. Click Save to keep it.";
            }
        }
        if (themeMessage.Length > 0)
        {
            ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + Unit * 24);
            ImGui.TextWrapped(themeMessage);
            ImGui.PopTextWrapPos();
        }
    }
}
