using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace EnhancedCombatAI;

internal enum CoverKind
{
    /// <summary>Crouch to hide, stand up to shoot over it.</summary>
    Low,
    /// <summary>Too high to shoot over: hide behind it, lean or step out sideways to shoot.</summary>
    Full,
}

internal enum CoverMode
{
    Hold, Advance, Retreat, Flank, Reload, Lkp,
    /// <summary>The next hiding place on the way to the target, for one who has to get right up to it (a blade).</summary>
    Approach,
}

internal sealed class CoverPoint
{
    public Vector3 Pos, PeekPos, Threat;
    public CoverKind Kind;
    /// <summary>The target can be shot at from here (standing up behind low cover, or from the peek position).</summary>
    public bool CanShoot;
    /// <summary>Full cover, but not high enough to stand behind: its head would show, so it crouches there.</summary>
    public bool HeadShows;
    public float Score, PathLength;
    public TacSoldier Owner;
    /// <summary>Not cover: a point in the open to bound to (short-range guns closing in where there's no cover).</summary>
    public bool Transit;
    /// <summary>
    /// Full cover peeked round by leaning: at PeekPos the feet and body stay behind the corner and the upper body
    /// leans out this way (unit, flat). Zero = it steps all the way out to shoot.
    /// </summary>
    public Vector3 LeanSide;
    /// <summary>How far it leans there (degrees, LeanGeom.Degrees).</summary>
    public float LeanDeg;
    /// <summary>Lean peek: how far it stands out from the cover spot, and whether its chest shows there.</summary>
    public float LeanStep;
    public bool BodyShows;
    /// <summary>How it leans there: LeanGeom.Right (the gun side, standing), Left or LeftCrouched.</summary>
    public int LeanWay;
    /// <summary>Approach: how far it is from there to the target, along the ground.</summary>
    public float Left;
    /// <summary>How far its peek spot has been moved out because the gun hit the corner (metres).</summary>
    public float Nudged;

    /// <summary>"(left 40 deg crouched, 0.62 m out, chest hidden)" for the log.</summary>
    public string LeanText
    {
        get
        {
            return $"({(LeanWay == LeanGeom.Right ? "right" : "left")} {LeanDeg:0} deg{(LeanGeom.Crouched(LeanWay) ? " crouched" : "")}, " +
                   $"{LeanStep:0.00} m out, " +
                   $"chest {(BodyShows ? "shows" : "hidden")})";
        }
    }

    public override string ToString() => Transit
        ? $"open ground at {Pos.x:0.0},{Pos.y:0.0},{Pos.z:0.0}"
        : $"{Kind}{(HeadShows ? " (head-high, crouching)" : "")}{(CanShoot ? "" : ", hidden")}{(LeanSide != Vector3.zero ? $", lean peek {LeanText}" : "")} at {Pos.x:0.0},{Pos.y:0.0},{Pos.z:0.0} (score {Score:0.0})";
}

/// <summary>
/// How tall the enemies are: heights above the floor for one of size 1, to be multiplied by TacSoldier.Size (most are
/// 1.14, Wardens 1.7). From the game's own model and poses. Checked in game: most enemies' heads are 1.84 m up standing
/// and 1.00 m up crouched.
/// </summary>
internal static class BodyHeights
{
    /// <summary>The size of most enemies.</summary>
    public const float Usual = 1.14f;
    /// <summary>The head bone, crouched and standing.</summary>
    public const float Crouch = 0.88f, Stand = 1.615f;
    /// <summary>What has to be hidden of a crouched one: its shoulders.</summary>
    public const float Hide = 0.745f;
    /// <summary>What has to be hidden of a standing one: its head, up to the top.</summary>
    public const float Top = 1.85f;
    /// <summary>
    /// The highest wall a standing one is sent behind to shoot over it. That's with the gun as low as the game has it; aiming, it's
    /// about 0.25 m higher (Posture).
    /// </summary>
    public const float Shoot = 1.35f;
}

/// <summary>
/// Where the head and the gun's muzzle end up when an enemy leans out at a corner, per way of leaning: how far out
/// sideways from its feet toward the open side, and how high above the floor, for one of size 1 (as in BodyHeights).
/// Measured on leaning enemies; the first measurement replaces the guesses below. The gun tilts out along with the body
/// (TacSoldier.LeanGun). It leans right standing: the gun is on that side anyway, and the head is what has to get round
/// the corner. It leans left crouched and further, so that the gun comes round while its feet stay behind the corner;
/// leaning left standing it has to stand further out for that.
/// </summary>
internal static class LeanGeom
{
    /// <summary>
    /// The ways it leans: to its right standing, to its left standing (only when it never crouches: CrouchInCover off, or
    /// a woman), to its left crouched.
    /// </summary>
    public const int Right = 0, Left = 1, LeftCrouched = 2;
    private static readonly string[] Names = { "right", "left", "left crouched" };
    public static readonly float[] HeadOut = { 0.22f, 0.26f, 0.53f }, HeadUp = { 1.58f, 1.56f, 0.73f };
    public static readonly float[] GunOut = { 0.27f, 0.25f, 0.49f }, GunUp = { 1.62f, 1.59f, 0.79f };
    private static readonly int[] _n = new int[3];

