using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace EnhancedCombatAI;

/// <summary>
/// A Topielec, or an Impaler, a weaker one that had a bayonet (Loadout gives him the others' gun): a drowned body with machines in it and no head.
/// In the game it's a soldier like any other, only with extreme numbers. Here:
/// <list type="bullet">
/// <item>It's blind. Light, shadow and distance mean nothing to it, nobody can point someone out to it, and it finds no bodies.</item>
/// <item>It hears far better than the others (Stealth.ForBlind), everyone it isn't friends with, not only the player. But through
/// walls only gunshots and blasts, like all of them.</item>
/// <item>It runs straight to a noise, and shoots (or stabs) at where the noise was, not at whoever made it. No cover, no squad, no fear.</item>
/// <item>Every few seconds it clicks, and the echo tells it who stands close in front of it, however quiet they are.</item>
/// <item>Where the last noise was it stops and listens, then it wanders about for a while, and then it goes back to where it belongs.</item>
/// </list>
/// The game still walks it, turns it, raises its gun and fires it. It does that in its attack state, which this keeps up from the
/// first noise to the end of the wandering, with the game's "last known position" at the noise.
/// </summary>
internal sealed class Topielec
{
    private enum Mode
    {
        /// <summary>The game has it.</summary>
        Calm,

        /// <summary>On the way to a noise.</summary>
        Hunt,

        /// <summary>There, and standing still.</summary>
        Listen,

        /// <summary>Slowly about the place.</summary>
        Wander,
    }

    // The echo.
    private const float EchoRange = 4f, EchoAngle = 60f; // metres, degrees to each side
    private const float ClickCalmMin = 4f, ClickCalmMax = 6f, ClickHunt = 2.5f, ClickClose = 1.2f; // seconds in between

    // What it does with a noise.
    private const float Sure = 1f;           // enough heard: it goes there
    private const float Turns = 0.6f;        // it turns to it
    private const float Forgets = 0.25f;     // of that a second
    private const float Careful = 3.6f;      // m/s: no faster than this is a careful step
    private const float Fresh = 1.6f;        // seconds it goes for a place it has heard someone at
    private const float ReactMin = 0.25f, ReactMax = 0.45f;
    private const float FireRange = 45f;
    private const float ShotgunFrom = 10f;   // with a shotgun it runs up so near first, as long as it gets any closer
    private const float Charges = 40f;       // so far it runs toward someone who has hit it from far away
    private const float Minded = 3f;         // seconds in which what falls or breaks around it doesn't lead it away from someone
    private const float PastIt = 6f;         // a bullet striking so near flew past it: it knows which way that came from

    private const float ListenMin = 10f, ListenMax = 14f, WanderMin = 25f, WanderMax = 35f;
    private const float WanderPace = 1.4f;   // m/s
    private const float GiveUp = 25f;        // seconds on the way to a noise at most
    private const float Thrust = 2.2f, Inside = 0.8f; // the bayonet's reach, and how much closer an Impaler goes

    private readonly Npc _n;
    private EnemyController Ec => _n.Ec;
    private Transform Tr => _n.Tr;

    private Mode _mode;
    private float _until, _beforeAt = -99f, _deafUntil;
    /// <summary>What it has heard so far (0 to Sure), as long as it isn't after something.</summary>
    private float _heard, _heardAt = -99f;
    /// <summary>Where the last noise was (on the floor), when, how good a trace it was, and who made it (nobody: the player, for the game).</summary>
    private Vector3 _spot;
    private float _spotAt = -99f, _spotGood;
    private Transform _target;
    /// <summary>The echo found someone there.</summary>
    private float _touchedAt = -99f;
    private float _runsAt, _nextClick, _stillSince = -1f, _nextLine;
    private bool _open, _fires;
    /// <summary>It runs toward someone who has hit it from far away: it has heard nobody there, so there's nothing to shoot at yet.</summary>
    private bool _charge;
    /// <summary>It only goes to where something fell, broke or was hit by a bullet: nobody to shoot at either. And: it's there and has clicked.</summary>
    private bool _looks, _looked;
    private Vector3 _goal, _look, _lookDir;
    private float _nextLook, _nextGoal;

    // Its gun.
    private IntPtr _gunPtr;
    private WeaponProfile _w;
    private float _burstEnd = -1f, _pauseEnd, _semiNext, _shotAt = -99f, _loadedAt = -99f;
    private int _ammo;

    public Topielec(Npc n)
    {
        _n = n;
        _nextClick = Time.time + Util.Rand(0.5f, ClickCalmMax);
        _look = n.Tr.position + n.Tr.forward * 5f;
    }

    // ------------------------------------------------------------------ who

    /// <summary>Its name in the game's files; what it's called on screen is empty.</summary>
    public static bool Fits(string body, string name) =>
        body.Contains("Topielec", StringComparison.OrdinalIgnoreCase) || name.Contains("Topielec", StringComparison.OrdinalIgnoreCase) ||
        body.Contains("Topie-Chan", StringComparison.OrdinalIgnoreCase);

    public static Topielec Of(EnemyController ec) => ec is null ? null : Allies.Of(ec)?.Ears;

