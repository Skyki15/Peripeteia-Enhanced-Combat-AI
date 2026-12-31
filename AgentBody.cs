using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;
using UnityEngine.AI;

namespace EnhancedCombatAI;

internal enum AgentMove { None, Step, Roll, Jump, Land }

/// <summary>
/// Whom he hides from: their eyes now, and where those will be if they keep going, after a side step of his (Soon) and once he's up
/// again after a roll (Later).
/// </summary>
internal readonly struct Eyes
{
    public readonly Vector3 Now, Soon, Later;
    public readonly bool Still;

    public Eyes(Vector3 now)
    {
        Now = Soon = Later = now;
        Still = true;
    }

    public Eyes(Vector3 now, Vector3 soon, Vector3 later)
    {
        Now = now;
        Soon = soon;
        Later = later;
        Still = false;
    }
}

/// <summary>
/// The CIA agent's body in a side step, a dive roll or a jump (Soldier.Agent.cs decides when he does one).
/// <list type="bullet">
/// <item>It runs right after the game's own update of him, so a move also ends if the fight does in the middle of it.</item>
/// <item>When he's hit he gets out of the way from here too: he may not be in a fight yet, or something has made him flinch, and then
/// nothing else of his runs.</item>
/// <item>Side steps and rolls slide him along the navmesh, where the way was found free before; a jump carries him along its
/// arc and puts him back on the navmesh where he lands.</item>
/// <item>His whole model is turned and moved for it (nothing in the game touches that), with the hit boxes and the gun on it;
/// his legs, back and head are posed in the game's IK pass, like a lean (AgentPose has the poses).</item>
/// <item>While he rolls, nothing can hurt him: his hit boxes are on the layer the game itself puts an enemy's on while it
/// shoots, so bullets, blasts and blades go through, and damage from anything else is dropped. His gun doesn't fire then either.</item>
/// <item>In a side step and a jump he shoots (Soldier.Agent.cs says when): his gun stays on you all the way. You can hurt him
/// then, but like everyone he doesn't flinch from a bullet (Flinch).</item>
/// </list>
/// </summary>
internal sealed class AgentBody
{
    /// <summary>The game's prefab. He's in no level: he comes from the cheat menu.</summary>
    private const string Prefab = "Basic Rifleman CIA";

    /// <summary>Seconds a side step (a short one less) and a roll take.</summary>
    public const float StepTime = 0.36f, RollTime = 0.85f;

    private static readonly Dictionary<IntPtr, AgentBody> All = new(), ByIk = new(), ByHealth = new();

    /// <summary>There is one (or was, in this session).</summary>
    public static bool Any => All.Count > 0;

    public readonly EnemyController Ec;
    private readonly Transform _tr;
    private readonly NavMeshAgent _agent;
    private readonly HealthScript _health;
    private readonly float _size;
    private readonly string _label;

    // The parts of his model: what it all hangs on, the stand-ins for his bones, and the gun's mount.
    private Transform _model, _hips, _thighL, _shinL, _thighR, _shinR, _head, _mount;
    // Where the model and the mount belong.
    private Vector3 _homeAt, _mountHome;
    private Quaternion _homeTurn;

    /// <summary>What he's doing right now.</summary>
    public AgentMove Now { get; private set; }
    public bool Busy => Now != AgentMove.None;
    /// <summary>Where on the floor he'll be at the end of it.</summary>
    public Vector3 Goal { get; private set; }
    /// <summary>He doesn't side step, roll or jump for a shot again before this (Plugin.DodgePause)...</summary>
    public float NextDodge;
    /// <summary>...but under fire he gets out of the way again from here on.</summary>
    public float NextEscape;
    /// <summary>When his last move was over.</summary>
    public float DoneAt = -99f;
    public float RolledAt = -99f;
    /// <summary>When he last got behind something, with a roll or a side step into cover, and whether he's in the middle of that.</summary>
    public float HidAt = -99f;
    public bool Hiding { get; private set; }
    /// <summary>When he last did anything in a fight. A second of flinching ends that for the rest of the mod.</summary>
    public float FoughtAt = -99f;
    /// <summary>How many moves he has made, this one included.</summary>
    public int Count { get; private set; }
    public readonly AgentLull Lull = new();
    /// <summary>What he does with his time in a fight.</summary>
    public readonly AgentSpent Spent;
    /// <summary>The nearest place to hide, while he's in the open.</summary>
    public readonly Refuge Refuge;

    private float _at, _time, _len, _moved, _yaw, _ticked, _flinched;
    private int _missed, _ammo, _took;
    private Vector3 _dir, _aimedFrom;
    private Shoot _gun;
    private AgentPose.Body _body;
    private AgentPose.Pose _pose;
    private bool _posed, _thudded;
    private string _why = "";

    private AgentBody(EnemyController ec)
    {
        Ec = ec;
        _tr = ec.transform;
        _agent = ec.agent;
        _health = ec.health;
        _size = Mathf.Clamp(_tr.lossyScale.y, 0.5f, 3f);
        _label = string.IsNullOrEmpty(ec.CharacterName) ? ec.gameObject.name : ec.CharacterName;
        Spent = new AgentSpent(_label);
        Refuge = new Refuge(this);
    }

    /// <summary>His moves, if this enemy is him (null = someone else).</summary>
    public static AgentBody Of(EnemyController ec)
    {
        if (All.TryGetValue(ec.Pointer, out var known) && Util.Alive(known.Ec)) return known;
        if (!ec.gameObject.name.StartsWith(Prefab, StringComparison.Ordinal)) return null;
        Tidy();
        var b = new AgentBody(ec);
        if (!b.FindParts()) return null;
        All[ec.Pointer] = b;
        if (Util.Alive(ec.Ik)) ByIk[ec.Ik.Pointer] = b;
        if (Util.Alive(b._health)) ByHealth[b._health.Pointer] = b;
        Rays.Init(ec); // he may be hit before anybody fights
        Util.InfoOnce("agent", $"CIA agent: '{b._label}' side steps, rolls and jumps (size {b._size:0.00}).");
        return b;
    }

    /// <summary>He's in the middle of a dive roll.</summary>
    public static bool Rolling(EnemyController ec) => All.Count > 0 && All.TryGetValue(ec.Pointer, out var b) && b.Now == AgentMove.Roll;

    /// <summary>Forgets the ones of a level that's gone.</summary>
    private static void Tidy()
    {
        foreach (var map in new[] { All, ByIk, ByHealth })
        {
            var gone = new List<IntPtr>();
            foreach (var kv in map)
                if (!Util.Alive(kv.Value.Ec)) gone.Add(kv.Key);
            foreach (var key in gone) map.Remove(key);
        }
    }

    private bool FindParts()
    {
        var anim = Ec.anim;
        _mount = Ec.EnemyWeaponChestPivot;
        if (Util.Alive(anim) && anim.isHuman && Util.Alive(_mount) && Util.Alive(_agent))
        {
            _model = anim.transform;
            _hips = anim.GetBoneTransform(HumanBodyBones.Hips);
            _thighL = anim.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
            _shinL = anim.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
            _thighR = anim.GetBoneTransform(HumanBodyBones.RightUpperLeg);
            _shinR = anim.GetBoneTransform(HumanBodyBones.RightLowerLeg);
            _head = anim.GetBoneTransform(HumanBodyBones.Head);
            if (Util.Alive(_hips) && Util.Alive(_thighL) && Util.Alive(_shinL) && Util.Alive(_thighR) && Util.Alive(_shinR) && Util.Alive(_head))
                return true;
        }
        Util.InfoOnce("agent-parts", $"CIA agent: '{_label}' fights like the others, his skeleton isn't as expected.");
        return false;
    }

    // ------------------------------------------------------------------ side steps and rolls

