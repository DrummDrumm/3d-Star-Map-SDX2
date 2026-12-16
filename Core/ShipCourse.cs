using System;
using System.Collections.Generic;

namespace SDX2_SystemMap;

/// <summary>
/// Where the ship has been and where it is heading, for the map to draw: the trail of places it was, and the
/// straight line its present velocity takes it along (nothing is planned: it is where it ends up if nothing changes).
/// Game-free so it can be tested.
/// </summary>
public sealed class ShipTrail
{
    /// <summary>The most points kept; past it the older half is thinned, so the recent part stays fine.</summary>
    public const int Max = 3000;
    /// <summary>A step this long between two readings is not flown (a sector change, a respawn, another ship): the trail starts again.</summary>
    public const double JumpM = 2_000_000;
    public const double MinStepM = 200, MinStepS = 0.5;

    public readonly List<V3> Points = new List<V3>();
    private double lastTime = double.NegativeInfinity;
    private string ship;

    public void Clear() { Points.Clear(); lastTime = double.NegativeInfinity; ship = null; }

    /// <summary>Adds where the ship is now, once it has moved on; another ship, or a jump, starts the trail again.</summary>
    public void Record(string shipKey, V3 pos, double now)
    {
        if (shipKey != ship) { Clear(); ship = shipKey; }
        if (Points.Count > 0)
        {
            double d = V3.Distance(Points[Points.Count - 1], pos);
            if (d > JumpM) { Points.Clear(); }
            else if (now - lastTime < MinStepS || d < MinStepM) return;
        }
        lastTime = now;
        Points.Add(pos);
        if (Points.Count > Max)
            for (int i = Points.Count / 2; i >= 1; i -= 2) Points.RemoveAt(i); // thin the older half (keep the start)
    }
}

/// <summary>
/// How the ship's velocity is changing, measured from the velocity itself (nothing is read from the drive): the map
/// uses it to see a retro burn and say where the ship comes to rest if the burn goes on as it is. Game-free.
/// </summary>
public sealed class ShipBurn
{
    /// <summary>The velocity is compared with the one this long ago (s); a gap longer than <see cref="GapS"/> starts again.</summary>
    public const double WindowS = 0.5, GapS = 3;
    /// <summary>Slowing less than this (m/s²) along the course is not a burn: drift, dampers idling, noise.</summary>
    public const double MinDecel = 0.5;

    private V3 refVel, lastVel;
    private double refTime = double.NegativeInfinity, lastTime = double.NegativeInfinity;
    private string ship;
    private bool has;

    /// <summary>The measured acceleration (m/s²), smoothed; zero until two readings half a second apart are in.</summary>
    public V3 Accel { get; private set; }

    public void Clear() { has = false; Accel = default(V3); refTime = lastTime = double.NegativeInfinity; ship = null; }

    public void Record(string shipKey, V3 vel, double now)
    {
        if (shipKey != ship || now < lastTime || now - lastTime > GapS) { Clear(); ship = shipKey; }
        lastTime = now; lastVel = vel;
        if (double.IsNegativeInfinity(refTime)) { refTime = now; refVel = vel; return; }
        double dt = now - refTime;
        if (dt < WindowS) return;
        var a = (vel - refVel) / dt;
        // half old, half new: steady within a second or two, without the jitter of single readings
        Accel = has ? (Accel + a) * 0.5 : a;
        has = true;
        refTime = now; refVel = vel;
    }

    /// <summary>
    /// A retro burn: the ship is slowing along its course by <see cref="MinDecel"/> or more, and most of the push is
    /// against the course (not a turn). Gives the slowing (m/s²), the time to rest (s) and the distance to it (m).
    /// </summary>
    public bool Retro(out double decel, out double stopS, out double stopM) => Retro(lastVel, Accel, out decel, out stopS, out stopM);

    public static bool Retro(V3 vel, V3 accel, out double decel, out double stopS, out double stopM)
    {
        decel = stopS = stopM = 0;
        double speed = vel.Length, a = accel.Length;
        if (speed < 1 || a < MinDecel) return false;
        double against = -accel.Dot(vel) / speed;
        if (against < MinDecel || against < 0.7 * a) return false;
        decel = against; stopS = speed / against; stopM = speed * speed / (2 * against);
        return true;
    }

    /// <summary>How far along the course (m) after <paramref name="t"/> seconds of slowing; no further than the stop.</summary>
    public static double Along(double speed, double decel, double t)
    {
        double stop = speed / decel;
        if (t >= stop) return speed * speed / (2 * decel);
        return speed * t - 0.5 * decel * t * t;
    }

    /// <summary>When (s) the slowing ship has gone <paramref name="m"/> metres; the stop time when it never gets that far.</summary>
    public static double TimeTo(double speed, double decel, double m)
    {
        double q = speed * speed - 2 * decel * m;
        return q <= 0 ? speed / decel : (speed - Math.Sqrt(q)) / decel;
    }
}

public static class ShipCourse
{
    /// <summary>The times (s) marked along the line ahead.</summary>
    public static readonly double[] Marks = { 60, 300, 900, 1800, 3600, 2 * 3600, 6 * 3600, 12 * 3600, 86400, 2 * 86400, 7 * 86400 };

    /// <summary>
    /// How far ahead (s) the line is drawn: an hour, or longer so it still shows at the view's scale (half the view's
    /// distance), a week at most.
    /// </summary>
    public static double Horizon(double speed, double viewDistance)
    {
        if (speed < 1) return 0;
        return Math.Min(7 * 86400, Math.Max(3600, viewDistance * 0.5 / speed));
    }

    /// <summary>
    /// The first world the ship meets flying straight on at this velocity within the horizon, and when (s); null when
    /// the way is clear. The Sun, the fields and marker "worlds" are left out.
    /// </summary>
    public static SystemData.World Hit(V3 pos, V3 vel, double horizonS, out double time)
    {
        time = 0;
        double speed = vel.Length;
        if (speed < 1) return null;
        var dir = vel / speed;
        SystemData.World best = null; double bestT = horizonS;
        foreach (var w in SystemData.Worlds)
        {
            if (w.IsStar || w.IsField || w.IsObstacle) continue;
            var to = w.Pos - pos;
            double along = to.Dot(dir);
            double off2 = to.Dot(to) - along * along, r2 = w.Radius * w.Radius;
            if (off2 > r2) continue;
            double near = along - Math.Sqrt(r2 - off2); // where the line goes into the sphere
            if (near < 0) { if (along + Math.Sqrt(r2 - off2) < 0) continue; near = 0; } // inside it now
            double t = near / speed;
            if (t <= bestT) { bestT = t; best = w; }
        }
        if (best != null) time = bestT;
        return best;
    }
}