    public static bool Is(EnemyController ec) => Of(ec) != null;

    /// <summary>Out for someone: the game's own calm-down has to wait.</summary>
    public bool Busy => _mode != Mode.Calm;

    private bool Blade => _w is { Class: WClass.Melee };

    private bool Able => !_n.Dead && !(Util.Alive(_n.Hp) && _n.Hp.unconcious) && Ec.status != EnemyController.AIStatus.possessed;

    // ------------------------------------------------------------------ hearing

    // For the log.
    private static int _steps, _jumps, _reloads, _shots, _silenced, _others, _clicks, _echoes, _hunts, _lost, _logged, _hits;
    private static int _charges, _past, _things, _fired, _firedFar;
    private static float _firedFrom;
    private static int _hers, _hersNear, _hersWall, _close, _closeBehind, _closeWall; // your steps, and clicks with you close by

    /// <summary>
    /// AISoundSource.activateSound: something makes a noise. The game itself passes noises on only from time to time, only those of the
    /// player, and with one reach for everyone, so a Topielec listens here (and not in EnemyController.heardSound).
    /// </summary>
    public static void Listen(AISoundSource s, int faction)
    {
        if (Any && Util.Alive(s) && Stealth.ForBlind(s, faction, out var noise)) Listen(noise, faction, s.transform);
    }

    private const float ReloadClicks = 0.8f; // seconds between two clicks of a reload: the magazine out, the new one in, the bolt
    private static float _nextReloadClick;
    private static IntPtr _herGun;
    private static bool _herGunLoads;

    /// <summary>
    /// Every frame: is she reloading? The game makes no noise for that which an enemy could hear, so here it's one for as long as it
    /// takes, whichever way a mod shows it. (The "reload" of a bayonet is its thrust.)
    /// </summary>
    public static void HerReload(float now)
    {
        if (now < _nextReloadClick) return;
        Topielec one = null;
        var all = Allies.List;
        for (int i = 0; i < all.Count && one is null; i++) one = all[i].Ears;
        if (one is null)
        {
            _nextReloadClick = now + 1f; // none of them here
            return;
        }
        if (TargetInfo.Of(one.Player()) is not { Player: not null, Reloading: true } her) return;
        var ps = her.Player.playerShoot;
        var gun = Util.Alive(ps) ? ps.AttachedGun : null;
        if (!Util.Alive(gun)) return;
        if (gun.Pointer != _herGun) (_herGun, _herGunLoads) = (gun.Pointer, !Weapons.IsBlade(gun));
        if (!_herGunLoads) return;
        _nextReloadClick = now + ReloadClicks;
        her.Refresh();
        Listen(new Stealth.Noise { What = Stealth.Reloaded, At = her.Feet, Range = StealthModel.BlindReload, Speed = -1f, Person = true, Hers = true }, 0, her.Root);
    }

    private static bool Any
    {
        get
        {
            var all = Allies.List;
            for (int i = 0; i < all.Count; i++)
                if (all[i].Ears != null) return true;
            return false;
        }
    }

    public static void Listen(in Stealth.Noise noise, int faction, Transform source)
    {
        var all = Allies.List;
        float now = Time.time;
        bool step = noise.Hers && noise.Speed >= 0f, near = false;
        // What their own bullets break and the magazines they drop would keep them going for good.
        if (faction < 0 && !noise.Loud)
            foreach (var o in all)
                if (o.Ears is { } e && (now - e._shotAt < 0.8f || (now - e._loadedAt < 4f && Vector3.Distance(o.Pos, noise.At) < 3f))) return;
        for (int i = 0; i < all.Count; i++)
        {
            var n = all[i];
            if (n.Ears == null || now - n.Seen > 0.5f) continue;
            float d = Vector3.Distance(n.Pos, noise.At);
            if (d >= noise.Range) continue;
            near = true;
            n.Ears.Hear(now, noise, faction, d, source);
        }
        if (step) _hers++;
        if (step && near) _hersNear++;
    }

