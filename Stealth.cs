using System;
using System.Collections.Generic;
using UnityEngine;

namespace EnhancedCombatAI;

/// <summary>
/// [Stealth]: how enemies notice the player.
///
/// The game (read from the disassembly, AIController.calculateThreat): light on Marie x distance x view cone x the share
/// of her body in sight, and anything at or below 0.2 counts as nothing at all. So in shadow she's invisible however she
/// moves, someone peeking with only the head out is never noticed, past 25 m only half the body is counted, and more
/// than 10 m above or below the line of sight there's nothing. Movement and what's behind her don't count.
///
/// After the game's own calculation this one is made (StealthModel) and the HIGHER of the two is used: enemies never see
/// less than in the base game. The exceptions: with thermoptic camo the game's value stands, and an enemy right behind a
/// wall (under 1.5 m the game doesn't check for one) no longer sees through it.
/// </summary>
internal static class Stealth
{
    /// <summary>What an enemy's suspicion comes from (for the log).</summary>
    private enum Cause
    {
        Sight,
        Others,
        Shout,
        Noise,
        Shots,
        Gunfire,
        Hit,
        Body,
        Script,
    }

    private static readonly string[] CauseText =
    {
        "seeing you", "seeing someone else", "its squad's shout", "noise", "your shots", "a squadmate's gunfire", "getting hit",
        "a dead body", "the game's scripts",
    };

    /// <summary>What one enemy last made of the player.</summary>
    private sealed class Eye
    {
        public float BehindAt = -99f, Behind;
        public float LogAt;
        public bool Noticed, Sure;
        public float HurtAt = -99f, BodyAt = -99f; // you hit it, it learned of a body
        public float ToldAt = -99f; // its squad told it where you are
        public float FoughtAt = -99f; // it was fighting you, or you hit it
        public float FellAt = -99f; // the last hard landing or roll of yours it has dealt with (_fellAt then)
        /// <summary>Its suspicion as far as it's accounted for, and what it came from since it was last calm.</summary>
        public float Level;
        public readonly float[] From = new float[CauseText.Length];
        public float NoticedAt = -99f; // the first time it saw you since then
        // Its last look at you.
        public StealthModel.View Look;
        public float LookAt = -99f, Game, Mine;
        public wardencontrollerREAL Warden; // the script only Wardens have
    }

    /// <summary>One lamp near the player.</summary>
    private struct Lamp
    {
        public lightDetector Det;
        public Vector3 Pos;
        public float Range, Skip;
        public bool Spot, Area, NoShadow, Cookie;
    }

    // By instance id, not by address: something new can get the address of something that's gone.
    private static readonly Dictionary<int, Eye> Eyes = new();
    private static readonly List<Lamp> Lamps = new();
    private static readonly Vector3[] Points = new Vector3[6];
    private static readonly float[] Weight = { 0.2f, 0.3f, 0.12f, 0.12f, 0.16f, 0.1f };
    private static readonly float[] Ring = new float[6];

    /// <summary>What makes a noise: her steps (and everyone else's), her jump, a gun, a blast, or anything else.</summary>
    private enum Kind
    {
        Other,
        Steps,
        Jump,
        Shot,
        Blast,
    }

    private static readonly Dictionary<int, (Kind Kind, FootStep Foot)> Noises = new(); // by instance id too

    /// <summary>How her body got on the floor.</summary>
    private enum Down
    {
        /// <summary>A hard landing.</summary>
        Hard,

        /// <summary>A hard landing she rolled out of in time (Dodge mod).</summary>
        Saved,

        /// <summary>A roll on the ground (Dodge mod).</summary>
        Roll,

        /// <summary>The roll after a dolphin dive that didn't end in a hard landing (Dodge mod).</summary>
        DiveRoll,
    }

    /// <summary>Seconds a hard landing or a roll is there to be heard. The game keeps a noise for at least half a second.</summary>
    private const float FallLasts = 1f;
    /// <summary>Seconds until she's back on her feet when she rolls out of a landing (Dodge mod).</summary>
    private const float RollLasts = 0.7f;
    private static LightController _lc;
    private static TargetInfo _player;
    private static PlayerMovement _pm;
    private static float _lampsAt = -99f, _ringAt, _speed, _speedAt, _shotAt = -99f, _flash;
    private static int _ringNext;
    private static Vector3 _ringPos;
    // For the debug line and the log.
    private static float _light, _around, _nearest, _nearestAt = -99f, _nearestRange, _best, _bestAt = -99f, _stepRange, _stepAt = -99f, _bangRange, _bangAt = -99f;
    // The last time her body was on the floor: how, when, and how far it's heard.
    private static Down _down;
    private static float _fellAt = -99f, _fallRange, _floor = 1f; // _floor = how loud the floor of her last step is
    private static bool _logFall;
    private static int _logged, _sureLogged, _heardLogged, _fallsLogged, _rollsLogged, _divesLogged, _gunState = -1;
    private static IntPtr _gun;

    public static bool On => Plugin.Enabled.Value && Plugin.StealthOn.Value;

    /// <summary>A suppressor quietens a shot for enemies too, not only for you.</summary>
    private static bool Suppressors => On && Plugin.StealthSuppressors.Value;

    /// <summary>
    /// How much of a shot's bang and flash gets out, 0-1, by the numbers Shoot.Fire works with: 1 without a suppressor, 0
    /// with a built-in one or a cool one on the muzzle. That one lets more and more out as it heats up (30 quick shots: all).
    /// </summary>
    private static float Through(Shoot gun)
    {
        if (!Util.Alive(gun)) return 1f;
        var can = gun.currentSilencer;
        if (!Util.Alive(can)) return gun.internallySuppressed ? 0f : 1f;
        float f = Mathf.Clamp01(1f - can.currentSoundReduction);
        return f <= 0.1f ? 0f : f; // up to here the game makes no noise at all
    }

    /// <summary>The gun is quiet enough that a shot of it doesn't give away where it came from.</summary>
    public static bool Quiet(Shoot gun) => Suppressors && Through(gun) < StealthModel.Gunshot;