    /// <summary>How it leans toward one side: sgn +1 = its right (the gun side), -1 = its left.</summary>
    public static int Way(float sgn, bool canCrouch) => sgn > 0f ? Right : canCrouch && Plugin.CrouchInCover.Value ? LeftCrouched : Left;

    public static bool Crouched(int way) => way == LeftCrouched;

    public static string Name(int way) => Names[way];

    /// <summary>The lean angle: LeanAngle standing, LeanAngleCrouched crouched.</summary>
    public static float Degrees(int way) => Crouched(way) ? Plugin.LeanAngleCrouched.Value : Plugin.LeanAngle.Value;

    public static void Observe(int way, float size, float headOut, float headUp, float gunOut, float gunUp)
    {
        headOut /= size;
        headUp /= size;
        gunOut /= size;
        gunUp /= size;
        // Not on stairs or a ledge, and all the way up or down.
        bool low = Crouched(way);
        if (headUp < (low ? 0.5f : 1.3f) || headUp > (low ? 1f : 1.9f) || gunUp < (low ? 0.4f : 1.1f) || gunUp > (low ? 1.2f : 1.9f)) return;
        if (Mathf.Abs(headOut) > 0.9f || Mathf.Abs(gunOut) > 1.1f) return;
        float k = _n[way] == 0 ? 1f : _n[way] < 6 ? 0.3f : 0.1f;
        HeadOut[way] = Mathf.Lerp(HeadOut[way], headOut, k);
        HeadUp[way] = Mathf.Lerp(HeadUp[way], headUp, k);
        GunOut[way] = Mathf.Lerp(GunOut[way], gunOut, k);
        GunUp[way] = Mathf.Lerp(GunUp[way], gunUp, k);
        _n[way]++;
        if (_n[way] == 6)
            Plugin.L.LogInfo($"Leaning {Names[way]} (measured, for most enemies): " +
                             $"head {HeadOut[way] * BodyHeights.Usual:0.00} m out at {HeadUp[way] * BodyHeights.Usual:0.00} m, " +
                             $"gun muzzle {GunOut[way] * BodyHeights.Usual:0.00} m out at {GunUp[way] * BodyHeights.Usual:0.00} m.");
    }

    /// <summary>Head and gun muzzle of an enemy this big with its feet at feet, leaning toward outDir that way.</summary>
    public static void Points(Vector3 feet, Vector3 outDir, int way, float size, out Vector3 head, out Vector3 gun)
    {
        // 5 cm in from where they were measured, so it sees past the corner and a shot doesn't graze it.
        head = feet + outDir * (HeadOut[way] * size - 0.05f) + Vector3.up * (HeadUp[way] * size);
        gun = feet + outDir * (GunOut[way] * size - 0.05f) + Vector3.up * (GunUp[way] * size);
    }
}

internal sealed class CoverQuery
{
    public TacSoldier S;
    public CoverMode Mode;
    public bool Emergency;
    public Vector3 Me, Threat, ThreatEye, ThreatChest, SquadCenter;
    public Band Band;
    public float Radius, Started;
    public int Phase, Index;
    public readonly List<CoverPoint> Cands = new();
    public bool Cancelled;
    /// <summary>Only spots it can shoot from count (repositioning while things are calm: no point hiding somewhere new).</summary>
    public bool NeedLineOfFire;
    /// <summary>No further from the target than this. The CIA agent only moves up to places that are nearer.</summary>
    public float Within = float.MaxValue;
    /// <summary>Approach: how far it is to the target from here, along the ground.</summary>
    public float Way;
    /// <summary>For one with a blade, who won't shoot from there: on his way to the target, or to reload his shotgun.</summary>
    public bool Hides => Mode == CoverMode.Approach || Loads;
    public bool Loads => Mode == CoverMode.Reload && S.Blade;
    // Diagnostics for the decision log.
    public int Generated, Open, Thin, Low, Full, Peekable, Leans, PathTried, PathFailed;
}

/// <summary>
/// Finds cover against a threat around a soldier:
/// <list type="number">
/// <item>Sample points in rings (around the soldier, or around where it wants to be: closer, farther, or out on the
/// target's flank), snap them to the navmesh, and also snap each to the nearest navmesh edge (walls, crates, cars),
/// stepping out by about an agent radius.</item>
/// <item>Test each against the threat with rays: crouched shoulders hidden behind something close in front means cover;
/// a standing one's gun in the clear means low cover (shoot over it); otherwise full cover, and a peek position to either
/// side that sees the target is looked for. If it doesn't hide a standing one's head, it crouches there.</item>
/// <item>Score them: right distance for the weapon, a place to shoot from, short way there that doesn't cross the
/// target's front, not crowding squadmates, flank angle when flanking, higher ground. Check the best few have a
/// complete path that isn't much longer than the straight line.</item>
/// </list>
/// Searches share the per-frame ray budget and run over several frames; emergencies go first.
/// </summary>
internal static class CoverSearch
{
    private static readonly List<CoverQuery> Queue = new();
    private static readonly HashSet<long> Seen = new();
    private static NavMeshPath _path;
    private static int _wayAt = -1;
    private static Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<Vector3> _corners;

