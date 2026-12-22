using System.Collections.Generic;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.AI;

namespace EnhancedCombatAI;

/// <summary>
/// Where the target will show up again: the furthest point along the walking path from a soldier's shooting spot to
/// where the target was last seen that the soldier can still see from there. That's the corner, doorway or edge of
/// cover the target comes round, whichever way it hides. While the target is out of sight the soldier looks and aims
/// there (not at a wall in front of the last known position), fires its covering fire there when that's near the last
/// known position, and when the target shows up right there it's already on target.
/// </summary>
internal sealed class CornerWatch
{
    private static Il2CppStructArray<Vector3> _corners;
    private NavMeshPath _path;
    private float _next, _soonest;
    private Vector3 _lastFrom, _lastLkp;

    public bool Valid;
    /// <summary>The point on the floor (the path), and since when it's been about the same.</summary>
    public Vector3 Point;
    public float HeldSince;
    /// <summary>How far it is from the last known position, and whether that's close enough to fire at.</summary>
    public float FromLkp;
    public bool FireOk;

    /// <summary>Height above the floor that counts as seeing someone there (chest of a standing person).</summary>
    private const float SeeHeight = 1.3f;
    /// <summary>Aim this high above the point (a standing person's chest).</summary>
    public const float AimHeight = 1.1f;

    public Vector3 AimPoint => Point + Vector3.up * AimHeight;

    public void Update(TacSoldier s, float now)
    {
        var sq = s.Squad;
        if (sq == null || !sq.HasLkp || !Util.Alive(s.Agent)) return;
        var lkp = sq.Lkp;
        // From where it shoots: its peek spot (low cover: standing behind it), else where it stands.
        var c = s.Cover;
        Vector3 feet = c != null && !c.Transit && c.CanShoot ? (c.Kind == CoverKind.Low ? c.Pos : c.PeekPos) : s.Feet;
        if (now < _soonest) return;
        if (now < _next && (feet - _lastFrom).sqrMagnitude < 0.25f && (lkp - _lastLkp).sqrMagnitude < 0.25f) return;
        if (Rays.Budget < 24) return; // next frame
        _next = now + 0.6f * Util.Rand(0.8f, 1.2f);
        _soonest = now + 0.25f; // on the move: at most four times a second
        _lastFrom = feet;
        _lastLkp = lkp;
        var eye = feet + Vector3.up * (BodyHeights.Shoot * s.Size);
        if (c != null && c.LeanSide != Vector3.zero)
        {
            if (LeanGeom.Crouched(c.LeanWay)) LeanGeom.Points(feet, c.LeanSide, c.LeanWay, s.Size, out eye, out _); // its head is much lower then
            else eye += c.LeanSide * 0.25f;
        }

        int tests = 0;
        bool ok = Find(s, feet, eye, lkp, ref tests, out var pt);
        Stats.Computed++;
        Stats.RayCount += tests;
        if (!ok || Vector3.Distance(eye, pt) < 3f)
        {
            // No path, or the corner is right beside it (the edge of its own cover): the last known position will do.
            if (Valid) Stats.Fallbacks++;
            Valid = false;
            return;
        }
        if (!Valid || Vector3.Distance(pt, Point) > 1.5f) HeldSince = now;
        Valid = true;
        Point = pt;
        FromLkp = Util.FlatDist(pt, lkp);
        FireOk = FromLkp < 3f || (FromLkp < 12f && Vector3.Angle(pt - eye, lkp - eye) < 45f);
        // Distance stats only for those holding a shooting spot (far-off enemies on their way in would swamp them).
        if (c != null && c.CanShoot) Stats.FromLkp.Add(FromLkp);
        Stats.Found++;
    }

    private bool Find(TacSoldier s, Vector3 feet, Vector3 eye, Vector3 lkp, ref int tests, out Vector3 pt)
    {
        pt = lkp;
        int mask = s.Agent.areaMask;
        if (!NavMesh.SamplePosition(lkp, out NavMeshHit b, 2.5f, mask)) return false;
        int t = 0;
        bool Sees(Vector3 p)
        {
            t++;
            Rays.Spend(1);
            return !Rays.Blocked(eye, p + Vector3.up * SeeHeight, out _);
        }

        bool onPath = PathCorner(feet, b.position, mask, Sees, out var pathPt);
        if (onPath && Util.FlatDist(pathPt, lkp) <= 4f)
        {
            tests = t;
            pt = pathPt;
            return true;
        }
        // The way round is long (stairs, another door) or there's none: where would the target show itself right
        // beside its hiding place - leaning or stepping out to either side, or a step toward the soldier (a ledge)?
        if (PeekSpot(feet, b.position, mask, Sees, out var spot))
        {
            tests = t;
            pt = spot;
            Stats.PeekSpots++;
            return true;
        }
        tests = t;
        pt = pathPt;
        return onPath;
    }

    private static readonly Vector3[] Offsets = new Vector3[6];

    /// <summary>The nearest spot beside <paramref name="lkp"/> (walkable straight from it) that the soldier can see.</summary>
    private static bool PeekSpot(Vector3 feet, Vector3 lkp, int mask, System.Func<Vector3, bool> sees, out Vector3 spot)
    {
        spot = lkp;
        var toMe = Util.FlatDir(lkp, feet);
        var side = Vector3.Cross(Vector3.up, toMe);
        Offsets[0] = side * 0.8f;
        Offsets[1] = -side * 0.8f;
        Offsets[2] = toMe * 1.2f;
        Offsets[3] = side * 1.6f;
        Offsets[4] = -side * 1.6f;
        Offsets[5] = toMe * 2.2f;
        foreach (var o in Offsets)
        {
            var p = lkp + o;
            // Only as far as it can walk from there: at a wall's end that's the corner it would lean round.
            if (NavMesh.Raycast(lkp, p, out NavMeshHit edge, mask))
            {
                if (Vector3.Distance(lkp, edge.position) < 0.5f) continue;
                p = edge.position;
            }
            if (sees(p))
            {
                spot = p;
                return true;
            }
        }
        return false;
    }