    /// <summary>
    /// A side step: this way (level) and this far, along a stretch of navmesh that's known to be free. <paramref name="cover"/> = it
    /// takes him behind something.
    /// </summary>
    public void Step(Vector3 dir, float len, string why, bool cover = false)
    {
        float time = Mathf.Lerp(0.22f, StepTime, len / 2.6f);
        Slide(AgentMove.Step, dir, len, time, why);
        Pause(time);
        Steps++;
        if (!cover) return;
        GetsBehind();
        CoverSteps++;
    }

    private void GetsBehind()
    {
        Hiding = true;
        HidAt = Time.time;
    }

    /// <summary>
    /// A dive roll, likewise, but only into cover (RollBehind, or along his way there). Until he's back on his feet nothing hurts
    /// him, and he doesn't shoot (HoldsFire).
    /// </summary>
    public void Roll(Vector3 dir, float len, string why)
    {
        Slide(AgentMove.Roll, dir, len, RollTime, why);
        Pause(RollTime);
        RolledAt = Time.time;
        Rolls++;
        GetsBehind();
        Touchable(false);
        if (!Util.Alive(_gun)) return;
        _gun.burstStep = 0; // the rest of a burst would come out right after the roll
        _gun.releaseTrigger();
    }

    private void Slide(AgentMove move, Vector3 dir, float len, float time, string why)
    {
        Begin(move, time, why);
        _dir = dir;
        _len = len;
        _moved = 0f;
        _yaw = Vector3.SignedAngle(Util.Flat(_tr.forward), dir, Vector3.up);
        Goal = _tr.position + dir * len + Vector3.down * (_agent.baseOffset * _size);
        if (NavMesh.SamplePosition(Goal, out NavMeshHit hit, 1.5f, _agent.areaMask)) Goal = hit.position;
    }

    private void Begin(AgentMove move, float time, string why)
    {
        Stop();
        Now = move;
        Count++;
        Hopping = Hiding = false;
        Lull.Clear();
        _why = why;
        _at = 0f;
        _time = time;
        _aimedFrom = _tr.position;
        _gun = Ec.attachedGun;
        _ammo = Ammo;
        _held = _took = 0;
        _flinched = 0f;
        Ticked();
        _thudded = false;
        _homeAt = _model.localPosition;
        _homeTurn = _model.localRotation;
        _mountHome = _mount.localPosition;
        ReadLegs();
        _worst = 0f;
        _lowest = 9f;
        _airState = 0;
    }

    /// <summary>No side step, roll or jump for a shot for a while, so that he can be hit in between; less than half as long under fire.</summary>
    private void Pause(float busy)
    {
        float now = DoneAt = Time.time + busy;
        NextDodge = now + Plugin.DodgePause * Util.Rand(0.8f, 1.4f);
        NextEscape = now + PauseUnderFire;
    }

    private static float PauseUnderFire => Plugin.DodgePause * Util.Rand(0.3f, 0.55f);

    private void Slide()
    {
        float u = _at / _time;
        Halt();
        float to = AgentPose.Along(u) * _len;
        if (OnMesh) _agent.Move(_dir * (to - _moved));
        _moved = to;
        if (u >= 1f)
        {
            End();
            return;
        }
        ReadHips();
        var dir = Util.Flat(Quaternion.Inverse(_tr.rotation) * _dir).normalized;
        if (Now == AgentMove.Step)
        {
            AgentPose.Step(u, dir, _body, out _pose);
            Pose();
            return;
        }
        Touchable(false); // the game has moments of its own when it puts the layer back
        // He may turn while he rolls: the same way round all the time, also past straight behind him.
        _yaw += Mathf.DeltaAngle(_yaw, Vector3.SignedAngle(Vector3.forward, dir, Vector3.up));
        AgentPose.Roll(u, _yaw, _body, out _pose);
        Pose();
        if (u > 0.5f) Thud(0.35f);
    }

    /// <summary>He goes nowhere by himself (the game sets his speed again every frame).</summary>
    private void Halt()
    {
        if (!OnMesh) return;
        _agent.speed = 0f;
        _agent.velocity = Vector3.zero;
    }

    private bool OnMesh => Util.Alive(_agent) && _agent.isActiveAndEnabled && _agent.isOnNavMesh;

    /// <summary>He isn't on the navmesh, or just on his way over a link between two pieces of it.</summary>
    public bool OffFloor => !OnMesh || Engine.OnLink(_agent);

    // ------------------------------------------------------------------ out of the way

    /// <summary>
    /// The shortest roll, side step and jump aside worth it, the longest roll, and the longest side step into cover. (In a jump it's
    /// how high he gets that has you swing your aim after him. He just needs somewhere else to land.)
    /// </summary>
    public const float RollShort = 3.5f, StepShort = 2f, JumpShort = 1.5f, RollLong = 6.5f, StepLong = 3.4f;
    /// <summary>The farthest cover that's worth a side step all the way there, if it isn't right beside him.</summary>
    private const float StepFar = 3.8f;
    /// <summary>Cover this near is right beside him: he just steps behind it, and never rolls.</summary>
    private const float StepQuick = 1.8f;
    private static readonly float[] Sides = { 90f, -90f, 55f, -55f };

    /// <summary>
    /// A side step out of someone's line where there's nothing to hide behind: to the side, or back a little. If there's room it goes
    /// toward <paramref name="side"/>: positive = to the right as they look at him, negative = to the left, about 0 = either.
    /// </summary>
    public bool Aside(Vector3 me, Vector3 threat, float side, string why)
    {
        var away = Util.FlatDir(threat, me);
        float s = Mathf.Abs(side) > 0.1f ? Mathf.Sign(side) : Util.Rand(0f, 1f) < 0.5f ? 1f : -1f, want = Util.Rand(2.6f, 3.4f);
        foreach (float a in Sides)
        {
            var dir = Quaternion.AngleAxis(a * s, Vector3.up) * away;
            float len = Room(me, dir, want, threat);
            if (len < StepShort) continue;
            Step(dir, len, why);
            return true;
        }
        Lull.Full();
        return false;
    }

    /// <summary>
    /// A side step on his way to something to hide behind that's further off: as far along the way there as one takes him (the way
    /// OnFoot has just measured, <paramref name="way"/> metres), though not straight at them nor straight back, where they'd still have him
    /// in their sights. All the way if it's near enough. False = no step brings him any closer; he had better run.
    /// </summary>
    public bool Toward(Vector3 me, Vector3 threat, float way, string why)
    {
        var goal = OnFoot.BeforeEnd(0f);
        float far = Util.FlatDist(me, goal);
        if (way < StepFar && way < far + 0.2f && far > 0.5f && Room(me, Util.FlatDir(me, goal), far, threat) > far - 0.1f)
        {
            Step(Util.FlatDir(me, goal), far, why, true);
            return true;
        }
        var away = Util.FlatDir(threat, me);
        float want = Util.Rand(2.6f, StepLong), len = 0f, best = 0.5f;
        float ahead = Vector3.SignedAngle(away, Util.FlatDir(me, OnFoot.BeforeEnd(Mathf.Max(0f, way - want))), Vector3.up);
        var way1 = Vector3.zero;
        for (int i = 0; i < 13; i++)
        {
            // The way he'd run first, then every 15 degrees further off it, as long as that could still be better.
            float off = 15f * ((i + 1) / 2), a = Mathf.DeltaAngle(0f, ahead + (i % 2 == 0 ? off : -off)), turned = Mathf.Abs(a);
            if (want * Mathf.Cos(off * Mathf.Deg2Rad) <= best) break;
            if (turned < 35f || turned > 130f) continue;
            var dir = Quaternion.AngleAxis(a, Vector3.up) * away;
            float room = Room(me, dir, want, threat);
            if (room < StepShort) continue;
            float rest = OnFoot.Rest(me + dir * room, _agent.areaMask);
            if (rest < 0f || way - rest <= best) continue;
            best = way - rest;
            way1 = dir;
            len = room;
        }
        if (len <= 0f) return false;
        Step(way1, len, $"{why}, {way - best:0.0} m left");
        CloserSteps++;
        return true;
    }