    /// <summary>How far along the wall it may step out to peek (corners are rarely right beside the spot).</summary>
    private static readonly float[] PeekSteps = { 0.8f, 1.3f, 1.8f };
    private static readonly float[] LeanSteps = { 0.45f, 0.8f, 1.3f, 1.8f };

    public static int Pending => Queue.Count;

    /// <summary>Looks for cover from where it is, or from where it will be in a moment.</summary>
    public static CoverQuery Start(TacSoldier s, CoverMode mode, bool emergency, Vector3? from = null)
    {
        var q = Ask(s, mode, emergency, from ?? s.Feet);
        if (emergency) Queue.Insert(0, q);
        else Queue.Add(q);
        return q;
    }

    /// <summary>Is this very spot cover? Null = no.</summary>
    public static CoverPoint At(TacSoldier s, Vector3 spot)
    {
        var c = new CoverPoint { Pos = spot, Threat = s.Squad.ThreatFeet, Score = float.MinValue };
        Evaluate(Ask(s, CoverMode.Hold, true, spot), c);
        return c.Score > float.MinValue / 2f ? c : null;
    }

    private static CoverQuery Ask(TacSoldier s, CoverMode mode, bool emergency, Vector3 from)
    {
        var sq = s.Squad;
        return new CoverQuery
        {
            S = s,
            Mode = mode,
            Emergency = emergency,
            Me = from,
            Threat = sq.ThreatFeet,
            ThreatEye = sq.ThreatEye,
            ThreatChest = sq.ThreatCenter,
            SquadCenter = sq.Centroid,
            Band = s.CurrentBand,
            Radius = mode == CoverMode.Reload && s.Blade ? TacSoldier.LoadRun : mode == CoverMode.Reload ? Mathf.Min(10f, Plugin.CoverRadius.Value) : Plugin.CoverRadius.Value,
            Started = Time.time,
            // A flank is only worth it with a line of fire; calm repositioning likewise. Urgent moves take any cover.
            NeedLineOfFire = mode == CoverMode.Flank || (!emergency && mode is CoverMode.Hold or CoverMode.Advance),
            // (He'd run to and fro between two places that are both too far away.)
            Within = mode == CoverMode.Advance && s.Agile ? Util.FlatDist(from, sq.ThreatFeet) - 3f : float.MaxValue,
        };
    }

    public static void Run()
    {
        int guard = 0;
        while (Queue.Count > 0 && guard++ < 8)
        {
            var q = Queue[0];
            if (q.Cancelled || !q.S.Usable)
            {
                Queue.RemoveAt(0);
                continue;
            }
            try
            {
                if (!Step(q)) return; // out of budget this frame
            }
            catch (Exception e)
            {
                Util.Warn("cover", e);
                q.Phase = 9;
            }
            if (q.Phase >= 3)
            {
                Queue.RemoveAt(0);
                if (!q.Cancelled) Deliver(q);
            }
        }
    }

    /// <summary>Advances a search. False = the frame's ray budget ran out.</summary>
    private static bool Step(CoverQuery q)
    {
        if (q.Phase == 0)
        {
            if (q.Hides)
            {
                if (_wayAt == Time.frameCount) return false; // many looks at the ground: one of these a frame
                _wayAt = Time.frameCount;
            }
            Generate(q);
            q.Phase = 1;
            q.Index = 0;
        }
        if (q.Phase == 1)
        {
            while (q.Index < q.Cands.Count)
            {
                if (Rays.Budget < 8) return false; // a spot costs up to 8 rays (2 + 6 peeks)
                Evaluate(q, q.Cands[q.Index]);
                q.Index++;
            }
            q.Phase = 2;
        }
        if (q.Phase == 2)
        {
            Pick(q);
            q.Phase = 3;
        }
        return true;
    }

    private static void Deliver(CoverQuery q)
    {
        CoverPoint best = null;
        if (q.Cands.Count > 0 && q.Cands[0].Owner == null && q.Cands[0].Score > float.MinValue / 2f) best = q.Cands[0];
        q.S.OnCover(q, best);
    }

    // ------------------------------------------------------------------ 1. candidates

