using UnityEngine;
using UnityEngine.AI;

namespace EnhancedCombatAI;

/// <summary>What you could shoot an enemy with: no gun in your hands, one that's loaded, or one that's empty or being reloaded.</summary>
internal enum Arms { None, Ready, Empty }

/// <summary>What an enemy with a blade is doing about its target.</summary>
internal enum Duel
{
    /// <summary>Running at it, from side to side while it aims at him.</summary>
    Charge,
    /// <summary>His turn: goes in to where a blow gets there, and strikes.</summary>
    Strike,
    /// <summary>His blows are over: a few steps back, out of its reach.</summary>
    Back,
    /// <summary>Circles it, toward its back, until it's his turn again.</summary>
    Circle,
    /// <summary>Lost sight of it: runs after it, to where it was going, and looks round there.</summary>
    Follow,
    /// <summary>Still far from it: works his way up to it from cover to cover (not one whose sword stops bullets).</summary>
    Approach,
    /// <summary>You run from him and he could leap at you (Melee Overhaul): he lets you get far enough away for it.</summary>
    Stalk,
    /// <summary>There's no way to it (it's up on something): out of its sight, and out again now and then to see whether there is.</summary>
    Hide,
    /// <summary>You're in cover: a grenade, and then he waits for you to come out (Soldier.Nades.cs).</summary>
    Throw,
    /// <summary>You're out of his sight and his shotgun is empty: into cover, to reload it (Soldier.Load.cs).</summary>
    Load,
}

/// <summary>
/// The fight of an enemy with a sword or a bayonet. To the game that's a gun with a single round and no damage, whose "reload" is the
/// blow, so he was led like a rifleman: he took cover from you, leaned round corners with his sword, kept his distance and went into
/// hiding to "reload". Now he comes for you: from cover to cover, and the last few metres at a run; Iskander, whose sword stops bullets
/// (Melee Overhaul), at a run all the way (the user's wish, 2026-12-29). This decides where he goes and when he goes in; how he strikes and
/// guards is the game's, or Melee Overhaul's (MeleeLink).
/// </summary>
internal sealed partial class TacSoldier
{
    /// <summary>He fights with a blade (Weapons.IsBlade).</summary>
    public bool Blade => W is { Class: WClass.Melee };
    public Duel Duel { get; private set; }

    // Metres between him and you, from middle to middle.
    private const float SlashReach = 2.9f;  // Melee Overhaul's slashes begin from here (NpcMelee.StartReach; he steps in with them)
    private const float ThrustReach = 2.2f; // the game's own swings and thrusts get so far
    private const float Inside = 0.8f;      // to strike he goes so much closer than that
    private const float Outside = 0.9f;     // and he circles so much farther away
    private const float BreakOff = 3f;      // you got so far beyond that: he runs after you again
    private const float Flat = 2f;          // metres up or down that a blow still gets there

    private const float BlowPace = 1.5f;    // m/s while he strikes (Melee Overhaul's slashes step in by themselves)
    private const float GetAway = 4f;       // m/s away from him: you're running from him
    private const int AtOnce = 2;           // so many of them go for you at a time, the others wait their turn round you
    private const float Apart = 0.5f;       // seconds between one going in and the next
    private const float WaitsAfter = 0.6f;  // seconds near you without a blow: Melee Overhaul has him wait for you to reload; he goes round you meanwhile

    // Coming up to you, along the ground.
    private const float RushFrom = 7f;      // from here he runs straight at you
    private const float RushOver = 11f;     // you got so far away from him again: back to going from cover to cover
    private const float RushOff = 12f;      // from here too, when you reload or look somewhere else

    // A leap of Melee Overhaul's only comes from far away, and running after you he never let you get there.
    private const float StalkPace = 2.5f;   // m/s: he walks after you
    private const float StalkFor = 2.5f;    // seconds: then you aren't getting there, and he runs again
    private const float StalkWait = 0.6f;   // seconds until he can leap, at most

    private float Reach => _doing == MeleeLink.None ? ThrustReach : SlashReach;

    /// <summary>He guards with Melee Overhaul's moves, against your bullets too: he needs no cover on his way to you.</summary>
    private bool StopsBullets => Time.time < _stopsTill;
    private float _stopsTill;

    private int _doing, _sees, _thrusts;
    private bool _near, _hidden;
    private float _way, _nextCover, _goesOn, _nextHidden;
    private bool _striking, _leapt, _noWay, _otherFloor, _openGround, _looksFor, _gunUp;
    private float _duelSince, _struckAt, _rest, _ring, _pace, _nextGoal, _weaveAt, _straight, _nextWay, _noWaySince = -1f, _shownUntil, _hidAt = -1f,
        _lookAt = -1f, _nextHide, _nextGunLook, _levelAt, _setOff, _nextStalk;
    private float _sideways = 1f, _weave = 1f;
    private Vector3 _goal, _wayEnds, _lostAt, _lookedAlong;
    private static int _duelLogs;