    /// <summary>
    /// Out of sight of whoever has these <paramref name="eyes"/>. Something to hide behind right beside him: a quick side step. If
    /// it's further away: a dive roll, on along his way (<paramref name="onHisWay"/>) or anywhere else (<paramref name="rolls"/> = how
    /// likely), or a longer side step. False = there's nothing to hide behind that near.
    /// </summary>
    public bool IntoCover(Vector3 me, in Eyes eyes, float rolls, string why, Func<bool> onHisWay = null)
    {
        bool near = Beside(me, eyes, out var way, out float len);
        if (!Refuge.WasLooking) _dice = Util.Rand(0f, 1f); // one throw, also if it takes him a few frames to make up his mind
        if ((!near || len > StepQuick) && rolls > 0f && ((onHisWay != null && onHisWay()) || (_dice < rolls && RollBehind(me, eyes, why)))) return true;
        if (!near) return false;
        Step(way, len, why, true);
        return true;
    }

    private float _dice;

    /// <summary>The nearest spot within a side step of him where they can't see him any more: which way, and how far.</summary>
    private bool Beside(Vector3 me, in Eyes eyes, out Vector3 way, out float len)
    {
        const float grid = StepLong / 4f;
        var eye = eyes.Now;
        var away = Util.FlatDir(eye, me);
        var threat = new Vector3(eye.x, me.y, eye.z);
        float best = 99f;
        len = 0f;
        way = Vector3.zero;
        for (int i = 0; i < 26; i++)
        {
            // 90 degrees to either side first, then every 10 further forward and back, half of those only for the longer steps.
            // Straight back or forward they'd still see him.
            float a = (i % 2 == 0 ? 1f : -1f) * (90f + ((i / 2) % 2 == 0 ? -10f : 10f) * ((i / 2 + 1) / 2));
            var dir = Quaternion.AngleAxis(a, Vector3.up) * away;
            float most = Mathf.Min(OnFloor(me, dir, StepLong) + 0.05f, best);
            for (float d = i / 2 % 4 is 1 or 2 ? 3f * grid : grid; d <= most && d < best; d += grid)
            {
                float bad = Behind(eyes, me + dir * d), to = d;
                if (bad < 0f) continue;
                if (d > grid && Behind(eyes, me + dir * (d - grid / 2f)) is >= 0f and var sooner) (bad, to) = (sooner, d - grid / 2f);
                if (to + bad >= best) continue;
                if (Room(me, dir, to, threat) < to - 0.05f) break;
                best = to + bad;
                way = dir;
                len = to;
            }
        }
        return len > 0f;
    }

    /// <summary>
    /// How bad a spot is to side step to: 0 = not at all, less than 0 = they'd see him there. It's worse if they come round it in a
    /// moment, and if what hides him isn't right in front of him: then he can't fight from there.
    /// </summary>
    private float Behind(in Eyes eyes, Vector3 floor)
    {
        if (!Rays.Blocked(floor + Vector3.up * 1.2f, eyes.Now, out float near) || near > 4f || !Hides(eyes.Now, floor)) return -1f;
        if (!eyes.Still && !HidesChest(eyes.Soon, floor)) return -1f;
        return (near > 2.2f ? 1f : 0f) + (eyes.Still || HidesChest(eyes.Later, floor) ? 0f : 1.5f);
    }

    // Which way he looks for something to get behind. Round: 0 = straight away from them. Ahead: 0 = the way he's running.
    private static readonly float[] Round = { 90f, -90f, 70f, -70f, 110f, -110f, 50f, -50f, 130f, -130f, 30f, -30f, 150f, -150f, 10f, -10f };
    private static readonly float[] Ahead = { 0f, 6f, -6f, 13f, -13f, 21f, -21f, 30f, -30f };

    /// <summary>
    /// A dive roll behind something, best right behind it, so that whoever has these <paramref name="eyes"/> can't see him any more
    /// when he's up again. In the open he doesn't roll: he can't shoot in it, and comes up right in front of them.
    /// <paramref name="cover"/> = the cover he's running to: then only about that way, and as close to it as possible.
    /// <paramref name="blast"/> = a grenade to get away from. False = there's nothing to hide behind within one roll.
    /// </summary>
    public bool RollBehind(Vector3 me, in Eyes eyes, string why, Vector3? cover = null, Vector3? blast = null)
    {
        var eye = eyes.Now;
        var ahead = cover is { } c ? Util.FlatDir(me, c) : Util.FlatDir(eye, me);
        if (cover != null && Util.Flat(_agent.velocity).sqrMagnitude > 4f) ahead = Util.Flat(_agent.velocity).normalized;
        var threat = new Vector3(eye.x, me.y, eye.z);
        float best = float.MinValue, len = 0f;
        var way = Vector3.zero;
        foreach (float a in cover != null ? Ahead : Round)
        {
            var dir = Quaternion.AngleAxis(a, Vector3.up) * ahead;
            float most = OnFloor(me, dir, RollLong) + 0.05f;
            for (float d = RollShort; d <= most; d += 1f)
            {
                var end = me + dir * d;
                float score = cover is { } goal ? -Util.FlatDist(end, goal) : 1f + Mathf.Abs(Mathf.Sin(a * Mathf.Deg2Rad)) - 0.1f * d + Util.Rand(0f, 0.5f);
                if (score <= best || !Shelters(eyes, end, out float near)) continue;
                if (cover == null && near > 2.2f && --score <= best) continue; // right behind it he can fight from there
                if (blast is { } b)
                {
                    float further = Util.FlatDist(b, end) - Util.FlatDist(b, me);
                    if (further < 0f || (further < 2f && !Rays.Blocked(b + Vector3.up * 0.3f, end + Vector3.up * 1.1f, out _))) continue; // walls stop a blast
                }
                if (Room(me, dir, d, threat) < d - 0.05f) break; // no further that way either
                best = score;
                way = dir;
                len = d;
            }
        }
        if (len <= 0f)
        {
            if (cover == null && blast == null) Lull.Bare++;
            return false;
        }
        Roll(way, len, why);
        return true;
    }

    /// <summary>About where the eyes of someone are who stands there (the position the game gives may be at their feet or their hips).</summary>
    public static Vector3 EyesOver(Vector3 at) =>
        NavMesh.SamplePosition(at, out NavMeshHit floor, 2.5f, NavMesh.AllAreas) ? floor.position + Vector3.up * 1.6f : at + Vector3.up;

    /// <summary>From there nobody sees anything of him on this spot, whether he's still down or up again.</summary>
    public bool Hides(Vector3 eye, Vector3 floor)
    {
        var up = Vector3.up;
        return Rays.Blocked(eye, floor + up * 1.2f, out _) && Rays.Blocked(eye, floor + up * 0.4f, out _) &&
               Rays.Blocked(eye, floor + up * (1.6f * _size), out _) && HidesChest(eye, floor);
    }

    /// <summary>The same for his chest alone, from side to side.</summary>
    private static bool HidesChest(Vector3 eye, Vector3 floor)
    {
        Vector3 side = Vector3.Cross(Vector3.up, Util.FlatDir(eye, floor)) * 0.35f, chest = floor + Vector3.up * 1.2f;
        return Rays.Blocked(eye, chest + side, out _) && Rays.Blocked(eye, chest - side, out _);
    }

    /// <summary>
    /// The same after a roll, and behind something <paramref name="near"/> him: a wall far away only hides him until they take a
    /// step to the side.
    /// </summary>
    public bool Shelters(in Eyes eyes, Vector3 floor, out float near)
    {
        near = 99f;
        return Hides(eyes.Now, floor) && Rays.Blocked(floor + Vector3.up * 1.2f, eyes.Now, out near) && near < 4f && Hides(eyes.Later, floor);
    }

