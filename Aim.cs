using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace EnhancedCombatAI;

/// <summary>
/// What a squad is fighting: the transform the game gave it (EnemyController.currentTarget), resolved to the
/// character's root, chest and head, with its feet on the navmesh. The root's path over the last half second is kept,
/// so the mod knows how fast and which way the target moves, and where it was a moment ago (see <see cref="Predict"/>).
/// </summary>
internal sealed class TargetInfo
{
    private static readonly Dictionary<IntPtr, TargetInfo> Cache = new();

    public readonly Transform Raw;
    public readonly IntPtr Key;
    public Transform Root;
    public PlayerMovement Player;
    /// <summary>The enemy this is (null for the player and for anything else).</summary>
    public EnemyController Npc;
    private Transform _center, _head;
    /// <summary>The middle of the head as the head joint has it (see MiddleOf).</summary>
    private Vector3 _headMiddle;
    private CharacterController _cc;
    private HealthScript _hp;
    private float _gravity = -9.81f;

    /// <summary>
    /// Chest, middle of the head, the joint under it (the player's neck), feet and root now; Velocity = the root's over the last 0.1 s.
    /// </summary>
    public Vector3 Center, Head, Neck, Feet, RootPos, Velocity;
    public bool Grounded = true;
    private int _frame = -1;
    private float _nextFeet;
    private Vector3 _feetOffset = new(0f, -1.1f, 0f);

    // The root's path: one point a frame (at most one per 4 ms), so the 128 kept cover at least half a second.
    private const int PathCap = 128;
    private const float VelocityWindow = 0.1f;
    private readonly float[] _pathT = new float[PathCap];
    private readonly Vector3[] _pathP = new Vector3[PathCap];
    private readonly bool[] _pathG = new bool[PathCap];
    private int _pathN, _pathI = -1;

    private TargetInfo(Transform t)
    {
        Raw = t;
        Key = t.Pointer;
        Resolve();
    }

    public static TargetInfo Of(Transform t)
    {
        if (!Util.Alive(t)) return null;
        if (Cache.TryGetValue(t.Pointer, out var ti) && Util.Alive(ti.Raw)) return ti;
        if (Cache.Count > 200) Cache.Clear();
        ti = new TargetInfo(t);
        Cache[t.Pointer] = ti;
        return ti;
    }

    /// <summary>
    /// Still a threat: not dead, and (for another character) not lying knocked out. Enemies used to keep shooting at a
    /// body on the floor when the health they checked wasn't found next to its hitboxes (see Resolve).
    /// </summary>
    public bool Alive
    {
        get
        {
            if (!Util.Alive(Raw)) return false;
            if (!Util.Alive(_hp)) return true;
            if (_hp.dead) return false;
            return Player is not null || !_hp.unconcious;
        }
    }

    private Transform _view;

    /// <summary>The player's view (its camera), for whether it's looking at someone.</summary>
    public Transform View
    {
        get
        {
            if (Util.Alive(_view) || Player is null) return _view;
            try
            {
                var pivot = Player.camPivot;
                var cam = Util.Alive(pivot) && Util.Alive(pivot.AttachedCam) ? pivot.AttachedCam : Player.maincam;
                _view = Util.Alive(cam) ? cam.transform : null;
            }
            catch
            {
                _view = null;
            }
            return _view;
        }
    }

    /// <summary>How squarely the player looks at <paramref name="p"/>: 1 = straight at it, 0 = sideways, -1 = away (or no player).</summary>
    public float LookDot(Vector3 p)
    {
        var v = View;
        if (!Util.Alive(v)) return -1f;
        var d = p - v.position;
        float m = d.magnitude;
        return m < 0.01f ? 1f : Vector3.Dot(v.forward, d / m);
    }

    /// <summary>The player is reloading.</summary>
    public bool Reloading
    {
        get
        {
            if (Player is null) return false;
            try
            {
                var ps = Player.playerShoot;
                if (!Util.Alive(ps)) return false;
                return ps.reloading || (Util.Alive(ps.AttachedGun) && ps.AttachedGun.reloading);
            }
            catch
            {
                return false;
            }
        }
    }

