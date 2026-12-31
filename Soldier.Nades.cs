using System;
using UnityEngine;
using UnityEngine.AI;

namespace EnhancedCombatAI;

/// <summary>
/// The grenades of a swordsman who carries a lot of them (Npc.Grenades: Iskander): one at a
/// time, only at somebody who is behind something, and never standing still in the open for it. Then he keeps far enough away for his
/// leap and goes to where he sees them come out; Melee Overhaul leaps as soon as they do. If they don't, he comes for them.
///
/// And when you run away from him while you look at him: to where you're going, one, and none for a while after it. (Show him your back
/// and he leaps instead.) See WatchAway. At once, and from a bit nearer, when you run on out of your roll and he has had to hold
/// his stab back (Melee Overhaul, MeleeLink.Flees; the user's idea, 2026-12-31): you can't stab him just then.
///
/// Since 2026-12-29: the leap from farther
/// than NadeFrom, a grenade from nearer, and never while you could shoot him meanwhile. With your gun empty he throws it wherever you
/// are, in cover or in the open. See WatchGun. But at your back he leaps
/// from nearer too, instead of throwing. See LeapsInstead.
///
/// They go off where they hit, and he throws them low, so that you don't wait ages for the bang (2026-12-28).
/// Melee Overhaul moves his arm, too (MeleeLink.Throws, MeleeLink.HoldLeap).
/// </summary>
internal sealed partial class TacSoldier
{
    // Metres over the ground to you: from nearer he comes with his blade; you're farther away: that's for his leap (Melee Overhaul:
    // LeapFrom). (Both the user's numbers, 2026-12-29.)
    private const float NadeNear = 10f, NadeFrom = 25f;
    private const float NadeFlees = 8f;     // ... and from here on when you run on out of your roll
    // Metres to where it lands (to where you're going): at least, and as far as he throws; you came so near: he lets it be; and so much
    // farther away than his leap at your back needs (Melee Overhaul: LeapUnseen) he waits for you to come out.
    private const float LandsNear = 8f, LandsFar = 30f, NadeBreak = 6f, LeapUnseen = 10f, WatchSpare = 1.2f;
    private const float SeesEmpty = 0.25f;  // seconds until he has seen that your gun is empty
    private const float LoadsFor = 0.8f;    // seconds that your reload must still take: he's open while he throws
    private const float LeapsSoon = 1.5f;   // seconds that he holds a grenade back for a leap at your back
    private const float NadeWindUp = 0.55f; // seconds until it leaves his hand
    private const float CoveredFor = 0.4f;  // seconds you must be behind something
    private const float HidesFor = 9f;      // and so long after you went out of sight he still believes you're there
    private const float BesideYou = 1.5f;   // metres to the side of you, if there's no way right to you
    private const float SlipsAway = 5f;     // metres from where it would land: you're out of there, he keeps it
    private const float LurkFor = 1.3f;     // seconds after the bang that he waits for you to come out
    private const float LeapTakes = 1f;     // a leap takes longer than that: it may begin so long before the bang

    private int _nadeStep, _nadeTry;
    private float _nadeLands, _nadeBlows, _nadeGoes = -1f, _nadeAsked = -1f, _nadeFlight, _rushTill, _nextSide, _outSince = -1f, _threwAt = -99f;
    private bool _nadeStands, _threw;
    private Vector3 _nadeSpot, _nadeFor, _sideGoal;
    private float[] _nadeArc = Grenades.Low;
    private static int _nadeLogs;

    /// <summary>So near a live grenade of his own side a swordsman doesn't go (the others keep SafeDistance).</summary>
    private float NadeSpace => Blade ? Grenades.BlastRange + 1f : Grenades.SafeDistance;

    // ------------------------------------------------------------------ are you behind something?

    private float _nextCovered, _covered, _coveredAt, _lookedAt = -99f, _weighs;
    private Vector3 _hides;

