using UnityEngine;

namespace EnhancedCombatAI;

/// <summary>
/// How the CIA agent's side step, dive roll and landing look. The game has no animations for them: the whole model is turned
/// and moved, and his legs, back and head are posed on top of the game's animation (AgentBody does both).
/// <para>
/// Only maths in here: his skeleton's measures are the constants below and nothing is asked from the game, so
/// Tools\AgentMoves draws the very same poses on his model. All of it is in the model's own frame (x to his right, y up,
/// z ahead, from its origin on the floor between his feet) and for an enemy of size 1.
/// </para>
/// </summary>
internal static class AgentPose
{
    /// <summary>What the game's animation makes of him, for the pose to start from and to end in.</summary>
    public struct Body
    {
        /// <summary>His hips in this frame.</summary>
        public Vector3 Hips;
        public Quaternion HipsTurn;
        /// <summary>His legs (each bone's turn seen from the bone it hangs on) when the move began.</summary>
        public Quaternion ThighL, ShinL, ThighR, ShinR;
        /// <summary>Where the gun sits, seen from its mount (EnemyWeaponChestPivot) and along it.</summary>
        public Vector3 Gun;
    }

    public struct Pose
    {
        /// <summary>The whole model: how far it's moved from its own place and how it's turned.</summary>
        public Vector3 Shift;
        public Quaternion Turn;
        /// <summary>His bones, each seen from the bone it hangs on.</summary>
        public Quaternion ThighL, ShinL, FootL, ThighR, ShinR, FootR;
        /// <summary>How much of the back, the head and the gun below counts (0 = as the game has them).</summary>
        public float Back;
        public Quaternion Spine, Chest, UpperChest, Head;
        /// <summary>The gun's mount, held against his chest.</summary>
        public Vector3 Mount;
        public Quaternion MountTurn;
    }

    // ------------------------------------------------------------------ his skeleton (the game's men, avatar 4086)

    /// <summary>The hips' bone is scaled by this, and everything that hangs on it.</summary>
    private const float Scale = 1.15894f;
    private const float Thigh = 0.50437f * Scale, Shin = 0.40594f * Scale;
    private static readonly Vector3 ToThighL = new Vector3(-0.08924f, 0.12863f, -0.00736f) * Scale;
    private static readonly Vector3 ToThighR = new Vector3(0.08924f, 0.12862f, -0.00736f) * Scale;
    private static readonly Vector3 ToSpine = new Vector3(0f, 0.14154f, -0.04515f) * Scale;
    private static readonly Vector3 ToChest = new Vector3(0f, 0.08363f, 0f) * Scale;
    /// <summary>The gun's mount on the hips.</summary>
    public static readonly Vector3 ToMount = new Vector3(0f, 0.25f, -0.13f) * Scale;

    /// <summary>His hips as he stands and aims, and how high the floor is then: the model's origin is a little below his soles.</summary>
    public static readonly Vector3 StandHips = new(0.00764f, 1.03446f, 0.03763f);
    public static readonly Quaternion StandHipsTurn = new(-0.03954f, -0.00415f, 0.02216f, 0.99896f);
    private const float Floor = 0.0552f;

    public static readonly Quaternion StandThighL = new(0.99892f, -0.00972f, -0.04238f, -0.01654f);
    public static readonly Quaternion StandShinL = new(0.08658f, 0.21039f, 0.01154f, 0.97371f);
    public static readonly Quaternion StandThighR = new(0.99753f, 0.00245f, -0.06748f, 0.0195f);
    public static readonly Quaternion StandShinR = new(0.10525f, -0.07305f, -0.00077f, 0.99176f);
    private static readonly Quaternion StandFootL = new(-0.67054f, -0.03417f, 0.05422f, 0.7391f);
    private static readonly Quaternion StandFootR = new(-0.63458f, 0.0123f, -0.01953f, 0.77252f);
    /// <summary>Heel, ball and tip of a foot, seen from its bone.</summary>
    private static readonly Vector3[] Sole = { new(0f, -0.06f, 0.086f), new(0f, 0.15f, 0.04f), new(0f, 0.24f, 0.006f) };
    /// <summary>His feet flat on the floor.</summary>
    private static readonly Quaternion FlatL = new(0.77602f, -0.16609f, 0.09074f, 0.60165f);
    private static readonly Quaternion FlatR = new(0.79338f, 0.11481f, -0.08601f, 0.59158f);
    /// <summary>His neck (no bone of its own in the animation) and his head.</summary>
    private static readonly Quaternion Neck = new(0.14166f, 0f, 0f, 0.98992f);
    private static readonly Quaternion StandHead = new(-0.26669f, 0.02793f, -0.01441f, 0.96327f);