    private void Resolve()
    {
        Root = Raw;
        var t = Raw;
        string how = "the transform itself";
        for (int i = 0; i < 10 && t is not null; i++, t = t.parent)
        {
            var pm = t.GetComponent<PlayerMovement>();
            if (Util.Alive(pm))
            {
                Player = pm;
                Root = t;
                _cc = pm.attachedCC;
                how = "the player";
                break;
            }
            var hb = t.GetComponent<HitBoxes>();
            if (Util.Alive(hb))
            {
                Root = t;
                if (Util.Alive(hb.centerOfMass)) _center = hb.centerOfMass;
                if (Util.Alive(hb.head)) _head = hb.head;
                _hp = t.GetComponent<HealthScript>();
                how = "a character's hitboxes";
                break;
            }
        }
        if (Player is not null)
        {
            // The player's body has hitboxes too: use its chest and head when they're there.
            var hb = Player.GetComponentInChildren<HitBoxes>();
            if (Util.Alive(hb))
            {
                if (Util.Alive(hb.centerOfMass)) _center = hb.centerOfMass;
                if (Util.Alive(hb.head)) _head = hb.head;
            }
            _hp = Player.GetComponent<HealthScript>();
        }
        if (Player is null)
        {
            try
            {
                var ec = Raw.GetComponentInParent<EnemyController>();
                if (!Util.Alive(ec) && Util.Alive(Root)) ec = Root.GetComponentInChildren<EnemyController>();
                if (Util.Alive(ec)) Npc = ec;
                // Another character's health isn't always next to its hitboxes: its EnemyController knows where it is.
                if (!Util.Alive(_hp) && Util.Alive(ec) && Util.Alive(ec.health)) _hp = ec.health;
            }
            catch { }
        }
        if (Util.Alive(_head)) _headMiddle = MiddleOf(_head);
        // The player falls at twice Physics.gravity (PlayerMovement.Update: vSpeedVal += gravity.y * 2 * deltaTime).
        _gravity = Physics.gravity.y * (Player is not null ? 2f : 1f);
        Util.InfoOnce("target:" + how, $"Targets: '{Raw.name}' resolved through {how} (root '{Root.name}', chest " +
                                         $"{(_center is not null ? _center.name : "estimated")}, head {(_head is not null ? _head.name : "estimated")}" +
                                         (Util.Alive(_head) ? $", its middle {(_head.TransformPoint(_headMiddle) - _head.position).magnitude:0.00} m from that joint)." : ")."));
    }

    /// <summary>
    /// What the game calls the head is the joint under it; the player's is her neck, 18 cm below the middle of her head. With only her
    /// head over a wall they looked for her inside the wall. The middle of the head is that of its hitbox.
    /// </summary>
    private static Vector3 MiddleOf(Transform head)
    {
        try
        {
            var box = head.GetComponent<Collider>();
            if (!Util.Alive(box)) return Vector3.zero;
            if (box.TryCast<SphereCollider>() is { } ball) return ball.center;
            if (box.TryCast<CapsuleCollider>() is { } capsule) return capsule.center;
            if (box.TryCast<BoxCollider>() is { } cube) return cube.center;
        }
        catch (Exception e) { Util.Warn("head", e); }
        return Vector3.zero;
    }

    public void Refresh()
    {
        if (_frame == Time.frameCount) return;
        _frame = Time.frameCount;
        if (!Util.Alive(Raw)) return;

        if (Util.Alive(_center)) Center = _center.position;
        else if (Util.Alive(_cc)) Center = _cc.transform.TransformPoint(_cc.center);
        else Center = Raw.position + (Player is not null ? Vector3.up * 1f : Vector3.zero);

        if (Util.Alive(_head))
        {
            Neck = _head.position;
            Head = _head.TransformPoint(_headMiddle);
        }
        else Head = Neck = Center + Vector3.up * (Util.Alive(_cc) ? _cc.height * 0.38f : 0.6f);

        float now = Time.time;
        if (now >= _nextFeet)
        {
            _nextFeet = now + 0.2f;
            if (NavMesh.SamplePosition(Center, out NavMeshHit hit, 2.5f, NavMesh.AllAreas)) _feetOffset = hit.position - Center;
        }
        Feet = Center + _feetOffset;

        // The root moves smoothly (the chest bobs with every step); the player's is the CharacterController the game moves.
        RootPos = Util.Alive(_cc) ? _cc.transform.position : Util.Alive(Root) ? Root.position : Center;
        // Off the ground and not hanging on a ledge (the game's gravity skips ledge grabs too) = falling.
        Grounded = !Util.Alive(Player) || Player.IsOnGround || Player.LedgeGrab;
        Record(now, RootPos, Grounded);
        Velocity = VelocityAt(now, out _);
    }

