using System;

namespace SDX2_SystemMap;

/// <summary>
/// Picks up a route another plugin wants drawn (<see cref="ShownRoute"/>). The map only reads it, about four times a
/// second, and stops drawing one that isn't refreshed: nothing stale stays up when the other plugin unloads.
/// </summary>
internal static class RouteHook
{
    public static ShownRoute Current { get; private set; }
    private static double next;

    public static void Reset() { Current = null; next = 0; }

    /// <summary>Reads it on the next update, not up to a quarter second later (after a pick was handed to the planner).</summary>
    public static void ReadNow() { next = 0; }

    public static void Update(double now)
    {
        if (now < next) return;
        next = now + 0.25;
        try { Current = ShownRoute.Read(AppDomain.CurrentDomain.GetData(ShownRoute.Key), DateTime.UtcNow.Ticks); }
        catch (Exception e) { Current = null; Plugin.LogThrottled("shown route: " + e.Message); }
    }
}