    private void TakeUpBlade(float now)
    {
        if (_query != null)
        {
            _query.Cancelled = true;
            _query = null;
        }
        _flankOrdered = _lkpOrdered = false;
        FreeCover();
        Duel = Duel.Charge;
        _duelSince = _struckAt = _levelAt = now;
        _nextGoal = _nextWay = _nextCover = 0f;
        _near = false;
        _weave = Util.Rand(0f, 1f) < 0.5f ? -1f : 1f;
        Go(Tac.Blade, now);
    }

    private void Turn(Duel to, float now, string why)
    {
        if (Duel == to) return;
        if (Duel is Duel.Hide or Duel.Approach or Duel.Load)
        {
            if (to != Duel.Load) FreeCover(); // (he may stay behind the one he has)
            if (_query != null) _query.Cancelled = true;
            _query = null;
        }
        if (_duelLogs < 80)
        {
            _duelLogs++;
            Plugin.Decision($"[{Label}] blade: {Duel} -> {to} ({why}; {Dist:0.0} m away)");
        }
        Duel = to;
        _duelSince = now;
        _nextGoal = 0f;
        _stuckSince = -1f;
        switch (to)
        {
            case Duel.Charge: Stats.Charges++; break;
            case Duel.Strike:
                _thrusts = 2 + (int)Util.Rand(0f, 2.99f);
                _struckAt = now;
                break;
            case Duel.Back: Stats.StepsBack++; break;
            case Duel.Follow: Stats.Followed++; break;
            case Duel.Stalk: Stats.Stalks++; break;
            case Duel.Hide: Stats.NoWays++; break;
            case Duel.Load: Stats.Loads++; break;
        }
    }

    /// <summary>Every frame of his fight, instead of everything a gunman does.</summary>
    private void BladeFight(float now, Vector3 me)
    {
        float dt = Time.deltaTime;
        _doing = MeleeLink.Doing(Ec);
        if (_doing != MeleeLink.None) _stopsTill = now + 3f; // (knocked about he has none of them for a moment)
        int saw = _sees;
        _sees = MeleeLink.Sees(Ec);
        if (_sees != saw && _sees == MeleeLink.AtGuard) Stats.AtGuards++;
        if (_sees != saw && _sees == MeleeLink.Missed) Stats.Misses++;
        if (_sees != saw && _sees == MeleeLink.Heals) Stats.Heals++;
        _loads = MeleeLink.Loads(Ec, _loadHere);
        _loadHere = false;
        CurrentBand = new Band { Min = 0f, Ideal = Reach - Inside, Max = Reach + Outside };
        PinTier = 0;
        _wantFire = false;
        _held = Held.Busy;
        _look = Squad.ThreatCenter;
        Holds = GunHold.Rest;
        UpdateWatched(now);
        if (State is not (Tac.Blade or Tac.Search)) TakeUpBlade(now);

        // In a leap of Melee Overhaul's it moves him.
        if (_doing == MeleeLink.Leaping)
        {
            _hasDest = false;
            _speed = 0;
            _crouch = false;
            _leapt = true;
            if (_threwAt > 0f && now - _threwAt < 6f)
            {
                Stats.NadeLeaps++;
                _threwAt = -99f;
            }
            if (Duel == Duel.Throw) NadeOver(now, "leaps");
            else if (Duel is Duel.Approach or Duel.Stalk or Duel.Load) Turn(Duel.Charge, now, "leaps");
            return;
        }
        // Iskander has his shotgun in his hand (Melee Overhaul 1.5.11): it turns him and shoots. Then he goes on with what he was at.
        if (_doing == MeleeLink.Shooting)
        {
            if (Duel == Duel.Throw) NadeOver(now, "shoots");
            if (Duel == Duel.Load) Ambush(now, me);
            else if (_loads == MeleeLink.Loading) Stay(me, false);
            else Stroll(now, me);
            return;
        }
        if (Immobile)
        {
            Stay(me, false);
            _wantFire = CanHit(me);
            return;
        }
        bool over = BlowsOver(now);
        if (State == Tac.Search)
        {
            SearchState(now, me);
            if (State == Tac.Search)
            {
                AvoidGrenades(now, me);
                return;
            }
        }

        bool known = now - LastSaw < 0.6f || (!Knows && Squad.LostFor < 0.35f);
        if (known || Knows || Duel is Duel.Hide or Duel.Approach) FindWay(now, me);
        float far = Mathf.Max(Dist, _way);
        if (far < RushFrom) _near = true;
        else if (far > RushOver) _near = false;
        WatchAway(now, me);
        WatchGun(now);
        if (Duel != Duel.Throw) LeapOrNade(now, me);
        if (Duel == Duel.Load || WantsLoad(now))
        {
            LoadUp(now, me);
            AvoidGrenades(now, me);
            return;
        }
        if (Duel == Duel.Throw || WantsNade(now, me))
        {
            ThrowNade(now, me);
            AvoidGrenades(now, me);
            return;
        }
        // You've just gone behind something: he doesn't run on at you, he's about to throw one.
        if (now < _weighs && !(Duel == Duel.Approach && _hidAt >= 0f))
        {
            Sidle(now, me, 4f, KeepOff);
            AvoidGrenades(now, me);
            return;
        }
        // (Hiding from you he doesn't see you either.)
        if (_noWay && (known || (Duel == Duel.Hide && now - LastSaw < 8f))) Hide(now, me);
        else if (!known && Duel == Duel.Approach && !_near && (Knows || now - LastSaw < 8f)) Approach(now, me);
        else if (!known && Knows) ComesFor(now, me);
        else if (!known) Follow(now, me);
        else
        {
            if (Duel is Duel.Follow or Duel.Hide) Turn(Duel.Charge, now, Duel == Duel.Hide ? "there's a way to you" : "sees you again");
            if (OtherFloor(now, me))
            {
                if (Duel is not (Duel.Charge or Duel.Approach)) Turn(Duel.Charge, now, "you're on another floor");
            }
            else if (_striking && Duel != Duel.Strike) Turn(Duel.Strike, now, "strikes");
            if (over) AfterBlows(now, me);
            if (Duel is not (Duel.Stalk or Duel.Approach) && LetsYouGo(now, me)) Turn(Duel.Stalk, now, _away == Flees.Looking ? "lets you get away, for a grenade" : "lets you get away, for a leap");
            if (Dist < Reach) Stats.InReach += dt;
            switch (Duel)
            {
                case Duel.Charge: Charge(now, me); break;
                case Duel.Approach: Approach(now, me); break;
                case Duel.Stalk: Stalk(now, me); break;
                case Duel.Strike: Strike(now, me); break;
                case Duel.Back: StepBack(now, me); break;
                default: Circle(now, me); break;
            }
        }
        AvoidGrenades(now, me);
    }

