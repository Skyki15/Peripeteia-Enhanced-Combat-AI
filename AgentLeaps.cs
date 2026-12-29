using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.AI;

namespace EnhancedCombatAI;

/// <summary>A jump of the CIA agent's: the arc his feet take from one spot on the floor to another.</summary>
internal readonly struct Leap
{
    /// <summary>Over something on his way: up and down twice as fast as things fall, a quick, low arc.</summary>
    private const float Quick = 19.62f;

    /// <summary>
    /// In a fight he jumps like the player does: as high as she gets (the game's own numbers: a strength of 60 for 0.3 s), and up
    /// there just as fast. He comes down like anything that falls, slower than she does: time to shoot.
    /// </summary>
    public const float High = 2.7f;
    private const float Launch = 60f, Drop = 9.81f;

    public readonly Vector3 From, To;
    /// <summary>How far above the higher one of the two spots he gets.</summary>
    public readonly float Over;
    /// <summary>How high he jumps, and the seconds he's in the air.</summary>
    public readonly float Rise, Time;
    // When he's at the top; how fast he loses speed on the way up to it and gains it on the way down.
    private readonly float _top, _up, _down;

    public Leap(Vector3 from, Vector3 to, float over, bool fight = false)
    {
        From = from;
        To = to;
        Over = over;
        _up = fight ? Launch : Quick;
        _down = fight ? Drop : Quick;
        Rise = Mathf.Max(from.y, to.y) + over - from.y;
        _top = Mathf.Sqrt(2f * Rise / _up);
        Time = _top + Mathf.Sqrt(2f * (from.y + Rise - to.y) / _down);
    }

    /// <summary>How far he comes down.</summary>
    public float Fall => From.y + Rise - To.y;

    public Vector3 At(float t)
    {
        t = Mathf.Clamp(t, 0f, Time);
        var p = From + (To - From) * (t / Time);
        float off = t - _top;
        p.y = From.y + Rise - 0.5f * (off < 0f ? _up : _down) * off * off;
        return p;
    }

    /// <summary>He pulls his feet up a little on the way.</summary>
    public const float FeetUp = 0.2f;

    /// <summary>Nothing in his way along the arc, with this much room to spare (metres).</summary>
    public bool Clear(float size, float spare = 0f)
    {
        float r = 0.3f + spare;
        int n = Mathf.CeilToInt(Time / 0.05f);
        for (int first = 1; first <= 3; first++) // every third spot first: what's in the way shows sooner
            for (int i = first; i < n; i += 3)
            {
                var p = At(Time * i / n);
                if (Physics.CheckCapsule(p + Vector3.up * (FeetUp - spare + r), p + Vector3.up * (1.75f * size + spare - r), r, Rays.BodyMask, QueryTriggerInteraction.Ignore))
                    return false;
            }
        return true;
    }
}

/// <summary>A way on foot from one place to another.</summary>
internal static class OnFoot
{
    private static NavMeshPath _path;
    private static Il2CppStructArray<Vector3> _corners;
    private static int _count;

    /// <summary>
    /// How long it is, or -1 if there's none. With <paramref name="near"/> it may end where he gets closest, if he can't get all the way
    /// there on foot.
    /// </summary>
    public static float Length(Vector3 from, Vector3 to, int mask, bool near = false)
    {
        _path ??= new NavMeshPath();
        _corners ??= new Il2CppStructArray<Vector3>(64);
        _count = 0;
        if (!NavMesh.CalculatePath(from, to, mask, _path) ||
            _path.status != NavMeshPathStatus.PathComplete && !(near && _path.status == NavMeshPathStatus.PathPartial)) return -1f;
        _count = _path.GetCornersNonAlloc(_corners);
        float len = 0f;
        for (int k = 1; k < _count; k++) len += Vector3.Distance(_corners[k - 1], _corners[k]);
        return len;
    }