    private static void Generate(CoverQuery q)
    {
        var s = q.S;
        int mask = s.Agent.areaMask;
        Seen.Clear();
        q.Cands.Clear();
        var me = q.Me;
        var toThreat = Util.FlatDir(me, q.Threat);
        float dist = Util.FlatDist(me, q.Threat);
        float ideal = q.Band.Ideal;

        switch (q.Mode)
        {
            case CoverMode.Hold:
                Rings(q, me, true, mask, new[] { 1.5f, 3.5f, 6f, 9f, 13f, 17f }, 8);
                break;
            case CoverMode.Reload when q.Loads:
                Around(q, mask);
                break;
            case CoverMode.Reload:
                Rings(q, me, true, mask, new[] { 1.5f, 3.5f, 6f, 9f }, 8);
                break;
            case CoverMode.Advance:
            {
                float step = Mathf.Clamp(dist - ideal, 4f, 12f);
                Rings(q, me + toThreat * step, false, mask, new[] { 0f, 3f, 6f }, 7);
                Rings(q, me, true, mask, new[] { 3f, 6f }, 6);
                break;
            }
            case CoverMode.Retreat:
            {
                float step = Mathf.Clamp(ideal - dist + 3f, 4f, 12f);
                Rings(q, me - toThreat * step, false, mask, new[] { 0f, 3f, 6f }, 7);
                Rings(q, me, true, mask, new[] { 3f, 6f }, 6);
                break;
            }
            case CoverMode.Flank:
            {
                var fromThreat = Util.FlatDir(q.Threat, q.SquadCenter);
                float r = Mathf.Max(6f, Mathf.Min(ideal, dist));
                foreach (float ang in new[] { 75f, -75f })
                {
                    var dir = Quaternion.Euler(0f, ang, 0f) * fromThreat;
                    Rings(q, q.Threat + dir * r, false, mask, new[] { 0f, 3f, 6f }, 6);
                }
                break;
            }
            case CoverMode.Lkp:
            {
                var back = Util.FlatDir(q.Threat, me);
                Rings(q, q.Threat + back * 4f, false, mask, new[] { 0f, 2.5f, 5f }, 7);
                break;
            }
            case CoverMode.Approach:
                OnTheWay(q, mask);
                break;
        }
        q.Generated = q.Cands.Count;
    }

    /// <summary>
    /// Every wall, crate and car near the next stretch of the way to the target (round corners, up the stairs), on the side
    /// turned away from it. There's little real cover in most places, so random spots would miss it.
    /// </summary>
    private static void OnTheWay(CoverQuery q, int mask)
    {
        const float Grid = 2f, Half = 10f, Every = 2.5f;
        q.Way = WayTo(q.Me, q.Threat, mask, out int n);
        if (q.Way < 0f) return;
        // Points on the way, up to 17 m on.
        int marks = 0;
        float gone = 0f, on = Every;
        for (int k = 1; k < n; k++)
        {
            Vector3 a = _corners[k - 1], b = _corners[k];
            float len = Vector3.Distance(a, b);
            for (; on <= gone + len && marks < Marks.Length && on < q.Way - 1f; on += Every) Marks[marks++] = Vector3.Lerp(a, b, (on - gone) / len);
            gone += len;
        }
        if (marks == 0) return;
        var mid = Marks[Mathf.Min(2, marks - 1)];
        float dx = Util.Rand(0f, Grid), dz = Util.Rand(0f, Grid);
        for (float x = dx - Half; x < Half; x += Grid)
        {
            for (float z = dz - Half; z < Half; z += Grid)
            {
                var p = mid + new Vector3(x, 0f, z);
                float left = float.MaxValue, near = float.MaxValue;
                for (int i = 0; i < marks; i++)
                {
                    float d = Util.FlatDist(p, Marks[i]);
                    left = Mathf.Min(left, q.Way - (i + 1) * Every + d);
                    if (d >= near) continue;
                    near = d;
                    p.y = Marks[i].y;
                }
                if (left > q.Way - 1f) continue; // no nearer than he is
                int first = q.Cands.Count;
                BehindEdge(q, p, mask);
                if (q.Cands.Count > first) q.Cands[first].Left = left;
            }
        }
    }

    /// <summary>The same all round him, as far as he'd go to reload.</summary>
    private static void Around(CoverQuery q, int mask)
    {
        const float Grid = 2.5f;
        float dx = Util.Rand(0f, Grid), dz = Util.Rand(0f, Grid);
        for (float x = dx - q.Radius; x < q.Radius; x += Grid)
            for (float z = dz - q.Radius; z < q.Radius; z += Grid)
                if (x * x + z * z < q.Radius * q.Radius) BehindEdge(q, q.Me + new Vector3(x, 0f, z), mask);
    }

    /// <summary>The foot of the wall or crate next to that place, if that side of it is turned away from the target.</summary>
    private static void BehindEdge(CoverQuery q, Vector3 p, int mask)
    {
        if (!NavMesh.SamplePosition(p, out NavMeshHit hit, 1.5f, mask) || !NavMesh.FindClosestEdge(hit.position, out NavMeshHit edge, mask)) return;
        if (edge.distance > 2.2f || Vector3.Dot(Util.Flat(edge.normal), Util.FlatDir(edge.position, q.Threat)) > -0.1f) return;
        if (NavMesh.SamplePosition(edge.position + edge.normal * 0.45f, out hit, 0.7f, mask)) Add(q, hit.position);
    }

    private static readonly Vector3[] Marks = new Vector3[7];