    /// <summary>The player's gun went off (every player bullet).</summary>
    public static void PlayerFired(Shoot gun)
    {
        _bulletFrame = Time.frameCount;
        float now = Time.time, through = Suppressors ? Through(gun) : 1f;
        if (through >= Flash(now))
        {
            _flash = through;
            _shotAt = now;
        }
        if (!On || !Util.Alive(gun)) return;
        Silenced(gun);
        var effects = gun.muzzleFlashManager;
        var s = effects is null ? null : effects.lastAISoundSource;
        float game = Util.Alive(s) ? Reach(s) : 0f;
        _bangRange = game * through;
        _bangAt = now;
        // Once per gun and state of its suppressor: how far enemies hear it.
        bool can = Util.Alive(gun.currentSilencer);
        int state = (through <= 0f ? 0 : through < StealthModel.Gunshot ? 1 : 2) + (can ? 3 : 0);
        if (state == _gunState && gun.Pointer == _gun) return;
        _gunState = state;
        _gun = gun.Pointer;
        string name = gun.gameObject.name;
        string how = can ? $"suppressor, {through * 100f:0}% of the noise gets out" : gun.internallySuppressed ? "built-in suppressor" : "no suppressor";
        Util.InfoOnce($"shot-{name}-{state}", $"Stealth: your '{name}' ({how}): enemies hear its shots up to {_bangRange:0} m away " +
                                              $"(base game {(can && through <= 0f ? 0f : game):0} m){(through < StealthModel.Gunshot ? ", not through walls" : "")}.");
    }

    private static int _silencedFrame = -1;

    /// <summary>
    /// With a cool suppressor on the muzzle the game makes no noise at all (with a built-in one it makes one that nobody hears,
    /// see ForBlind). The Topielecs hear a little of both. Once per shot: a shell has several pellets.
    /// </summary>
    private static void Silenced(Shoot gun)
    {
        if (!Util.Alive(gun.currentSilencer) || Through(gun) > 0f || _silencedFrame == Time.frameCount) return;
        _silencedFrame = Time.frameCount;
        var n = new Noise { What = SilencedShot, At = gun.transform.position, Range = StealthModel.BlindSilenced, Muddle = StealthModel.BlindMuddle, Speed = -1f, Hers = true };
        Topielec.Listen(n, 0, gun.transform);
    }

    private const string SilencedShot = "a silenced shot";
    private static int _bulletFrame = -1;
    internal const string Jumped = "a jump", Reloaded = "a reload";

    /// <summary>What's left of the muzzle flash of her last shot: it's seen for a moment after it.</summary>
    private static float Flash(float now) => now - _shotAt < 1.2f ? _flash : 0f;

    /// <summary>The player hit this enemy.</summary>
    public static void Hurt(EnemyController ec)
    {
        if (!On) return;
        var e = Known(ec);
        e.HurtAt = e.FoughtAt = Time.time;
    }

    /// <summary>A squadmate's shout told this enemy where the player is (Alarm). True if that's news to it.</summary>
    public static bool Told(EnemyController ec)
    {
        var e = Known(ec);
        float now = Time.time;
        bool news = now - e.ToldAt > 10f;
        e.ToldAt = now;
        return news;
    }

    /// <summary>It found a body, or its squad told it of one (Alarm).</summary>
    public static void Body(EnemyController ec) => Known(ec).BodyAt = Time.time;

    /// <summary>A squadmate's gunfire made it more suspicious (Alarm).</summary>
    public static void Gunfire(EnemyController ec, float more) => Count(Known(ec), Cause.Gunfire, more);

    private static Eye Known(EnemyController ec)
    {
        int id = ec.GetInstanceID();
        if (Eyes.TryGetValue(id, out var e)) return e;
        if (Eyes.Count > 1000) Eyes.Clear();
        return Eyes[id] = new Eye { Level = ec.suspicionLevel, Warden = ec.GetComponent<wardencontrollerREAL>() };
    }

    // ------------------------------------------------------------------ its suspicion

    /// <summary>
    /// EnemyController.Update prefix. Whatever was added since its last update and isn't accounted for yet was a hit, a body
    /// or one of the game's scripts.
    /// </summary>
    public static void Before(EnemyController ec)
    {
        if (!On) return;
        var e = Known(ec);
        float now = Time.time, level = ec.suspicionLevel;
        Count(e, now - e.HurtAt < 1f ? Cause.Hit : now - e.BodyAt < 1f ? Cause.Body : Cause.Script, level - e.Level);
        e.Level = level;
        CalmNerves(e, level);
    }

    /// <summary>
    /// A Warden's nerves: its script (wardencontrollerREAL.FixedUpdate) adds 0.2 to its suspicion every 24 or 44 s, out of
    /// nothing, and makes it look around. A calm one is itself again after a while. But on top of a noise or a squadmate's
    /// gunfire it was enough for an attack on someone it couldn't see. So one that's suspicious already gets no more of it:
    /// the timer (1 less every physics step, 50 a second) starts over just before it runs out.
    /// </summary>
    private static void CalmNerves(Eye e, float level)
    {
        var w = e.Warden;
        if (w is null || level <= 0.05f || !Util.Alive(w) || w.sustimer > 25f) return;
        w.sustimer = w.oldsus;
        w.spergtimer = 0; // the script does this too then: how many of its wild shots it has fired
        Util.InfoOnce("nerves", $"Stealth: '{w.gameObject.name}' is suspicious already ({level:0.00}): its nerves (the game adds {w.setsusto:0.0} every " +
                                $"{w.oldsus / 50f:0} s) don't add to it.");
    }

    /// <summary>EnemyController.Update postfix: what it sees was added just now (its squad's shout comes in the same way).</summary>
    public static void After(EnemyController ec)
    {
        if (!On) return;
        var e = Known(ec);
        float now = Time.time, level = ec.suspicionLevel, more = level - e.Level;
        if (more > 0f)
        {
            var why = !Allies.IsPlayer(ec.currentTarget) ? Cause.Others : now - e.ToldAt < 0.3f ? Cause.Shout : Cause.Sight;
            Count(e, why, more);
            if (why == Cause.Sight && e.NoticedAt < 0f) e.NoticedAt = now;
        }
        e.Level = level;
        if (level <= 0f)
        {
            // Calm again.
            e.Sure = false;
            e.NoticedAt = -99f;
            Array.Clear(e.From, 0, e.From.Length);
        }
        else if (level >= 0.6f && !e.Sure && !Allies.FightsOthers(ec))
        {
            e.Sure = true;
            Explain(ec, e, now);
        }
    }

    private static void Count(Eye e, Cause why, float more)
    {
        if (more <= 0f) return;
        e.From[(int)why] += more;
        e.Level += more;
    }

    // ------------------------------------------------------------------ the game's sight check

