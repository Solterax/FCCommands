using System.Numerics;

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

    internal static string Timer(int seconds) => seconds switch
    {
        <= 0 => "",
        >= 3600 => $"{seconds/3600}h {seconds/60%60}m",
        >= 60 => $"{seconds/60}:{seconds%60:00}",
        _ => seconds.ToString()
    };
}