    /// <summary>
    /// How far he can go that way in a straight line, at most <paramref name="want"/>: on level floor, with nothing and nobody in the
    /// way and no grenade at the end of it (0 = not at all).
    /// </summary>
    public float Room(Vector3 me, Vector3 dir, float want, Vector3 threat)
    {
        int mask = _agent.areaMask;
        float len = OnFloor(me, dir, want);
        float least = Mathf.Min(1.5f, want - 0.1f);
        if (len < least) return Lull.Blocked("the floor ends", len);
        if (Physics.SphereCast(me + Vector3.up * 0.8f, 0.3f, dir, out RaycastHit thing, len, Rays.BodyMask, QueryTriggerInteraction.Ignore))
        {
            len = thing.distance - 0.1f;
            if (len < least) return Lull.Blocked(AgentLull.Telling && Util.Alive(thing.collider) ? $"'{thing.collider.name}'" : "something", len);
        }
        for (int i = 1; i <= 2; i++) // no stairs or ramps
            if (!NavMesh.SamplePosition(me + dir * (len * i / 2f), out NavMeshHit at, 0.6f, mask) || Mathf.Abs(at.position.y - me.y) > 0.3f)
                return Lull.Blocked("a slope", len * i / 2f);
        var end = me + dir * len;
        if (InTheWay(threat, me, end, 1.1f)) return Lull.Blocked("the one he's fighting", len);
        foreach (var n in Allies.List)
            if (n.Key != Ec.Pointer && InTheWay(n.Feet, me, end, 0.9f) && !n.Dead) return Lull.Blocked("someone", len);
        foreach (var b in All.Values)
            if (b != this && b.Busy && InTheWay(b.Goal, me, end, 0.9f)) return Lull.Blocked("where another one is jumping to", len);
        return Grenades.Near(Allies.Of(Ec), end) ? Lull.Blocked("a grenade", len) : len;
    }

    /// <summary>How far the floor goes that way.</summary>
    private float OnFloor(Vector3 me, Vector3 dir, float want) =>
        NavMesh.Raycast(me, me + dir * want, out NavMeshHit edge, _agent.areaMask) ? Util.FlatDist(me, edge.position) - 0.1f : want;

    /// <summary>He'd come too close to someone on that way (from right beside them: any closer than he is).</summary>
    private static bool InTheWay(Vector3 who, Vector3 from, Vector3 to, float room)
    {
        float now = Util.FlatDist(who, from);
        return Mathf.Abs(who.y - from.y) < 1.5f && now > 0.05f && Util.FlatSegmentDistance(who, from, to) < Mathf.Min(room, now - 0.05f);
    }

    // ------------------------------------------------------------------ hit

    private float _outAt = -1f, _nextShrug;
    private Transform _hitBy;
    private Vector3 _hitFrom;

    /// <summary>
    /// EnemyController.tookDamage postfix: someone hit him, and after a moment he gets out of the way, also when he hadn't noticed
    /// anybody yet. What isn't a bullet makes him flinch first, like everyone (Flinch), wherever he is; he gets away right after that.
    /// A stray bullet of his own side doesn't count. (He used to jump away from the squadmate next to him, with the player 21 m off.)
    /// </summary>
    public static void Hurt(EnemyController ec, Transform dealer)
    {
        if (!Plugin.AgentMoves) return;
        var b = Of(ec);
        if (b == null || Allies.OwnSide(ec, dealer)) return;
        if (b.Busy) b._took++;
        if (!Util.Alive(dealer) || Util.FlatDist(dealer.position, b._tr.position) < 0.3f) return;
        b.Lull.Hits++;
        b._hitBy = dealer;
        b._hitFrom = dealer.position;
        if (b._outAt < 0f) b._outAt = Time.time + Util.Rand(0.05f, 0.18f);
    }

    private void GetOut()
    {
        float now = Time.time;
        if (now < _outAt) return;
        if (Ec.HurtTimer > 0f)
        {
            _outAt = now; // still flinching (not from a bullet: Flinch)
            return;
        }
        if (now > _outAt + 0.5f)
        {
            _outAt = -1f; // too soon after the last time
            return;
        }
        if (now < NextEscape || now < _nextShrug) return;
        if (Util.Alive(_health) && (_health.dead || _health.unconcious)) return;
        if (Ec.status is EnemyController.AIStatus.possessed or EnemyController.AIStatus.panic or EnemyController.AIStatus.shaking) return;
        const string why = "he was hit";
        if (Util.Alive(_hitBy)) _hitFrom = _hitBy.position;
        const float rolls = 0.7f; // how often he rolls into cover, if there's some within one roll
        bool gone = false;
        var s = Director.Find(Ec);
        if (Barred(out var me) is { } bar) Lull.Barred(bar);
        else if (s != null) gone = s.Evade(me, _hitFrom, rolls, why);
        else
        {
            var eyes = new Eyes(EyesOver(_hitFrom));
            var gun = Ec.attachedGun;
            gone = (Vector3.Distance(me, _hitFrom) <= TacSoldier.JumpWithin && JumpAway(me, eyes, 0f, false, null, why)) ||
                   IntoCover(me, eyes, Util.Alive(gun) && gun.reloading ? 0f : rolls, why + ", into cover") ||
                   (Refuge.Find(null, me, eyes, 99f, out _, out _, out float way) ? Toward(me, _hitFrom, way, $"{why}, toward cover {way:0.0} m away")
                                                                                  : !Refuge.Looking && Aside(me, _hitFrom, 0f, why + NothingNear));
        }
        if (!gone && Refuge.Looking) return; // in the next frame or two
        if (!gone)
        {
            // Leaning out, crouched, right at his cover or with nowhere to go: he gets back behind his cover, or shoots back.
            Lull.Shaken++;
            _nextShrug = now + PauseUnderFire; // (not NextEscape: he may be on the run, and about to roll into cover)
        }
        _outAt = -1f;
    }

    /// <summary>For the log: a side step in the open.</summary>
    public static readonly string NothingNear = $", nothing to hide behind within {Refuge.Farthest:0} m";

    /// <summary>Why he can't side step or roll right now, null = he can. <paramref name="floor"/> = where he stands.</summary>
    private string Barred(out Vector3 floor)
    {
        floor = default;
        if (OffFloor) return "he's not on the floor map, or on a link between two pieces of it";
        if (!NavMesh.SamplePosition(_tr.position + Vector3.down * (_agent.baseOffset * _size), out NavMeshHit hit, 1f, _agent.areaMask)) return "there's no floor under him";
        floor = hit.position;
        float head = (_head.position.y - floor.y) / _size;
        return head > 1.3f ? null : $"he's crouched (head {head:0.0} m up)";
    }

    // ------------------------------------------------------------------ jumping

    private Leap _leap;
    private float _windup, _rootUp, _dip, _bend;
    private bool _flying, _run;
    private int _airState;
    private float _away; // how far off whoever he fights was when he took off, for the log

    /// <summary>
    /// Jumps to somewhere else. Running, he runs on where he lands; otherwise he gives in the knees before and after, the
    /// deeper the further he comes down.
    /// </summary>
    public void Jump(in Leap leap, bool run, string why)
    {
        Launch(leap, run, why);
        Leaps++;
    }

    /// <summary>Jumps up on the spot, to shoot over his cover. The seconds until he's down again.</summary>
    public float Hop(Vector3 at, float rise, string why)
    {
        Launch(new Leap(at, at, rise, true), false, why);
        Hopping = true;
        Pause(_windup + _time);
        Hops++;
        return _windup + _time;
    }

    /// <summary>This jump is one to shoot over his cover.</summary>
    public bool Hopping { get; private set; }

    /// <summary>The lowest jump out of someone's line that's worth it: with less room above him he side steps instead.</summary>
    private const float Lowest = 1.2f;