    /// <summary>The way along the ground (its corners are in _corners) and how long it is; below 0 = there's none all the way.</summary>
    private static float WayTo(Vector3 from, Vector3 to, int mask, out int corners)
    {
        corners = 0;
        _path ??= new NavMeshPath();
        _corners ??= new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<Vector3>(64);
        _path.ClearCorners();
        if (!NavMesh.CalculatePath(from, to, mask, _path) || _path.status != NavMeshPathStatus.PathComplete) return -1f;
        corners = _path.GetCornersNonAlloc(_corners);
        float len = 0f;
        for (int k = 1; k < corners; k++) len += Vector3.Distance(_corners[k - 1], _corners[k]);
        return len;
    }

    /// <summary>
    /// Samples rings round a centre. Around the soldier, spots are limited to the search radius; around a point it
    /// wants to get to (closer, farther, the flank, the last known position) they're limited to that point's area.
    /// </summary>
    private static void Rings(CoverQuery q, Vector3 center, bool aroundMe, int mask, float[] radii, int dirs)
    {
        float jitter = Util.Rand(0f, 360f);
        foreach (float r in radii)
        {
            int n = r < 0.1f ? 1 : dirs;
            for (int k = 0; k < n; k++)
            {
                if (q.Cands.Count >= 72) return;
                float a = (jitter + k * 360f / n) * Mathf.Deg2Rad;
                var p = center + new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
                if (aroundMe ? Util.FlatDist(p, q.Me) > q.Radius : Util.FlatDist(p, center) > 7.5f) continue;
                if (!NavMesh.SamplePosition(p, out NavMeshHit hit, 1.8f, mask)) continue;
                Add(q, hit.position);
                if (NavMesh.FindClosestEdge(hit.position, out NavMeshHit edge, mask) && edge.distance < 3f)
                {
                    var c = edge.position + edge.normal * 0.45f;
                    if (NavMesh.SamplePosition(c, out NavMeshHit h2, 0.7f, mask)) Add(q, h2.position);
                }
            }
        }
    }

    private static void Add(CoverQuery q, Vector3 p)
    {
        long key = ((long)Mathf.FloorToInt(p.x / 0.8f) & 0x1FFFFF) | (((long)Mathf.FloorToInt(p.z / 0.8f) & 0x1FFFFF) << 21) |
                   (((long)Mathf.FloorToInt(p.y / 1.5f) & 0x3FFFFF) << 42);
        if (!Seen.Add(key)) return;
        float far = Util.FlatDist(p, q.Threat);
        if (far < 2.5f || far > q.Within) return;
        q.Cands.Add(new CoverPoint { Pos = p, Threat = q.Threat, Score = float.MinValue });
    }

    // ------------------------------------------------------------------ 2. ray tests

    private static void Evaluate(CoverQuery q, CoverPoint c)
    {
        float size = q.S.Size;
        // Something close in front of a crouched enemy's shoulders, between it and the threat's eyes? (One that can't crouch
        // has to be hidden standing.)
        var eyeC = c.Pos + Vector3.up * ((q.S.CanCrouch ? BodyHeights.Hide : BodyHeights.Top) * size);
        Rays.Spend(1);
        if (!Rays.Blocked(eyeC, q.ThreatEye, out float d1) || d1 > 2.4f)
        {
            q.Open++;
            return; // not cover
        }
        // Wide enough to hide a body? A pipe or a thin post blocks the middle, not the shoulders either side of it.
        var across = Vector3.Cross(Vector3.up, Util.FlatDir(c.Pos, q.Threat)) * (ShoulderHalf * size);
        if (!Covers(eyeC + across, q.ThreatEye) || !Covers(eyeC - across, q.ThreatEye))
        {
            q.Thin++;
            return;
        }

        if (q.Hides)
        {
            // Only to hide behind for a moment: standing if it's high enough, else crouched.
            c.Kind = Covers(c.Pos + Vector3.up * (BodyHeights.Top * size), q.ThreatEye) ? CoverKind.Full : CoverKind.Low;
            c.PeekPos = c.Pos;
            if (c.Kind == CoverKind.Low) q.Low++;
            else q.Full++;
            c.Score = 0f;
            return;
        }

        var gunS = c.Pos + Vector3.up * (BodyHeights.Shoot * size);
        Rays.Spend(1);
        bool standBlocked = Rays.Blocked(gunS, q.ThreatChest, out float d2);
        // Full cover has to be wide at that height too (a post in front of a low wall isn't).
        if (standBlocked && d2 <= 2.4f && (!Covers(gunS + across, q.ThreatChest) || !Covers(gunS - across, q.ThreatChest)))
        {
            c.Kind = CoverKind.Low;
            c.CanShoot = false;
            c.PeekPos = c.Pos;
            q.Low++;
            q.Thin++;
        }
        else if (!standBlocked)
        {
            c.Kind = CoverKind.Low;
            c.CanShoot = SeesStanding(q, c.Pos);
            c.PeekPos = c.Pos;
            q.Low++;
            if (c.CanShoot) q.Peekable++;
        }
        else if (d2 > 2.4f)
        {
            // Hidden crouching, and the wall in front is low, but something farther away blocks the view: still cover.
            c.Kind = CoverKind.Low;
            c.CanShoot = false;
            c.PeekPos = c.Pos;
            q.Low++;
        }
        else
        {
            q.Full++;
            c.Kind = CoverKind.Full;
            c.CanShoot = false;
            c.HeadShows = !Covers(c.Pos + Vector3.up * (BodyHeights.Top * size), q.ThreatEye);
            // Full cover: look along the wall to both sides for the edge to lean or step round.
            var side = Vector3.Cross(Vector3.up, Util.FlatDir(c.Pos, q.Threat));
            int mask = q.S.Agent.areaMask;
            if (Plugin.Lean.Value) FindLean(q, c, side, mask);
            if (!c.CanShoot)
            {
                // No corner to lean round within reach: step all the way out, nearest first.
                float first = Util.Rand(0f, 1f) < 0.5f ? 1f : -1f;
                bool[] sideBlocked = new bool[2];
                foreach (float step in PeekSteps)
                {
                    for (int i = 0; i < 2 && !c.CanShoot; i++)
                    {
                        if (sideBlocked[i]) continue;
                        float sgn = i == 0 ? first : -first;
                        if (!StepTo(c.Pos, side * sgn, step, mask, out var p))
                        {
                            sideBlocked[i] = true;
                            continue;
                        }
                        Rays.Spend(1);
                        if (!Rays.Blocked(p + Vector3.up * (BodyHeights.Shoot * size), q.ThreatChest, out _) && SeesStanding(q, p))
                        {
                            c.CanShoot = true;
                            c.PeekPos = p;
                            q.Peekable++;
                        }
                    }
                    if (c.CanShoot) break;
                }
            }
            if (!c.CanShoot) c.PeekPos = c.Pos;
        }
        c.Score = 0f; // valid: scored in Pick
    }