    private void Hear(float now, in Stealth.Noise noise, int faction, float d, Transform source)
    {
        if (now < _deafUntil || !Able) return;
        // Its own kind it leaves alone, whatever they do.
        if (faction > 0 && faction == _n.FactionNo) return;
        if (Util.Alive(noise.By) && (noise.By.Pointer == _n.Key || Allies.SameSide(Allies.Of(noise.By), _n))) return;
        if (noise.Hers && !Stealth.Hostile(Ec)) return;

        // Over its own feet and its own gun it only hears a careful step or a reload from half as far: then is the time to step aside.
        bool reload = noise.What == Stealth.Reloaded;
        if ((reload || noise.Speed is >= 0f and < Careful) && d > noise.Range * 0.5f && (now - _shotAt < 0.5f || (Util.Alive(_n.Agent) && Util.Flat(_n.Agent.velocity).sqrMagnitude > 4f))) return;

        // It's after someone: what falls or breaks meanwhile, or is hit by a bullet, is nothing to go for.
        if (noise.Thing && Busy && !_looks && now - _spotAt < Minded) return;

        float good = 1f - d / noise.Range;
        if (noise.Loud) good = 0.5f + 0.5f * good;
        // A poorer trace than the one it's following, and that one is still warm.
        if (Busy && (!_looks || noise.Thing) && now - _spotAt < 1.5f && good < _spotGood * 0.7f) return;
        // How much of it comes off a careful step: a quarter of a run. A reload it knows for what it is: from 10 m a whole one is enough.
        float more = noise.Muddle > 0f ? 1.5f : reload ? 3f : noise.Speed < 0f ? 2f : Mathf.Lerp(0.55f, 2f, Mathf.InverseLerp(Careful, 7f, noise.Speed));
        float before = Mathf.Max(0f, _heard - Forgets * (now - _heardAt)), heard = before + good * more;
        if (!Busy && !noise.Loud && heard < 0.05f) return;
        if (!noise.Loud && !Stealth.Open(Ec, noise.At, noise.Person, source)) // (the rays last)
        {
            if (noise.Hers && noise.Speed >= 0f) _hersWall++;
            return;
        }
        if (noise.Bullet && d < PastIt && TargetInfo.Of(Player()) is { } shooter)
        {
            shooter.Refresh();
            float far = Util.FlatDist(shooter.Feet, Tr.position);
            Util.InfoOnce("drowned-past", $"Topielec: a bullet of yours strikes {d:0} m from '{_n.Name}', which charges at you, {far:0} m away.");
            _heardAt = now;
            _past++;
            Go(now, Toward(shooter.Feet, far), 0.4f, shooter.Raw, "a bullet right past it", true);
            return;
        }
        if (noise.Hers && noise.Speed >= 0f)
            Util.InfoOnce("drowned-steps", $"Topielec: '{_n.Name}' hears you walk, {d:0} m away at {noise.Speed:0.0} m/s (it hears that up to {noise.Range:0} m).");

        if (noise.Hers && noise.Muddle > 0f)
            Util.InfoOnce("drowned-silenced", $"Topielec: '{_n.Name}' hears a silenced shot of yours, {d:0} m away (it hears that up to {noise.Range:0} m).");

        bool jump = noise.What == Stealth.Jumped;
        if (jump)
            Util.InfoOnce("drowned-jump", $"Topielec: '{_n.Name}' hears you jump, {d:0} m away (it hears that up to {noise.Range:0} m).");

        if (reload)
            Util.InfoOnce("drowned-reload", $"Topielec: '{_n.Name}' hears you reload, {d:0} m away (it hears that up to {noise.Range:0} m).");

        _heardAt = now;
        if (noise.Speed >= 0f) _steps++;
        else if (jump) _jumps++;
        else if (reload) _reloads++;
        else if (noise.Loud) _shots++;
        else if (noise.Muddle > 0f) _silenced++;
        else _others++;
        // It can't tell the place to the metre from far away, that of a silenced shot least of all.
        var off = UnityEngine.Random.insideUnitSphere * (noise.Loud ? 0.01f * d : 0.1f + 0.02f * d);
        if (noise.Muddle > 0f) off = Quaternion.Euler(0f, UnityEngine.Random.value * 360f, 0f) * Vector3.forward * (noise.Muddle * d);
        off.y = 0f;
        var at = noise.At + off;
        if (!noise.Person) at = Floor(at);
        var who = noise.Hers ? Player() : Util.Alive(noise.By) ? noise.By.transform : null;

        if (!Busy && !noise.Loud && heard < Sure)
        {
            if (heard >= Turns && before < Turns) TurnTo(at);
            _heard = heard;
            return;
        }
        _heard = Sure;
        if (noise.Thing) _things++;
        Go(now, at, good, who, $"{noise.What}, {d:0} m away (it hears them within {noise.Range:0})", false, noise.Thing);
    }

    /// <summary>The game's other calls to EnemyController.heardSound: someone does something right next to it.</summary>
    public void Called(Transform source, bool passing)
    {
        if (passing || !Util.Alive(source) || Util.Alive(source.GetComponent<AISoundSource>())) return; // had that already
        float now = Time.time;
        if (now < _deafUntil || !Able || !Stealth.Hostile(Ec) || Vector3.Distance(_n.Pos, source.position) > 10f) return;
        Go(now, Floor(source.position), 1f, Player(), "someone right next to it");
    }

    /// <summary>
    /// Something hurt it. A blow gives away where it came from. A shot only the direction, unless it was heard too: then it charges that way.
    /// </summary>
    public void Hit(Transform dealer)
    {
        if (!Util.Alive(dealer) || !Able) return;
        float now = Time.time;
        if (now < _deafUntil) return;
        var ti = TargetInfo.Of(dealer);
        if (ti == null || (ti.Player is null && !Util.Alive(ti.Npc))) return;
        if (Util.Alive(ti.Npc) && (ti.Npc.Pointer == _n.Key || Allies.SameSide(Allies.Of(ti.Npc), _n))) return;
        ti.Refresh();
        float d = Util.FlatDist(ti.Feet, Tr.position);
        bool near = d < EchoRange;
        if (!near && !_looks && now - _spotAt < 0.5f) return; // the bang has just told it better
        _hits++;
        Go(now, near ? ti.Feet : Toward(ti.Feet, d), near ? 1f : 0.4f, ti.Raw, near ? "a hit from close by" : "a hit from far away", !near);
        if (near) _touchedAt = now;
        else if (ti.Player is not null) Util.InfoOnce("drowned-charge", $"Topielec: '{_n.Name}' was hit from {d:0} m away and charges at you.");
    }