    /// <summary>How high he can jump from there before he knocks his head on something, at most as high as the player.</summary>
    public float Headroom(Vector3 floor)
    {
        const float r = 0.3f, spare = 0.1f;
        float head = 1.75f * _size + spare;
        return Physics.SphereCast(floor + Vector3.up, r, Vector3.up, out RaycastHit above, head + Leap.High - 1f - r, Rays.BodyMask, QueryTriggerInteraction.Ignore)
            ? above.distance + 1f + r - head : Leap.High;
    }

    /// <summary>
    /// Jumps out of someone's line: as high as the player, or as high as there's room for. He's in the air for about a second, so
    /// there's time to shoot, for both of them: nothing protects him up there.
    /// </summary>
    private bool Spring(Vector3 from, Vector3 to, float highest, string why, bool cover)
    {
        if (!NavMesh.SamplePosition(to, out NavMeshHit land, 0.6f, _agent.areaMask)) return false;
        for (float rise = highest; rise >= Lowest; rise -= 0.6f)
        {
            var leap = new Leap(from, land.position, rise, true);
            if (!leap.Clear(_size)) continue;
            Launch(leap, false, why);
            Pause(_windup + _time);
            Springs++;
            if (cover) GetsBehind();
            return true;
        }
        Lull.Blocked("something in the way of a jump", Util.FlatDist(from, to));
        return false;
    }

    // Which way he jumps: 0 = straight away from them (and at the end, toward the nearest cover). And what came of each: where he'd
    // land, how good that is, and whether it's out of their sight.
    private static readonly float[] JumpSides = { 90f, -90f, 75f, -75f, 105f, -105f, 58f, -58f, 120f, -120f, 40f, -40f, float.NaN };
    private static readonly Vector3[] Landing = new Vector3[JumpSides.Length];
    private static readonly float[] Worth = new float[JumpSides.Length];
    private static readonly bool[] Unseen = new bool[JumpSides.Length];

    /// <summary>
    /// They're right in front of him: he jumps out of their aim, to the side. Best to where they can't see him any more, or closer to
    /// <paramref name="cover"/>, and rather toward <paramref name="side"/> (as in Aside). From behind a corner (<paramref name="corner"/>)
    /// only out to that side, to where he sees them. False = there's no room for it: a low ceiling, a corridor.
    /// </summary>
    public bool JumpAway(Vector3 me, in Eyes eyes, float side, bool corner, Vector3? cover, string why)
    {
        float up = Jumps(me, eyes, side, corner, cover);
        for (int tries = 0; up > 0f && tries < 4; tries++)
        {
            int best = 0;
            for (int i = 1; i < Worth.Length; i++)
                if (Worth[i] > Worth[best]) best = i;
            if (Worth[best] <= float.MinValue) return false;
            if (Spring(me, Landing[best], up, why, Unseen[best])) return true;
            Worth[best] = float.MinValue;
        }
        return false;
    }

    /// <summary>Is there room for that? How high he'd get, 0 = no.</summary>
    public float Jumps(Vector3 me, in Eyes eyes, float side, bool corner, Vector3? cover)
    {
        float up = Headroom(me), want = Util.Rand(3.5f, 5f);
        if (up < Lowest) return Lull.Blocked("the ceiling (for a jump)", up);
        var eye = eyes.Now;
        var threat = new Vector3(eye.x, me.y, eye.z);
        var away = Util.FlatDir(threat, me);
        bool any = false;
        for (int i = 0; i < JumpSides.Length; i++)
        {
            Worth[i] = float.MinValue;
            float a = JumpSides[i], most = want;
            if (float.IsNaN(a))
            {
                if (corner || cover is not { } there) continue;
                a = Vector3.SignedAngle(away, Util.FlatDir(me, there), Vector3.up);
                most = Mathf.Clamp(Util.FlatDist(me, there), JumpShort + 0.1f, 5f);
                if (Mathf.Abs(a) > 140f) continue; // right at them
            }
            if (corner && a * side < 0f) continue;
            var dir = Quaternion.AngleAxis(a, Vector3.up) * away;
            float len = Room(me, dir, most, threat);
            if (len < JumpShort) continue;
            var end = me + dir * len;
            Unseen[i] = false;
            if (corner)
            {
                if (Rays.Blocked(end + Vector3.up * 1.2f, eye, out _)) continue;
            }
            else
                for (float d = len; d >= JumpShort && !Unseen[i]; d -= 0.8f)
                    if (Unseen[i] = Shelters(eyes, me + dir * d, out _)) end = me + dir * d;
            if (Mathf.Abs(a) < 30f && !Unseen[i]) continue; // straight back they'd still have him in their sights
            Landing[i] = end;
            Worth[i] = (Unseen[i] ? 2.5f : 0f) + 0.25f * Util.FlatDist(me, end) - 1.5f * Mathf.Max(0f, 3f - Util.FlatDist(end, threat)) +
                       (cover is { } c ? 0.6f * (Util.FlatDist(me, c) - Util.FlatDist(end, c)) : 0f) + (a * side > 0f ? 0.4f : 0f) + Util.Rand(0f, 0.6f);
            any = true;
        }
        if (any) return up;
        Lull.Full();
        return 0f;
    }

    private void Launch(in Leap leap, bool run, string why)
    {
        Begin(AgentMove.Jump, leap.Time, why);
        _leap = leap;
        _run = run;
        _flying = false;
        _windup = run ? 0f : leap.Rise > 1.5f ? 0.16f : 0.12f;
        _bend = Mathf.Clamp(0.33f + 0.2f * leap.Rise, 0.5f, 0.9f);
        _rootUp = _tr.position.y - leap.From.y;
        _away = Director.Find(Ec)?.Away(leap.From) ?? Vector3.Distance(leap.From, _hitFrom);
        Goal = leap.To;
    }

    /// <summary>He's off the floor.</summary>
    public bool InAir => _flying;

    private void Fly()
    {
        Halt();
        float t = _at - _windup;
        if (t < 0f)
        {
            float k = AgentPose.Smooth(_at / _windup);
            ReadHips();
            AgentPose.Land(_bend * k, k, _body, out _pose);
            Pose();
            return;
        }
        if (!_flying)
        {
            _flying = true;
            Home();
            _agent.updatePosition = false; // from here on his place is the arc's, not the navmesh's
            Airborne(true);
        }
        // The animator's own way into the jump, in case it didn't take being told; left on, it would start it over and over.
        if (t > 0.15f) Ec.anim.SetBool("Jumping", false);
        if (_airState == 0 && t > _leap.Time * 0.6f) _airState = Ec.anim.GetCurrentAnimatorStateInfo(1).fullPathHash;
        if (t >= _leap.Time)
        {
            Touchdown();
            return;
        }
        _tr.position = _leap.At(t) + Vector3.up * _rootUp;
    }

    private void Touchdown()
    {
        ReadLegs(); // his knees as they were in the air
        BackOnMesh(_leap.To);
        Tell();
        float fell = _leap.Fall;
        if (fell > 1.5f) Thud(0.5f);
        if (_run && fell < 2f)
        {
            Now = AgentMove.None;
            if (OnMesh) _agent.velocity = Util.Flat(_leap.To - _leap.From) / _leap.Time;
            return;
        }
        Now = AgentMove.Land;
        _at = 0f;
        _dip = Mathf.Clamp(0.35f + 0.13f * fell, 0.4f, 1f);
        _time = 0.24f + 0.16f * _dip;
    }

    /// <summary>
    /// He stands on the navmesh again, and the game looks for his way from there. (Warp puts his transform right where it's told,
    /// and looks for the navmesh as far below that as his transform is above the floor.)
    /// </summary>
    private void BackOnMesh(Vector3 floor)
    {
        _flying = false;
        Airborne(false);
        if (!Util.Alive(_agent)) return;
        var up = Vector3.up * _rootUp;
        _tr.position = floor + up;
        if (_agent.isActiveAndEnabled && !_agent.Warp(floor + up))
        {
            Plugin.L.LogWarning($"[{_label}] couldn't land on the navmesh at {floor}: back to where he jumped off.");
            _agent.Warp(_leap.From + up);
        }
        _agent.updatePosition = true;
        NewWay();
    }