    // ------------------------------------------------------------------ what he knows

    private Vector3 HerSpeed => Visible && Squad.Target != null ? Util.Flat(Squad.Target.Velocity) : Vector3.zero;

    private bool RunsAway(Vector3 me) => Vector3.Dot(HerSpeed, Util.FlatDir(me, Squad.ThreatFeet)) > GetAway;

    /// <summary>A good moment: you reload, heal, look somewhere else, run away from him or have just swung past him.</summary>
    private bool OffGuard(Vector3 me)
    {
        var tgt = Squad.Target;
        if (tgt == null || !Visible) return false;
        return _sees is MeleeLink.Missed or MeleeLink.Heals || tgt.Reloading || RunsAway(me) || (tgt.Player is not null && tgt.LookDot(Eye() - Vector3.up * 0.35f) < 0.1f);
    }

    /// <summary>There's a gun in your hands, not a blade.</summary>
    private bool GunUp(float now)
    {
        if (now < _nextGunLook) return _gunUp;
        _nextGunLook = now + 0.25f;
        var ps = Squad.Target?.Player?.playerShoot;
        return _gunUp = Squad.Target?.Player is null || (Util.Alive(ps) && Weapons.IsRealGun(ps.AttachedGun));
    }

    /// <summary>You're above or below him, and not just in a jump: near as you look, he has to come to you by the stairs.</summary>
    private bool OtherFloor(float now, Vector3 me)
    {
        if (Mathf.Abs(Squad.ThreatFeet.y - me.y) < Flat) _levelAt = now;
        return _otherFloor = now - _levelAt > 0.9f;
    }

    /// <summary>He runs straight at you now: near enough, or you're not looking, reloading, running away from him or from his grenades.</summary>
    private bool Rushes(Vector3 me) =>
        _near || RunsAway(me) || (Dist < RushOff && (OffGuard(me) || Time.time < _rushTill || (Squad.Target is { Reloading: true } && Unseen < 2f)));

    private bool CanHit(Vector3 me)
    {
        var her = Squad.ThreatFeet;
        return Visible && Dist <= Reach && Mathf.Abs(her.y - me.y) < Flat && Vector3.Angle(Util.Flat(Tr.forward), Util.FlatDir(me, her)) < 35f;
    }