    /// <summary>The place to charge at: whoever has hit it, or as far that way as it runs.</summary>
    private Vector3 Toward(Vector3 feet, float d)
    {
        var from = _n.Feet;
        for (float go = Mathf.Min(d, Charges); go > EchoRange; go -= 6f)
            if (NavMesh.SamplePosition(Vector3.Lerp(from, feet, go / d), out NavMeshHit hit, 3f, NavMesh.AllAreas)) return hit.position;
        return Floor(Tr.position + Util.FlatDir(Tr.position, feet) * Mathf.Min(d, 12f));
    }

    private Transform Player()
    {
        try { return Ec.playerTransform; }
        catch { return null; } // none yet (between two levels)
    }

    private Vector3 Floor(Vector3 p) =>
        NavMesh.SamplePosition(p, out NavMeshHit hit, 3f, NavMesh.AllAreas) ? hit.position : p;

    /// <summary>Not sure yet: it turns to the noise, as the game does it at this suspicion.</summary>
    private void TurnTo(Vector3 at)
    {
        if (Ec.suspicionLevel >= 0.4f) return;
        Ec.suspicionLevel = 0.3f;
        Ec.LKP = Ec.logicalLKP = Ec.earlierLKP = at + Vector3.up * _n.BaseOffset;
        if (_logged++ < 60) Plugin.Decision($"[{_n.Name}] Topielec: heard something {Util.FlatDist(at, Tr.position):0} m away and turns to it");
    }

    private void Go(float now, Vector3 at, float good, Transform who, string why, bool charge = false, bool looks = false)
    {
        bool fresh = _mode != Mode.Hunt;
        if (charge && !_charge) _charges++;
        _charge = charge;
        _looks = looks;
        _looked = false;
        _spot = at;
        _spotAt = now;
        _spotGood = good;
        if (Util.Alive(who)) _target = who;
        if (!fresh)
        {
            _until = now + GiveUp;
            return;
        }
        _hunts++;
        if (_logged++ < 60) Plugin.Decision($"[{_n.Name}] Topielec: {why}: goes for it (it was {_mode switch { Mode.Calm => "calm", Mode.Listen => "listening", _ => "wandering" }})");
        // Out of its calm it takes a moment.
        _runsAt = _mode == Mode.Calm ? now + Util.Rand(ReactMin, ReactMax) : now;
        _nextClick = Mathf.Min(_nextClick, now + ClickHunt);
        Turn(Mode.Hunt, now, GiveUp);
    }

    private void Turn(Mode to, float now, float seconds)
    {
        _mode = to;
        _until = now + seconds;
        _stillSince = -1f;
        _nextGoal = _nextLook = 0f;
    }

    // ------------------------------------------------------------------ the echo

    private static AudioClip _click;
    private static bool _noClick;

    private void Click(float now, Vector3 me)
    {
        _clicks++;
        var ears = Ec.sound;
        if (Util.Alive(ears) && ClickSound() is { } clip) ears.PlayOneShot(clip, 0.9f);

        Transform found = null;
        EnemyController npc = null;
        var at = Vector3.zero;
        float best = EchoRange;
        var player = Player();
        if (Util.Alive(player) && Stealth.Hostile(Ec) && now >= _deafUntil)
        {
            var ti = TargetInfo.Of(player);
            if (ti is { Alive: true })
            {
                ti.Refresh();
                if (Echo(me, ti.Feet, ti.Center, ref best)) (found, at) = (player, ti.Feet);
                if (Util.FlatDist(me, ti.Feet) < EchoRange && Mathf.Abs(ti.Feet.y - _n.Feet.y) <= 2f)
                {
                    _close++;
                    if (found is null && Vector3.Angle(Util.Flat(Tr.forward), Util.FlatDir(me, ti.Feet)) > EchoAngle) _closeBehind++;
                    else if (found is null) _closeWall++;
                }
            }
        }
        foreach (var o in Allies.List)
        {
            if (ReferenceEquals(o, _n) || now - o.Seen > 0.5f || Util.FlatDist(o.Pos, me) >= best || Allies.SameSide(o, _n) || o.Dead) continue;
            if (Util.Alive(o.Hp) && o.Hp.unconcious) continue;
            if (Echo(me, o.Feet, o.Pos, ref best)) (found, npc, at) = (o.Tr, o.Ec, o.Feet);
        }
        bool close = Util.Alive(found);
        _nextClick = now + (close ? ClickClose : Busy ? ClickHunt : Util.Rand(ClickCalmMin, ClickCalmMax));
        if (!close) return;
        _echoes++;
        _touchedAt = now;
        Go(now, at, 1f, found, $"its click finds {(npc is null ? "you" : $"'{Allies.Of(npc).Name}'")} {best:0.0} m in front of it");
    }