    /// <summary>The game only looks for a way again when he's sent somewhere else: it thinks he is.</summary>
    private void NewWay() => Ec.sampledPosition = new Vector3(0f, -9999f, 0f);

    private void Settle()
    {
        Halt();
        float u = _at / _time;
        if (u >= 1f)
        {
            End();
            return;
        }
        ReadHips();
        float w = _dip * (u < 0.3f ? AgentPose.Smooth(u / 0.3f) : 1f - AgentPose.Smooth((u - 0.3f) / 0.7f));
        AgentPose.Land(w, AgentPose.Smooth(u / 0.3f), _body, out _pose);
        Pose();
    }

    private static readonly int JumpState = Animator.StringToHash("LegLayer.New State"), AirState = Animator.StringToHash("LegLayer.New State 0"),
        StandState = Animator.StringToHash("LegLayer.Blend Tree");

    /// <summary>
    /// The enemies' animator has a jump that nothing in the game uses: from its legs' standing state into the jump and on to a
    /// loop in the air. It's started where he leaves the floor.
    /// </summary>
    private void Airborne(bool on)
    {
        var anim = Ec.anim;
        if (!Util.Alive(anim)) return;
        anim.SetBool("Jumping", on);
        anim.SetBool("InAir", on);
        int state = on ? JumpState : StandState;
        if (anim.isActiveAndEnabled && anim.layerCount > 1 && Engine.HasState(anim, 1, state))
            anim.CrossFadeInFixedTime(state, on ? 0.06f : 0.1f, 1, on ? 0.12f : 0f);
    }

    // ------------------------------------------------------------------ every frame

    /// <summary>EnemyController.Update postfix.</summary>
    public static void After(EnemyController ec)
    {
        if (All.Count == 0 || !All.TryGetValue(ec.Pointer, out var b) || (!b.Busy && b._outAt < 0f)) return;
        try
        {
            if (!b.Busy) b.GetOut();
            if (b.Busy) b.Tick();
        }
        catch (Exception e)
        {
            Util.Warn("agent", e);
            b.GiveUp();
        }
    }

    /// <summary>
    /// Every frame: whoever's update isn't running any more in the middle of a move (switched off, or it stopped with an
    /// error) is put back as he was. Half a second and a few frames, so not after one long one (back from another window).
    /// </summary>
    public static void Watch()
    {
        if (All.Count == 0 || Time.timeScale <= 0f) return;
        float now = Time.unscaledTime;
        foreach (var b in All.Values)
            if (b.Busy && ++b._missed > 5 && now - b._ticked > 0.5f) b.GiveUp();
    }

    private void Ticked()
    {
        _ticked = Time.unscaledTime;
        _missed = 0;
    }

    private void Tick()
    {
        Ticked();
        if (Ec.status == EnemyController.AIStatus.possessed)
        {
            Stop();
            return;
        }
        if (_posed) Measure();
        _at += Time.deltaTime;
        if (Ec.HurtTimer > 0f) _flinched += Time.deltaTime;
        var move = Now;
        switch (move)
        {
            case AgentMove.Jump: Fly(); break;
            case AgentMove.Land: Settle(); break;
            default: Slide(); break;
        }
        if (move != AgentMove.Roll) StayOnTarget();
    }

    /// <summary>
    /// The game has his gun follow what he's aiming at with a lag, too slow for how fast he moves in a side step or a jump. So his
    /// own way is taken out of it: the gun stays on you as well as it was.
    /// </summary>
    private void StayOnTarget()
    {
        Vector3 at = Ec.lookAtTarger, gun = _mount.position, was = gun - (_tr.position - _aimedFrom);
        _aimedFrom = _tr.position;
        if ((at - gun).sqrMagnitude < 1f || (at - was).sqrMagnitude < 1f) return;
        var look = Quaternion.LookRotation(at - gun) * Quaternion.Inverse(Quaternion.LookRotation(at - was)) * Ec.lookrot;
        Ec.lookrot = look;
        _mount.rotation = look;
    }

    // ------------------------------------------------------------------ ending

    private void End()
    {
        if (Now == AgentMove.Roll) Touchable(true);
        if (Now is AgentMove.Step or AgentMove.Roll) NewWay();
        if (Now != AgentMove.Jump) Tell();
        Home();
        Now = AgentMove.None;
        Hiding = false;
    }

    /// <summary>Whatever he's doing ends right now, on his feet: before a save, when the mod is switched off or he's possessed.</summary>
    public void Stop()
    {
        if (!Busy) return;
        if (_flying) BackOnMesh(_leap.To);
        End();
    }

    /// <summary>Stop, whatever comes in between.</summary>
    private void GiveUp()
    {
        try
        {
            Stop();
        }
        catch (Exception e)
        {
            Util.Warn("agent-stop", e);
        }
        _flying = false;
        _posed = false;
        Now = AgentMove.None;
        Hiding = false;
    }

    public static void StopAll()
    {
        foreach (var b in All.Values)
            if (b.Busy) b.GiveUp();
    }

    /// <summary>
    /// HealthScript.FallDown prefix: he dies or is knocked out. The game makes a ragdoll of his model now, so that has to be
    /// back in its place; in the middle of a jump he falls from where he is.
    /// </summary>
    public static void Falls(HealthScript health)
    {
        if (All.Count == 0 || !ByHealth.TryGetValue(health.Pointer, out var b)) return;
        b._outAt = -1f;
        b.Spent.Tell(true);
        if (!b.Busy)
        {
            b.Lull.Tell(b._label, true);
            return;
        }
        if (b._flying)
        {
            b._flying = false;
            b._afloat = true;
            b.Airborne(false);
        }
        b.End();
    }

    private bool _afloat;

    /// <summary>HealthScript.FallDown postfix: the game has switched his navigation off, so it can be set back for when he wakes up.</summary>
    public static void Fell(HealthScript health)
    {
        if (All.Count == 0 || !ByHealth.TryGetValue(health.Pointer, out var b) || !b._afloat) return;
        b._afloat = false;
        if (!Util.Alive(b._agent)) return;
        var at = b._tr.position;
        b._agent.updatePosition = true;
        b._tr.position = at;
    }

    // ------------------------------------------------------------------ out of harm's way

    private int _dodged;

    /// <summary>
    /// His hit boxes on or off the layer that gets hit. The game does the same around each of an enemy's own shots, with these
    /// two layers.
    /// </summary>
    private void Touchable(bool on)
    {
        var hb = Ec.hitBoxes;
        if (Util.Alive(hb)) hb.setLayer(on ? Ec.enemyLayer : Ec.ignoreLayer);
    }

    /// <summary>Is this his health, and he's rolling? Then nothing gets to him.</summary>
    public static bool Dodges(HealthScript health)
    {
        if (!Rolling(health)) return false;
        ByHealth[health.Pointer]._dodged++;
        return true;
    }

    /// <summary>He's rolling: nothing hurts him.</summary>
    public static bool Rolling(HealthScript health) =>
        All.Count > 0 && health is not null && ByHealth.TryGetValue(health.Pointer, out var b) && b.Now == AgentMove.Roll;

    private int _held;

    /// <summary>
    /// Is this his gun, and he's rolling? Then it doesn't fire, whatever pulls the trigger. Nothing of this mod does, but a gun set
    /// to bursts fires the rest of one by itself, and the game has a few shots of its own.
    /// </summary>
    public static bool HoldsFire(Shoot gun)
    {
        if (All.Count == 0 || gun is null) return false;
        foreach (var b in All.Values)
        {
            if (b.Now != AgentMove.Roll || !Util.Alive(b.Ec) || !Util.Alive(b.Ec.attachedGun) || b.Ec.attachedGun.Pointer != gun.Pointer) continue;
            b._held++;
            return true;
        }
        return false;
    }