    /// <summary>
    /// A few times a second: are you behind something, and where? In sight: your legs are hidden by something near you. Out of sight:
    /// something near where you went stands in between (not his own cover, and he doesn't see that you've gone from there).
    /// </summary>
    private void WatchCover(float now, Vector3 me)
    {
        if (now < _nextCovered) return;
        var tgt = Squad.Target;
        if (tgt == null || !Rays.Spend(1)) return;
        _nextCovered = now + 0.15f;
        _lookedAt = now;
        var eye = Eye();
        bool behind = false;
        Vector3 at;
        if (Visible)
        {
            at = tgt.Feet;
            var legs = at + Vector3.up * 0.7f;
            behind = HerSpeed.magnitude < 4.5f && Rays.Blocked(eye, legs, out float hd) && Vector3.Distance(eye, legs) - hd < 2.5f;
        }
        else if (Unseen < HidesFor)
        {
            at = Squad.LostFor < 0.35f ? Squad.Lkp : Along(Squad.Lkp, Vector3.ClampMagnitude(Util.Flat(Squad.LastSeenVelocity) * 0.6f, 3.5f));
            var chest = at + Vector3.up;
            behind = Rays.Blocked(eye, chest, out float hd) && hd > 3f && Vector3.Distance(eye, chest) - hd < 9f;
        }
        else at = Squad.Lkp;
        if (behind) _hides = at;
        // (Seconds in a row; a single look that says no doesn't end it.)
        if (behind)
        {
            _covered = now - _coveredAt < 0.5f ? _covered + (now - _coveredAt) : 0.01f;
            _coveredAt = now;
        }
        else if (Visible || now - _coveredAt > 0.4f) _covered = 0f;
    }

    // ------------------------------------------------------------------ could you shoot him?

    private Arms _arms;
    private IntPtr _armsGun;
    private bool _armsReal, _armsLoads;
    private float _emptySince, _loadLeft;

    /// <summary>Every frame: is there a gun in your hands that shoots, or one that's empty or being reloaded?</summary>
    private void WatchGun(float now)
    {
        var was = _arms;
        _arms = Arms.None;
        _armsLoads = false;
        var tgt = Squad.Target;
        var ps = tgt?.Player is null ? null : tgt.Player.playerShoot;
        if (!Util.Alive(ps)) return;
        var gun = ps.AttachedGun;
        if (Util.Alive(gun))
        {
            if (gun.Pointer != _armsGun) (_armsGun, _armsReal) = (gun.Pointer, Weapons.IsRealGun(gun));
            if (_armsReal)
            {
                _armsLoads = tgt.Reloading;
                _loadLeft = _armsLoads ? gun.reloadTimer : 0f;
                _arms = _armsLoads || gun.CurrentAmmoCount <= 0 ? Arms.Empty : Arms.Ready;
            }
        }
        if (_arms == Arms.None) _arms = MeleeLink.LeftGun();
        if (_arms == Arms.Empty && was != Arms.Empty) _emptySince = now;
    }

    /// <summary>Your gun is empty, or you've only just begun to reload it: time enough for a throw.</summary>
    private bool GunEmpty(float now) => _arms == Arms.Empty && now - _emptySince >= SeesEmpty && (!_armsLoads || _loadLeft >= LoadsFor);

    /// <summary>He's behind his own cover while your gun is empty, and you're near enough for a grenade, or far enough away for his leap: out he comes.</summary>
    private bool ComesOut(float now) =>
        GunEmpty(now) && Unseen < 2f && ((Dist is > NadeNear and <= NadeFrom && OpenNade(now)) || (MeleeLink.Leap(Ec, out float from, out float wait) && Dist > from && wait <= 0f));

    private float _leapSince = -1f;