    private bool Echo(Vector3 me, Vector3 feet, Vector3 middle, ref float best)
    {
        float d = Util.FlatDist(me, feet);
        if (d >= best || Mathf.Abs(feet.y - _n.Feet.y) > 2f) return false;
        if (d > 0.6f && Vector3.Angle(Util.Flat(Tr.forward), Util.FlatDir(me, feet)) > EchoAngle) return false;
        Rays.Init(Ec);
        if (Rays.Blocked(Chest, middle, out _)) return false;
        best = d;
        return true;
    }

    private Vector3 Chest => _n.Feet + Vector3.up * 1.3f;

    /// <summary>
    /// A bat's click, low enough for people: a train of short knocks that get quicker. Made here, no file needed.
    /// </summary>
    private static AudioClip ClickSound()
    {
        if (Util.Alive(_click)) return _click;
        if (_noClick) return null;
        try
        {
            const int rate = 44100;
            var data = new float[(int)(rate * 0.42f)];
            float at = 0f, gap = 0.062f, loud = 1f;
            for (int k = 0; k < 9; k++)
            {
                int from = (int)(at * rate);
                for (int i = 0; i < rate / 40 && from + i < data.Length; i++)
                {
                    float t = i / (float)rate;
                    // A hard edge at 2.9 kHz and the hollow chest behind it.
                    data[from + i] += loud * (0.62f * Mathf.Exp(-t * 900f) * Mathf.Sin(t * 2f * Mathf.PI * 2900f) +
                                              0.38f * Mathf.Exp(-t * 260f) * Mathf.Sin(t * 2f * Mathf.PI * 640f));
                }
                at += gap;
                gap *= 0.84f;
                loud *= 0.93f;
            }
            for (int i = 0; i < data.Length; i++) data[i] = Mathf.Clamp(data[i], -1f, 1f);
            // (As AudioClip.Create does it. That one also knows callbacks the game doesn't have.)
            var clip = AudioClip.Construct_Internal();
            clip.CreateUserSound("EnhancedCombatAI.Click", data.Length, 1, rate, false);
            clip.SetData(data, 0);
            clip.hideFlags = HideFlags.HideAndDontSave;
            _click = clip;
            Util.InfoOnce("topielec-click", "The Topielecs' click is ready.");
        }
        catch (Exception e)
        {
            _noClick = true;
            Util.Warn("topielec-click", e);
        }
        return _click;
    }

    // ------------------------------------------------------------------ every frame

    private static readonly HashSet<int> Started = new();

    /// <summary>EnemyController.Update prefix.</summary>
    public void Before()
    {
        float now = Time.time;
        // The game doesn't run those far away: what it was after is long gone.
        bool back = now - _beforeAt > 2f;
        _beforeAt = now;
        if (!Able)
        {
            _mode = Mode.Calm;
            return;
        }
        var st = Ec.status;
        if (back)
        {
            if (Started.Count > 500) Started.Clear();
            // Some are let loose on the player by the level, angry from the start: they know where she is then, once.
            if (Started.Add(Ec.GetInstanceID()) && Util.Alive(Ec.GetComponent<startpissed>()) && Util.Alive(Player()) && TargetInfo.Of(Player()) is { } ti)
            {
                ti.Refresh();
                Go(now, ti.Feet, 1f, ti.Raw, "let loose on you by the level");
            }
            else if (Busy) Calm();
        }
        if (!Busy && st == EnemyController.AIStatus.attacking)
        {
            // Something of the game's sent it into a fight.
            _spot = Floor(Tr.position);
            _spotAt = now - Fresh;
            Turn(Mode.Listen, now, ListenMin);
        }
        if (!Busy)
        {
            // The game's own scripts and its squad can't tell it anything.
            Ec.currentTarget = null;
            return;
        }
        Hold();
        if (st is EnemyController.AIStatus.attacking or EnemyController.AIStatus.flinching or EnemyController.AIStatus.shaking or EnemyController.AIStatus.sniping
            or EnemyController.AIStatus.panic) return;
        Ec.statusChange(EnemyController.AIStatus.attacking);
    }

    /// <summary>What the game goes by in its attack state.</summary>
    private void Hold()
    {
        if (!Util.Alive(_target)) _target = Player();
        Ec.currentTarget = _target;
        Ec.suspicionLevel = Mathf.Max(Ec.suspicionLevel, 0.65f);
        Ec.AttackTimer = Mathf.Max(Ec.AttackTimer, 5f);
        Ec.targetingFriendly = false; // only ever changed by its eyes
        Ec.emptyLKP = false;
        Ec.LKP = Ec.logicalLKP = Ec.earlierLKP = _spot + Vector3.up * _n.BaseOffset;
        if (Ec.HurtTimer <= 0f && Ec.raiseTimer < 1f) Ec.raiseTimer = Mathf.Min(1f, Ec.raiseTimer + Time.deltaTime * 1.5f);
    }