    /// <summary>
    /// Where to aim at a point on the target (given at its pose now, e.g. its chest) for a shooter whose picture of the
    /// target is <paramref name="delay"/> seconds old, as a person's eyes and hands lag behind what happens. It
    /// carries the target on from where it saw it, at the speed and in the direction it saw
    /// then (falling, while in the air), to where it will be when the bullet arrives. The game's guns hit the instant
    /// they fire, so that's now: at a steady run the prediction is spot on, and a change of direction beats it for
    /// about <paramref name="delay"/>.
    /// </summary>
    public Vector3 Predict(Vector3 point, float delay)
    {
        if (_pathN < 2) return point;
        float now = Time.time;
        float seenAt = Mathf.Max(now - Mathf.Clamp(delay, 0f, 0.5f), OldestTime);
        var p = PosAt(seenAt, out bool grounded);
        float ahead = now - seenAt; // + the bullet's flight time, which is 0 for the game's hitscan guns
        if (ahead > 0f)
        {
            var v = VelocityAt(seenAt, out float span);
            if (span > 0f)
            {
                if (!grounded) v.y += _gravity * span * 0.5f; // an average over the window is the speed at its middle
                var d = v * ahead;
                if (!grounded) d.y += 0.5f * _gravity * ahead * ahead;
                d.y = Mathf.Clamp(d.y, -1.5f, 1.5f);
                p += d;
            }
        }
        return point + (p - RootPos);
    }

    /// <summary>The root's average velocity over the 0.1 s up to time t; span = how long that really was (0 = unknown).</summary>
    public Vector3 VelocityAt(float t, out float span)
    {
        span = 0f;
        if (_pathN < 2) return Vector3.zero;
        float t2 = Mathf.Clamp(t, OldestTime, _pathT[_pathI]);
        float t1 = Mathf.Max(OldestTime, t2 - VelocityWindow);
        if (t2 - t1 < 0.03f) return Vector3.zero;
        span = t2 - t1;
        return (PosAt(t2, out _) - PosAt(t1, out _)) / span;
    }

    private float OldestTime => _pathN == 0 ? Time.time : _pathT[(_pathI - _pathN + 1 + PathCap) % PathCap];

    private void Record(float now, Vector3 p, bool grounded)
    {
        if (_pathN > 0)
        {
            float dt = now - _pathT[_pathI];
            if (dt >= 0f && dt < 0.004f) return;
            float max = 40f * dt + 0.5f;
            // A gap (no one was fighting it), a reload or a teleport/respawn: start the path over.
            if (dt < 0f || dt > 0.5f || (p - _pathP[_pathI]).sqrMagnitude > max * max) _pathN = 0;
        }
        _pathI = (_pathI + 1) % PathCap;
        _pathT[_pathI] = now;
        _pathP[_pathI] = p;
        _pathG[_pathI] = grounded;
        if (_pathN < PathCap) _pathN++;
    }

    /// <summary>Where the root was at time t: in between two points of the path, or its oldest point before that.</summary>
    private Vector3 PosAt(float t, out bool grounded)
    {
        if (_pathN == 0)
        {
            grounded = Grounded;
            return RootPos;
        }
        int i = _pathI;
        if (t >= _pathT[i])
        {
            grounded = _pathG[i];
            return _pathP[i];
        }
        for (int k = 1; k < _pathN; k++)
        {
            int j = (i + PathCap - 1) % PathCap;
            if (t >= _pathT[j])
            {
                float span = _pathT[i] - _pathT[j];
                float u = span > 1e-5f ? (t - _pathT[j]) / span : 1f;
                grounded = u < 0.5f ? _pathG[j] : _pathG[i];
                return Vector3.Lerp(_pathP[j], _pathP[i], u);
            }
            i = j;
        }
        grounded = _pathG[i];
        return _pathP[i];
    }
}