    /// <summary>
    /// You aren't looking at him and he can leap at you from here, or from where you'll be in a moment: that's better than a
    /// grenade. (For a while: if nothing comes of it, he throws.)
    /// </summary>
    private bool LeapsInstead(float now)
    {
        if (!MeleeLink.Leap(Ec, out float from, out float wait) || wait > StalkWait || from >= NadeFrom || (Dist <= from && _away != Flees.Back))
        {
            _leapSince = -1f;
            return false;
        }
        if (_leapSince < 0f) _leapSince = now;
        return now - _leapSince < LeapsSoon;
    }

    // ------------------------------------------------------------------ do you run away from him?

    private enum Flees { No, Looking, Back }

    private const float BackingOff = 2.5f;  // m/s away from him while you look at him (GetAway with your back to him)
    private const float LooksAt = 75f;      // degrees: so far off your view he's still in it
    private const float AwayFor = 0.4f;     // seconds that you back away from him: then he throws
    private const float OpenRest = 8f;      // seconds after any grenade of his until one at you in the open
    private const float LeadMost = 16f;     // metres ahead of you
    private const float ComesAfter = 4f;    // m/s: he walks after you while he throws it

    private Flees _away;
    private float _awayAt = -99f, _awaySince, _openRest;
    private bool _nadeOpen;

    /// <summary>Every frame: do you run away from him, and are you looking at him or is your back turned?</summary>
    private void WatchAway(float now, Vector3 me)
    {
        var tgt = Squad.Target;
        var view = tgt?.Player is null ? null : tgt.View;
        if (Visible && Util.Alive(view))
        {
            var ahead = Util.Flat(view.forward);
            var to = Util.FlatDir(Squad.ThreatFeet, me);
            // (Looking straight down on her from above doesn't say where she looks.)
            bool looks = ahead.sqrMagnitude > 0.01f ? Vector3.Angle(ahead, to) < LooksAt + (_away == Flees.Looking ? 8f : _away == Flees.Back ? -8f : 0f) : _away != Flees.Back;
            var kind = looks ? Flees.Looking : Flees.Back;
            if (-Vector3.Dot(HerSpeed, to) > (looks ? BackingOff : GetAway) - (_away == Flees.No ? 0f : 0.8f))
            {
                if (_away != kind) _awaySince = now;
                _away = kind;
                _awayAt = now;
                return;
            }
        }
        if (now - _awayAt > 0.3f) _away = Flees.No;
    }

    /// <summary>He could throw one at you in the open now.</summary>
    private bool OpenNade(float now) =>
        Plugin.UseGrenades.Value && Self.Grenades > 0 && GrenadesLeft > 0 && now >= _kit.NadeRest && now >= _openRest && Grenades.Available;

    /// <summary>
    /// Every frame outside the throw: may Melee Overhaul leap? Never into his own grenade.
    /// </summary>
    private void LeapOrNade(float now, Vector3 me)
    {
        if (now < _nadeBlows && _nadeOpen) MeleeLink.HoldLeap(Ec, _away == Flees.Back && ClearOfNade(now, me) ? 0f : 0.25f);
    }

    /// <summary>A leap now lands after the bang, or well away from it.</summary>
    private bool ClearOfNade(float now, Vector3 me) =>
        now >= _nadeBlows - LeapTakes || (Visible && Util.FlatDist(Squad.ThreatFeet + Util.FlatDir(Squad.ThreatFeet, me) * 1.7f, _nadeSpot) > NadeSpace + 1f);

    /// <summary>Where you'll be when it gets there, if you go on like that (up to the next wall).</summary>
    private Vector3 WhereYouGo(Vector3 me, float until)
    {
        Vector3 v = HerSpeed, at = Squad.ThreatFeet;
        // (The farther, the longer it flies: Grenades.Plan.)
        for (int i = 0; i < 3; i++)
            at = Squad.ThreatFeet + Vector3.ClampMagnitude(v * (until + Grenades.HardFlight(Util.FlatDist(me, at))), LeadMost);
        return Along(Squad.ThreatFeet, at - Squad.ThreatFeet);
    }