    /// <summary>EnemyController.gunBehaviour prefix, in its attack state: what it does now. True: the game's code may fire (or reload).</summary>
    public bool Frame()
    {
        if (!Busy || !Able) return Allies.LetGameFire(Ec);
        float now = Time.time;
        var me = Tr.position;
        var gun = Ec.attachedGun;
        RefreshGun(gun);
        Hold();
        _fires = false;
        switch (_mode)
        {
            case Mode.Hunt: Hunt(now, me); break;
            case Mode.Listen: ListenThere(now, me); break;
            default: Wander(now, me); break;
        }
        if (!Busy || !Util.Alive(gun)) return true;
        if (gun.reloading) _loadedAt = now;
        if (!Blade && (gun.CurrentAmmoCount <= 0 || gun.reloading || Ec.reloadin)) return true; // the game reloads
        if (_fires)
        {
            Ec.reactionTimer = 0f;
            PointGun();
            if (Blade || Allies.LetGameFire(Ec)) return true;
        }
        gun.releaseTrigger();
        return false;
    }

    /// <summary>EnemyController.gunBehaviour postfix: where it goes, how fast and where it turns.</summary>
    public void Apply()
    {
        if (!Busy || !Able) return;
        Ec.goToPosition = _speed > 0 ? _goal : Tr.position;
        Ec.speedMode = _speed;
        Ec.lookAtTarger = _look;
        // Standing still the game lets it look 70 degrees past its body before that turns along.
        var to = Util.Flat(_look - Tr.position);
        if (_speed == 0 && to.sqrMagnitude > 0.25f && Vector3.Angle(Util.Flat(Tr.forward), to) > 15f) Ec.YRotation = Quaternion.LookRotation(to).eulerAngles.y;
    }

    private int _speed;
    private float _ownPush = -1f; // its own acceleration, while it has another

    /// <summary>EnemyController.Update postfix.</summary>
    public void After()
    {
        if (!Able) return;
        float now = Time.time;
        if (Busy)
        {
            // The Cheat Menu's NoClip makes every enemy forget her at this point of the update.
            if (Ec.suspicionLevel <= 0.01f)
            {
                _deafUntil = now + 3f;
                Calm();
                return;
            }
            Pace(now);
            if (_fires) PointGun();
        }
        if (now >= _nextClick) Click(now, Tr.position);
    }

    /// <summary>On its hunt it sets off as quickly as everyone else in a fight, and it brakes before the place instead of behind it.</summary>
    private void Pace(float now)
    {
        var agent = _n.Agent;
        if (!Util.Alive(agent)) return;
        if (_mode == Mode.Wander && _speed > 0) agent.speed = WanderPace;
        if (_mode != Mode.Hunt) return;
        if (_ownPush <= 0f) _ownPush = agent.acceleration;
        float push = Mathf.Max(_ownPush, Plugin.Acceleration.Value);
        if (Mathf.Abs(agent.acceleration - push) > 0.01f) agent.acceleration = push;
        if (_speed <= 0) return;
        float left = Util.FlatDist(Tr.position, _spot) - StopAt(now);
        if (left < 4f) agent.speed = Mathf.Min(agent.speed, Mathf.Max(2.5f, Mathf.Sqrt(push * Mathf.Max(0f, left))));
    }

    /// <summary>The gun goes straight to where it aims once the body faces there (as Moves.PointGun does it for the soldiers).</summary>
    private void PointGun()
    {
        var gun = Ec.attachedGun;
        if (!Util.Alive(gun)) return;
        var to = Util.Flat(_look - Tr.position);
        if (to.sqrMagnitude < 0.25f || Vector3.Angle(Util.Flat(Tr.forward), to) > 25f) return;
        gun.shootDirection = _look;
    }

    private void RefreshGun(Shoot gun)
    {
        if (!Util.Alive(gun))
        {
            _w = null;
            _gunPtr = IntPtr.Zero;
            return;
        }
        if (gun.Pointer == _gunPtr) return;
        _gunPtr = gun.Pointer;
        _w = Weapons.Get(gun);
        _ammo = gun.CurrentAmmoCount;
    }

    // ------------------------------------------------------------------ on the way to a noise