    /// <summary>For the game's own script on him: how far away you are, as far as he sees it.</summary>
    public float BladeFar => Visible && Squad?.Target != null ? Util.FlatDist(Tr.position, Squad.Target.Feet) : 5f;

    /// <summary>
    /// His row of blows has just come to an end. Melee Overhaul tells for its slashes; the game's own swing is the "reload" of his
    /// weapon, and he does two to four of those.
    /// </summary>
    private bool BlowsOver(float now)
    {
        bool on = _doing == MeleeLink.None ? Util.Alive(Gun) && Gun.reloading : _doing == MeleeLink.Striking, was = _striking;
        _striking = on;
        if (on)
        {
            _struckAt = now;
            if (!was) Stats.Blows++;
            return false;
        }
        if (_leapt)
        {
            _leapt = false;
            if (Dist > Reach + Outside + 1f) return false; // you got out of the way of it
            if (Duel != Duel.Strike) Turn(Duel.Strike, now, "he has landed");
            return true;
        }
        return was && (_doing != MeleeLink.None || --_thrusts <= 0);
    }

    private static NavMeshPath _bladeWay;
    private static Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<Vector3> _bladeCorners;

    /// <summary>
    /// Is there a way to you, and is it straight? You can be up on a crate or a ledge (a jump of yours is over before he gives up).
    /// </summary>
    private void FindWay(float now, Vector3 me)
    {
        if (now < _nextWay) return;
        _nextWay = now + 0.5f;
        var her = Squad.ThreatFeet;
        int mask = Agent.areaMask;
        bool there = false;
        _openGround = false;
        _wayEnds = me;
        _way = Dist;
        if (NavMesh.SamplePosition(her, out NavMeshHit at, 2f, mask))
        {
            if (!NavMesh.Raycast(me, at.position, out _, mask))
            {
                _openGround = there = true;
                _wayEnds = at.position;
            }
            else
            {
                _bladeWay ??= new NavMeshPath();
                _bladeCorners ??= new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<Vector3>(64);
                _bladeWay.ClearCorners();
                if (NavMesh.CalculatePath(me, at.position, mask, _bladeWay) && _bladeWay.status != NavMeshPathStatus.PathInvalid)
                {
                    int n = _bladeWay.GetCornersNonAlloc(_bladeCorners);
                    if (n > 0) _wayEnds = _bladeCorners[n - 1];
                    _way = 0f;
                    for (int i = 1; i < n; i++) _way += Vector3.Distance(_bladeCorners[i - 1], _bladeCorners[i]);
                    there = _bladeWay.status == NavMeshPathStatus.PathComplete || n >= 64;
                }
            }
            // From where the ground ends he has to reach you.
            if (there && (Util.FlatDist(at.position, her) > Reach - 0.3f || Mathf.Abs(at.position.y - her.y) > Flat)) there = false;
        }
        if (there)
        {
            _noWaySince = -1f;
            _noWay = false;
        }
        else if (_noWaySince < 0f) _noWaySince = now;
        else if (now - _noWaySince > 1.5f) _noWay = true;
    }

    /// <summary>So far from there (along the ground, up to the next wall).</summary>
    private Vector3 Along(Vector3 from, Vector3 by)
    {
        int mask = Agent.areaMask;
        if (!NavMesh.SamplePosition(from, out NavMeshHit on, 1.5f, mask)) return from;
        if (by.sqrMagnitude < 0.01f) return on.position;
        NavMesh.Raycast(on.position, on.position + by, out NavMeshHit end, mask);
        return float.IsInfinity(end.position.x) ? on.position : end.position;
    }

    /// <summary>A place he can walk straight to.</summary>
    private bool Straight(Vector3 me, Vector3 p, out Vector3 spot)
    {
        spot = me;
        if (!NavMesh.SamplePosition(p, out NavMeshHit hit, 0.8f, Agent.areaMask) || NavMesh.Raycast(me, hit.position, out _, Agent.areaMask)) return false;
        spot = hit.position;
        return true;
    }

    // ------------------------------------------------------------------ coming at you

