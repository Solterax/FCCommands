using System.Numerics;
using Dalamud.Bindings.ImGui;
using StatusRow = Lumina.Excel.Sheets.Status;

namespace FCCommands;

public sealed partial class Config
{
    // Empty key sets the shared gradient. One name covers duplicate status rows.
    public Dictionary<string,BannerGradient> BannerGradients { get; set; } = [];
}

public readonly record struct BannerGradient(uint? Start,uint? End)
{
    internal BannerGradient Over(BannerGradient fallback) => new(Start ?? fallback.Start,End ?? fallback.End);
    internal static uint Pack(Vector4 value)
    {
        static uint Byte(float n) => (uint)MathF.Round(Math.Clamp(n,0,1)*255);
        return Byte(value.X)<<24 | Byte(value.Y)<<16 | Byte(value.Z)<<8 | Byte(value.W);
    }

    internal static Vector4 Colour(uint c) =>
        new Vector4(c>>24,(c>>16)&255,(c>>8)&255,c&255)/255f;
}

public sealed unsafe partial class Plugin
{
    private Dictionary<string,uint>? bannerNames;
    private string gradientKey = "", gradientFilter = "";
    private BannerGradient gradientDraft;
    private Banner? gradientSample;

    private (Vector4 Start,Vector4 End) BannerColours(Banner b,BannerGradient gradient)
    {
        var theme = Palette;
        var accent = b.Maximum > 1 ? Vector4.Lerp(theme[Tone.Start],theme[Tone.Half],.52f)
            : b.Movement ? theme[Tone.Hover] : theme[Tone.Start];
        var shade = Vector4.Lerp(theme[Tone.Surface],accent,.21f);
        accent.W = .68f;
        shade.W = .82f;
        return (gradient.Start is uint left ? BannerGradient.Colour(left) : accent,
                gradient.End is uint right ? BannerGradient.Colour(right) : shade);
    }

    private void GradientOptions()
    {
        if (!ImGui.TreeNode("Banner gradients")) return;
        try { GradientEditor(); }
        finally { ImGui.TreePop(); }
    }

    private void GradientEditor()
    {
        var saved = config.BannerGradients;
        var now = Environment.TickCount64/1000d;
        void Select(string key)
        {
            gradientKey = key;
            gradientDraft = saved.GetValueOrDefault(key);
            var row = data.GetExcelSheet<StatusRow>().GetRow(key.Length == 0 ? 18u : bannerNames![key]);
            gradientSample = new(row,now-.3);
        }
        if (gradientSample == null) Select("");
        bool dirty = gradientDraft != saved.GetValueOrDefault(gradientKey);
        ImGui.SetNextItemWidth(-1);
        if (dirty) ImGui.BeginDisabled();
        if (ImGui.BeginCombo("##bannerTarget",gradientKey.Length == 0 ? "All banners" : gradientKey))
        {
            try
            {
                bannerNames ??= data.GetExcelSheet<StatusRow>()
                    .Where(r => r.StatusCategory == 2 && r.Icon != 0)
                    .Select(r => (Name:r.Name.ExtractText(),Id:r.RowId))
                    .Where(r => !string.IsNullOrWhiteSpace(r.Name))
                    .OrderBy(r => r.Name,StringComparer.CurrentCultureIgnoreCase)
                    .DistinctBy(r => r.Name).ToDictionary(r => r.Name,r => r.Id);
                if (ImGui.IsWindowAppearing()) { gradientFilter = ""; ImGui.SetKeyboardFocusHere(); }
                ImGui.SetNextItemWidth(-1);
                ImGui.InputTextWithHint("##findDebuff","Search debuffs",ref gradientFilter,80);
                if (ImGui.Selectable("All banners",gradientKey.Length == 0)) Select("");
                foreach (var name in bannerNames.Keys)
                {
                    if (!name.Contains(gradientFilter,StringComparison.CurrentCultureIgnoreCase)) continue;
                    if (ImGui.Selectable(saved.ContainsKey(name) ? name+"  *" : name,name == gradientKey)) Select(name);
                }
            }
            finally { ImGui.EndCombo(); }
        }
        if (dirty) ImGui.EndDisabled();
        if (dirty) ImGui.TextDisabled("Save or cancel before switching banners.");
        Wrapped(gradientKey.Length == 0 ? "Individual colours take priority. An asterisk marks customised debuffs." :
            "Applies to all effects with this name. Reset a colour to inherit it from All banners.");
        var sample = gradientSample!;
        var fallback = gradientKey.Length == 0 ? default : saved.GetValueOrDefault("");
        var colours = BannerColours(sample,gradientDraft.Over(fallback));
        void Picker(string label,Vector4 value,bool start)
        {
            ImGui.PushID(label);
            ImGui.AlignTextToFramePadding();
            float x = ImGui.GetCursorPosX();
            ImGui.TextUnformatted(label);
            ImGui.SameLine(x+Unit*4);
            ImGui.SetNextItemWidth(Unit*9);
            if (ImGui.ColorEdit4("##colour",ref value,ImGuiColorEditFlags.DisplayHex |
                ImGuiColorEditFlags.AlphaBar | ImGuiColorEditFlags.NoLabel | ImGuiColorEditFlags.NoOptions))
            {
                var packed = BannerGradient.Pack(value);
                gradientDraft = start ? gradientDraft with { Start = packed } : gradientDraft with { End = packed };
            }
            Tooltip(start ? "Left colour and opacity" : "Right colour and opacity");
            ImGui.SameLine();
            if (CommandStyle.Button(Palette,"Reset"))
                gradientDraft = start ? gradientDraft with { Start = null } : gradientDraft with { End = null };
            ImGui.PopID();
        }
        Picker("Start",colours.Start,true);
        Picker("End",colours.End,false);
        float s = Math.Clamp(ImGui.GetContentRegionAvail().X/28f,.1f,1.05f*Unit);
        sample.Duration = 15;
        double remaining = 15-(now-sample.Born)%15;
        sample.Remaining = BannerRules.Fraction(remaining,15);
        sample.Update(sample.Maximum > 1 ? 2 : 0,(int)Math.Ceiling(remaining));
        sample.Height = BannerHeight(sample,s);
        var pos = ImGui.GetCursorScreenPos()+new Vector2(0,.35f*s);
        ImGui.Dummy(new Vector2(28*s,sample.Height+.7f*s));
        PaintBanner(ImGui.GetWindowDrawList(),sample,pos,s,now,gradientDraft.Over(fallback));
        if (CommandStyle.Button(Palette,"Save gradient"))
        {
            if (gradientDraft == default) saved.Remove(gradientKey);
            else saved[gradientKey] = gradientDraft;
            Save();
        }
        ImGui.SameLine();
        if (CommandStyle.Button(Palette,"Cancel")) gradientDraft = saved.GetValueOrDefault(gradientKey);
        if (ImGui.GetContentRegionAvail().X > 23*Unit) ImGui.SameLine();
        if (CommandStyle.Button(Palette,"Default")) gradientDraft = default;
        Tooltip("Reset both colours for this selection. Save gradient to apply.");
    }
}