    // ------------------------------------------------------------------ the pose

    private void ReadLegs()
    {
        var hips = Quaternion.Inverse(_hips.rotation);
        _body.ThighL = hips * _thighL.rotation;
        _body.ThighR = hips * _thighR.rotation;
        _body.ShinL = Quaternion.Inverse(_thighL.rotation) * _shinL.rotation;
        _body.ShinR = Quaternion.Inverse(_thighR.rotation) * _shinR.rotation;
    }

    /// <summary>Where the game's animation has his hips, and where the gun sits on its mount.</summary>
    private void ReadHips()
    {
        _body.Hips = _model.InverseTransformPoint(_hips.position);
        _body.HipsTurn = Quaternion.Inverse(_model.rotation) * _hips.rotation;
        var gun = Ec.attachedGun;
        // (Where the game has it: raised to his eye it comes down again before he's over.)
        _body.Gun = Util.Alive(gun) ? Quaternion.Inverse(_mount.rotation) * (gun.transform.position - _mount.position) / _size - Posture.Shift(Ec)
            : new Vector3(0.12f, -0.09f, 0.75f);
    }

    /// <summary>
    /// Turns and moves his model, and the gun with his chest. The game has just pointed the gun's mount at the target; that
    /// stays, except in a roll. His arms follow the gun by themselves.
    /// </summary>
    private void Pose()
    {
        _posed = true;
        _model.localPosition = _homeAt + _homeTurn * _pose.Shift;
        _model.localRotation = _homeTurn * _pose.Turn;
        var look = Ec.lookrot;
        if (_pose.Back <= 0f)
        {
            _mount.localPosition = _mountHome;
            _mount.rotation = look;
            return;
        }
        var home = _mount.parent.TransformPoint(_mountHome);
        _mount.position = Vector3.Lerp(home, _model.TransformPoint(_pose.Mount), _pose.Back);
        _mount.rotation = Quaternion.Slerp(look, _model.rotation * _pose.MountTurn, _pose.Back);
    }

    private void Home()
    {
        if (!_posed) return;
        _posed = false;
        if (Util.Alive(_model))
        {
            _model.localPosition = _homeAt;
            _model.localRotation = _homeTurn;
        }
        if (Util.Alive(_mount)) _mount.localPosition = _mountHome;
    }

    /// <summary>After the game's IK pass (IKControl.OnAnimatorIK): his legs, and in a roll his back and head. True = this was him.</summary>
    public static bool InIK(IKControl ik)
    {
        if (All.Count == 0 || !ByIk.TryGetValue(ik.Pointer, out var b) || !b._posed) return false;
        var anim = ik.animator;
        if (!Util.Alive(anim)) return true;
        ref var p = ref b._pose;
        anim.SetBoneLocalRotation(HumanBodyBones.LeftUpperLeg, p.ThighL);
        anim.SetBoneLocalRotation(HumanBodyBones.LeftLowerLeg, p.ShinL);
        anim.SetBoneLocalRotation(HumanBodyBones.LeftFoot, p.FootL);
        anim.SetBoneLocalRotation(HumanBodyBones.RightUpperLeg, p.ThighR);
        anim.SetBoneLocalRotation(HumanBodyBones.RightLowerLeg, p.ShinR);
        anim.SetBoneLocalRotation(HumanBodyBones.RightFoot, p.FootR);
        if (p.Back <= 0f) return true;
        // The game bends his spine to aim, a third each in the spine, the chest and the upper chest (Posture turns that one too).
        var third = ik.thirdBackRot;
        anim.SetBoneLocalRotation(HumanBodyBones.Spine, Quaternion.Slerp(third * ik.quatTwist, p.Spine, p.Back));
        anim.SetBoneLocalRotation(HumanBodyBones.Chest, Quaternion.Slerp(third, p.Chest, p.Back));
        anim.SetBoneLocalRotation(HumanBodyBones.UpperChest, Quaternion.Slerp(third, p.UpperChest, p.Back));
        anim.SetBoneLocalRotation(HumanBodyBones.Head, p.Head);
        anim.SetLookAtWeight(1f - p.Back);
        return true;
    }

    /// <summary>In a roll: how far he's in that pose (0 to 1), and what InIK has turned his upper chest and his head to.</summary>
    public static float RollPose(EnemyController ec, IKControl ik, out Quaternion upperChest, out Quaternion head)
    {
        upperChest = head = Quaternion.identity;
        if (All.Count == 0 || !All.TryGetValue(ec.Pointer, out var b) || !b._posed || b._pose.Back <= 0f) return 0f;
        upperChest = Quaternion.Slerp(ik.thirdBackRot, b._pose.UpperChest, b._pose.Back);
        head = b._pose.Head;
        return b._pose.Back;
    }

    // ------------------------------------------------------------------ sound and log

    /// <summary>The game's own sound of a body on the floor, quieter; once a move.</summary>
    private void Thud(float volume)
    {
        if (_thudded) return;
        _thudded = true;
        var hb = Ec.hitBoxes;
        if (Util.Alive(hb) && Util.Alive(hb.audio) && Util.Alive(hb.thud)) hb.audio.PlayOneShot(hb.thud, volume);
    }

    /// <summary>
    /// For the log: his moves (CoverSteps = side steps into cover, CloserSteps = toward it, Springs = jumps aside, Leaps = on his way,
    /// Hops = to shoot over his cover), and the shots in them.
    /// </summary>
    public static int Steps, CoverSteps, CloserSteps, Rolls, Springs, Leaps, Hops, Hits, StepShots, RollShots, JumpShots;
    private const int Tellable = 60;
    private static int _told;
    private float _worst, _lowest;

    private int Ammo => Util.Alive(_gun) ? _gun.CurrentAmmoCount : 0;

    /// <summary>
    /// How it really came out in the frame before: how far his legs were off the pose, and how close to the floor his head,
    /// hips and ankles got. For the log.
    /// </summary>
    private void Measure()
    {
        if (_told >= Tellable) return;
        var back = Quaternion.Inverse(_hips.rotation);
        _worst = Mathf.Max(_worst, Mathf.Max(Vector3.Angle(back * _thighL.up, _pose.ThighL * Vector3.up), Vector3.Angle(back * _thighR.up, _pose.ThighR * Vector3.up)));
        float floor = _tr.TransformPoint(_homeAt).y + 0.055f * _size;
        _lowest = Mathf.Min(_lowest, Mathf.Min(_head.position.y, _hips.position.y) - floor);
        _lowest = Mathf.Min(_lowest, Mathf.Min(_shinL.TransformPoint(0f, 0.406f, 0f).y, _shinR.TransformPoint(0f, 0.406f, 0f).y) - floor);
    }

    private void Tell()
    {
        Hits += _dodged;
        int shots = Mathf.Max(0, _ammo - Ammo);
        _ammo -= shots;
        float flinched = _flinched;
        _flinched = 0f;
        string took = _took > 0 ? $", hit {_took} times" : "";
        _took = 0;
        if (Now == AgentMove.Step) StepShots += shots;
        else if (Now == AgentMove.Roll) RollShots += shots;
        else JumpShots += shots;
        if (_told < Tellable)
        {
            _told++;
            string pose = $"in {_at:0.00} s; legs within {_worst:0} degrees of the pose, lowest joint {_lowest:0.00} m over the floor";
            string held = Now == AgentMove.Roll ? "" : Director.Find(Ec)?.HeldBack(flinched) ?? "; he wasn't in a fight";
            Plugin.L.LogInfo($"[{_label}] " + Now switch
            {
                AgentMove.Step => $"side stepped {_moved:0.0} m ({_why}), {shots} shots in it{took}, {pose}{held}{(Hiding ? Director.Find(Ec)?.AfterHiding() : "")}.",
                AgentMove.Roll => $"rolled {_moved:0.0} m ({_why}), {shots} shots in it ({_held} held back), {pose}; {_dodged} hits did nothing to him{Director.Find(Ec)?.AfterHiding()}.",
                AgentMove.Jump => $"jumped {_leap.Rise:0.0} m high and {Util.FlatDist(_leap.From, _leap.To):0.0} m across, {_leap.Fall:0.0} m down again ({_why}), you {_away:0.0} m away, " +
                                  $"{shots} shots in {_at:0.00} s{took}; animation {(_airState == JumpState ? "jump" : _airState == AirState ? "in the air" : "not the jump's")}{held}{(Hiding ? Director.Find(Ec)?.AfterHiding() : "")}.",
                _ => $"landed, {shots} more shots{took}, {pose}{held}.",
            } + (_told == Tellable ? " (No more of these lines.)" : ""));
        }
        _dodged = 0;
    }