    /// <summary>The spot this many metres before the end of the way just measured.</summary>
    public static Vector3 BeforeEnd(float metres)
    {
        for (int k = _count - 1; k > 0; k--)
        {
            Vector3 a = _corners[k], b = _corners[k - 1];
            float d = Vector3.Distance(a, b);
            if (metres <= d) return d > 0f ? Vector3.Lerp(a, b, metres / d) : a;
            metres -= d;
        }
        return _corners[0];
    }

    /// <summary>How far it still is from here, if he goes straight to the last part of it he can walk straight to (-1 = to none).</summary>
    public static float Rest(Vector3 from, int mask)
    {
        float rest = 0f;
        for (int k = _count - 1; k > 0; k--)
        {
            // (Its corners are right at the edge of the floor, so a way there may end just short of one.)
            if (!NavMesh.Raycast(from, _corners[k], out NavMeshHit end, mask) || Util.FlatDist(end.position, _corners[k]) < 0.15f)
                return rest + Vector3.Distance(from, _corners[k]);
            rest += Vector3.Distance(_corners[k], _corners[k - 1]);
        }
        return -1f;
    }

    /// <summary>How close it comes to someone.</summary>
    public static float Passes(Vector3 who)
    {
        float d = float.MaxValue;
        for (int k = 1; k < _count; k++) d = Mathf.Min(d, Util.FlatSegmentDistance(who, _corners[k - 1], _corners[k]));
        return d;
    }
}

/// <summary>
/// Looks for a jump that saves him a detour on his way somewhere: over a low wall, across a gap or down from a ledge. The
/// navmesh ends at all of those. So it goes to where the navmesh ends around him, further off toward where he's going, looks for
/// floor beyond that, and for an arc to it with nothing in the way. One direction a frame.
/// </summary>
internal sealed class LeapSearch
{
    /// <summary>The longest jump, metres along the floor.</summary>
    public const float Longest = 5f;
    /// <summary>How far off the end of the navmesh may be: toward where he's going (he runs up to it), and elsewhere.</summary>
    private const float Ahead = 12f, Around = 3.2f;
    /// <summary>How high he can jump, and how far up or down he goes with it.</summary>
    public const float Highest = 1.6f;
    private const float StepUp = 1f, Drop = 5f;
    /// <summary>The detour it has to save him, and what counts as his way if he can't walk there at all (metres).</summary>
    private const float Worth = 4f, NoWay = 60f;

    private static readonly float[] Fan = { 0f, 30f, -30f, 60f, -60f, 90f, -90f, 135f, -135f, 180f };
    /// <summary>How far before the end of the navmesh he takes off: right at a ledge, further back from a wall.</summary>
    private static readonly float[] Backs = { 0.2f, 0.9f, 1.6f };
    private static readonly float[] Overs = { 0.4f, 0.75f, 1.1f, 1.45f };
    /// <summary>How far beyond the end of the navmesh he may land, the best first.</summary>
    private static readonly float[] Far = { 2.2f, 2.7f, 1.7f, 3.2f, 1.2f, 3.7f, 4.2f };
    /// <summary>Room to spare in the plan: he won't take off exactly where it says.</summary>
    private const float Spare = 0.1f;

    // One direction's findings.
    private static readonly float[] Free = new float[Overs.Length];
    private static readonly Vector3[] Land = new Vector3[Far.Length];
    private static readonly bool[] Found = new bool[Far.Length];

    private Vector3 _me, _ahead;
    private float _walk, _size;
    private int _mask, _i;

    public bool Running { get; private set; }
    /// <summary>Where he wants to get to.</summary>
    public Vector3 Goal { get; private set; }
    /// <summary>The best jump so far, and how many metres on foot it saves.</summary>
    public Leap Best { get; private set; }
    public float Saves { get; private set; }

    /// <summary>From here to there. There's nothing to look for if the way on foot is no detour.</summary>
    public void Start(Vector3 me, Vector3 goal, int mask, float size)
    {
        Running = false;
        Saves = 0f;
        if (!NavMesh.SamplePosition(goal, out NavMeshHit hit, 1.5f, mask)) return;
        Goal = goal;
        _me = me;
        _mask = mask;
        _size = size;
        _walk = OnFoot.Length(me, hit.position, mask);
        if (_walk < 0f) _walk = NoWay;
        if (_walk < Vector3.Distance(me, goal) + Worth) return;
        _ahead = Util.FlatDir(me, goal);
        _i = 0;
        Running = true;
    }