    // ------------------------------------------------------------------ the dive roll

    // How far over he is (degrees, head first) through the roll: push-off, leap, hands to the floor, over the shoulders, up.
    private static readonly float[] RollU = { 0f, 0.1f, 0.34f, 0.46f, 0.74f, 0.88f, 1f };
    private static readonly float[] RollA = { 0f, 40f, 90f, 135f, 320f, 352f, 360f };

    /// <summary>
    /// How high his hips are through the roll, every 1/25 of it: the leap's arc, then as low as he can be without his arms, head,
    /// back or seat in the floor (measured on his model with Tools\AgentMoves). His feet are looked after separately.
    /// </summary>
    public static readonly float[] RollHips =
    {
        0.97f, 0.97f, 0.97f, 1.02f, 1.06f, 1.07f, 1.05f, 1.02f, 0.98f, 0.94f, 0.91f, 0.9f, 0.92f,
        0.87f, 0.66f, 0.4f, 0.23f, 0.15f, 0.05f, 0.06f, 0.1f, 0.15f, 0.2f, 0.2f, 0.2f, 0.2f,
    };

    private enum Legs { Lunge, Dive, Tuck, Crouch }

    /// <summary>
    /// The dive roll, <paramref name="u"/> (0 to 1) through it, going <paramref name="yaw"/> degrees to his right of where he
    /// faces (behind him: about 180 either way): a lunge to push off, a leap head first with his body straight, then over his
    /// shoulders tucked up with his chin in and the gun held to his chest, and up through a crouch. He turns to face the way he
    /// rolls, however far that is (backwards he twists round in the leap), and back again while he gets up.
    /// </summary>
    public static void Roll(float u, float yaw, in Body b, out Pose p)
    {
        p = default;
        var up = Vector3.up;
        var dir = Quaternion.AngleAxis(yaw, up) * Vector3.forward;
        float far = Mathf.Clamp01((Mathf.Abs(yaw) - 60f) / 120f);
        float facing = Smooth(u / Mathf.Lerp(0.12f, 0.34f, far)) * (1f - Smooth((u - Mathf.Lerp(0.82f, 0.68f, far)) / Mathf.Lerp(0.18f, 0.32f, far)));
        var turned = Quaternion.AngleAxis(yaw * facing, up);
        p.Turn = Quaternion.AngleAxis(Curve(u, RollU, RollA), Vector3.Cross(up, dir)) * turned;

        // Legs.
        Schedule(u, out var from, out var to, out float mix, out float e);
        var back = Quaternion.Inverse(p.Turn);
        var down = back * Vector3.down;
        var ahead = back * dir;
        float settle = Smooth(u / 0.5f);
        float flat = u < 0.5f ? 0f : Smooth((u - 0.78f) / 0.1f);
        Leg(b, true, settle, Mix(from, to, mix, true, true, down, ahead), Mix(from, to, mix, true, false, down, ahead), e, flat, p.Turn, out p.ThighR, out p.ShinR, out p.FootR);
        Leg(b, false, settle, Mix(from, to, mix, false, true, down, ahead), Mix(from, to, mix, false, false, down, ahead), e, flat, p.Turn, out p.ThighL, out p.ShinL, out p.FootL);

        // His hips stay over the spot where the animation has them, at the roll's own height and never so low that a foot is
        // in the floor.
        float mine = Smooth(u / 0.08f) * (1f - Smooth((u - 0.92f) / 0.08f));
        var hips = turned * new Vector3(b.Hips.x, 0f, b.Hips.z);
        var now = p.Turn * b.Hips;
        hips.y = Mathf.Lerp(b.Hips.y, Mathf.Max(Every(u, RollHips), Floor + now.y - Soles(b, p)), mine);
        p.Shift = hips - now;

        // His back rounded and his chin on his chest while he's on the floor, the gun held close.
        p.Back = Smooth(u / 0.12f) * (1f - Smooth((u - 0.8f) / 0.2f));
        float curl = 36f * Smooth((u - 0.36f) / 0.12f) * (1f - Smooth((u - 0.72f) / 0.2f));
        float nod = 1f * Smooth((u - 0.3f) / 0.1f) * (1f - Smooth((u - 0.74f) / 0.14f));
        Upper(b, curl, 14f * nod, 40f * nod, ref p);
    }