    /// <summary>Half a body's width (of one of size 1): the shoulder rays that tell a wall from a pipe.</summary>
    private const float ShoulderHalf = 0.19f;

    /// <summary>Its eyes are higher up than its gun: standing at p, is there nothing in front of them (a low ceiling, the top of a window)?</summary>
    private static bool SeesStanding(CoverQuery q, Vector3 p)
    {
        Rays.Spend(1);
        return !Rays.Blocked(p + Vector3.up * (BodyHeights.Stand * q.S.Size), q.ThreatChest, out _);
    }

    /// <summary>Something close in front of this shoulder point (within 2.6 m), between it and the threat?</summary>
    private static bool Covers(Vector3 from, Vector3 threat)
    {
        Rays.Spend(1);
        return Rays.Blocked(from, threat, out float d) && d <= 2.6f;
    }

    /// <summary>The floor point step metres from the cover spot along dir, if it can step straight there.</summary>
    private static bool StepTo(Vector3 from, Vector3 dir, float step, int mask, out Vector3 p)
    {
        p = from;
        if (!NavMesh.SamplePosition(from + dir * step, out NavMeshHit h, 0.45f, mask) || NavMesh.Raycast(from, h.position, out _, mask))
            return false;
        p = h.position;
        return true;
    }

    /// <summary>Leaning toward outDir that way from feet position p: do its head and its gun muzzle both clear the corner?</summary>
    private static bool LeanClear(CoverQuery q, Vector3 p, Vector3 outDir, int way)
    {
        LeanGeom.Points(p, outDir, way, q.S.Size, out var head, out var gun);
        Rays.Spend(2);
        return !Rays.Blocked(head, q.ThreatChest, out _) && !Rays.Blocked(gun, q.ThreatChest, out _);
    }