    private void Hunt(float now, Vector3 me)
    {
        bool warm = now - _spotAt < Fresh;
        float d = Util.FlatDist(me, _spot);
        _look = _spot + Vector3.up * 1.05f;
        if (_charge && d < EchoRange)
        {
            // There: now it wants to know who it was.
            _charge = false;
            _nextClick = Mathf.Min(_nextClick, now);
        }
        if (_looks && !_looked && d < EchoRange)
        {
            _looked = true;
            _nextClick = Mathf.Min(_nextClick, now);
        }
        bool open = warm && !_charge && !_looks && Clear(now);
        bool still = !Util.Alive(_n.Agent) || Util.Flat(_n.Agent.velocity).sqrMagnitude < 0.1f;
        if (!still || now < _runsAt || _speed == 0) _stillSince = -1f; // (it only counts while it wants to get on)
        else if (_stillSince < 0f) _stillSince = now;
        bool there = d < StopAt(now) && Mathf.Abs(_spot.y - _n.Feet.y) < 2f;
        if (now < _runsAt || there) Stand();
        else
        {
            _goal = _spot;
            _speed = 3;
        }
        if (Blade)
        {
            _fires = warm && now >= _runsAt && d <= Thrust && Mathf.Abs(_spot.y - _n.Feet.y) < 2f && Vector3.Angle(Util.Flat(Tr.forward), Util.FlatDir(me, _spot)) < 35f;
        }
        // (Before it faces there the gun doesn't point there either: see PointGun.)
        else if (open && now >= _runsAt && d < Reach && (d < 1f || Vector3.Angle(Util.Flat(Tr.forward), Util.FlatDir(me, _spot)) < 25f)) _fires = Rhythm(now);
        // Running it faces where it runs, unless there's nothing between it and the noise.
        if (_speed > 0 && !open && d > 3f && Util.Alive(_n.Agent))
        {
            var v = Util.Flat(_n.Agent.velocity);
            if (v.sqrMagnitude > 1f) _look = Chest + v.normalized * 6f;
        }

        if (warm) return;
        // There, and nothing any more; or it can't get any closer.
        if (!there && now < _until && !(still && now > _runsAt + 1f && now - _stillSince > 0.8f)) return;
        _lost++;
        if (_logged++ < 60) Plugin.Decision($"[{_n.Name}] Topielec: {(there ? "is where the noise was" : $"gets no closer to the noise than {d:0} m")} and listens");
        _lookDir = Util.Flat(Tr.forward).normalized;
        Turn(Mode.Listen, now, Util.Rand(ListenMin, ListenMax));
        Stand();
    }

    /// <summary>So near it goes: to someone it has in front of it not as close as to an empty place.</summary>
    private float StopAt(float now) => Blade ? Thrust - Inside : now - _touchedAt < ClickClose + 0.2f ? 1.5f : 0.8f;

    /// <summary>Is there nothing between it and the place? (The game itself would only shoot at someone its eyes have, or nearly so.)</summary>
    private bool Clear(float now)
    {
        if (now < _nextLine) return _open;
        _nextLine = now + 0.15f;
        Rays.Init(Ec);
        Rays.Spend(1);
        return _open = !Rays.Stops(Chest, _look);
    }

    /// <summary>
    /// From so near it shoots. With a shotgun (an FK COWS, as Loadout has it) it charges first; only where it gets no closer it
    /// shoots from as far away as everyone else with one.
    /// </summary>
    private float Reach => _w is not { Class: WClass.Shotgun } ? FireRange
        : Mathf.Min(_stillSince >= 0f && Time.time - _stillSince > 0.4f ? FireRange : ShotgunFrom, Plugin.ShotgunFireRange);

    /// <summary>Its click has just found someone there, whose body stops the bullets. Else they fly on past the noise.</summary>
    public bool Touches => Time.time - _touchedAt < ClickClose + 0.2f;

    /// <summary>For the game's own last look before a shot (EnemyController.hasLOSToLKP).</summary>
    public bool Fires => Busy && _fires;

    /// <summary>Bursts and pauses like everyone else's with this gun.</summary>
    private bool Rhythm(float now)
    {
        if (_w == null) return false;
        var gun = Ec.attachedGun;
        int ammo = gun.CurrentAmmoCount;
        bool shot = ammo < _ammo;
        _ammo = ammo;
        if (shot)
        {
            _shotAt = now;
            Fired();
        }
        if (now < _pauseEnd) return false;
        if (_w.Semi)
        {
            if (shot) _semiNext = now + Util.Rand(_w.SemiMin, _w.SemiMax);
            return now >= _semiNext;
        }
        if (_burstEnd < 0f || now - _burstEnd > 1f) _burstEnd = now + Util.Rand(_w.BurstMin, _w.BurstMax);
        if (now < _burstEnd) return true;
        _pauseEnd = now + Util.Rand(_w.PauseMin, _w.PauseMax);
        _burstEnd = -1f;
        return false;
    }

    /// <summary>For the log: from how far away they shoot at her.</summary>
    private void Fired()
    {
        var her = Player();
        if (!Util.Alive(her) || !Util.Alive(_target) || _target.Pointer != her.Pointer || TargetInfo.Of(her) is not { } ti) return;
        ti.Refresh();
        float d = Util.FlatDist(ti.Feet, Tr.position);
        _fired++;
        _firedFrom += d;
        if (d > Plugin.ShotgunFireRange) _firedFar++;
    }

    // ------------------------------------------------------------------ and after it

    private void Stand()
    {
        _speed = 0;
        _goal = Tr.position;
    }

    private void ListenThere(float now, Vector3 me)
    {
        Stand();
        LookAbout(now, me);
        if (now < _until) return;
        Turn(Mode.Wander, now, Util.Rand(WanderMin, WanderMax));
        if (_logged++ < 60) Plugin.Decision($"[{_n.Name}] Topielec: hears nothing more and wanders off");
    }