    /// <summary>
    /// The way up to you, from one hiding place to the next (CoverMode.Approach), with a short wait behind each. Where there's none
    /// he runs on in the open (Charge) and keeps looking for the next one.
    /// </summary>
    private void Approach(float now, Vector3 me)
    {
        bool empty = ComesOut(now);
        if (Cover == null || empty || StopsBullets || Rushes(me))
        {
            Turn(Duel.Charge, now, StopsBullets ? "his sword stops your bullets" : _near ? "near enough" : empty ? "your gun is empty" : "a good moment");
            _nextCover = now + 1f;
            Charge(now, me);
            return;
        }
        // Does it still hide him from you?
        if (now >= _nextHidden)
        {
            _nextHidden = now + 0.25f;
            Rays.Spend(1);
            float up = Cover.Kind == CoverKind.Low && CanCrouch ? BodyHeights.Hide : BodyHeights.Top;
            _hidden = Rays.Blocked(Cover.Pos + Vector3.up * (up * Size), Squad.ThreatEye, out _);
        }
        if (_hidAt < 0f)
        {
            MoveTo(Cover.Pos, 3);
            if (!Visible || Vector3.Angle(Util.FlatDir(me, Ahead()), Util.FlatDir(me, Squad.ThreatFeet)) > 70f) _look = Ahead();
            if (Stuck(now))
            {
                Turn(Duel.Charge, now, "stuck");
                _nextCover = now + 1f;
                return;
            }
            if (!Arrived(Cover.Pos, 0.45f))
            {
                if (!_hidden && _query == null && now >= _nextCover) NextCover(now);
                return;
            }
            _hidAt = now;
            _goesOn = now + (Watched ? Util.Rand(0.8f, 1.5f) : Util.Rand(0.3f, 0.8f));
            Stats.Hidden++;
        }
        Stay(Cover.Pos, Cover.Kind == CoverKind.Low);
        if (_query == null && (now >= _goesOn || !_hidden)) NextCover(now);
    }

    private void NextCover(float now)
    {
        _nextCover = now + 1f;
        Search(CoverMode.Approach, true);
    }

    private void Charge(float now, Vector3 me)
    {
        if (Plugin.UseCover.Value && !StopsBullets && _query == null && now >= _nextCover && !Rushes(me)) NextCover(now);
        if (Dist <= Reach + Outside + 0.7f && !_otherFloor)
        {
            if (MyTurn(now)) Turn(Duel.Strike, now, "got to you");
            else
            {
                Rest(now, 0.3f, Outside, 3.2f);
                Turn(Duel.Circle, now, "waits for his turn");
            }
            return;
        }
        if (now >= _nextGoal)
        {
            _nextGoal = now + 0.12f;
            GoalIs(ChargeTo(now, me));
        }
        MoveTo(_goal, 3);
        if (!Visible || Vector3.Angle(Util.FlatDir(me, Ahead()), Util.FlatDir(me, Squad.ThreatFeet)) > 70f) _look = Ahead();
        if (!Stuck(now)) return;
        _straight = now + 2f;
        _nextWay = 0f;
    }

    /// <summary>You run from him, and by the time you're far enough away he can leap at your back, or throw one if you're looking at him.</summary>
    private bool LetsYouGo(float now, Vector3 me)
    {
        if (now < _nextStalk || _striking || _otherFloor || !Visible || Dist <= Reach) return false;
        if (_away == Flees.Looking)
        {
            if (_arms == Arms.Ready || now < _openRest) return false; // (neither: he comes after you behind his guard)
            if (OpenNade(now)) return now - _awaySince > AwayFor && GetsTo(NadeNear, me);
        }
        if (!RunsAway(me) || !MeleeLink.Leap(Ec, out float from, out float wait) || Dist >= from || wait > StalkWait) return false;
        return GetsTo(from, me);
    }

    /// <summary>You're nearer than that and get so far away from him in time, if he only walks. (Otherwise he stays on your heels.)</summary>
    private bool GetsTo(float metres, Vector3 me) =>
        Dist < metres && metres - Dist < (Vector3.Dot(HerSpeed, Util.FlatDir(me, Squad.ThreatFeet)) - StalkPace) * StalkFor;

    private void Stalk(float now, Vector3 me)
    {
        bool can = MeleeLink.Leap(Ec, out float from, out _);
        if (_away == Flees.Looking && _arms != Arms.Ready && OpenNade(now)) (can, from) = (true, NadeNear + 0.5f);
        bool far = Dist >= from;
        string why = _nadeOpen && now < _nadeBlows ? null : _away == Flees.Looking && _arms == Arms.Ready ? "you've got your gun on him" : !can ? "no room for a leap" : now - _duelSince > StalkFor ? "you don't get far enough away"
            : !far && Vector3.Dot(HerSpeed, Util.FlatDir(me, Squad.ThreatFeet)) < StalkPace ? "you've stopped running" : null;
        if (why != null)
        {
            _nextStalk = now + 1.5f;
            Turn(Duel.Charge, now, why);
            Charge(now, me);
            return;
        }
        if (now >= _nextGoal)
        {
            _nextGoal = now + 0.12f;
            GoalIs(Along(Squad.ThreatFeet, Util.FlatDir(me, Squad.ThreatFeet) * (Inside - Reach)));
        }
        MoveTo(_goal, 2);
        SpeedOverride = StalkPace;
    }