    /// <summary>Goes on looking. True = it's through and there is one.</summary>
    public bool Tick()
    {
        TryWay(Fan[_i]);
        if (++_i < Fan.Length) return false;
        Running = false;
        return Saves >= Worth;
    }

    public void Stop() => Running = false;

    private void TryWay(float turn)
    {
        var dir = Quaternion.AngleAxis(turn, Vector3.up) * _ahead;
        float look = Mathf.Abs(turn) <= 30f ? Ahead : Around;
        if (!NavMesh.Raycast(_me, _me + dir * look, out NavMeshHit end, _mask) || float.IsInfinity(end.position.x)) return; // open floor
        var edge = end.position;
        float to = Util.FlatDist(_me, edge);
        // How far it's free beyond the edge at the height his feet get over in each of the jumps.
        for (int k = 0; k < Overs.Length; k++)
            Free[k] = Physics.Raycast(edge + Vector3.up * (Overs[k] + Leap.FeetUp), dir, out RaycastHit wall, 5f, Rays.BodyMask, QueryTriggerInteraction.Ignore)
                ? wall.distance : 99f;
        // Floor to land on.
        int spots = 0;
        for (int i = 0; i < Far.Length; i++)
        {
            Found[i] = Floor(edge, edge + dir * Far[i], out Land[i]) && NavMesh.Raycast(_me, Land[i], out _, _mask);
            if (Found[i]) spots++;
        }
        if (spots == 0) return;
        // The lowest jump, then the best spot, that he can go on from.
        int deadEnds = 0;
        for (int k = 0; k < Overs.Length; k++)
            for (int i = 0; i < Far.Length; i++)
            {
                if (!Found[i] || (Free[k] < Far[i] && Land[i].y < edge.y + 0.1f)) continue;
                if (!Arc(edge, to, Land[i], Overs[k], out var leap)) continue;
                float left = OnFoot.Length(Land[i], Goal, _mask);
                if (left < 0f)
                {
                    if (++deadEnds >= 2) return;
                    Found[i] = false;
                    continue;
                }
                float saves = _walk - left - Util.FlatDist(_me, leap.From) - Util.FlatDist(leap.From, leap.To);
                if (saves > Saves)
                {
                    Saves = saves;
                    Best = leap;
                }
                return;
            }
    }

    /// <summary>Floor to land on there, no higher or lower than he can go from the edge: a spot on the navmesh.</summary>
    private bool Floor(Vector3 edge, Vector3 p, out Vector3 land)
    {
        land = default;
        p.y = edge.y + StepUp + 0.6f;
        if (!Physics.Raycast(p, Vector3.down, out RaycastHit hit, StepUp + 0.6f + Drop, Rays.BodyMask, QueryTriggerInteraction.Ignore)) return false;
        if (!NavMesh.SamplePosition(hit.point, out NavMeshHit nm, 0.6f, _mask)) return false;
        land = nm.position;
        return Util.FlatDist(land, p) < 0.45f && Mathf.Abs(land.y - hit.point.y) < 0.45f && land.y - edge.y <= StepUp;
    }

    /// <summary>A clear arc of that height to there from his way to the edge, from as close to it as possible.</summary>
    private bool Arc(Vector3 edge, float to, Vector3 land, float over, out Leap leap)
    {
        leap = default;
        foreach (float back in Backs)
        {
            float at = Mathf.Max(0f, to - back);
            leap = new Leap(Vector3.Lerp(_me, edge, to > 0.01f ? at / to : 0f), land, over);
            if (leap.Rise > Highest || Util.FlatDist(leap.From, land) > Longest) return false; // from further back it only gets longer
            if (leap.Clear(_size, Spare)) return true;
            if (at <= 0f) return false;
        }
        return false;
    }
}
