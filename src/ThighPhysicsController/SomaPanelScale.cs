using System;

namespace ThighPhysicsController;

// Configuration uses logical dimensions. IMGUI draws and hit-tests in native pixels.
internal static class SomaPanelScale
{
    internal const int MinWidth = 600, MinHeight = 410;
    internal const int DefaultWidth = 680, DefaultHeight = 536;
    internal const int MinPercent = 100, MaxPercent = 300;

    internal static int Limit(int width, int height)
    {
        int fit = Math.Min(width * 100 / MinWidth, height * 100 / MinHeight);
        return Math.Max(MinPercent, Math.Min(MaxPercent, fit));
    }

    internal static int Resolve(int width, int height, int setting)
    {
        // Height governs ultrawide displays. Portrait and small windows must still fit the controls.
        int target = setting == 0 ? (height * 100 + 540) / 1080 : setting;
        return Math.Max(MinPercent, Math.Min(Limit(width, height), target));
    }

    internal static int Step(int current, int delta, int limit)
    {
        int next = (delta > 0 ? current / 25 + 1 : (current - 1) / 25) * 25;
        return Math.Max(MinPercent, Math.Min(next, limit));
    }

    internal static int LegacySize(int pixels, int minimum, int percent)
    {
        if (pixels <= 0) return 0;
        return (int)Math.Min(32768L, Math.Max(minimum, (pixels * 100L + percent / 2) / percent));
    }
}