    /// <summary>(The game looks for a new way whenever the place changes.)</summary>
    private void GoalIs(Vector3 p)
    {
        if ((p - _goal).sqrMagnitude > 0.04f) _goal = p;
    }

    private Vector3 ChargeTo(float now, Vector3 me)
    {
        // Where you'll be by then.
        var at = Along(Squad.ThreatFeet, Vector3.ClampMagnitude(HerSpeed * Mathf.Min(0.8f, Dist / 12f), 5f));
        var dir = Util.FlatDir(me, at);
        // From side to side while you aim at him, as long as there's room.
        if (_openGround && Visible && Watched && now >= _straight && Dist > Reach + Outside + 2.5f && GunUp(now))
        {
            if (now >= _weaveAt)
            {
                _weave = -_weave;
                _weaveAt = now + Util.Rand(0.4f, 0.75f);
            }
            var side = Vector3.Cross(Vector3.up, dir);
            for (int i = 0; i < 2; i++)
            {
                if (Straight(me, me + dir * 4.5f + side * (_weave * 2.8f), out var spot)) return spot;
                _weave = -_weave;
            }
        }
        return Along(at, dir * (Inside - Reach));
    }

    // ------------------------------------------------------------------ striking

    /// <summary>At most two go in at a time, one after the other.</summary>
    private bool MyTurn(float now)
    {
        int others = 0;
        foreach (var s in Director.List)
        {
            if (s == this || !s.Blade || s.State != Tac.Blade || s.Duel != Duel.Strike || !s.Usable) continue;
            if (!ReferenceEquals(s.Squad?.Target, Squad.Target)) continue;
            if (now - s._duelSince < Apart) return false;
            others++;
        }
        return others < AtOnce;
    }

    /// <summary>How many others are at you with a blade.</summary>
    private int Others()
    {
        int n = 0;
        foreach (var s in Director.List)
            if (s != this && s.Blade && s.State == Tac.Blade && s.Usable && s.Dist < 8f && ReferenceEquals(s.Squad?.Target, Squad.Target)) n++;
        return n;
    }

    private void Strike(float now, Vector3 me)
    {
        if (Dist > Reach + Outside + BreakOff)
        {
            Turn(Duel.Charge, now, "you got away");
            return;
        }
        if (now >= _nextGoal)
        {
            _nextGoal = now + 0.1f;
            var at = Along(Squad.ThreatFeet, HerSpeed * 0.25f);
            float left = Util.FlatDist(me, at) - (Reach - Inside);
            GoalIs(left > 0.15f ? Along(at, Util.FlatDir(me, at) * (Inside - Reach)) : me);
        }
        float to = Util.FlatDist(me, _goal);
        if (to > 0.15f) MoveTo(_goal, to > 2f || RunsAway(me) ? 3 : 2);
        else Stay(me, false);
        // In the middle of a blow he doesn't run along with you: a step out of the way, and it goes past.
        if (_striking) SpeedOverride = _doing == MeleeLink.None ? BlowPace * 2f : BlowPace;
        _wantFire = _doing == MeleeLink.None && CanHit(me);
        if (!_striking && _doing is (MeleeLink.Pausing or MeleeLink.Guarding) && now - _struckAt > WaitsAfter && GunUp(now) && !OffGuard(me))
        {
            Rest(now, 0f, 0f, 3.4f);
            Turn(Duel.Circle, now, "waits behind his guard");
            return;
        }
        // Your guard is up: no use standing before it, so round you, to where it isn't.
        if (!_striking && _sees == MeleeLink.AtGuard && !OffGuard(me))
        {
            Rest(now, 0f, 0f, 3.4f);
            Turn(Duel.Circle, now, "you hold your guard: goes round it");
            return;
        }
        if (_striking || now - _struckAt < 2.5f) return;
        Rest(now, 0.4f, 0f, 3.6f);
        Turn(Duel.Circle, now, "didn't get to strike");
    }

    /// <summary>
    /// After a row of blows. Off your guard you get no rest, and with a gun in your hands he hardly gives you room either: he stays
    /// close and goes round you. Against a blade he usually steps back out of your reach first.
    /// </summary>
    private void AfterBlows(float now, Vector3 me)
    {
        if (Duel != Duel.Strike) return;
        if (OffGuard(me))
        {
            _thrusts = 2;
            _struckAt = now;
            if (_doing != MeleeLink.Pausing) return; // right on
            Rest(now, 0f, -0.5f, 4f);
            Turn(Duel.Circle, now, "you're off your guard: stays on you");
        }
        else if (Others() >= AtOnce)
        {
            Rest(now, Util.Rand(0.8f, 1.6f), Outside + 0.6f, 3.2f);
            Turn(Duel.Back, now, "makes room for the others");
        }
        else if (Util.Rand(0f, 1f) < (GunUp(now) ? 0.75f : 0.25f))
        {
            Rest(now, Util.Rand(0.25f, 0.55f), -0.3f, 3.8f);
            Turn(Duel.Circle, now, "stays close");
        }
        else
        {
            Rest(now, Util.Rand(0.35f, 0.6f), Outside, 3.2f);
            Turn(Duel.Back, now, "steps back");
        }
    }