/// <summary>
/// Where a soldier points its gun: the target's chest (the head, when that's all it sees; the neck, for a settled sniper)
/// where it predicts the target to be (<see cref="TargetInfo.Predict"/>), plus an error that's large when it has just peeked
/// out, is moving or under fire, and shrinks as it settles. The error drifts smoothly (a person's aim wanders), it isn't
/// per-shot noise. Behind someone who moves the aim lags as well, by the gun's <see cref="Handling"/>. The gun's own spread comes on top.
/// </summary>
internal sealed class AimModel
{
    private readonly float _p1 = Util.Rand(0f, 6.28f), _p2 = Util.Rand(0f, 6.28f), _p3 = Util.Rand(0f, 6.28f), _p4 = Util.Rand(0f, 6.28f);
    private readonly float _p5 = Util.Rand(0f, 6.28f), _p6 = Util.Rand(0f, 6.28f);
    private readonly float _f = Util.Rand(0.85f, 1.2f);
    public float Since;

    public void Reset(float now) => Since = now;

    public Vector3 Point(TacSoldier s, Vector3 eye, Vector3 basePoint, Vector3 targetVel, bool suppress, out float radius)
    {
        float now = Time.time;
        var w = s.W;
        float dist = Vector3.Distance(eye, basePoint);
        float err = w.BaseErr + w.ErrPerM * dist;
        // Measured in game (1.0.5): at 30 m the aim point alone was 0.66 m off, mostly from these multipliers and the
        // moving-target term, so they're smaller now; a settled, calm rifleman is now about 0.17 m off at 30 m.
        float settle = 1f + 0.7f * Mathf.Exp(-(now - Since) / Mathf.Max(0.05f, Plugin.SettleTime.Value * s.SettleScale));
        // (In the CIA agent's side steps and jumps the game thinks he stands still. At a run he aims no better than in those.)
        float pace = Util.Alive(s.Agent) ? s.Agent.velocity.sqrMagnitude : 0f;
        float moving = s.Acro is { Busy: true } || (s.Agile && pace > 16f) ? 2f : pace > 0.36f ? 1.3f : 1f;
        float underFire = now - s.DamagedAt < 1.5f || s.Ec.suppressionTimer > 0f ? 1.15f : 1f;
        underFire = Mathf.Max(underFire, PinMeter.AimMul[s.PinTier]); // pinned down by the player's fire
        float skill = Mathf.Max(0.2f, Plugin.AimSkill.Value);
        radius = err * settle * moving * underFire / skill;
        if (suppress) radius = Mathf.Max(radius * 1.2f, 0.45f);

        // Slow drift: the game turns the body toward this point with some lag, so a fast-wandering point is missed by more.
        float t = now * _f;
        float nx = Mathf.Sin(t * 0.9f + _p1) * 0.6f + Mathf.Sin(t * 2.1f + _p2) * 0.4f;
        float ny = Mathf.Sin(t * 0.7f + _p3) * 0.6f + Mathf.Sin(t * 1.8f + _p4) * 0.4f;
        var fwd = basePoint - eye;
        if (fwd.sqrMagnitude < 1e-4f) fwd = s.Tr.forward;
        fwd.Normalize();
        var right = Vector3.Cross(Vector3.up, fwd);
        if (right.sqrMagnitude < 1e-4f) right = s.Tr.right;
        right.Normalize();
        var up = Vector3.Cross(fwd, right);
        // No lead here any more: basePoint is already where the target is predicted to be. (Up to 1.1.0 this added
        // 0.16 s of velocity, which put the aim 1.7 m in front of a player running at 10.5 m/s.)
        var point = basePoint + (right * nx + up * (ny * 0.75f)) * radius;
        // But it doesn't keep up with someone who moves across its line of fire, the less so the heavier the gun and the further
        // away they are: the aim falls behind them, catches up and falls behind again.
        var across = targetVel - fwd * Vector3.Dot(targetVel, fwd);
        float theirs = across.magnitude;
        if (theirs > 0.3f)
        {
            float share = 0.45f + 0.55f * (Mathf.Sin(t * 3.1f + _p5) * 0.6f + Mathf.Sin(t * 5.3f + _p6) * 0.4f); // -0.1 to 1
            point -= across / theirs * (w.Handling.Behind(theirs, dist) * share * Plugin.MovingTarget.Value / skill);
        }
        return point;
    }
}