    /// <summary>AIController.calculateThreat postfix, for the player only.</summary>
    public static float Notice(AIController ai, EnemyController ec, Transform eyes, Transform target, float ahead, float distance, float game)
    {
        if (!On || !Util.Alive(ec) || !Util.Alive(eyes)) return game;
        if (!Hostile(ec)) return game; // the game drops the value anyway
        float now = Time.time, alert = Alert(ec, now);
        // SightRange is for fights: until then the base game's part of it sees as far as in the base game.
        if (alert < 1f) game = StealthModel.Unstretched(game, distance, Sight.Own(ec), ec.sightRange);
        if (distance > 1.5f && ahead <= 0.5f) return game; // behind it

        var ti = Player(target);
        if (ti == null) return game;
        Rays.Init(ec);
        var eye = eyes.position;
        float share = Share(ai, eye, ti);

        if (distance < 1.5f)
        {
            // The game doesn't look for a wall this close: someone on the other side of one "saw" you.
            if (share <= 0f && Rays.Blocked(eye, ti.Center, out _) && Rays.Blocked(eye, ti.Head, out _)) return 0f;
            return game;
        }
        if (share <= 0f || Camo(ai.lightcontrol)) return game;

        var v = Look(ai.lightcontrol, ec, eye, ti, share, distance, alert, now);
        v.Side = Mathf.Acos(Mathf.Clamp(ahead / Mathf.Max(0.1f, Util.FlatDist(eye, ti.Center)), -1f, 1f)) * Mathf.Rad2Deg;
        float mine = StealthModel.Threat(v);
        Remember(ec, v, game, mine, now);
        return Mathf.Max(game, mine);
    }

    /// <summary>The same test as in AIController.checkCone.</summary>
    public static bool Hostile(EnemyController ec)
    {
        if (!ec.friendly || ec.squadHatesPlayer) return true;
        var zones = ec.hostileZones;
        return zones != null && zones.Count > 0;
    }

    // ------------------------------------------------------------------ in a fight

    /// <summary>
    /// A soldier has a clear line to the player: can it make her out? Used in a fight, where a clear line used to be
    /// enough for good, however dark it was. Some slack while it already sees her, so she doesn't flicker at the edge.
    /// </summary>
    public static bool MakesOut(EnemyController ec, Vector3 eye, TargetInfo ti, bool already, float now)
    {
        var lc = Controller();
        if (lc is null) return true;
        if (Camo(lc)) return Flash(now) >= 0.5f;
        Track(ti, now);
        var v = Look(lc, ec, eye, ti, 1f, Vector3.Distance(eye, ti.Center), 1f, now);
        return v.Distance <= StealthModel.Range(v) * (already ? 1.25f : 1f);
    }

    // ------------------------------------------------------------------ what it has to go on

    private static StealthModel.View Look(LightController lc, EnemyController ec, Vector3 eye, TargetInfo ti, float share, float distance, float alert, float now)
    {
        _light = Util.Alive(lc) ? Mathf.Clamp01(lc.LerpedAttenuation) : 1f;
        Surroundings(lc, ti, now);
        var e = Known(ec);
        float behind = _around;
        // Bright enough already: what's behind her makes no difference.
        if (Plugin.StealthBacklight.Value && _light < 0.6f)
        {
            if (now - e.BehindAt > 0.4f)
            {
                e.BehindAt = now;
                e.Behind = Backdrop(lc, eye, ti);
            }
            behind = Mathf.Max(behind, e.Behind);
        }
        var to = ti.Center - eye;
        float flat = Mathf.Sqrt(to.x * to.x + to.z * to.z);
        return new StealthModel.View
        {
            Distance = distance,
            Light = _light,
            Behind = behind,
            Speed = _speed,
            Crouched = Crouched(ti),
            Share = share,
            Elevation = Mathf.Atan2(to.y, Mathf.Max(0.01f, flat)) * Mathf.Rad2Deg,
            Alert = alert,
            SightRange = Mathf.Max(30f, ec.sightRange),
            Difficulty = Plugin.StealthDifficulty.Value,
            Flash = Flash(now),
        };
    }

    private static bool Crouched(TargetInfo ti) => Util.Alive(ti.Player) && ti.Player.isCrouched;

    /// <summary>
    /// How much it's on the lookout for the player: 1 = fighting her, 0.5 = looking for her or fighting someone else, 0 =
    /// calm. One that's only uneasy (suspicion up to 0.2, like a Warden's nerves) sees like a calm one. After a fight or a
    /// hit it still knows where to look for a while, so it doesn't go blind the moment she's behind something.
    /// </summary>
    private static float Alert(EnemyController ec, float now)
    {
        var e = Known(ec);
        float alert = 0.5f * Mathf.InverseLerp(0.2f, 0.4f, ec.suspicionLevel);
        switch (ec.status)
        {
            case EnemyController.AIStatus.attacking:
            case EnemyController.AIStatus.sniping:
                if (Allies.FightsOthers(ec)) break;
                e.FoughtAt = now;
                return 1f;
            case EnemyController.AIStatus.checkingout:
            case EnemyController.AIStatus.searching:
            case EnemyController.AIStatus.following:
            case EnemyController.AIStatus.checkingBody:
                alert = 0.5f;
                break;
        }
        float since = now - e.FoughtAt;
        return since < 20f ? Mathf.Max(alert, 1f - 0.5f * Mathf.InverseLerp(5f, 20f, since)) : alert;
    }

    private static TargetInfo Player(Transform target)
    {
        if (!Util.Alive(target)) return null;
        if (_player == null || !Util.Alive(_player.Raw) || _player.Raw.Pointer != target.Pointer)
        {
            var ti = TargetInfo.Of(target);
            if (ti == null || !Util.Alive(ti.Player))
            {
                Util.InfoOnce("stealth-player", $"Stealth: '{target.name}' is the player to the game, but not recognised here: the game's own sight is used.");
                return null;
            }
            _player = ti;
        }
        _player.Refresh();
        Track(_player, Time.time);
        return _player;
    }

    /// <summary>Her speed: up at once, down over about half a second (stopping for a moment doesn't hide the movement).</summary>
    private static void Track(TargetInfo ti, float now)
    {
        if (now < _speedAt) _speedAt = now; // the clock went back (new level)
        if (now == _speedAt) return;
        float dt = Mathf.Min(1f, now - _speedAt);
        _speedAt = now;
        _speed = Mathf.Max(ti.Velocity.magnitude, _speed - 12f * dt);
        if (_speed < 0.3f) _speed = 0f;
    }