    /// <summary>Which leg pose it's in, on the way to which, and how much of that counts over the game's animation.</summary>
    private static void Schedule(float u, out Legs from, out Legs to, out float mix, out float e)
    {
        mix = 0f;
        e = 1f;
        if (u < 0.1f)
        {
            from = to = Legs.Lunge;
            e = Smooth(u / 0.07f);
        }
        else if (u < 0.2f)
        {
            from = Legs.Lunge;
            to = Legs.Dive;
            mix = Smooth((u - 0.1f) / 0.1f);
        }
        else if (u < 0.5f)
        {
            from = Legs.Dive;
            to = Legs.Tuck;
            mix = Smooth((u - 0.36f) / 0.14f);
        }
        else if (u < 0.86f)
        {
            from = Legs.Tuck;
            to = Legs.Crouch;
            mix = Smooth((u - 0.7f) / 0.16f);
        }
        else
        {
            from = to = Legs.Crouch;
            e = 1f - Smooth((u - 0.86f) / 0.14f);
        }
    }

    private static Vector3 Mix(Legs from, Legs to, float mix, bool right, bool thigh, Vector3 down, Vector3 ahead) =>
        Vector3.Lerp(Way(from, right, thigh, down, ahead), Way(to, right, thigh, down, ahead), mix).normalized;

    /// <summary>
    /// Where a thigh or a shin points in a leg pose, in the model's frame. The lunge is the floor's: <paramref name="down"/>
    /// and <paramref name="ahead"/> (the way he rolls) are the world's.
    /// </summary>
    private static Vector3 Way(Legs pose, bool right, bool thigh, Vector3 down, Vector3 ahead)
    {
        float side = right ? 1f : -1f;
        var v = pose switch
        {
            // The right knee ahead with the foot under it, the left leg stretched out behind.
            Legs.Lunge => right ? down + (thigh ? 0.55f : -0.1f) * ahead : down - (thigh ? 0.45f : 0.65f) * ahead,
            // Straight back along his body, the knees a little bent.
            Legs.Dive => thigh ? new Vector3(0.04f * side, -1f, -0.12f) : new Vector3(0.04f * side, -1f, -0.3f),
            // The knees to his chest, the heels to his seat.
            Legs.Tuck => thigh ? new Vector3(0.1f * side, 0.5f, 0.85f) : new Vector3(0.05f * side, -0.9f, -0.35f),
            // The feet under him, the knees well bent.
            _ => thigh ? new Vector3(0.12f * side, -0.35f, 0.9f) : new Vector3(0f, -0.85f, -0.5f),
        };
        return v.normalized;
    }

    // ------------------------------------------------------------------ the side step