    /// <summary>
    /// Leaning round the corner, on each side: the first of the coarse steps along the wall where its head and its gun
    /// clear the corner, narrowed down toward the cover spot (the less it steps out, the less of it shows; often it needs
    /// no step at all), and whether its chest still shows there. To its right it leans standing, to its left crouched
    /// (LeanGeom.Way). The better side wins: chest hidden first, then the gun side (its right), then the shorter step.
    /// Crouched it only leans left when it has to, however little shows: a spot on its right comes first unless that's a
    /// metre further along.
    /// </summary>
    private static void FindLean(CoverQuery q, CoverPoint c, Vector3 right, int mask)
    {
        bool found = false, bestShows = false;
        Vector3 bestPos = default, bestDir = default;
        float bestStep = 0f, bestDeg = 0f, bestRank = float.MaxValue;
        int bestWay = LeanGeom.Right;
        for (int i = 0; i < 2; i++)
        {
            float sgn = i == 0 ? 1f : -1f;
            var outDir = right * sgn;
            int way = LeanGeom.Way(sgn, q.S.CanCrouch);
            float deg = LeanGeom.Degrees(way);
            bool low = LeanGeom.Crouched(way);
            float prev = 0f;
            foreach (float step in LeanSteps)
            {
                if (!StepTo(c.Pos, outDir, step, mask, out var p)) break; // can't get further along the wall this way
                if (!LeanClear(q, p, outDir, way))
                {
                    prev = step;
                    continue;
                }
                float lo = prev, hi = step;
                for (int k = 0; k < 4; k++)
                {
                    float mid = (lo + hi) * 0.5f;
                    if (StepTo(c.Pos, outDir, mid, mask, out var pm) && LeanClear(q, pm, outDir, way))
                    {
                        hi = mid;
                        p = pm;
                    }
                    else lo = mid;
                }
                Rays.Spend(1);
                bool shows = !Rays.Blocked(p + Vector3.up * ((LeanGeom.HeadUp[way] - 0.31f) * q.S.Size), q.ThreatEye, out _);
                float rank = (shows || low ? 10f : 0f) + (sgn > 0f ? 0f : 1f) + hi;
                if (rank < bestRank)
                {
                    found = true;
                    bestRank = rank;
                    bestPos = p;
                    bestDir = outDir;
                    bestStep = hi;
                    bestDeg = deg;
                    bestShows = shows;
                    bestWay = way;
                }
                break;
            }
        }
        if (!found) return;
        c.CanShoot = true;
        c.PeekPos = bestPos;
        c.LeanSide = bestDir;
        c.LeanDeg = bestDeg;
        c.LeanStep = bestStep;
        c.BodyShows = bestShows;
        c.LeanWay = bestWay;
        q.Peekable++;
        q.Leans++;
    }

    // ------------------------------------------------------------------ 3. scoring

    private static void Pick(CoverQuery q)
    {
        var s = q.S;
        if (q.Mode == CoverMode.Approach)
        {
            PickNext(q, s.Agent.areaMask);
            return;
        }
        var valid = new List<CoverPoint>();
        foreach (var c in q.Cands)
        {
            if (c.Score == float.MinValue) continue;
            if (q.NeedLineOfFire && !c.CanShoot) continue;
            if (q.Loads && (c.Kind == CoverKind.Low || Util.FlatDist(c.Pos, q.Threat) < 6f)) continue; // (he does it standing, and not beside you)
            c.Score = Score(q, c);
            valid.Add(c);
        }
        valid.Sort((a, b) => b.Score.CompareTo(a.Score));
        bool far = q.Mode is CoverMode.Flank or CoverMode.Lkp or CoverMode.Advance;

        int mask = s.Agent.areaMask;
        CoverPoint chosen = null;
        float best = float.MinValue;
        for (int i = 0; i < valid.Count && i < 5; i++)
        {
            var c = valid[i];
            float straight = Util.FlatDist(q.Me, c.Pos);
            if (straight < 0.7f && !q.Loads)
            {
                c.PathLength = straight;
                chosen = c;
                break;
            }
            q.PathTried++;
            float len = WayTo(q.Me, c.Pos, mask, out _);
            if (len < 0f || len > straight * 1.9f + 4f || len > (far ? 60f : q.Radius * 2f))
            {
                q.PathFailed++;
                continue;
            }
            c.PathLength = len;
            if (q.Loads)
            {
                // If you run after him: is he done by the time you're there? (The best of the five.)
                float hers = WayTo(q.Threat, c.Pos, mask, out _);
                float left = (hers < 0f ? Util.FlatDist(c.Pos, q.Threat) : hers) / LoadHers - len / LoadHis - LoadTakes;
                float score = c.Score + LoadWorth * Mathf.Clamp(left, -3f, 1f);
                if (score <= best) continue;
                best = score;
                chosen = c;
                continue;
            }
            chosen = c;
            break;
        }

        Found(q, chosen);
    }

    private const float LoadHers = 10.5f, LoadHis = 8f; // m/s: your sprint, and Iskander's
    private const float LoadTakes = 2.1f;             // seconds from getting there until the shells are in
    private const float LoadWorth = 1.5f;             // ... and what one of them is worth to him

    /// <summary>
    /// The next hiding place on the way to the target: a good bit nearer to it, not far to go, and as little as possible of the way
    /// there in its sight.
    /// </summary>
    private static void PickNext(CoverQuery q, int mask)
    {
        var valid = new List<CoverPoint>();
        foreach (var c in q.Cands)
        {
            if (c.Score == float.MinValue) continue;
            c.Score = Next(q.Way - c.Left, Util.FlatDist(q.Me, c.Pos)) + (c.Kind == CoverKind.Full ? 0.4f : 0f) - Crowded(q, c);
            valid.Add(c);
        }
        valid.Sort((a, b) => b.Score.CompareTo(a.Score));
        CoverPoint chosen = null;
        float best = float.MinValue;
        for (int i = 0; i < valid.Count && i < 7; i++)
        {
            var c = valid[i];
            q.PathTried++;
            float left = WayTo(c.Pos, q.Threat, mask, out int n), len = left < 0f ? -1f : WayTo(q.Me, c.Pos, mask, out n);
            float nearer = q.Way - left;
            if (len < 0f || nearer < 1.5f || len > nearer * 2f + 7f)
            {
                q.PathFailed++;
                continue;
            }
            float score = Next(nearer, len) - 0.35f * InSight(q, n) + (c.Kind == CoverKind.Full ? 0.4f : 0f) - Crowded(q, c);
            if (score <= best) continue;
            best = score;
            c.Left = left;
            c.PathLength = len;
            chosen = c;
        }
        Found(q, chosen);
    }