    private static int _said;

    /// <summary>For the log: anything else about him.</summary>
    public void Say(string what)
    {
        if (_said++ < Tellable) Plugin.L.LogInfo($"[{_label}] {what}.{(_said == Tellable ? " (No more of these lines.)" : "")}");
    }
}

/// <summary>For the log: how the CIA agent spends a fight. A line for every 30 s of it, and one when he goes down.</summary>
internal sealed class AgentSpent
{
    private const int Tellable = 30, TellableWays = 16;
    private const float Every = 30f;
    private static int _told, _ways;

    private readonly string _label;
    private float _all, _behind, _looking, _going, _open, _reloading, _moves, _saw, _pinned, _since;
    private int _shots, _comes, _met, _duds;
    private readonly float[] _held = new float[HeldText.Length];

    /// <summary>In the order of <see cref="Held"/>.</summary>
    private static readonly string[] HeldText =
    {
        "firing", "busy (rolling, reloading, choosing cover...)", "getting his aim", "between two bursts", "his cover in front of his gun",
        "his gun not on you or something in front of it", "a friend in the way", "his gun not up yet", "his gun still turning", "empty",
    };

    public AgentSpent(string label) => _label = label;

    public void Shot(int n) => _shots += n;

    public void Add(Tac state, bool sees, bool pinned, bool move, float dt)
    {
        _all += dt;
        if (sees) _saw += dt;
        if (pinned) _pinned += dt;
        if (move) _moves += dt;
        else switch (state)
        {
            case Tac.InCover or Tac.Hold: _behind += dt; break;
            case Tac.Peek or Tac.Suppress: _looking += dt; break;
            case Tac.MoveToCover: _going += dt; break;
            case Tac.Reload: _reloading += dt; break;
            default: _open += dt; break;
        }
        if (_all >= Every) Tell(false);
    }

    /// <summary>He sees the player: is he firing, and if not, what keeps him from it?</summary>
    public void Sees(Held held, float dt) => _held[(int)held] += dt;

    /// <summary>He saw the player from his cover for a while, and didn't get to fire a single shot.</summary>
    public void Dud() => _duds++;

    /// <summary>He comes for the player.</summary>
    public void Comes(string why, float way)
    {
        _comes++;
        _since = Time.time;
        if (_ways < TellableWays) Plugin.L.LogInfo($"[{_label}] comes for you, {way:0} m on foot: {why}.");
    }

    /// <summary>That's how it ended.</summary>
    public void Came(string how)
    {
        if (how.StartsWith("he sees")) _met++;
        if (_ways++ < TellableWays) Plugin.L.LogInfo($"[{_label}] came for you for {Time.time - _since:0.0} s: {how}.{(_ways == TellableWays ? " (No more of these lines.)" : "")}");
    }

    public void Tell(bool down)
    {
        if (_all >= 3f && _told++ < Tellable)
            Plugin.L.LogInfo($"[{_label}] {_all:0} s of fighting{(down ? " until he went down" : "")}: {_shots} shots; waiting behind his cover {_behind:0.0} s, looking round it " +
                             $"{_looking:0.0} s, on his way to it {_going:0.0} s, out in the open {_open:0.0} s, dodging {_moves:0.0} s, reloading {_reloading:0.0} s. He saw you {_saw:0.0} s{Split()}, " +
                             $"your fire would have kept others down for {_pinned:0.0} s, he came for you {_comes} x ({_met} x he found you).{(_told == Tellable ? " (No more of these lines.)" : "")}");
        _all = _behind = _looking = _going = _open = _moves = _reloading = _saw = _pinned = 0f;
        _shots = _comes = _met = _duds = 0;
        Array.Clear(_held);
    }

    /// <summary>What he did in the time in which he saw the player, the longest first.</summary>
    private string Split()
    {
        var b = new StringBuilder();
        foreach (int i in Enumerable.Range(0, _held.Length).Where(i => _held[i] >= 0.05f).OrderByDescending(i => _held[i]))
            b.Append(b.Length == 0 ? " (" : ", ").Append(HeldText[i]).Append($" {_held[i]:0.0} s");
        if (b.Length > 0) b.Append(')');
        if (_duds > 0) b.Append($", gave up {_duds} places he saw you from but couldn't shoot");
        return b.ToString();
    }
}

/// <summary>
/// For the log: what the CIA agent noticed and what was in his way, for as long as he fights without a single move. A line for
/// every 10 s of that, and for what came before he went down.
/// </summary>
internal sealed class AgentLull
{
    private const int Tellable = 20;
    private static int _told;

    /// <summary>There are still lines to come, or someone wants to know right now, so it's worth finding out the details.</summary>
    public static bool Telling => _told < Tellable || Asked;
    public static bool Asked;

    public float Fought, Saw, Eyed, AimedAt, Reloading, Crouched, Leaning, Bent, AtCover, Paused;
    public int Misses, Hits, Shaken;
    /// <summary>How often he looked for something to roll behind and there wasn't anything.</summary>
    public int Bare;
    private int _bars, _noRoom;
    private string _blocked = "", _last = "", _bar = "";

    public void Clear()
    {
        Fought = Saw = Eyed = AimedAt = Reloading = Crouched = Leaning = Bent = AtCover = Paused = 0f;
        Misses = Hits = Shaken = Bare = _bars = _noRoom = 0;
        _blocked = _last = _bar = "";
    }

    /// <summary>Remembers what ended a way he could have gone. Always 0: no room.</summary>
    public float Blocked(string what, float after)
    {
        if (Telling) _blocked = $"{what} after {after:0.0} m";
        return 0f;
    }

    /// <summary>What was in the way just now.</summary>
    public string Last => _blocked;

    /// <summary>He'd have side stepped or jumped, but there was no room on either side.</summary>
    public void Full()
    {
        _noRoom++;
        _last = _blocked;
    }

    /// <summary>He'd have moved, or thought about it, but couldn't at all.</summary>
    public void Barred(string why, float fought = 0f)
    {
        Fought += fought;
        _bars++;
        _bar = why;
    }

    public void Tell(string label, bool down = false)
    {
        if (!down && Fought < 10f) return;
        if (_told < Tellable)
        {
            _told++;
            Plugin.L.LogInfo($"[{label}] {(down ? "went down" : "fights on")}, {Fought:0.0} s of fighting after his last side step or roll. In that time he saw " +
                             $"you {Saw:0.0} s; you looked his way {Eyed:0.0} s, right at him {AimedAt:0.0} s, reloaded {Reloading:0.0} s; {Misses} " +
                             $"bullets passed him, {Hits} hit him. He was crouched {Crouched:0.0} s, leaning {Leaning:0.0} s, not up yet {Bent:0.0} s, at " +
                             $"his cover {AtCover:0.0} s, waiting after a move {Paused:0.0} s; no room {_noRoom} times" +
                             $"{(_last.Length > 0 ? $" (last: {_last})" : "")}, nothing near to roll behind {Bare} times{(_bars > 0 ? $"; couldn't {_bars} times: {_bar}" : "")}; got over a hit without one {Shaken} times." + (_told == Tellable ? " (No more of these lines.)" : ""));
        }
        Clear();
    }
}