    /// <summary>
    /// How much of her this enemy can see: rays to head, chest, both shoulders, hips and knees, through the same
    /// see-through surfaces as the game's own check (fences, grates).
    /// </summary>
    private static float Share(AIController ai, Vector3 eye, TargetInfo ti)
    {
        var side = Vector3.Cross(Vector3.up, Util.FlatDir(eye, ti.Center)) * 0.2f;
        Points[0] = ti.Head;
        Points[1] = ti.Center;
        Points[2] = ti.Center + side + Vector3.up * 0.15f;
        Points[3] = ti.Center - side + Vector3.up * 0.15f;
        Points[4] = Vector3.Lerp(ti.Center, ti.Feet, 0.35f);
        Points[5] = Vector3.Lerp(ti.Center, ti.Feet, 0.7f);
        float sum = 0f;
        for (int i = 0; i < Points.Length; i++)
        {
            var d = Points[i] - eye;
            float len = d.magnitude;
            if (len < 0.05f) return 1f;
            var hit = FootstepController.alphaRaycast(new Ray(eye, d / len), len, ai.raycastLayers, true);
            var col = hit.collider;
            if (Util.Alive(col) && hit.distance < len - 0.1f && !Util.IsUnder(col.transform, ti.Root)) continue;
            sum += Weight[i];
        }
        return Mathf.Clamp01(sum);
    }

    // ------------------------------------------------------------------ light around and behind her

    private static LightController Controller()
    {
        if (!Util.Alive(_lc)) _lc = UnityEngine.Object.FindObjectOfType<LightController>();
        return Util.Alive(_lc) ? _lc : null;
    }

    private static bool Camo(LightController lc)
    {
        if (!Util.Alive(lc)) return false;
        var c = lc.camo;
        return Util.Alive(c) && c.camoOn;
    }

    /// <summary>
    /// Light on the floor in a ring of 1.3 m round her, one spot every 0.05 s: a dark strip between two lit ones is no
    /// place to hide. Takes the average of the two brightest spots.
    /// </summary>
    private static void Surroundings(LightController lc, TargetInfo ti, float now)
    {
        if (!Plugin.StealthBacklight.Value || !Util.Alive(lc))
        {
            _around = 0f;
            return;
        }
        if (Mathf.Abs(now - _lampsAt) > 1f) FindLamps(lc, ti.Center, now);
        if (now < _ringAt && _ringAt - now < 1f) return;
        _ringAt = now + 0.05f;
        if ((ti.Center - _ringPos).sqrMagnitude > 100f) // teleported, new level
            for (int i = 0; i < Ring.Length; i++) Ring[i] = 0f;
        _ringPos = ti.Center;
        float a = _ringNext * Mathf.PI * 2f / Ring.Length;
        var p = ti.Feet + new Vector3(Mathf.Cos(a) * 1.3f, 0.2f, Mathf.Sin(a) * 1.3f);
        Ring[_ringNext] = Rays.Blocked(ti.Center, p, out _) ? 0f : LightAt(lc, p);
        _ringNext = (_ringNext + 1) % Ring.Length;
        float first = 0f, second = 0f;
        foreach (float l in Ring)
        {
            if (l > first)
            {
                second = first;
                first = l;
            }
            else if (l > second) second = l;
        }
        _around = (first + second) * 0.5f;
    }

    /// <summary>Light on whatever is behind her as this enemy sees her, up to 40 m on.</summary>
    private static float Backdrop(LightController lc, Vector3 eye, TargetInfo ti)
    {
        if (!Util.Alive(lc)) return 0f;
        var dir = (ti.Center - eye).normalized;
        var from = ti.Center + dir * 0.4f;
        if (!Rays.Blocked(from, from + dir * 40f, out float d)) return 0f; // open space: nothing to stand out against
        return LightAt(lc, from + dir * Mathf.Max(0f, d - 0.15f));
    }

    /// <summary>The lamps that can light something within 40 m of her.</summary>
    private static void FindLamps(LightController lc, Vector3 at, float now)
    {
        _lampsAt = now;
        Lamps.Clear();
        var all = lc.allDetectors;
        if (all == null) return;
        int n = all.Count;
        for (int i = 0; i < n && Lamps.Count < 200; i++)
        {
            var d = all[i];
            if (!Util.Alive(d) || d.muzzleFlash || !d.isActiveAndEnabled) continue;
            var pos = d.transform.position;
            float range = d.detectionRange;
            if ((pos - at).magnitude > range + 40f) continue;
            var lamp = d.targetLight;
            if (!Util.Alive(lamp) || !lamp.enabled) continue;
            Lamps.Add(new Lamp
            {
                Det = d, Pos = pos, Range = range, Skip = Mathf.Clamp(d.AttenuationRange, 0f, 10f),
                Spot = d.spotlight, Area = d.arealight, NoShadow = d.BakedNoShadows, Cookie = d.assignedCookie >= 0,
            });
        }
    }

    /// <summary>
    /// How bright a spot is, 0-1, added up the way the game does it for her body parts (LightController.calculateAttenuation):
    /// each lamp in range whose cone covers it and that nothing blocks.
    /// </summary>
    private static float LightAt(LightController lc, Vector3 p)
    {
        var sun = lc.directionalLight;
        if (Util.Alive(sun) && lc.directionalAngleSet && sun.gameObject.activeInHierarchy)
        {
            var dir = lc.directionalLightAngle;
            if (dir.sqrMagnitude > 0.01f && !Rays.Blocked(p + dir * 0.1f, p + dir * 200f, out _)) return 1f;
        }
        float sum = 0f;
        for (int i = 0; i < Lamps.Count && sum < 1f; i++)
        {
            var l = Lamps[i];
            var to = p - l.Pos;
            float dist = to.magnitude;
            if (dist >= l.Range || !Util.Alive(l.Det)) continue;
            if (l.Spot && !l.Area && !l.Det.checkAngle(p, l.Pos)) continue;
            if (!l.NoShadow && dist > l.Skip + 0.1f && Rays.Blocked(l.Pos + to * (l.Skip / dist), p, out _)) continue;
            // A lamp with a pattern reads its brightness from where the spot falls on it.
            if (l.Cookie && !l.Area) l.Det.projected = lc.projectedDetector(l.Det.transform, p, l.Det.spotangle);
            float a = l.Det.calculateAttenuation(dist);
            if (a > 0f) sum += a;
        }
        return Mathf.Clamp01(sum);
    }

    // ------------------------------------------------------------------ hearing

    private static FootStep _walker; // whose foot is coming down right now
    private static int _walkFrame = -1;