    /// <summary>
    /// The side step going <paramref name="dir"/>: he leans into it from the feet up, the leading leg out, the other pushing
    /// off. His upper body and the gun stay the game's: he keeps aiming.
    /// </summary>
    public static void Step(float u, Vector3 dir, in Body b, out Pose p)
    {
        p = default;
        float w = u < 0.3f ? Smooth(u / 0.3f) : u < 0.6f ? 1f : 1f - Smooth((u - 0.6f) / 0.4f);
        p.Turn = Quaternion.AngleAxis(14f * w, Vector3.Cross(Vector3.up, dir));
        var down = Vector3.down;
        bool rightLeads = dir.x >= 0f;
        float settle = Smooth(u / 0.5f);
        for (int i = 0; i < 2; i++)
        {
            bool right = i == 0, leads = right == rightLeads;
            var thigh = (down + (leads ? 0.6f : -0.35f) * dir).normalized;
            var shin = (down + (leads ? 0.45f : -0.45f) * dir).normalized;
            if (right) Leg(b, true, settle, thigh, shin, w, 0.7f * w, p.Turn, out p.ThighR, out p.ShinR, out p.FootR);
            else Leg(b, false, settle, thigh, shin, w, 0.7f * w, p.Turn, out p.ThighL, out p.ShinL, out p.FootL);
        }
        p.Shift = new Vector3(0f, (Floor - Soles(b, p)) * w, 0f);
    }

    // ------------------------------------------------------------------ landing from a jump

    /// <summary>
    /// He comes down on his feet and gives in the knees, leaning ahead a little (also before he jumps up):
    /// <paramref name="w"/> 0 = standing, 1 = a deep crouch; <paramref name="settle"/> as in <see cref="Leg"/>.
    /// </summary>
    public static void Land(float w, float settle, in Body b, out Pose p)
    {
        p = default;
        p.Turn = Quaternion.AngleAxis(16f * w, Vector3.right);
        for (int i = 0; i < 2; i++)
        {
            bool right = i == 0;
            var thigh = Way(Legs.Crouch, right, true, default, default);
            var shin = Way(Legs.Crouch, right, false, default, default);
            if (right) Leg(b, true, settle, thigh, shin, w, settle, p.Turn, out p.ThighR, out p.ShinR, out p.FootR);
            else Leg(b, false, settle, thigh, shin, w, settle, p.Turn, out p.ThighL, out p.ShinL, out p.FootL);
        }
        p.Shift = new Vector3(0f, (Floor - Soles(b, p)) * Mathf.Min(1f, w * 4f), 0f);
    }

    // ------------------------------------------------------------------ parts

    /// <summary>
    /// One leg toward <paramref name="thighWay"/> and <paramref name="shinWay"/> as far as <paramref name="e"/> says, starting
    /// from where the game had it (<paramref name="settle"/> 0) or from the standing pose (1). The foot follows the shin, or
    /// stays flat on the floor.
    /// </summary>
    private static void Leg(in Body b, bool right, float settle, Vector3 thighWay, Vector3 shinWay, float e, float flat, Quaternion turn,
        out Quaternion thigh, out Quaternion shin, out Quaternion foot)
    {
        var t = b.HipsTurn * Quaternion.Slerp(right ? b.ThighR : b.ThighL, right ? StandThighR : StandThighL, settle);
        t = Toward(t, thighWay, e);
        var s = t * Quaternion.Slerp(right ? b.ShinR : b.ShinL, right ? StandShinR : StandShinL, settle);
        s = Toward(s, shinWay, e);
        thigh = Quaternion.Inverse(b.HipsTurn) * t;
        shin = Quaternion.Inverse(t) * s;
        foot = right ? StandFootR : StandFootL;
        if (flat > 0f) foot = Quaternion.Slerp(foot, Quaternion.Inverse(s) * (Quaternion.Inverse(turn) * (right ? FlatR : FlatL)), flat);
    }