    private void StepBack(float now, Vector3 me)
    {
        if (_sees == MeleeLink.Missed && MyTurn(now))
        {
            Turn(Duel.Strike, now, "you've missed him");
            Strike(now, me);
            return;
        }
        if (now >= _rest || Dist >= Reach + Outside)
        {
            if (_ring <= Reach + Outside) Rest(now, Util.Rand(0.25f, 0.8f), Outside, 3.2f);
            Turn(Duel.Circle, now, "out of your reach");
            return;
        }
        if (now >= _nextGoal)
        {
            _nextGoal = _rest;
            var away = Util.FlatDir(Squad.ThreatFeet, me);
            PickSide(me);
            bool room = false;
            foreach (float a in BackAngles)
                if (Straight(me, me + Quaternion.AngleAxis(a * _sideways, Vector3.up) * away * 2.4f, out _goal)) { room = true; break; }
            if (!room)
            {
                Rest(now, 0.2f, -0.3f, 3.8f);
                Turn(Duel.Circle, now, "no room behind him");
                return;
            }
        }
        MoveTo(_goal, 2);
        SpeedOverride = 5f;
    }

    private static readonly float[] BackAngles = { 20f, -20f, 55f, -55f };

    // ------------------------------------------------------------------ round you

    private void Rest(float now, float seconds, float outside, float pace)
    {
        _rest = now + seconds;
        _ring = Reach + outside;
        _pace = pace;
    }

    /// <summary>Which way round you: toward your back, but not to where one of the others is.</summary>
    private void PickSide(Vector3 me)
    {
        var her = Squad.ThreatFeet;
        var here = Util.FlatDir(her, me);
        var view = Squad.Target?.View;
        _sideways = Util.Alive(view) && Vector3.SignedAngle(Util.Flat(view.forward), here, Vector3.up) < 0f ? -1f : 1f;
        foreach (var s in Director.List)
        {
            if (s == this || !s.Blade || !s.Usable || Util.FlatDist(s.Tr.position, her) > Reach + 4f) continue;
            float to = Vector3.SignedAngle(here, Util.FlatDir(her, s.Tr.position), Vector3.up);
            if (Mathf.Abs(to) > 60f) continue;
            _sideways = to > 0f ? -1f : 1f;
            return;
        }
    }

    private void Circle(float now, Vector3 me)
    {
        if (Dist > _ring + BreakOff)
        {
            Turn(Duel.Charge, now, "you got away");
            return;
        }
        // (A blow of Melee Overhaul's has its own pause.) You come at him, or it's a good moment: no more waiting.
        bool ready = _doing is not (MeleeLink.Pausing or MeleeLink.Guarding);
        if (ready && (now >= _rest || Dist < Reach - Inside || OffGuard(me)) && !_striking)
        {
            if (MyTurn(now))
            {
                Turn(Duel.Strike, now, "goes in");
                Strike(now, me);
                return;
            }
            _ring = Reach + Outside + 0.6f;
            Stats.Waited += Time.deltaTime;
        }
        Stats.Circled += Time.deltaTime;
        if (now >= _nextGoal || Arrived(_goal, 0.35f))
        {
            if (_nextGoal <= 0f) PickSide(me);
            _nextGoal = now + 0.4f;
            var her = Squad.ThreatFeet;
            var here = Util.FlatDir(her, me);
            bool room = false;
            for (int i = 0; i < 2 && !room; i++)
            {
                // About 2.5 m along the circle; farther in if there's no room out there.
                float step = Mathf.Rad2Deg * 2.5f / Mathf.Max(1.5f, _ring);
                room = Straight(me, her + Quaternion.AngleAxis(step * _sideways, Vector3.up) * here * _ring, out _goal) ||
                       Straight(me, her + Quaternion.AngleAxis(step * _sideways, Vector3.up) * here * (Reach - Inside), out _goal);
                if (!room) _sideways = -_sideways;
            }
            if (!room)
            {
                _goal = me;
                _rest = Mathf.Min(_rest, now); // a corridor: straight at you
            }
        }
        if (Util.FlatDist(_goal, me) > 0.15f) MoveTo(_goal, 2);
        else Stay(me, false);
        SpeedOverride = _pace;
    }