    /// <summary>
    /// Around FootStep.playFootstep (from Patches): a foot of this one comes down, and null when that's done. Her steps and her
    /// jump share one noise source (Player/.../PlayerSound), so the source alone doesn't tell which of the two it is.
    /// </summary>
    public static void Walks(FootStep f)
    {
        _walker = f;
        _walkFrame = f is null ? -1 : Time.frameCount;
    }

    /// <summary>
    /// What a noise is that's being made right now (inside AISoundSource.activateSound). A step is one because the game's step
    /// code is running; anything else from the source of her jumps is a jump, or a landing or roll of ours (Thud). That's
    /// noted for the enemies, who get to hear it a moment later (Hears).
    /// </summary>
    private static (Kind Kind, FootStep Foot) Made(AISoundSource s)
    {
        int id = s.GetInstanceID();
        if (_walker is not null && _walkFrame == Time.frameCount && Util.Alive(_walker))
        {
            var own = _walker.aisound;
            if (Util.Alive(own) && own.Pointer == s.Pointer)
            {
                if (!Landing(s, id)) Noises[id] = (Kind.Steps, _walker);
                return (Kind.Steps, _walker);
            }
        }
        var n = What(s);
        if (n.Kind == Kind.Steps && IsJump(s, id)) Noises[id] = n = (Kind.Jump, null);
        return n;
    }

    /// <summary>In the first second after a hard landing or a roll its noise covers the steps from the same source.</summary>
    private static bool Landing(AISoundSource s, int id) => Time.time - _fellAt < FallLasts && IsJump(s, id);

    private static (Kind Kind, FootStep Foot) What(AISoundSource s)
    {
        int id = s.GetInstanceID();
        if (Noises.TryGetValue(id, out var n)) return n;
        if (Noises.Count > 3000) Noises.Clear();
        var foot = s.GetComponent<FootStep>();
        if (Util.Alive(foot)) n = (Kind.Steps, foot);
        else if (Util.Alive(s.GetComponent<InHandParticle>())) n = (Kind.Shot, null); // only muzzle flashes have both
        else if (Util.Alive(s.GetComponent<Explosion>())) n = (Kind.Blast, null);
        else if (IsJump(s, id)) n = (Kind.Jump, null);
        else n = (Kind.Other, null);
        Noises[id] = n;
        return n;
    }

    /// <summary>The source of the noise the game makes when she jumps. (It's the one of her steps too: see Made.)</summary>
    private static bool IsJump(AISoundSource s, int id)
    {
        var pm = s.GetComponentInParent<PlayerMovement>();
        var jump = Util.Alive(pm) ? pm.jumpAISource : null;
        return Util.Alive(jump) && jump.GetInstanceID() == id;
    }

    /// <summary>How far a noise is heard in the game: as far as its sound clip reaches (AISoundSource.onStart).</summary>
    private static float Reach(AISoundSource s)
    {
        var a = s.source;
        return Util.Alive(a) ? a.maxDistance : s.range;
    }

    /// <summary>
    /// EnemyController.heardSound prefix: false = it doesn't hear it. The game sends one ray to a noise of yours; anything in
    /// the way only makes it a fifth as loud, and since a noise is added to the suspicion again and again while it lasts, a few
    /// steps behind a wall were enough for an attack. Here nothing of yours is heard through a wall, a closed door or a floor
    /// except gunshots and blasts, which stay as they are in the game. In the open a noise makes them come and look but not
    /// attack (limit, applied after the game's code by Heard). A shot is as loud as the suppressor lets it be: the game turns
    /// down only what you hear yourself. Only the Topielecs hear a jump (ForBlind); for the others its
    /// noise only stands for a hard landing or a roll (Thud).
    /// </summary>
    public static bool Hears(EnemyController ec, Transform source, ref float loudness, ref float limit, ref bool shot)
    {
        bool fell = Time.time - _fellAt < FallLasts;
        if (!On || Alarm.Passing || (loudness <= 0.005f && !fell) || !Util.Alive(source) || !Util.Alive(ec)) return true;
        var s = source.GetComponent<AISoundSource>();
        if (!Util.Alive(s) || s.faction != 0) return true; // not one of the player's noises
        var kind = What(s).Kind;
        if (kind == Kind.Jump)
        {
            if (fell) return HearsFall(ec, source, ref loudness, ref limit);
            Util.InfoOnce("jump", $"Stealth: jumps are silent to all but the Topielecs: '{ec.gameObject.name}' didn't hear you jump, " +
                                  $"{Vector3.Distance(ec.transform.position, source.position):0} m away.");
            return false;
        }
        if (loudness <= 0.005f) return true;
        shot = kind is Kind.Shot or Kind.Blast;
        if (kind == Kind.Shot && Suppressors)
        {
            float through = Mathf.Clamp01(s.volumeModifier);
            loudness *= through;
            if (loudness <= 0.005f) return false;
            shot = through >= StealthModel.Gunshot;
        }
        if (loudness <= ec.soundLoudness) return true; // the game drops it: it just heard something louder
        bool log = Plugin.ShowStealth.Value && _heardLogged < 1000;
        bool wall = (!shot || log) && Plugin.StealthWalls.Value && !Open(ec, source);
        if (log)
        {
            _heardLogged++;
            Plugin.L.LogInfo($"[stealth] '{ec.gameObject.name}' {(wall && !shot ? "doesn't hear" : "hears")} '{source.name}': " +
                             $"{Vector3.Distance(ec.transform.position, source.position):0.0} m of {s.range:0}{(wall ? ", behind a wall" : "")}, " +
                             $"loudness {loudness:0.000}, suspicion {ec.suspicionLevel:0.00}");
        }
        if (wall && !shot)
        {
            Util.InfoOnce("wall", $"Stealth: walls work: '{ec.gameObject.name}' didn't hear '{source.name}' behind one, " +
                                  $"{Vector3.Distance(ec.transform.position, source.position):0} m away.");
            return false;
        }
        if (kind == Kind.Steps)
            Util.InfoOnce("step-heard", $"Stealth: '{ec.gameObject.name}' hears you walk, {Vector3.Distance(ec.transform.position, source.position):0} m away " +
                                        $"(this step is heard up to {s.range:0} m).");
        // Once it's sure of you (0.6) noises count as always.
        if (!shot && ec.suspicionLevel < 0.6f) limit = Mathf.Max(ec.suspicionLevel, StealthModel.NoiseLimit);
        return true;
    }