    // ------------------------------------------------------------------ when

    /// <summary>Every frame of his fight: is it time for a grenade? Then he begins to throw it.</summary>
    private bool WantsNade(float now, Vector3 me)
    {
        if (!Plugin.UseGrenades.Value || Self.Grenades <= 0 || GrenadesLeft <= 0 || now < _kit.NadeRest) return false;
        bool flees = _sees == MeleeLink.Flees;
        if (_striking || (Duel is not (Duel.Charge or Duel.Approach or Duel.Hide or Duel.Follow or Duel.Stalk) && !(flees && Duel is Duel.Strike or Duel.Circle or Duel.Back))) return false;
        if (LoadsFirst(now)) return false; // (his shotgun: Soldier.Load.cs)
        float far = Util.FlatDist(me, Squad.ThreatFeet);
        if (far < (flees ? NadeFlees : NadeNear) || far > NadeFrom) return false;
        WatchCover(now, me);
        // (While you can shoot he keeps his guard up. In your hands a blade: only at you in cover, or when you back away from him.)
        bool empty = GunEmpty(now), open = _covered <= 0f;
        if (_arms != Arms.None && !empty) return false;
        var at = _hides;
        if (open)
        {
            if (!Visible || !(empty || flees || (_away == Flees.Looking && now - _awaySince >= AwayFor)) || !OpenNade(now) || LeapsInstead(now)) return false;
            at = WhereYouGo(me, NadeWindUp);
        }
        far = Util.FlatDist(me, at);
        if (far > LandsFar || far < LandsNear) return false;
        if (!open)
        {
            _weighs = now + 0.1f;
            if (_covered < CoveredFor) return false;
            if (!Grenades.Available) return NoNades(now, 5f);
        }
        if (Grenades.Near(Self, at, NadeSpace)) return NoNades(now, 0.5f); // (there's one already)
        if (now - _nadeAsked > 0.3f || Vector3.Distance(_nadeFor, at) > 1.5f)
        {
            _nadeSpot = _nadeFor = at;
            _nadeStep = _nadeTry = 0;
            _nadeArc = Grenades.Low;
        }
        _nadeAsked = now;
        switch (NadePlan(out string why))
        {
            case Arc.Later: return false; // (the frame's rays ran out: it goes on with the next)
            case Arc.None:
                if (why == null && ++_nadeTry <= 3)
                {
                    // No low way right to you: round one side of what you're behind, then the other, then high over it.
                    var side = Vector3.Cross(Vector3.up, Util.FlatDir(me, _nadeFor));
                    _nadeSpot = _nadeTry == 3 ? _nadeFor : Along(_nadeFor, side * (_nadeTry == 1 ? BesideYou : -BesideYou));
                    _nadeArc = _nadeTry == 3 ? Grenades.High : Grenades.Low;
                    _nadeStep = 0;
                    return false;
                }
                if (why != null && _nadeLogs++ < 20) Plugin.Decision($"[{Label}] keeps his grenades: {why}");
                return NoNades(now, why != null ? 1.2f : 0.6f);
        }
        float bang = NadeWindUp + _nadeFlight;
        if (_doing != MeleeLink.None && !MeleeLink.Throws(Ec, _nadeSpot, NadeWindUp, bang - LeapTakes)) return NoNades(now, 0.2f);
        _nadeGoes = now + NadeWindUp;
        _nadeBlows = now + bang;
        _nadeStep = 0;
        _threw = false;
        _outSince = -1f;
        _nadeOpen = open;
        _openRest = now + OpenRest;
        _nadeStands = !open && Duel == Duel.Approach && _hidAt >= 0f;
        Turn(Duel.Throw, now, (empty ? _armsLoads ? "you reload, " : "your gun is empty, " : "")
            + (open ? flees ? "you run on after your roll: a grenade at once" : _away == Flees.Looking ? "you back away and look at him: a grenade" : "you're in the open: a grenade"
                : Visible ? "you're behind something: a grenade" : $"you're in cover, out of sight for {Unseen:0.0} s: a grenade"));
        if (empty) Stats.EmptyNades++;
        return true;
    }

