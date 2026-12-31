using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Utility;
using Dalamud.Plugin.Services;
using StatusRow = Lumina.Excel.Sheets.Status;

namespace FCCommands;

public sealed partial class Config
{
    public bool Banners { get; set; }
    public int BannerOpacity { get; set; } = 100;
    public int BannerBackgroundOpacity { get; set; } = 100;
    public bool BannerGlass { get; set; }
    public int BannerBlur { get; set; } = 55;
    public bool BannerIcons { get; set; } = true;
    public bool BannerDetails { get; set; } = true;
    public bool BannerGlints { get; set; } = true;
    public bool UntimedBanners { get; set; }
    public int BannerScale { get; set; } = 100;
    public int BannerOrder { get; set; }
    public int BannerLimit { get; set; } = 6;
    public float BannerX { get; set; } = BannerRules.Default.X;
    public float? BannerTop { get; set; }
    // Old releases saved the centre of the three-row preview.
    public float BannerY { get; set; } = BannerRules.Default.Y;
}

public sealed unsafe partial class Plugin
{
    private readonly ITextureProvider textures;

    private sealed class Banner(StatusRow row,double now)
    {
        public readonly uint Id = row.RowId;
        public readonly uint Icon = row.Icon;
        public ISharedImmediateTexture? Texture;
        public readonly string Name = row.Name.ExtractText();
        public readonly string Detail = string.Join(" ",row.Description.ExtractText().Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries));
        public readonly int Maximum = row.MaxStacks;
        public readonly double Born = now;
        public long Arrival;
        public double End, Removed, Duration, ScanEnd;
        public float Remaining;
        public int Count, Seconds = -1;
        public float Height, Advance;
        public string Clock = "", Title = row.Name.ExtractText();
        public bool Seen;
        public void Update(int count,int seconds)
        {
            if (Count != count) { Count = count; Title = count > 1 ? $"{Name} ×{count}" : Name; }
            if (Seconds != seconds) { Seconds = seconds; Clock = BannerRules.Timer(seconds); }
        }
    }

    private readonly List<Banner> effects = [], examples = [];
    private long bannerSequence;
    private readonly List<Banner> activeRows = [];
    private static readonly string[] BannerOrders = ["Default (arrival order)", "Shortest first", "Longest first"];

    private static readonly Comparison<Banner>[] BannerComparisons = Enumerable.Range(0,3)
        .Select<int,Comparison<Banner>>(order => (a,b) =>
            BannerRules.OrderKey(order,a.End,a.Arrival,a.Id)
                .CompareTo(BannerRules.OrderKey(order,b.End,b.Arrival,b.Id))).ToArray();

    private void SortBanners(List<Banner> list)
    {
        if (list.Count < 2) return;
        // Arrival also breaks ties when multiple statuses arrive in the same scan.
        BannerRules.SortActive(list,activeRows,static b => b.Removed == 0,
            BannerComparisons[Math.Clamp(config.BannerOrder,0,BannerComparisons.Length-1)]);
    }

    private bool positioning;
    private Vector2 placement;
    private int previewScale, previewOpacity, previewBackground;
    private double nextScan;
    private ulong bannerPlayer;

    private void BannerOptions()
    {
        if (CommandStyle.Button(Palette,"Position banners"))
        {
            placement = new(config.BannerX,config.BannerTop ?? config.BannerY);
            previewScale = Math.Clamp(config.BannerScale,50,200);
            previewOpacity = Math.Clamp(config.BannerOpacity,0,100);
            previewBackground = Math.Clamp(config.BannerBackgroundOpacity,0,100);
            examples.Clear();
            positioning = true;
        }
        Tooltip("Drag and resize example banners, even while the tweak is off.");
        Option("Force all debuffs to use my default",config.ForceBannerDefault,v => config.ForceBannerDefault = v);
        Tooltip("Use the saved All banners gradient everywhere. Turn off to restore individual colours.");
        Slider("Overall opacity (%)",config.BannerOpacity,0,100,v => config.BannerOpacity = v);
        Tooltip("Fade the entire banner, including the text, icons and glass. 100% keeps your saved gradient opacity.");
        Slider("Background opacity (%)",config.BannerBackgroundOpacity,0,100,v => config.BannerBackgroundOpacity = v);
        Tooltip("Fade the gradient and frosted glass independently of text, icons and timers.");
        Option("Frosted glass background",config.BannerGlass,v => config.BannerGlass = v);
        Tooltip("Blur the game behind each banner and soften the gradient. May increase GPU usage.");
        if (config.BannerGlass)
        {
            Slider("Blur strength (%)",config.BannerBlur,1,100,v => config.BannerBlur = v);
            Tooltip("Adjust the blur behind the banner. Preview it with Position banners.");
        }
        GradientOptions();
        Slider("Scale (%)",config.BannerScale,50,200,v => config.BannerScale = v);
        int order = Math.Clamp(config.BannerOrder,0,BannerOrders.Length-1);
        ImGui.SetNextItemWidth(Unit*14);
        if (ImGui.BeginCombo("Order",BannerOrders[order]))
        {
            try
            {
                for (int i=0;i<BannerOrders.Length;i++)
                {
                    if (!ImGui.Selectable(BannerOrders[i],order == i)) continue;
                    config.BannerOrder = i;
                    nextScan = 0;
                    Save();
                }
            }
            finally { ImGui.EndCombo(); }
        }
        Tooltip("Sort by arrival or time remaining before applying the banner limit. Untimed effects come last when sorting by time.");
        Slider("Maximum banners",config.BannerLimit,1,10,v => config.BannerLimit = v);
        Option("Show debuff icons",config.BannerIcons,v => config.BannerIcons = v);
        Tooltip("Show the game's status icon before each debuff name.");
        Option("Show descriptions",config.BannerDetails,v => config.BannerDetails = v);
        Option("Show sparkles",config.BannerGlints,v => config.BannerGlints = v);
        Tooltip("A sparkle follows each countdown from right to left. The timer line remains visible when sparkles are off.");
        Option("Include untimed debuffs",config.UntimedBanners,v => config.UntimedBanners = v);
    }

    private void ScanBanners(double now)
    {
        var me = objects.LocalPlayer;
        if (me == null) return;
        var sample = WorkSample.Start();
        foreach (var b in effects) b.Seen = false;
        var sheet = data.GetExcelSheet<StatusRow>();
        foreach (var status in me.StatusList)
        {
            if (status == null || status.StatusId == 0 || sheet.GetRowOrDefault(status.StatusId) is not { } row ||
                !BannerRules.Show(row.StatusCategory,status.RemainingTime,config.UntimedBanners) || row.Icon == 0) continue;
            Banner? current = null;
            foreach (var b in effects) if (b.Id == row.RowId) { current = b; break; }
            if (current == null)
            {
                current = new(row,now) { Arrival = ++bannerSequence };
                if (current.Name.Length == 0) continue;
                effects.Add(current);
            }
            var end = status.RemainingTime > 0 ? now + status.RemainingTime : 0;
            var count = BannerRules.Stacks(current.Maximum,status.Param);
            if (!current.Seen || end > current.ScanEnd) current.ScanEnd = end;
            current.Update(current.Seen ? Math.Max(count,current.Count) : count,current.Seconds);
            current.Seen = true;
        }
        for (int i=effects.Count-1;i>=0;i--)
        {
            var b = effects[i];
            if (b.Seen)
            {
                b.Duration = BannerRules.Span(b.End,b.Removed == 0 ? b.Duration : 0,b.ScanEnd,now);
                b.End = b.ScanEnd;
                b.Removed = 0;
            }
            else if (b.Removed == 0) b.Removed = now;
            if (b.Removed > 0 && now-b.Removed >= BannerRules.FadeSeconds + BannerRules.SlideSeconds) effects.RemoveAt(i);
        }
        SortBanners(effects);
        if (effects.Count != 0) activity.Record("Debuff scans",sample,true);
    }

    private void DrawBanners()
    {
        if (!positioning && !config.Banners && effects.Count == 0) return;
        bool inactive = !config.Banners || loading || cinematic || objects.LocalPlayer == null;
        if (inactive || player.ContentId != bannerPlayer)
        {
            effects.Clear();
            nextScan = 0;
            bannerPlayer = player.ContentId;
            if (!positioning && inactive) return;
        }
        var now = Environment.TickCount64 / 1000d;
        if ((positioning || config.BannerTop == null) && examples.Count == 0)
        {
            var sheet = data.GetExcelSheet<StatusRow>();
            foreach (uint id in new uint[]{18,202,14})
                examples.Add(new(sheet.GetRow(id),now) { Duration = 15-2*examples.Count, Arrival = examples.Count });
        }
        if (positioning)
        {
            foreach (var b in examples)
                b.End = b.Born + (1 + Math.Floor((now-b.Born)/b.Duration))*b.Duration;
            SortBanners(examples);
        }
        if (!positioning && now >= nextScan) { nextScan = now+.1; ScanBanners(now); }
        var list = positioning ? examples : effects;
        if (list.Count == 0) return;
        var timer = WorkSample.Start();
        var view = ImGui.GetMainViewport();
        var screen = view.WorkSize;
        if (screen.X < 100 || screen.Y < 100) return;
        var unit = Math.Min(Unit*Math.Clamp(positioning ? previewScale : config.BannerScale,50,200)/100f,screen.X/28);
        if (config.BannerTop == null)
        {
            // Recover the old preview top once, independent of the current number of effects.
            float previewHeight = 0;
            foreach (var example in examples) previewHeight += BannerHeight(example,unit)+.35f*unit;
            var migrated = BannerRules.FromCenter(new(config.BannerX,config.BannerY),screen,new(28*unit,previewHeight));
            config.BannerTop = migrated.Y;
            if (positioning) placement = migrated;
            Save();
        }
        var anchor = positioning ? placement : new Vector2(config.BannerX,config.BannerTop.Value);
        var top = BannerRules.Top(anchor,screen,new(28*unit,0));
        int limit = Math.Min(list.Count,positioning ? 3 : Math.Clamp(config.BannerLimit,1,10));
        float height = 0;
        int n = 0;
        for (; n < limit; n++)
        {
            var b = list[n];
            double remaining = b.End-now;
            b.Remaining = BannerRules.Fraction(remaining,b.Duration);
            b.Update(positioning ? (b.Id == 202 ? 2 : 0) : b.Count,
                b.Duration > 0 ? Math.Max(1,(int)Math.Ceiling(remaining)) : 0);
            b.Height = BannerHeight(b,unit);
            var occupied = b.Height+.35f*unit;
            b.Advance = occupied*(b.Removed == 0 ? 1 : BannerRules.Slot(now-b.Removed));
            if (height+b.Advance > (positioning ? screen.Y : screen.Y-top.Y)+.01f && n > 0) break;
            height += b.Advance;
        }
        var size = new Vector2(28*unit,height);
        if (positioning) top = BannerRules.Top(anchor,screen,size);
        var origin = view.WorkPos+top-new Vector2(size.X*.5f,0);
        if (positioning)
        {
            EditBanners(origin,size,top,screen);
            if (!positioning) return;
        }
        var draw = ImGui.GetBackgroundDrawList();
        for (int i=0;i<n;i++)
        {
            var b = list[i];
            if (b.Removed == 0 || now-b.Removed < BannerRules.FadeSeconds)
                PaintBanner(draw,b,origin,unit,now);
            origin.Y += b.Advance;
        }
        if (!positioning) activity.Record("Debuff banner frames",timer,true);
    }
    private void EditBanners(Vector2 origin,Vector2 size,Vector2 top,Vector2 screen)
    {
        using var style = new CommandStyle(Palette);
        var view = ImGui.GetMainViewport();
        var flags = ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings |
                    ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse;
        ImGui.SetNextWindowPos(origin);
        ImGui.SetNextWindowSize(size);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding,Vector2.Zero);
        try
        {
            if (ImGui.Begin("##UtilityBeltDrag",flags | ImGuiWindowFlags.NoBackground))
            {
                ImGui.InvisibleButton("##moveBanners",size);
                if (ImGui.IsItemHovered() || ImGui.IsItemActive()) ImGui.SetMouseCursor(ImGuiMouseCursor.ResizeAll);
                if (ImGui.IsItemActive() && ImGui.IsMouseDragging(ImGuiMouseButton.Left))
                    placement = BannerRules.Top((top+ImGui.GetIO().MouseDelta)/screen,screen,size)/screen;
            }
        }
        finally { ImGui.End(); ImGui.PopStyleVar(); }
        var bottom = top.Y+size.Y*.5f < screen.Y*.5f;
        ImGui.SetNextWindowPos(view.WorkPos+new Vector2(screen.X*.5f,bottom ? screen.Y-Unit : Unit),
            ImGuiCond.Always,new Vector2(.5f,bottom ? 1 : 0));
        if (ImGui.Begin("##UtilityBeltPosition",flags | ImGuiWindowFlags.AlwaysAutoResize))
        {
            ImGui.TextUnformatted("Drag to position the first banner. Others stack below.");
            ImGui.SetNextItemWidth(Unit*11);
            ImGui.SliderInt("Scale",ref previewScale,50,200,"%d%%");
            previewScale = Math.Clamp(previewScale,50,200);
            ImGui.SetNextItemWidth(Unit*11);
            ImGui.SliderInt("Overall opacity",ref previewOpacity,0,100,"%d%%");
            previewOpacity = Math.Clamp(previewOpacity,0,100);
            ImGui.SetNextItemWidth(Unit*11);
            ImGui.SliderInt("Background opacity",ref previewBackground,0,100,"%d%%");
            previewBackground = Math.Clamp(previewBackground,0,100);
            if (CommandStyle.Button(Palette,"Default")) { placement = BannerRules.Default; previewScale = previewOpacity = previewBackground = 100; }
            Tooltip("Restore the starting position, 100% scale and 100% opacity.");
            ImGui.SameLine();
            if (CommandStyle.Button(Palette,"Lock position"))
            {
                var saved = BannerRules.Top(placement,screen,size)/screen;
                config.BannerX = saved.X;
                config.BannerTop = saved.Y;
                config.BannerScale = previewScale;
                config.BannerOpacity = previewOpacity;
                config.BannerBackgroundOpacity = previewBackground;
                positioning = false;
                Save();
            }
            Tooltip("Save placement, scale and opacity and return to Utility Belt.");
        }
        ImGui.End();
    }

    private float BannerHeight(Banner b,float unit)
    {
        float detail = config.BannerDetails && b.Detail.Length > 0 ?
            ImGui.CalcTextSize(b.Detail,false,22*Unit/.79f).Y/Unit*.79f : 0;
        return (detail > 0 ? 2.45f+detail : 2.2f)*unit;
    }

    private void PaintBanner(ImDrawListPtr draw,Banner b,Vector2 pos,float s,double now,BannerGradient? preview = null)
    {
        float age = (float)(now-b.Born);
        float enter = Math.Clamp(age/.28f,0,1);
        float fade = b.Removed == 0 ? 1 : BannerRules.Fade(now-b.Removed);
        float alpha = BannerRules.Opacity(positioning ? previewOpacity : config.BannerOpacity,enter*fade);
        if (alpha <= 0) return;
        float width = 28*s;
        float h = b.Height;
        var theme = Palette;
        var gradient = preview ?? BannerPalette.Resolve(b.Id,config.BannerGradients.GetValueOrDefault(b.Name),
            config.BannerGradients.GetValueOrDefault(""),config.ForceBannerDefault);
        var (accent,shade) = BannerColours(gradient);
        uint Ink(Vector4 c,float opacity) { c.W *= alpha*opacity; return ImGui.GetColorU32(c); }
        void Band(float left,float right,float y,float depth,uint a,uint z) =>
            draw.AddRectFilledMultiColor(pos+new Vector2(left,y),pos+new Vector2(right,y+depth),a,z,z,a);
        var bright = theme[Tone.Controls];
        float sweep = 1-(1-enter)*(1-enter);
        draw.PushClipRect(pos-new Vector2(0,.35f*s),pos+new Vector2(width*sweep,h+.35f*s),true);
        try
        {
            float background = BannerRules.Opacity(positioning ? previewBackground : config.BannerBackgroundOpacity,1);
            float glassAlpha = alpha*background;
            accent.W *= background;
            shade.W *= background;
            if (config.BannerGlass && glassAlpha > 0)
            {
                // Clip the native blur to the reveal and to the scrolling settings preview.
                var min = Vector2.Max(pos,draw.GetClipRectMin());
                var max = Vector2.Min(pos+new Vector2(width,h),draw.GetClipRectMax());
                if (max.X-min.X >= 2 && max.Y-min.Y >= 2)
                {
                    var tint = theme[Tone.Surface];
                    var light = theme[Tone.Controls];
                    tint.W = .24f*glassAlpha;
                    light.W = .055f*glassAlpha;
                    ImGuiHelpers.AddBlurBehind(draw,min,max,BannerRules.GlassStrength(config.BannerBlur,glassAlpha),
                        Math.Min(s*.32f,Math.Min(max.X-min.X,max.Y-min.Y)*.5f),light,tint,.035f*glassAlpha);
                }
                // Only change the local fill. User colours and opacity stay intact in settings.
                accent.W *= .72f;
                shade.W *= .68f;
            }
            Band(0,s*2,0,h,Ink(accent,0),Ink(accent,1));
            Band(s*2,s*22,0,h,Ink(accent,1),Ink(shade,1));
            Band(s*22,width,0,h,Ink(shade,1),Ink(shade,0));
            Band(0,width*.46f,0,1,Ink(bright,0),Ink(bright,.92f));
            Band(width*.46f,width,0,1,Ink(bright,.92f),Ink(bright,0));
            float y = h-1;
            float end = width*(.07f+.86f*b.Remaining);
            float line = Math.Max(1,s*.065f);
            if (b.Duration > 0)
            {
                Band(0,end*.6f,y,line,Ink(bright,0),Ink(bright,.72f));
                Band(end*.6f,end,y,line,Ink(bright,.72f),Ink(bright,1));
                Band(end,end+s*1.35f,y,line,Ink(bright,.95f),Ink(bright,0));
            }
            else
            {
                Band(0,width*.5f,y,line,Ink(bright,0),Ink(bright,.6f));
                Band(width*.5f,width,y,line,Ink(bright,.6f),Ink(bright,0));
            }
            if (config.BannerGlints)
            {
                void Star(Vector2 p,float power)
                {
                    if (power < .04f) return;
                    float radius = s*power;
                    for (int j=4;j>0;j--)
                        draw.AddCircleFilled(p,radius*.095f*j,Ink(bright,.22f/j),16);
                    draw.AddLine(p-new Vector2(.42f*radius,0),p+new Vector2(.42f*radius,0),Ink(bright,power),line);
                    draw.AddLine(p-new Vector2(0,.32f*radius),p+new Vector2(0,.32f*radius),Ink(bright,power),line);
                    draw.AddCircleFilled(p,Math.Max(1,.11f*radius),Ink(bright,1),12);
                }
                Star(pos+new Vector2(width*.25f,0),.56f+.18f*MathF.Sin(age*4));
                if (b.Duration > 0)
                {
                    var tip = pos+new Vector2(end,y);
                    Star(tip,.87f+.12f*MathF.Sin(age*7));
                    for (int k=0;k<4;k++)
                    {
                        float t = (age*1.4f+k*.25f)%1;
                        float pulse = MathF.Sin(t*MathF.PI);
                        Star(tip+new Vector2((k%2==0 ? 1 : -1)*(.35f+t*1.65f)*s,
                            MathF.Sin(k*4+age*2)*s*.16f),.49f*pulse*pulse);
                    }
                }
            }
            // Reserve the existing left margin so loading a texture never shifts the label.
            if (config.BannerIcons && b.Icon != 0)
            {
                b.Texture ??= textures.GetFromGameIcon(new GameIconLookup(b.Icon));
                if (b.Texture.TryGetWrap(out var icon,out _) && icon.Width > 0 && icon.Height > 0)
                {
                    var size = new Vector2(icon.Width,icon.Height) *
                        Math.Min(1.7f*s/icon.Width,Math.Min(2.2f*s,h-.45f*s)/icon.Height);
                    var topLeft = pos+new Vector2(2.8f*s-size.X,(h-size.Y)*.5f);
                    draw.AddImage(icon.Handle,topLeft,topLeft+size,Vector2.Zero,Vector2.One,Ink(Vector4.One,1));
                }
            }
            var font = ImGui.GetFont();
            var point = pos+new Vector2(3.2f*s,(h>2.3f*s ? .47f : .52f)*s);
            var head = b.Title;
            float title = Math.Min(1.13f*s,21*s*Unit/Math.Max(1,ImGui.CalcTextSize(head).X+ImGui.CalcTextSize(b.Clock).X+Unit));
            void Label(Vector2 p,float scale,string text,Vector4 color,float wrap=0)
            {
                draw.AddText(font,scale,p+Vector2.One,Ink(theme[Tone.Surface],.95f),text,wrap);
                draw.AddText(font,scale,p,Ink(color,1),text,wrap);
            }
            Label(point,title,head,theme[Tone.Heading]);
            point.X += ImGui.CalcTextSize(head).X*title/Unit+.8f*s;
            if (b.Seconds>0) Label(point,title,b.Clock,theme[b.Seconds<=5 ? Tone.Half : Tone.Text]);
            if (config.BannerDetails && b.Detail.Length>0)
                Label(pos+new Vector2(3.2f*s,1.92f*s),.79f*s,b.Detail,theme[Tone.Text],22*s);
        }
        finally { draw.PopClipRect(); }
    }
}