    /// <summary>
    /// She came down hard enough to get hurt: the game has just asked whether she can (PlayerMovement.CanTakeFallDamage, from
    /// Patches) and now plays the thud and her cry, but only for you to hear. If she rolled out of it in time (Dodge mod) it's
    /// quieter by the damage that saved her, and still a noise when she isn't hurt at all (<paramref name="hurts"/> = the
    /// game's answer).
    /// </summary>
    public static void Landed(PlayerMovement pm, bool hurts)
    {
        if (!On || Plugin.StealthFalls.Value <= 0f || !Util.Alive(pm) || pm.IsInAir) return;
        bool rolled = DodgeLink.LandingRoll(out float damage);
        if (!rolled)
        {
            // The game asks at other times too (in the air, for her implants).
            damage = pm.possibleDamage;
            if (!hurts || damage <= StealthModel.FallHurts || pm.verticalDistanceTraveled <= StealthModel.FallHeight) return;
        }
        if (Thud(pm, rolled ? Down.Saved : Down.Hard, StealthModel.FallRange(damage, Plugin.StealthFalls.Value), _fallsLogged++ < 10))
            Plugin.L.LogInfo($"Stealth: you {(rolled ? "rolled out of a hard landing" : "came down hard")} ({pm.verticalDistanceTraveled:0} m, " +
                             $"{damage:0} damage{(rolled ? " left" : "")}): enemies hear it up to {_fallRange:0} m away.");
    }

    /// <summary>
    /// Her body has just hit the floor in a roll (Dodge mod, from DodgeLink). On the ground it's as loud as a sprint on the floor
    /// of her last step. After a dolphin dive it's as loud as a hard landing rolled out of unhurt; if it was a hard landing, that
    /// has just been a noise of its own (Landed). A side step isn't heard.
    /// </summary>
    public static void Rolled(PlayerMovement pm, bool fromDive)
    {
        if (!On || !Util.Alive(pm)) return;
        if (fromDive && _down is Down.Hard or Down.Saved && Time.time - _fellAt < RollLasts) return;
        float range = fromDive ? StealthModel.FallRange(0f, Plugin.StealthFalls.Value) : StealthModel.RollRange(_floor, Plugin.StealthSteps.Value);
        if (range <= 0f) return;
        if (Thud(pm, fromDive ? Down.DiveRoll : Down.Roll, range, (fromDive ? _divesLogged++ : _rollsLogged++) < 10))
            Plugin.L.LogInfo($"Stealth: you rolled {(fromDive ? "out of a dive" : $"on the ground (floor {_floor:0.0})")}: " +
                             $"enemies hear it up to {_fallRange:0} m away.");
    }

    /// <summary>
    /// Her body on the floor as a noise for the game's list, made on the source of her jumps. How loud it is for whom is up to
    /// HearsFall: the game would go by what that source is playing at the moment, and this isn't played on it.
    /// </summary>
    /// <returns>True if it goes in the log (<paramref name="log"/>) and is there to be heard.</returns>
    private static bool Thud(PlayerMovement pm, Down how, float range, bool log)
    {
        var s = pm.jumpAISource;
        if (!Util.Alive(s)) return false;
        _pm = pm;
        _down = how;
        _fellAt = Time.time;
        _fallRange = range;
        _logFall = log;
        if (!s.started) s.onStart(); // sets the range: before this one, not after it
        s.range = range;
        s.activateSound(0);
        return log;
    }

    /// <summary>Does it hear her on the floor? Each of them only once per landing or roll. It's no attack: they come and look.</summary>
    private static bool HearsFall(EnemyController ec, Transform source, ref float loudness, ref float limit)
    {
        var e = Known(ec);
        if (e.FellAt == _fellAt) return false;
        float distance = Vector3.Distance(ec.transform.position, source.position);
        bool wall = !Open(ec, source), heard = !wall || !Plugin.StealthWalls.Value;
        loudness = StealthModel.FallLoudness(distance, _fallRange, wall);
        // Too far, or the game would drop it: it sees something, or has just heard something louder. It's asked again shortly.
        if (heard && (loudness <= 0.005f || loudness <= ec.soundLoudness || ec.suspicionRising)) return false;
        e.FellAt = _fellAt;
        if (_logFall)
            Plugin.L.LogInfo($"Stealth: '{ec.gameObject.name}' {(heard ? "hears" : "doesn't hear")} you {(_down >= Down.Roll ? "roll" : "come down")}, {distance:0} m away" +
                             $"{(wall ? ", behind a wall" : "")}{(heard ? $" (suspicion {ec.suspicionLevel:0.00}, {loudness:0.00} more)" : "")}.");
        if (heard && ec.suspicionLevel < 0.6f) limit = Mathf.Max(ec.suspicionLevel, StealthModel.NoiseLimit);
        return heard;
    }

    /// <summary>EnemyController.heardSound postfix: a noise alone doesn't take the suspicion past its limit (-1 = no limit).</summary>
    public static void Heard(EnemyController ec, Transform source, float before, float limit, bool shot)
    {
        if (!On) return;
        if (limit >= 0f && ec.suspicionLevel > limit) ec.suspicionLevel = limit;
        Count(Known(ec), shot ? Cause.Shots : Cause.Noise, ec.suspicionLevel - before);
    }

    /// <summary>
    /// AISoundSource.activateSound prefix. The game takes a noise's range from the reach of its sound clip. For her steps that
    /// was never set (500 m), so the whole level heard her walk: here it goes by speed and floor. For a shot it's the same
    /// with and without a suppressor: here it shrinks with what the suppressor lets out, which the game has just put into
    /// volumeModifier (Shoot.Fire). How loud a noise is within that and what else covers it stay the game's.
    /// </summary>
    public static void Sound(AISoundSource s, int faction)
    {
        if (!Util.Alive(s)) return;
        var (kind, foot) = Made(s);
        if (kind == Kind.Shot)
        {
            if (!s.started) s.onStart(); // sets the range: before this one, not after it
            if (Util.Alive(s.source)) s.range = Reach(s) * (Suppressors ? Mathf.Clamp01(s.volumeModifier) : 1f);
            if (faction != 0) Alarm.Shot(s.range, s.ThreatMultiplier);
            return;
        }
        if (kind == Kind.Jump && Time.time - _fellAt >= FallLasts) s.range = Reach(s); // the game's own again after a landing or roll
        if (kind != Kind.Steps || !Util.Alive(foot)) return;
        // Her movement script is there only for her own steps, and only some time after the level has started.
        var pm = foot.playerspeed;
        if (!Util.Alive(pm)) return;
        _pm = pm;
        if (On && Landing(s, s.GetInstanceID()))
        {
            _floor = foot.volumeModifier - 0.2f;
            return; // the landing stays as loud as it is
        }
        if (!s.started) s.onStart();
        float game = Reach(s), range = game;
        if (On)
        {
            var cc = pm.attachedCC;
            var v = Util.Alive(cc) ? cc.velocity : Vector3.zero;
            v.y = 0f;
            float floor = _floor = foot.volumeModifier - 0.2f; // the game stores the floor's value + 0.2
            range = StealthModel.StepRange(v.magnitude, floor, pm.isCrouched, Plugin.StealthSteps.Value);
            // Rolling out of a landing: if her legs are still running for a moment, that's no louder than the roll.
            if (_down is Down.Saved or Down.DiveRoll && Time.time - _fellAt < RollLasts) range = Mathf.Min(range, _fallRange);
            Util.InfoOnce("steps", $"Stealth: your steps are found (heard within {game:0} m in the game; first one {range:0} m at {v.magnitude:0.0} m/s, floor {floor:0.0}).");
        }
        _stepRange = range;
        _stepAt = Time.time;
        s.range = range;
    }

