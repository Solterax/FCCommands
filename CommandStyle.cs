using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace FCCommands;

internal sealed class CommandStyle : IDisposable
{
    internal static bool Button(Theme theme, string label, Vector2 size = default)
    {
        ImGui.PushStyleColor(ImGuiCol.Text, theme[Tone.Controls]);
        try { return ImGui.Button(label, size); }
        finally { ImGui.PopStyleColor(); }
    }

    internal static void Progress(Theme theme, float fraction, Vector2 size)
    {
        ImGui.PushStyleColor(ImGuiCol.FrameBg, theme[Tone.Track]);
        ImGui.PushStyleColor(ImGuiCol.PlotHistogram, theme.Fill(fraction));
        try { ImGui.ProgressBar(fraction, size, ""); }
        finally { ImGui.PopStyleColor(2); }
    }

    private int _count;
    internal CommandStyle(Theme theme)
    {
        void Push(ImGuiCol slot, Tone tone)
        {
            ImGui.PushStyleColor(slot, theme[tone]);
            ++_count;
        }

        Push(ImGuiCol.TitleBg, Tone.Bar);
        Push(ImGuiCol.TitleBgCollapsed, Tone.Bar);
        Push(ImGuiCol.Tab, Tone.Button);
        Push(ImGuiCol.TabHovered, Tone.Hover);
        Push(ImGuiCol.TabActive, Tone.Bar);
        Push(ImGuiCol.FrameBgActive, Tone.Bar);
        Push(ImGuiCol.HeaderActive, Tone.Bar);
        Push(ImGuiCol.SliderGrab, Tone.Reward);
        Push(ImGuiCol.SliderGrabActive, Tone.Streak);
        var scale = ImGui.GetFontSize() / 17f;
        Push(ImGuiCol.TitleBgActive, Tone.Bar);
        Push(ImGuiCol.TitleBgCollapsed, Tone.Bar);
        Push(ImGuiCol.WindowBg, Tone.Surface);
        Push(ImGuiCol.MenuBarBg, Tone.Surface);
        Push(ImGuiCol.PopupBg, Tone.Surface);
        Push(ImGuiCol.Button, Tone.Button);
        Push(ImGuiCol.FrameBg, Tone.Button);
        Push(ImGuiCol.Header, Tone.Button);
        Push(ImGuiCol.ButtonHovered, Tone.Hover);
        Push(ImGuiCol.HeaderHovered, Tone.Hover);
        Push(ImGuiCol.FrameBgHovered, Tone.Hover);
        Push(ImGuiCol.ButtonActive, Tone.Bar);
        Push(ImGuiCol.Border, Tone.Divider);
        Push(ImGuiCol.Separator, Tone.Divider);
        Push(ImGuiCol.CheckMark, Tone.Reward);
        Push(ImGuiCol.PlotHistogram, Tone.Half);
        Push(ImGuiCol.Text, Tone.Text);
        Push(ImGuiCol.TextDisabled, Tone.Muted);
        Push(ImGuiCol.ChildBg, Tone.Surface);
        ImGui.PushStyleVar(ImGuiStyleVar.FrameRounding, scale * 4f);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowRounding, scale * 7f);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, scale * new Vector2(13, 11));
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, scale * new Vector2(8, 5));
    }



    public void Dispose()
    {
        ImGui.PopStyleVar(4);
        ImGui.PopStyleColor(_count);
    }
}