    private bool NoNades(float now, float wait)
    {
        _kit.NadeRest = now + wait;
        _nadeAsked = -1f;
        _weighs = 0f;
        return false;
    }

    /// <summary>Is there a way for it to that place, with nobody of his own side there? (None without a reason: something is in the way.)</summary>
    private Arc NadePlan(out string why)
    {
        why = null;
        var arc = Grenades.Plan(OverShoulder(), _nadeSpot + Vector3.up * 0.15f, ref _nadeStep, out _, out _nadeFlight, _nadeArc);
        if (arc != Arc.Clear) return arc;
        why = NadeWouldHit();
        return why != null ? Arc.None : Arc.Clear;
    }

    /// <summary>One of his own side near that place, or you, if it's somebody else he throws it at.</summary>
    private string NadeWouldHit()
    {
        if (Plugin.AvoidFriendlyFire.Value && Allies.BlastWouldHit(Self, _nadeSpot, Grenades.SafeDistance, out string who, false)) return who;
        if (Squad.Target?.Player is not null) return null;
        var her = RangeRings.Player();
        return Util.Alive(her) && Vector3.Distance(her.transform.position, _nadeSpot) < Grenades.SafeDistance + 1f ? "you're there, and it isn't meant for you" : null;
    }

    /// <summary>His left hand as he lets go of it: over his shoulder, an arm's length ahead.</summary>
    private Vector3 OverShoulder() => Eye() + (Tr.forward * 0.3f - Tr.right * 0.2f + Vector3.up * 0.1f) * Size;

    private Vector3 LeftHand()
    {
        var over = OverShoulder();
        var anim = Util.Alive(Ec.Ik) ? Ec.Ik.animator : null;
        var hand = Util.Alive(anim) && anim.isHuman ? anim.GetBoneTransform(HumanBodyBones.LeftHand) : null;
        return Util.Alive(hand) && Vector3.Distance(hand.position, over) < 0.5f ? hand.position : over;
    }

    // ------------------------------------------------------------------ the throw, and what comes after it