    /// <summary>What a noise is to a Topielec.</summary>
    internal struct Noise
    {
        public string What;
        /// <summary>Where it is: on the floor for steps and falls.</summary>
        public Vector3 At;
        public float Range;
        /// <summary>How fast whoever made it walks (steps only, else -1).</summary>
        public float Speed;
        /// <summary>A gunshot or a blast: walls don't stop it.</summary>
        public bool Loud;
        /// <summary>How far off it's looked for, in metres per metre of distance (silenced shots only).</summary>
        public float Muddle;
        public bool Person;
        /// <summary>Something breaks, falls or blows up there: nobody stands there because of it.</summary>
        public bool Thing;
        /// <summary>One of her bullets strikes there.</summary>
        public bool Bullet;
        public EnemyController By;
        /// <summary>The player made it.</summary>
        public bool Hers;
    }

    /// <summary>
    /// A noise has just started (AISoundSource.activateSound, after Sound has set its range): how far a Topielec hears it. False:
    /// nothing for its ears. <paramref name="faction"/> is whose it is: 0 = the player's, -1 = nobody's.
    /// </summary>
    internal static bool ForBlind(AISoundSource s, int faction, out Noise n)
    {
        n = new Noise { At = s.transform.position, Speed = -1f, What = "a noise", Hers = faction == 0 };
        if (!s.started) s.onStart(); // sets the range
        var (kind, foot) = Made(s);
        switch (kind)
        {
            case Kind.Shot:
                float through = Suppressors ? Mathf.Clamp01(s.volumeModifier) : 1f;
                n.What = "a shot";
                n.Range = s.range;
                n.Loud = through >= StealthModel.Gunshot;
                if (!n.Loud)
                {
                    n.What = SilencedShot;
                    n.Range = Mathf.Max(n.Range, StealthModel.BlindSilenced);
                    n.Muddle = StealthModel.BlindMuddle;
                }
                if (!n.Hers) n.By = Allies.ShooterOf(Alarm.Gun)?.Ec;
                break;
            case Kind.Blast:
                n.What = "a blast";
                n.Range = Mathf.Min(s.range, MostBlast);
                n.Loud = n.Thing = true;
                break;
            case Kind.Jump:
                if (Time.time - _fellAt >= FallLasts)
                {
                    // The game makes it when she pushes off; coming down is silent, unless it hurts (Thud).
                    n.What = Jumped;
                    n.Range = StealthModel.BlindJumpRange(Plugin.StealthSteps.Value);
                }
                else
                {
                    n.What = _down >= Down.Roll ? "a roll" : "a fall";
                    n.Range = _fallRange * StealthModel.BlindHears;
                }
                n.Person = true;
                Feet(s.transform, out n.At);
                break;
            case Kind.Steps:
                if (foot.silentStep) return false; // her implant for silent steps
                n.What = "steps";
                n.Person = true;
                float floor = Mathf.Max(0.3f, foot.volumeModifier - 0.2f); // the game stores the floor's value + 0.2
                var pm = foot.playerspeed;
                if (Util.Alive(pm))
                {
                    var cc = pm.attachedCC;
                    n.Speed = Util.Alive(cc) ? Util.Flat(cc.velocity).magnitude : 0f;
                    n.Range = StealthModel.BlindStepRange(n.Speed, floor, pm.isCrouched, Plugin.StealthSteps.Value);
                    if (pm.isCrouched) n.Speed = Mathf.Min(n.Speed, 3.5f);
                    if (_down is Down.Saved or Down.DiveRoll && Time.time - _fellAt < RollLasts) n.Range = Mathf.Min(n.Range, _fallRange * StealthModel.BlindHears);
                    Feet(s.transform, out n.At);
                }
                else
                {
                    n.By = s.GetComponentInParent<EnemyController>();
                    if (!Util.Alive(n.By)) return false;
                    var ag = n.By.agent;
                    n.Speed = Util.Alive(ag) ? Util.Flat(ag.velocity).magnitude : 0f;
                    n.Range = StealthModel.BlindStepRange(n.Speed, floor, false, 1f);
                    n.At = Allies.Of(n.By).Feet;
                }
                break;
            default:
                // (Many of these never had a reach set: 500 m.)
                n.Range = Mathf.Min(s.range, MostOther) * StealthModel.BlindHears;
                n.Thing = true;
                n.Bullet = n.Hers && _bulletFrame == Time.frameCount; // (Shoot.Fire makes it right after the shot)
                break;
        }
        return n.Range > 0.5f;
    }

    /// <summary>A blast is heard so far by a Topielec, and any other thing (dropped, broken, hit) so far, at most.</summary>
    private const float MostBlast = 150f, MostOther = 20f;

    /// <summary>
    /// Does a noise get to its ears without going through a wall, a closed door or a floor? Three lines from its head: to
    /// the middle of whoever made it, over low cover to head height (not through a ceiling), and low down. One free line is
    /// enough. What the game lets them see through (fences, grates) is no wall, and neither are people.
    /// </summary>
    private static bool Open(EnemyController ec, Transform source)
    {
        bool hers = Feet(source, out var at);
        return Open(ec, at, hers, source);
    }