    // ------------------------------------------------------------------ out of sight, or out of reach

    /// <summary>
    /// He runs after you: to where you were last seen, and a little on the way you were going. There he looks round, and then he
    /// searches with his squad.
    /// </summary>
    private void Follow(float now, Vector3 me)
    {
        if (Duel != Duel.Follow || Vector3.Distance(_lostAt, Squad.Lkp) > 3f)
        {
            Turn(Duel.Follow, now, "lost sight of you");
            _lostAt = Squad.Lkp;
            _goal = Along(Squad.Lkp, Vector3.ClampMagnitude(Util.Flat(Squad.LastSeenVelocity), 6f));
            _lookAt = -1f;
            _setOff = now;
            _looksFor = false;
        }
        if (_lookAt < 0f)
        {
            MoveTo(_goal, _looksFor ? 1 : 3);
            if (_looksFor) SpeedOverride = 2.4f;
            _look = Ahead();
            bool there = Arrived(_goal, 0.8f) && Mathf.Abs(_goal.y - me.y) < Flat; // (right below it isn't there)
            if (!there && !Stuck(now) && now - _setOff < 10f) return;
            _lookAt = now;
            _lookedAlong = Util.Flat(Tr.forward).normalized;
        }
        Stay(me, false);
        float t = now - _lookAt;
        _look = Eye() + Quaternion.AngleAxis(Mathf.Sin(t * 3f) * 80f, Vector3.up) * _lookedAlong * 8f;
        if (t < 1.4f) return;
        if (!_looksFor)
        {
            _looksFor = true;
            Squad.Gone(this);
        }
        // Nobody searches (any more): he walks about there.
        _goal = Along(_lostAt, Quaternion.AngleAxis(Util.Rand(0f, 360f), Vector3.up) * Vector3.forward * Util.Rand(3f, 8f));
        _lookAt = -1f;
        _setOff = now;
    }

    private void Hide(float now, Vector3 me)
    {
        if (Duel != Duel.Hide)
        {
            Turn(Duel.Hide, now, "there's no way to you");
            _shownUntil = now + 1f;
            _hidAt = -1f;
        }
        if (now >= _shownUntil)
        {
            if (Cover == null && _query == null && now >= _nextHide)
            {
                _nextHide = now + 3f;
                CurrentBand = new Band { Min = 5f, Ideal = 12f, Max = 30f };
                Search(CoverMode.Hold, true);
            }
            if (Cover != null)
            {
                if (_hidAt < 0f && !Arrived(Cover.Pos, 0.45f))
                {
                    MoveTo(Cover.Pos, 3);
                    _look = Ahead();
                    if (!Stuck(now)) return;
                    FreeCover();
                    _shownUntil = now + 2f;
                    return;
                }
                if (_hidAt < 0f) _hidAt = now;
                Stay(Cover.Pos, Cover.Kind == CoverKind.Low || _crouchHere);
                if (now - _hidAt < 3f) return;
                FreeCover();
                _shownUntil = now + Util.Rand(2f, 3f);
                _hidAt = -1f;
            }
        }
        // Out: as near as he gets, and never still.
        if (now >= _nextGoal || Arrived(_goal, 0.4f))
        {
            _nextGoal = now + Util.Rand(0.6f, 1.1f);
            if (Util.FlatDist(me, _wayEnds) > 3f) _goal = _wayEnds;
            else
            {
                _weave = -_weave;
                var side = Vector3.Cross(Vector3.up, Util.FlatDir(me, Squad.ThreatFeet));
                if (!Straight(me, me + side * (_weave * 3f), out _goal) && !Straight(me, me - side * (_weave * 3f), out _goal)) _goal = me;
            }
        }
        if (Util.FlatDist(_goal, me) > 0.3f) MoveTo(_goal, Util.FlatDist(_goal, me) > 4f ? 3 : 2);
        else Stay(me, false);
    }

    /// <summary>The place to hide he asked for (null = there's none).</summary>
    private void BladeCover(CoverPoint c)
    {
        if (State == Tac.Blade && Duel == Duel.Load)
        {
            LoadCover(c, Time.time);
            return;
        }
        if (State != Tac.Blade || Duel is not (Duel.Hide or Duel.Approach or Duel.Charge)) return;
        if (c == null)
        {
            if (Duel == Duel.Approach) Turn(Duel.Charge, Time.time, "no cover any nearer");
            return;
        }
        if (Duel == Duel.Charge) Turn(Duel.Approach, Time.time, "there's cover on the way");
        TakeCover(c);
        _hidAt = _stuckSince = -1f;
        _hidden = true;
        _nextHidden = Time.time + 0.25f;
    }
}