    /// <summary>The grenade, and the wait for you to come out, frame by frame.</summary>
    private void ThrowNade(float now, Vector3 me)
    {
        if (_striking || (Visible && Dist < NadeBreak))
        {
            NadeOver(now, _striking ? "strikes" : "you're too near for that");
            return;
        }
        if (_threw)
        {
            Lurk(now, me);
            return;
        }
        if (_nadeStands) Stay(me, false);
        else if (_nadeOpen && Dist > LandsNear - 1f)
        {
            MoveTo(Squad.ThreatFeet, 3);
            SpeedOverride = ComesAfter;
        }
        else Sidle(now, me, 4f, KeepOff);
        _look = _nadeSpot + Vector3.up;
        if (now < _nadeGoes) return;
        var from = LeftHand();
        // (You've gone on, or another way: to where you go now, if there's still time and room for that.)
        if (_nadeOpen && Visible && _nadeStep == 0 && now < _nadeGoes + 0.05f)
        {
            var on = WhereYouGo(me, 0f);
            if (Util.FlatDist(me, on) is > LandsNear - 1f and <= LandsFar && !Grenades.Near(Self, on, NadeSpace) && Grenades.Plan(from, on + Vector3.up * 0.15f, ref _nadeStep, out _, out _, _nadeArc) == Arc.Clear) _nadeSpot = on;
            _nadeStep = 0;
        }
        string why = !_nadeOpen && Visible && Util.FlatDist(Squad.ThreatFeet, _nadeSpot) > SlipsAway ? "you're out of there" : NadeWouldHit(); // (somebody may have run there meanwhile)
        var v = Vector3.zero;
        float t = 0f;
        if (why == null)
        {
            var arc = Grenades.Plan(from, _nadeSpot + Vector3.up * 0.15f, ref _nadeStep, out v, out t, _nadeArc);
            if (arc == Arc.Later && now < _nadeGoes + 0.1f) return;
            if (arc == Arc.None && !_nadeOpen && _nadeArc != Grenades.High)
            {
                // (Not low any more: high over what you're behind.)
                _nadeArc = Grenades.High;
                _nadeStep = 0;
                arc = Grenades.Plan(from, _nadeSpot + Vector3.up * 0.15f, ref _nadeStep, out v, out t, _nadeArc);
            }
            if (arc != Arc.Clear) why = "something is in the way after all";
            else if (!Grenades.Throw(this, from, v, t, _nadeSpot, true)) why = "there's none";
        }
        if (why != null)
        {
            MeleeLink.HoldLeap(Ec, 0f);
            NadeOver(now, "keeps the grenade: " + why, 0.5f);
            return;
        }
        _threw = true;
        _threwAt = now;
        _kit.GrenadesThrown++;
        if (!_nadeOpen) Stats.Nades++;
        Squad.Bark(this, "grenade");
        if (_nadeLogs++ < 60)
            Plugin.Decision($"[{Label}] threw a grenade {Util.FlatDist(me, _nadeSpot):0} m ({Vector3.Distance(_nadeSpot, Squad.ThreatFeet):0.0} m from where he thinks you are, flight {t:0.0} s, {GrenadesLeft} left)");
        _nadeLands = now + t;
        _nadeBlows = _nadeLands;
        if (_nadeOpen)
        {
            Stats.OpenNades++;
            NoNades(now, _nadeBlows - now + Util.Rand(2.5f, 4.5f)); // (never two in a row, at you in cover neither)
            _nadeGoes = -1f;
            _threw = false;
            _covered = 0f;
            Turn(Duel.Stalk, now, "lets you run from it");
            return;
        }
        _watch = me;
        _watchNo = 0;
        _watchBest = -1f;
        _nextShift = 0f;
    }

    /// <summary>So far from you he waits: his leap has to have room.</summary>
    private float KeepOff => MeleeLink.Leap(Ec, out _, out _) ? LeapUnseen + WatchSpare : LandsNear;

    private Vector3 _watch;
    private int _watchNo;
    private float _watchBest, _nextShift;
    private static readonly float[] WatchSides = { 0f, 2.5f, -2.5f, 5f, -5f };

    /// <summary>
    /// It's on its way or has gone off: he keeps far enough away for his leap, goes to where he sees you come out, and gets
    /// clear for the leap when you do. (Out of sight behind his own cover he only comes out once it lands.)
    /// </summary>
    private void Lurk(float now, Vector3 me)
    {
        WatchCover(now, me);
        bool leaps = MeleeLink.Leap(Ec, out float from, out float wait), behind = _covered > 0f, live = now < _nadeBlows;
        _look = Visible ? Squad.ThreatCenter : _hides + Vector3.up;
        if (leaps)
        {
            MeleeLink.HoldLeap(Ec, Visible && ClearOfNade(now, me) && !behind ? 0f : 0.25f);
        }
        if (Visible && !behind)
        {
            if (_outSince < 0f) _outSince = now;
            // Out you are. He doesn't run at you now: nearer he can't leap. (You look at him and are too near for that: he comes for you.)
            float far = Util.FlatDist(me, Squad.ThreatFeet);
            if (!leaps || far < from || now - _outSince > (live ? 2.2f : 1.2f))
            {
                _rushTill = now + 2.5f;
                NadeOver(now, "you've come out");
                return;
            }
        }
        else _outSince = -1f;
        if (now >= _nadeBlows + LurkFor)
        {
            if (leaps) MeleeLink.HoldLeap(Ec, 0f);
            NadeOver(now, "you stay in there: comes for you");
            return;
        }
        if (_nadeStands && (now < _nadeLands || Cover is { Kind: CoverKind.Low }))
        {
            Stay(me, now < _nadeLands - 0.2f && Cover is { Kind: CoverKind.Low });
            return;
        }
        LooksForWatch(me, KeepOff);
        // Round that place, never quite still.
        if (now >= _nextShift || Util.FlatDist(_sideGoal, me) < 0.3f)
        {
            _nextShift = now + Util.Rand(0.5f, 0.9f);
            _weave = -_weave;
            if (Util.FlatDist(_watch, me) > 1.5f) _sideGoal = _watch;
            else if (!Straight(me, _watch + Vector3.Cross(Vector3.up, Util.FlatDir(me, _hides)) * (_weave * 1.3f), out _sideGoal)) _sideGoal = _watch;
        }
        if (Util.FlatDist(_sideGoal, me) > 0.25f)
        {
            MoveTo(_sideGoal, 2);
            SpeedOverride = Util.FlatDist(_sideGoal, me) > 1.5f ? 5f : 3f;
        }
        else Stay(me, false);
    }