    /// <summary>The same for a noise made at a place, or by someone standing there (<paramref name="person"/>).</summary>
    public static bool Open(EnemyController ec, Vector3 at, bool person, Transform source)
    {
        Rays.Init(ec);
        var hb = ec.hitBoxes;
        var ear = Util.Alive(hb) && Util.Alive(hb.head) ? hb.head.position : ec.transform.position + Vector3.up * 0.7f;
        var low = at + Vector3.up * 0.3f;
        float up = Rays.Blocked(low, low + Vector3.up * 1.4f, out float ceiling) ? Mathf.Max(0f, ceiling - 0.1f) : 1.4f;
        return Free(ear, low + Vector3.up * Mathf.Min(0.6f, up), source) ||
               (up > 0.6f && Free(ear, low + Vector3.up * up, source)) ||
               Free(ear, person ? low : at, source); // a dropped thing or a bullet hole: the very place
    }

    /// <summary>Where a noise comes from. For her own ones (steps, landing) that's her feet: true.</summary>
    private static bool Feet(Transform source, out Vector3 at)
    {
        at = source.position;
        var cc = Util.Alive(_pm) ? _pm.attachedCC : null;
        if (!Util.Alive(cc) || What(source.GetComponent<AISoundSource>()).Kind == Kind.Shot) return false;
        var b = cc.bounds;
        if (Util.FlatDist(at, b.center) > 0.5f || Mathf.Abs(at.y - b.center.y) > 2f) return false;
        at.y = b.min.y;
        return true;
    }

    private static bool Free(Vector3 from, Vector3 to, Transform source)
    {
        var d = to - from;
        float left = d.magnitude;
        if (left < 0.2f) return true;
        var dir = d / left;
        for (int i = 0; i < 6; i++)
        {
            if (!Physics.Raycast(from, dir, out RaycastHit hit, left, Rays.EnvMask, QueryTriggerInteraction.Ignore)) return true;
            var col = hit.collider;
            // There already, or it's the thing itself (a door, a crate).
            if (hit.distance > left - 0.1f || Util.IsUnder(col.transform, source)) return true;
            if (!Rays.IsCharacter(col))
            {
                var solid = FootstepController.alphaRaycast(new Ray(from, dir), hit.distance + 0.05f, Rays.EnvMask, true);
                if (Util.Alive(solid.collider)) return false;
            }
            float step = hit.distance + 0.1f; // on past it (from inside a collider a ray doesn't hit it again)
            from += dir * step;
            left -= step;
            if (left < 0.1f) return true;
        }
        return true;
    }

    // ------------------------------------------------------------------ debug

    private static void Remember(EnemyController ec, in StealthModel.View v, float game, float mine, float now)
    {
        if (now - _nearestAt > 0.5f || v.Distance <= _nearest)
        {
            _nearestAt = now;
            _nearest = v.Distance;
            _nearestRange = StealthModel.Range(v);
        }
        float result = Mathf.Max(game, mine);
        if (now - _bestAt > 0.5f || result >= _best)
        {
            _bestAt = now;
            _best = result;
        }
        var e = Known(ec);
        e.Look = v;
        e.LookAt = now;
        e.Game = game;
        e.Mine = mine;
        Util.InfoOnce("stealth", $"Stealth: working ({Lamps.Count} lamps near you at the first look).");
        if (!Plugin.ShowStealth.Value) return;
        bool noticed = result > StealthModel.GameCutoff;
        if (noticed == e.Noticed && (!noticed || now < e.LogAt)) return;
        e.Noticed = noticed;
        e.LogAt = now + 3f;
        if (_logged++ > 2000) return;
        Plugin.L.LogInfo($"[stealth] '{ec.gameObject.name}' {(noticed ? "notices you" : "no longer notices you")}: {v.Distance:0.0} m " +
                         $"(from {StealthModel.Range(v):0} m), light {v.Light:0.00}, around/behind {v.Behind:0.00}, speed {v.Speed:0.0}{(v.Crouched ? " crouched" : "")}, " +
                         $"{v.Share * 100f:0}% in sight, alert {v.Alert:0.0}, base game {game:0.00}, mod {mine:0.00}, suspicion {ec.suspicionLevel:0.00}");
    }

    /// <summary>Always in the log, once per enemy until it's calm again: what gave you away.</summary>
    private static void Explain(EnemyController ec, Eye e, float now)
    {
        if (_sureLogged++ >= 150) return;
        var why = new List<string>();
        for (int i = 0; i < e.From.Length; i++)
            if (e.From[i] >= 0.005f) why.Add($"{CauseText[i]} {e.From[i]:0.00}");
        var v = e.Look;
        string far = _player != null && Util.Alive(_player.Raw) ? $" from {Vector3.Distance(ec.transform.position, _player.Raw.position):0} m away" : "";
        string how = e.NoticedAt < 0f ? "without having seen you" : $"{now - e.NoticedAt:0.0} s after it first noticed you";
        string look = now - e.LookAt > 1f ? "No look at you just now (no line to you, camouflage, or closer than 1.5 m)"
            : $"Its last look: light {v.Light:0.00}, around/behind {v.Behind:0.00}, speed {v.Speed:0.0}{(v.Crouched ? " crouched" : "")}, " +
              $"{v.Share * 100f:0}% in sight, alert {v.Alert:0.00}, notices you from {StealthModel.Range(v):0} m, sees {e.Game:0.00} (base game) / {e.Mine:0.00} (mod)";
        Plugin.L.LogInfo($"Stealth: '{ec.gameObject.name}' is sure of you{far}, {how} ({ec.status}). Suspicion from: {string.Join(", ", why)}. {look}.");
    }

    /// <summary>The [Debug] ShowStealth line at the top of the screen.</summary>
    public static string DebugLine()
    {
        float now = Time.time;
        string near = now - _nearestAt < 1f
            ? $"nearest with a line to you: {_nearest:0} m, notices you from {_nearestRange:0} m, sees {(_best > StealthModel.GameCutoff ? _best * 100f : 0f):0}%"
            : "nobody has a line to you";
        return $"light {_light:0.00}   around you {_around:0.00}   speed {_speed:0.0} m/s{(_player != null && Crouched(_player) ? " crouched" : "")}   " +
               $"{(now - _stepAt < 1f ? $"steps heard from {_stepRange:0} m   " : "")}{(now - _bangAt < 3f ? $"shot heard from {_bangRange:0} m   " : "")}" +
               $"{(now - _fellAt < 3f ? $"{(_down >= Down.Roll ? "roll" : "landing")} heard from {_fallRange:0} m   " : "")}{near}";
    }
}