    /// <summary>It turns a bit further every now and then, so its clicks go all the way round.</summary>
    private void LookAbout(float now, Vector3 me)
    {
        if (now >= _nextLook)
        {
            _nextLook = now + Util.Rand(1.6f, 2.8f);
            if (_lookDir.sqrMagnitude < 0.5f) _lookDir = Util.Flat(Tr.forward).normalized;
            _lookDir = Quaternion.AngleAxis(Util.Rand(50f, 100f) * (Util.Rand(0f, 1f) < 0.7f ? 1f : -1f), Vector3.up) * _lookDir;
        }
        _look = me + _lookDir * 6f;
    }

    private void Wander(float now, Vector3 me)
    {
        if (now >= _until)
        {
            Calm();
            return;
        }
        bool walks = _speed > 0;
        if (walks && (Util.FlatDist(me, _goal) < 0.6f || now >= _nextGoal))
        {
            // It stops for a moment, then on.
            Stand();
            _nextGoal = now + Util.Rand(1.5f, 4f);
            _lookDir = Util.Flat(Tr.forward).normalized;
            _nextLook = now + 1f;
        }
        else if (!walks && now >= _nextGoal && Place(me, out _goal))
        {
            _speed = 1;
            _nextGoal = now + 10f;
        }
        if (_speed == 0) LookAbout(now, me);
        else
        {
            var v = Util.Alive(_n.Agent) ? Util.Flat(_n.Agent.velocity) : Vector3.zero;
            _look = me + (v.sqrMagnitude > 0.1f ? v.normalized : Util.FlatDir(me, _goal)) * 6f;
        }
    }

    /// <summary>Somewhere it can walk straight to.</summary>
    private bool Place(Vector3 me, out Vector3 p)
    {
        p = me;
        int mask = Util.Alive(_n.Agent) ? _n.Agent.areaMask : NavMesh.AllAreas;
        if (!NavMesh.SamplePosition(_n.Feet, out NavMeshHit on, 1.5f, mask)) return false;
        for (int i = 0; i < 4; i++)
        {
            var to = Quaternion.AngleAxis(Util.Rand(0f, 360f), Vector3.up) * Vector3.forward * Util.Rand(4f, 10f);
            NavMesh.Raycast(on.position, on.position + to, out NavMeshHit end, mask);
            if (float.IsInfinity(end.position.x) || Util.FlatDist(end.position, on.position) < 2f) continue;
            p = end.position;
            return true;
        }
        return false;
    }

    /// <summary>It's over: the game calms it down and takes it back to where it belongs.</summary>
    private void Calm()
    {
        _mode = Mode.Calm;
        _target = null;
        _heard = 0f;
        _spotGood = 0f;
        _fires = false;
        if (!Util.Alive(Ec)) return;
        if (_ownPush > 0f && Util.Alive(_n.Agent)) _n.Agent.acceleration = _ownPush;
        _ownPush = -1f;
        if (Util.Alive(Ec.attachedGun)) Ec.attachedGun.releaseTrigger();
        Ec.currentTarget = null;
        Ec.suspicionLevel = 0f;
        Ec.AttackTimer = 0f;
        Ec.suppressionTimer = 0f;
        if (Ec.status == EnemyController.AIStatus.attacking) Ec.statusChange(EnemyController.AIStatus.searching); // as the game ends it
    }

    // ------------------------------------------------------------------ for the others

    /// <summary>How far it still has to go, for the game's own script on an Impaler (wardencontroller).</summary>
    public float Far => Util.FlatDist(Tr.position, _spot);

    /// <summary>The Topielec with this gun in its hands, and what kind of gun it is.</summary>
    public static Topielec Holding(Shoot gun, out WeaponProfile w)
    {
        w = null;
        if (gun is null) return null;
        var all = Allies.List;
        for (int i = 0; i < all.Count; i++)
        {
            if (all[i].Ears is not { _w: { } p } t || t._gunPtr != gun.Pointer || !t.Able) continue;
            w = p;
            return t;
        }
        return null;
    }

    /// <summary>It shoots on the run, and that's not very exact.</summary>
    public float Spread => Util.Alive(_n.Agent) && Util.Flat(_n.Agent.velocity).sqrMagnitude > 9f ? 1.5f : 1f;

    public static string Told() =>
        _hunts + _steps + _jumps + _reloads + _shots + _silenced + _others + _hers == 0 && _echoes == 0 ? null
            : $"Topielecs so far: heard {_steps} steps, {_jumps} jumps, {_reloads} clicks of a reload, {_shots} shots or blasts, {_silenced} silenced shots and {_others} other noises, were hit {_hits} times; clicked {_clicks} times and found " +
              $"someone in front of them {_echoes} times. Of your {_hers} steps {_hersNear} were near enough for one of them ({_hersWall} times one was behind a wall); " +
              $"you were within {EchoRange:0} m at {_close} clicks ({_closeBehind} times not in front, {_closeWall} times behind something). {_hunts} times one went for a noise, {_lost} times it found nobody there and listened. " +
              $"{_charges} times one charged at someone who had shot at it from far away ({_past} bullets flew past one), {_things} times one only went to look what fell or broke. {_fired} shots at you, from {(_fired > 0 ? _firedFrom / _fired : 0f):0} m on average, " +
              $"{_firedFar} of them from more than {Plugin.ShotgunFireRange:0} m.";
}