    /// <summary>What a place is worth that brings it so much nearer to the target, for so long a way.</summary>
    private static float Next(float nearer, float way) => 0.35f * Mathf.Min(nearer, 9f) - 0.15f * way;

    /// <summary>How many metres of the way in _corners the target sees.</summary>
    private static float InSight(CoverQuery q, int corners)
    {
        const float Step = 1.8f;
        float seen = 0f, gone = 0f, on = Step * 0.5f;
        int rays = 0;
        for (int k = 1; k < corners; k++)
        {
            Vector3 a = _corners[k - 1], b = _corners[k];
            float len = Vector3.Distance(a, b);
            for (; on <= gone + len && rays < 7; on += Step, rays++)
            {
                Rays.Spend(1);
                if (!Rays.Blocked(Vector3.Lerp(a, b, (on - gone) / len) + Vector3.up * (1.2f * q.S.Size), q.ThreatEye, out _)) seen += Step;
            }
            gone += len;
        }
        return seen;
    }

    private static void Found(CoverQuery q, CoverPoint chosen)
    {
        var s = q.S;
        q.Cands.Clear();
        if (chosen != null) q.Cands.Add(chosen);
        Plugin.Decision($"[{s.Label}] cover search ({q.Mode}{(q.Emergency ? ", urgent" : "")}): {q.Generated} spots tried, " +
                        $"{q.Open} open, {q.Thin} too thin (posts, pipes), {q.Low} low cover, {q.Full} full cover, {q.Peekable} with a line of fire ({q.Leans} by leaning round a corner); " +
                        $"paths {q.PathTried - q.PathFailed}/{q.PathTried} ok -> " +
                        (chosen != null ? $"took {chosen}, path {chosen.PathLength:0.0} m" : "none usable") +
                        $" ({(Time.time - q.Started) * 1000f:0} ms)");
    }

    /// <summary>Others are there already, or on their way there.</summary>
    private static float Crowded(CoverQuery q, CoverPoint c)
    {
        float less = 0f;
        foreach (var o in Director.List)
        {
            if (o == q.S || !o.Usable) continue;
            var op = o.Cover != null ? o.Cover.Pos : o.Feet;
            if (Util.FlatDist(op, c.Pos) < 2.2f && Mathf.Abs(op.y - c.Pos.y) < 2f) less += 2.5f;
        }
        return less;
    }

    private static float Score(CoverQuery q, CoverPoint c)
    {
        float dT = Util.FlatDist(c.Pos, q.Threat);
        float travel = Util.FlatDist(c.Pos, q.Me);
        var b = q.Band;
        float sc = 0f;

        if (q.Mode != CoverMode.Reload)
        {
            float dev = Mathf.Abs(dT - b.Ideal) / Mathf.Max(4f, b.Ideal);
            sc += 2.2f * (1f - Mathf.Min(dev, 2f));
            if (dT < b.Min * 0.75f) sc -= 3f;
            if (dT > b.Max * 1.3f) sc -= 1.5f;
        }
        sc += c.CanShoot ? 4f : (q.Mode == CoverMode.Reload || q.Mode == CoverMode.Retreat ? 0.8f : -2.5f);
        sc += c.Kind == CoverKind.Full ? 0.6f : 0.4f;
        // Leaning round a corner shows the least of it, best with the chest still behind the cover.
        if (c.LeanSide != Vector3.zero) sc += c.BodyShows ? 0.1f : 0.6f;
        sc -= travel * (q.Mode == CoverMode.Reload ? 0.3f : q.Mode == CoverMode.Flank ? 0.04f : 0.09f);

        float dMe = Util.FlatDist(q.Me, q.Threat);
        if (q.Loads) sc -= 0.4f * Mathf.Max(0f, dMe - dT); // (he backs off for it)
        if (dMe > 3f && dT > 3f && Util.FlatSegmentDistance(q.Threat, q.Me, c.Pos) < 0.5f * Mathf.Min(dMe, dT)) sc -= 2.5f;

        sc -= Crowded(q, c);

        if (q.Mode == CoverMode.Flank)
        {
            float ang = Vector3.Angle(Util.Flat(c.Pos - q.Threat), Util.Flat(q.SquadCenter - q.Threat));
            sc += 3f * Mathf.Clamp01((ang - 25f) / 70f);
        }
        if (q.Mode == CoverMode.Lkp) sc += 2f * (1f - Mathf.Clamp01(dT / 12f));

        sc += 0.15f * Mathf.Clamp(c.Pos.y - q.Threat.y, -2f, 3f);
        return sc;
    }
}