    /// <summary>One place a frame, up to five of them: from which does he see both sides of what you're behind?</summary>
    private void LooksForWatch(Vector3 me, float off)
    {
        if (_watchNo >= WatchSides.Length || !Rays.Spend(2)) return;
        var to = Util.FlatDir(_hides, me);
        var side = Vector3.Cross(Vector3.up, to);
        float push = Mathf.Max(0f, off - Util.FlatDist(me, _hides)), s = WatchSides[_watchNo++];
        if (!Straight(me, me + side * s + to * push, out var spot)) return;
        float sees = -Mathf.Abs(s) * 0.05f - (Util.FlatDist(spot, _hides) < off - 0.3f ? 0.6f : 0f);
        var eye = spot + Vector3.up * (1.6f * Size);
        for (int i = -1; i <= 1; i += 2)
        {
            var way = Along(_hides, side * (i * 3f));
            if (Util.FlatDist(way, _hides) > 1.2f && !Rays.Blocked(eye, way + Vector3.up * 1.3f, out _)) sees += 1f;
        }
        if (sees <= _watchBest) return;
        _watchBest = sees;
        _watch = spot;
        _nextShift = 0f;
    }

    private void NadeOver(float now, string why, float rest = 0f)
    {
        NoNades(now, rest > 0f ? rest : Util.Rand(2.5f, 4.5f));
        _nadeGoes = -1f;
        _threw = false;
        _covered = 0f;
        Turn(_noWay ? Duel.Hide : Duel.Charge, now, why);
        if (_noWay) (_shownUntil, _hidAt) = (now + 1f, -1f);
    }

    /// <summary>From one side to the other: never still, and no nearer than that many metres (0: than he is).</summary>
    private void Sidle(float now, Vector3 me, float pace, float off = 0f)
    {
        if (now >= _nextSide || Util.FlatDist(_sideGoal, me) < 0.35f)
        {
            _nextSide = now + Util.Rand(0.6f, 1.1f);
            _weave = -_weave;
            var to = Util.FlatDir(me, Squad.ThreatFeet);
            var side = Vector3.Cross(Vector3.up, to);
            var from = me - to * Mathf.Clamp(off - Util.FlatDist(me, Squad.ThreatFeet), 0f, 3f);
            if (!Straight(me, from + side * (_weave * 3f), out _sideGoal) && !Straight(me, from - side * (_weave * 3f), out _sideGoal)) _sideGoal = me;
        }
        if (Util.FlatDist(_sideGoal, me) > 0.3f)
        {
            MoveTo(_sideGoal, 2);
            SpeedOverride = pace;
        }
        else Stay(me, false);
    }
}