    /// <summary>The bone turned so that it points (along its own y) toward <paramref name="way"/>, <paramref name="e"/> of the way there.</summary>
    private static Quaternion Toward(Quaternion bone, Vector3 way, float e)
    {
        var now = bone * Vector3.up;
        float angle = Vector3.Angle(now, way);
        if (angle < 0.01f || e <= 0f) return bone;
        var axis = Vector3.Cross(now, way);
        if (axis.sqrMagnitude < 1e-6f) axis = bone * Vector3.right; // it points the other way: over the knee's axis
        return Quaternion.AngleAxis(angle * e, axis.normalized) * bone;
    }

    /// <summary>Back, head and gun: bent forward by <paramref name="curl"/> degrees in the spine and chest, then on up to the head.</summary>
    private static void Upper(in Body b, float curl, float upperNod, float headNod, ref Pose p)
    {
        var x = Vector3.right;
        var spine = Quaternion.AngleAxis(curl * 0.5f, x) * b.HipsTurn;
        var chest = Quaternion.AngleAxis(curl * 0.5f, x) * spine;
        var upper = Quaternion.AngleAxis(upperNod, x) * chest;
        var neck = upper * Neck;
        p.Spine = Quaternion.Inverse(b.HipsTurn) * spine;
        p.Chest = Quaternion.Inverse(spine) * chest;
        p.UpperChest = Quaternion.Inverse(chest) * upper;
        p.Head = Quaternion.Inverse(neck) * (Quaternion.AngleAxis(headNod, x) * neck * StandHead);

        // The gun goes with his chest from where he holds it standing: a little closer, its muzzle down and across.
        var chestAt = b.Hips + b.HipsTurn * ToSpine + spine * ToChest;
        var chestStood = b.Hips + b.HipsTurn * (ToSpine + ToChest);
        var with = chest * Quaternion.Inverse(b.HipsTurn);
        var tilt = Quaternion.AngleAxis(35f, x) * Quaternion.AngleAxis(-38f, Vector3.up);
        var gun = b.Hips + b.HipsTurn * ToMount + b.Gun + new Vector3(-0.04f, -0.02f, -0.17f);
        p.MountTurn = with * tilt;
        p.Mount = chestAt + with * (gun - chestStood) - p.MountTurn * b.Gun;
    }

    /// <summary>How high the lowest point of his feet is with this pose (the model turned, not moved yet).</summary>
    private static float Soles(in Body b, in Pose p) =>
        Mathf.Min(Foot(b, ToThighL, p.ThighL, p.ShinL, p.FootL, p.Turn), Foot(b, ToThighR, p.ThighR, p.ShinR, p.FootR, p.Turn));

    private static float Foot(in Body b, Vector3 toThigh, Quaternion thigh, Quaternion shin, Quaternion foot, Quaternion turn)
    {
        var t = b.HipsTurn * thigh;
        var s = t * shin;
        var f = turn * (s * foot);
        float ankle = (turn * (b.Hips + b.HipsTurn * toThigh + t * (Vector3.up * Thigh) + s * (Vector3.up * Shin))).y;
        float low = 0f;
        for (int i = 0; i < Sole.Length; i++) low = Mathf.Min(low, (f * Sole[i]).y);
        return ankle + low;
    }

    // ------------------------------------------------------------------ curves

    public static float Smooth(float x)
    {
        x = Mathf.Clamp01(x);
        return x * x * (3f - 2f * x);
    }

    /// <summary>How far along its way a side step or a roll is: fast at first, then slowing down.</summary>
    public static float Along(float u) => 1f - Mathf.Pow(1f - Mathf.Clamp01(u), 1.6f);

    private static float Curve(float u, float[] at, float[] value)
    {
        for (int i = 1; i < at.Length; i++)
            if (u <= at[i]) return Mathf.Lerp(value[i - 1], value[i], (u - at[i - 1]) / (at[i] - at[i - 1]));
        return value[value.Length - 1];
    }

    private static float Every(float u, float[] value)
    {
        float x = Mathf.Clamp01(u) * (value.Length - 1);
        int i = Mathf.Min((int)x, value.Length - 2);
        return Mathf.Lerp(value[i], value[i + 1], x - i);
    }
}
