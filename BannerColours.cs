using System.Numerics;
using Dalamud.Bindings.ImGui;
using StatusRow = Lumina.Excel.Sheets.Status;

namespace FCCommands;

public sealed partial class Config
{
    public bool ForceBannerDefault { get; set; }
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

    private static (Vector4 Start,Vector4 End) BannerColours(BannerGradient gradient) =>
        (BannerGradient.Colour(gradient.Start!.Value),BannerGradient.Colour(gradient.End!.Value));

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
        bool shared = gradientKey.Length == 0;
        if (config.ForceBannerDefault)
            Wrapped(shared ? "All banners use these colours. Unset colours use slate." :
                "Preview only while forced. Turn off the override to show this debuff’s colours in game.");
        else
            Wrapped(shared ? "Unset colours follow the effect. Individual colours take priority. * marks customised debuffs." :
                "Applies to all effects with this name. Reset a colour to inherit the shared or automatic colour.");
        var sample = gradientSample!;
        BannerGradient Preview() => shared
            ? BannerPalette.Resolve(sample.Id,default,gradientDraft,config.ForceBannerDefault)
            : BannerPalette.Resolve(sample.Id,gradientDraft,saved.GetValueOrDefault(""),false);
        var colours = BannerColours(Preview());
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
        PaintBanner(ImGui.GetWindowDrawList(),sample,pos,s,now,Preview());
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
