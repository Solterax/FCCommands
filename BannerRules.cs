using System.Numerics;
using System.Collections.Generic;

namespace FCCommands;

internal static class BannerRules
{
    internal static readonly Vector2 Default = new(.76f,.48f);
    internal static Vector2 Center(Vector2 anchor,Vector2 screen,Vector2 size)
    {
        if (!float.IsFinite(anchor.X) || !float.IsFinite(anchor.Y)) anchor = Default;
        var edge = Vector2.Min(screen,size)*.5f;
        return Vector2.Clamp(anchor*screen,edge,screen-edge);
    }
    // X is the horizontal centre. Y is the top edge of the first row.
    internal static Vector2 Top(Vector2 anchor,Vector2 screen,Vector2 size)
    {
        if (!float.IsFinite(anchor.X) || !float.IsFinite(anchor.Y)) anchor = Default;
        float half = Math.Min(size.X,screen.X)*.5f;
        return Vector2.Clamp(anchor*screen,new(half,0),new(screen.X-half,Math.Max(0,screen.Y-size.Y)));
    }

    internal static Vector2 FromCenter(Vector2 legacy,Vector2 screen,Vector2 preview) =>
        (Center(legacy,screen,preview)-new Vector2(0,preview.Y*.5f))/screen;

    internal static float Opacity(int percent,float visibility) =>
        Math.Clamp(percent,0,100)/100f*visibility;

    internal static float GlassStrength(int percent,float visibility) =>
        Math.Clamp(percent,1,100)*.01f*Math.Clamp(visibility,0,1);

    internal static int Stacks(int maximum,int param) =>
        maximum > 1 && (param & 255) <= maximum ? param & 255 : 0;
    internal static bool Show(int category,float seconds,bool untimed) =>
        category == 2 && float.IsFinite(seconds) && (seconds > 0 || untimed);
    // The client supplies remaining time. Keep the original span until the
    // expiration moves forward, allowing for small differences between frames.
    internal static double Span(double previousEnd,double duration,double end,double now)
    {
        if (end <= now) return 0;
        if (duration <= 0 || previousEnd <= now || end > previousEnd + .15) return end-now;
        return Math.Max(duration,end-now);
    }
    internal static float Fraction(double remaining,double duration) =>
        duration > 0 ? (float)Math.Clamp(remaining/duration,0,1) : 0;

    internal const double FadeSeconds = .18;
    internal const double SlideSeconds = .20;
    internal static float Fade(double elapsed) => (float)Math.Clamp(1-elapsed/FadeSeconds,0,1);
    internal static float Slot(double elapsed)
    {
        float t = (float)Math.Clamp((elapsed-FadeSeconds)/SlideSeconds,0,1);
        return 1-t*t*(3-2*t);
    }

    // Only reorder live rows. A disappearing row owns its slot until the slide finishes.
    internal static void SortActive<T>(List<T> rows,List<T> scratch,Predicate<T> active,Comparison<T> compare)
    {
        scratch.Clear();
        foreach (var row in rows) if (active(row)) scratch.Add(row);
        scratch.Sort(compare);
        for (int i=0,j=0;i<rows.Count;i++)
            if (active(rows[i])) rows[i] = scratch[j++];
        scratch.Clear();
    }

    // Comparing expiration timestamps is equivalent to comparing remaining
    // times, without having to sort again between scans.
    internal static (int Group,double Time,long Arrival,uint Id) OrderKey(
        int order,double end,long arrival,uint id)
    {
        if (order is not (1 or 2)) return (0,0,arrival,id);
        int group = end > 0 ? 0 : 1;
        return (group,order == 2 ? -end : end,arrival,id);
    }

    internal static string Timer(int seconds) => seconds switch
    {
        <= 0 => "",
        >= 3600 => $"{seconds/3600}h {seconds/60%60}m",
        >= 60 => $"{seconds/60}:{seconds%60:00}",
        _ => seconds.ToString()
    };
}