    /// <summary>The furthest point along the walking path from <paramref name="feet"/> to the target's spot that it can see.</summary>
    private bool PathCorner(Vector3 feet, Vector3 lkp, int mask, System.Func<Vector3, bool> Sees, out Vector3 pt)
    {
        pt = lkp;
        if (!NavMesh.SamplePosition(feet, out NavMeshHit a, 1.5f, mask)) return false;
        _path ??= new NavMeshPath();
        _corners ??= new Il2CppStructArray<Vector3>(64);
        _path.ClearCorners();
        if (!NavMesh.CalculatePath(a.position, lkp, mask, _path) || _path.status == NavMeshPathStatus.PathInvalid) return false;
        int n = _path.GetCornersNonAlloc(_corners);
        if (n < 2) return false;
        float len = 0f;
        for (int i = 1; i < n; i++) len += Vector3.Distance(_corners[i - 1], _corners[i]);
        if (len > 90f) return false;

        // The last corner it can see, counting back from the target's end (where the target will come from).
        int k = -1, lowest = Mathf.Max(1, n - 12);
        for (int i = n - 1; i >= lowest; i--)
            if (Sees(_corners[i]))
            {
                k = i;
                break;
            }
        if (k == n - 1)
        {
            pt = _corners[n - 1]; // it can see the spot itself
            return true;
        }
        int seg = k;
        if (k < 0)
        {
            // A long, winding path: the first corner it can't see, counting from its own end.
            seg = lowest - 1;
            for (int i = 1; i < lowest; i++)
                if (!Sees(_corners[i]))
                {
                    seg = i - 1;
                    break;
                }
        }
        // Then how far along the next stretch it can still see.
        Vector3 p0 = _corners[seg], p1 = _corners[seg + 1];
        float lo = 0f, hi = 1f;
        for (int it = 0; it < 5; it++)
        {
            float m = (lo + hi) * 0.5f;
            if (Sees(Vector3.Lerp(p0, p1, m))) lo = m;
            else hi = m;
        }
        pt = Vector3.Lerp(p0, p1, lo);
        return true;
    }

    /// <summary>Was it holding this corner, facing it, when the target came round right there?</summary>
    public bool CaughtAt(TacSoldier s, Vector3 targetFeet, float now)
    {
        if (!Valid || now - HeldSince < 0.5f || Util.FlatDist(targetFeet, Point) > 2.5f) return false;
        var to = Util.Flat(Point - s.Tr.position);
        var fwd = Util.Flat(s.Tr.forward);
        return to.sqrMagnitude > 0.01f && fwd.sqrMagnitude > 0.01f && Vector3.Angle(fwd, to) < 30f;
    }
}

/// <summary>Numbers for the log: corners found and used, and how pinned down the player's fire got them.</summary>
internal static class Stats
{
    public static int Computed, Found, Fallbacks, RayCount, PreAimed, CornerShots, PeekSpots;
    public static readonly List<float> FromLkp = new();
    public static int PinShots, PeeksSkipped;
    public static readonly int[] TierHits = new int[5];
    public static int CloseFights, TurnedToFire, LookAwayPeeks, EarlyDucks, OpenStands, GunnerPushes;
    public static int Searches, PlacesCleared, FoundInSearch, CornersSliced;
    public static float LookAwaySeconds;
    private static float _next = 60f;

    public static void Tick(float now)
    {
        if (now < _next) return;
        _next = now + 60f;
        if (Computed > 0)
        {
            FromLkp.Sort();
            float med = FromLkp.Count > 0 ? FromLkp[FromLkp.Count / 2] : 0f;
            Plugin.L.LogInfo($"Corner aim so far: {Computed} looks for the corner you'd come round ({(Computed > 0 ? (float)RayCount / Computed : 0f):0} rays each), " +
                             $"{Found} found ({PeekSpots} of them a spot right beside your hiding place), for those in cover the middle one " +
                             $"{med:0.0} m from where you were last seen; {Fallbacks} fell back to " +
                             $"that spot; {CornerShots} covering shots went at a corner; {PreAimed} times you came round where " +
                             $"someone was already aiming.");
            if (FromLkp.Count > 400) FromLkp.RemoveRange(0, 200);
        }
        if (PinShots > 0)
            Plugin.L.LogInfo($"Suppression so far: {PinShots} of your shots came close to an enemy; pinned down light {TierHits[1]}, " +
                             $"medium {TierHits[2]}, heavy {TierHits[3]}, extreme {TierHits[4]} times; {PeeksSkipped} peeks skipped while pinned.");
        if (CloseFights + TurnedToFire + LookAwayPeeks + EarlyDucks + OpenStands + GunnerPushes > 0)
            Plugin.L.LogInfo($"Close quarters so far: {CloseFights} times. Turned toward fire they couldn't see: {TurnedToFire} times. " +
                             $"While you looked away: {LookAwayPeeks} peeks kept shooting ({LookAwaySeconds:0} s longer in all), " +
                             $"{OpenStands} times one in the open stopped to shoot; looking at them made {EarlyDucks} duck early. " +
                             $"Riflemen and pistol users pushed under their machine gunner's fire {GunnerPushes} times.");
        if (Searches > 0)
            Plugin.L.LogInfo($"Searches so far: {Searches}; {PlacesCleared} places cleared, {CornersSliced} corners checked " +
                             $"before going round; found you {FoundInSearch} times.");
    }
}
