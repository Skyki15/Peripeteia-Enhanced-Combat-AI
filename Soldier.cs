using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace EnhancedCombatAI;

/// <summary>For the log: what an enemy that sees its target is doing about it, or what keeps it from firing.</summary>
internal enum Held { Firing, Busy, Aim, Pause, Cover, Gun, Mate, Raising, Turning, Empty }

internal enum Tac
{
    /// <summary>Just started fighting (or lost its cover): looking for cover.</summary>
    Engage,
    MoveToCover,
    /// <summary>Down behind cover, waiting to peek.</summary>
    InCover,
    /// <summary>Up or stepped out, shooting at the target.</summary>
    Peek,
    /// <summary>Covering a squadmate: firing at the target or where it was last seen.</summary>
    Suppress,
    Reload,
    /// <summary>No cover around: keeps moving sideways at its distance and shoots.</summary>
    Skirmish,
    /// <summary>Lost the target: holds its cover watching where it was.</summary>
    Hold,
    /// <summary>Standing up to throw a grenade at where the target hides.</summary>
    Throw,
    /// <summary>The target is close and freshly seen: no peeking, push in / back off / hold by its push style.</summary>
    Close,
    /// <summary>The squad lost the target a while ago: leading or following its search.</summary>
    Search,
    /// <summary>It fights with a sword or a bayonet (Soldier.Melee.cs).</summary>
    Blade,
}

/// <summary>
/// What stays with an enemy from one fight to the next: a TacSoldier only lasts as long as the game keeps the enemy in its
/// attack state.
/// </summary>
internal sealed class Kit
{
    private static readonly Dictionary<int, Kit> All = new(); // by instance id

    /// <summary>Rolled once per enemy: whether a careful (rifle, pistol) one is one of the aggressive few.</summary>
    public readonly float Roll = UnityEngine.Random.value;
    public int GrenadesThrown;
    /// <summary>No grenades of a swordsman's before that (Soldier.Nades.cs).</summary>
    public float NadeRest;

    public static Kit Of(EnemyController ec)
    {
        int id = ec.GetInstanceID();
        if (All.TryGetValue(id, out var kit)) return kit;
        if (All.Count > 2000) All.Clear();
        return All[id] = new Kit();
    }
}

/// <summary>
/// One fighting enemy. Each frame, inside the game's attack code (EnemyController.gunBehaviour), it decides where to
/// go, how fast, where to look and aim, whether to crouch and whether to pull the trigger; the game's own update then
/// paths there, sets the speed and animation, turns the body and gun, and fires. Nothing else of the game's AI changes:
/// perception, stealth, alarms, barks, hurt reactions and the search after a fight are the game's.
/// </summary>
internal sealed partial class TacSoldier
{
    private static int _serial;

    public readonly EnemyController Ec;
    public readonly IntPtr Key;
    public readonly Transform Tr;
    public readonly NavMeshAgent Agent;
    public readonly string Label;
    public TacSquad Squad;
    public Role Role = Role.Rifleman;

    private readonly Kit _kit;

    /// <summary>When it last fired a shot (its magazine went down).</summary>
    public float LastShotAt = -999f;

    /// <summary>
    /// Aggressive by nature: shotgun and SMG users always; riflemen and pistol users only the [Squad] AggressiveShare of
    /// them; support gunners, marksmen, snipers, machine gunners and launchers never. (A CIA agent with a machine gun is one of
    /// the riflemen here.)
    /// </summary>
    public bool RolledAggressive => W != null && (W.Push == PushStyle.Aggressive ||
        ((Agile ? !KeepsAway : W.Push == PushStyle.Careful && Role is Role.Rifleman or Role.Flanker) && _kit.Roll < Plugin.AggressiveShare.Value));

    /// <summary>
    /// Fights aggressively right now: closes in, bounds across open ground, is sent round the flank first. The
    /// aggressive by nature, plus every rifleman and pistol user while its squad's machine gunner lays down fire
    /// (fire and move up).
    /// </summary>
    public bool Aggressive => RolledAggressive ||
        (W != null && W.Push == PushStyle.Careful && Role is Role.Rifleman or Role.Flanker && Squad != null && Squad.GunnerCovering);

    public bool SaidAggressive;

    /// <summary>
    /// Never pushes in: snipers and marksmen hold their ground, and machine and support gunners keep the target's head
    /// down so the others can push (they're the first asked for covering fire). Nor does one that can't move at all.
    /// </summary>
    public bool NeverPushes => W == null || Immobile || (Agile ? KeepsAway : W.Push == PushStyle.Never || Role is Role.Marksman or Role.Support);

    /// <summary>
    /// Can't move: the game gave it no run speed (a guard placed to stand its post), or it got stuck on the way to cover
    /// three times in a row. It fights from where it stands instead of being sent to cover over and over.
    /// </summary>
    public bool Immobile;
    private int _stuckRuns;

    private void SetImmobile(string why)
    {
        if (Immobile) return;
        Immobile = true;
        FreeCover();
        if (_query != null)
        {
            _query.Cancelled = true;
            _query = null;
        }
        _flankOrdered = false;
        _lkpOrdered = false;
        Plugin.Decision($"[{Label}] can't move ({why}): fights from where it stands");
        Go(Tac.Hold, Time.time);
    }

    /// <summary>The fight of one that can't move: stand, shoot what it sees, reload where it is, duck when pinned hard.</summary>
    private void StandYourGround(float now, Vector3 me)
    {
        Stay(me, HeldDown >= 3);
        if (Util.Alive(Gun) && !Gun.reloading && Gun.CurrentAmmoCount <= 0 && Gun.AmmoCount > 0) Ec.reloadin = true;
        AimAtTarget(false);
        _wantFire = Visible && Squad.TargetUp && Settled(now) && BurstAllows(now, false);
    }

    public Shoot Gun;
    private IntPtr _gunPtr;
    public WeaponProfile W;

    public Tac State = Tac.Engage;
    private float _stateSince;
    public CoverPoint Cover;
    private CoverQuery _query;
    private CoverMode _queryMode;
    private bool _moveUrgent, _reloadAfterMove, _flankOrdered, _lkpOrdered;
    private float _hideUntil, _peekUntil, _nextRetry, _nextBand, _nextExposure, _nextSkirmish, _nextLookout, _stuckSince = -1f;
    private int _exposedCount;
    private Vector3 _skirmishDest;
    private bool _reloadStarted;
    private float _reloadAt;
    private int _reloadCalls;

    // What the game's update gets (applied right after its gunBehaviour call).
    private Vector3 _dest;
    private bool _hasDest;
    private int _speed;
    private Vector3 _look;
    private bool _crouch, _crouchState, _crouchApplied, _wantFire, _closeStand, _crouchHere;
    private float _standUpAt = -10f, _noSuppressUntil;

    public bool Visible;
    /// <summary>It sees your head, but not your chest: that's what it shoots at then.</summary>
    public bool HeadOnly;
    public float LastSaw = -999f, DamagedAt = -999f, LastActive;
    private float _nextVis, _gamePerceived = -999f;

    private int _lastAmmo = -1, _burstShots, _burstShotsMax;
    private bool _bursting;
    private float _burstEnd, _pauseEnd, _semiNext;
    public float SuppressUntil;
    private float _downUntil; // hit while it was up: no covering fire until then

    private float _origStopping = -1f, _origAccel = -1f, _dryUntil, _crouchSince, _nextHeight, _relocateCooldown, _peekSaw;
    public float RunningSince = -1f;
    // The current move, for the speed log (Moves.Track).
    public bool MoveSeg;
    public float MoveTop, MoveStart;
    public int MoveMode;
    public Vector3 MoveFrom;
    private float _wantTime, _blockFriendly, _blockLowered, _blockAlign, _blockCycling, _blockMate, _blockCover, _blockWall, _missSum;
    private int _peekShots, _missCount, _matePeeks;

    /// <summary>This enemy in the list of everyone on a side (for its line of fire and grenades).</summary>
    public Npc Self => Allies.Of(Ec);

    /// <summary>The corner the target would come round, while it's out of sight.</summary>
    public readonly CornerWatch Corner = new();
    /// <summary>How pinned down it is by the player's fire, and the tier this frame (0 none ... 4 extreme).</summary>
    public readonly PinMeter Pin = new();
    public int PinTier;
    private int _lastTier;
    private float _pinnedSince;
    private bool _preAimed;
    /// <summary>Not pinned down enough to stop it moving up, flanking or relocating without need.</summary>
    private bool Calm => HeldDown < 2;
    private bool UseCorner => !Visible && Corner.Valid;

    /// <summary>Where it's told to aim this frame (for the shot measurements).</summary>
    public Vector3 LastLook => _look;
    public bool WantsFire => _wantFire && !_handsOff;
    /// <summary>
    /// Right before a shot the game wants a clear line from the enemy's head to where ITS senses last had the target
    /// (Patches.LastLookPost). In covering fire that place is often behind a wall by then, and about half of the shots never
    /// came. The mod has looked along the gun by itself (GunClear, GetsThere), so then the game's look doesn't count. Nor does it
    /// when it sees just your head: that place, 0.7 m above your feet, is behind your cover. For the CIA agent it never does.
    /// </summary>
    public bool SkipsLastLook => WantsFire && (Agile || Blade || HeadOnly || State == Tac.Suppress);
    private Held _held;

    public void RecordShot(float miss)
    {
        _missSum += miss;
        _missCount++;
    }
    private bool _handsOff;
    public bool Released;

    public readonly AimModel Aim = new();
    public Band CurrentBand;
    public float Dist;

    /// <summary>
    /// Set by Sidearm each frame for a shotgunner that carries a pistol (null otherwise): its distances and moves follow
    /// the shotgun even while it holds the pistol at range.
    /// </summary>
    public WeaponProfile RoleW;

    /// <summary>Moving up to a cover (or across open ground) closer to the target.</summary>
    public bool Advancing => State == Tac.MoveToCover && _queryMode == CoverMode.Advance && Cover != null;

    /// <summary>How big it is: 1.14 for most enemies, 1.7 for Wardens. What was measured on the model is for 1.</summary>
    public readonly float Size;
    /// <summary>The game's women have no crouch in their animator: told to crouch, they stay on their feet.</summary>
    public readonly bool CanCrouch = true;

    public TacSoldier(EnemyController ec)
    {
        Ec = ec;
        Key = ec.Pointer;
        _kit = Kit.Of(ec);
        Tr = ec.transform;
        Size = Mathf.Clamp(Tr.lossyScale.y, 0.5f, 3f);
        var anim = ec.anim;
        if (Util.Alive(anim) && anim.layerCount > BodyLayer && Engine.HasState(anim, BodyLayer, Animator.StringToHash(AnimStand)))
            CanCrouch = Engine.HasState(anim, BodyLayer, Animator.StringToHash(AnimCrouch));
        Agent = ec.agent;
        string n = ec.CharacterName;
        if (string.IsNullOrEmpty(n)) n = ec.gameObject.name;
        Label = $"{n}#{++_serial}";
        Rays.Init(ec);
        if (Util.Alive(Agent))
        {
            _origStopping = Agent.stoppingDistance;
            Agent.stoppingDistance = 0.2f; // stop on the cover spot, not a metre short of it
            _feetOffset = Vector3.down * Agent.baseOffset;
            _origAccel = Agent.acceleration;
            if (Plugin.Acceleration.Value > 0f && Agent.acceleration < Plugin.Acceleration.Value) Agent.acceleration = Plugin.Acceleration.Value;
        }
        Moves.Describe(ec);
        RefreshGun();
        try { Acro = AgentBody.Of(ec); }
        catch (Exception e) { Util.Warn("agent-parts", e); }
        float now = Time.time;
        _stateSince = now;
        LastActive = now;
        // A guard the level placed to stand its post: the game gives it no run speed, so it can't go anywhere.
        try
        {
            if (ec.runSpeed < 0.1f)
            {
                Immobile = true;
                State = Tac.Hold;
                Plugin.Decision($"[{Label}] can't move (the game gives it no run speed: a guard at its post): fights from where it stands");
            }
        }
        catch { }
        Aim.Reset(now);
    }

    public bool Usable => !Released && Util.Alive(Ec) && Util.Alive(Tr) && Util.Alive(Agent);

    private Vector3 _feetOffset;
    private float _nextFeet;

    /// <summary>
    /// Where it stands on the floor. The enemy's own position is about 0.9 m up (the agent's base offset), so the floor
    /// under it comes from the navmesh (a few times a second). In a jump: where it will land.
    /// </summary>
    public Vector3 Feet
    {
        get
        {
            if (Acro is { Now: AgentMove.Jump }) return Acro.Goal;
            var p = Tr.position;
            float now = Time.time;
            if (now >= _nextFeet)
            {
                _nextFeet = now + 0.25f;
                if (NavMesh.SamplePosition(p, out NavMeshHit hit, 2.5f, Agent.areaMask) && Mathf.Abs(hit.position.y - p.y) < 2.4f)
                    _feetOffset = new Vector3(0f, hit.position.y - p.y, 0f);
            }
            return p + _feetOffset;
        }
    }
    public bool IsRelocating => State == Tac.MoveToCover && !_moveUrgent;
    public bool CanTakeOrders => Usable && W != null && !_flankOrdered && !_lkpOrdered && _query == null && Calm && !Immobile &&
                                 (State is Tac.InCover or Tac.Peek or Tac.Hold or Tac.Skirmish);
    public bool CanSuppress => Usable && W != null && Cover != null && Cover.CanShoot && AmmoFrac > 0.25f && HeldDown < 3 &&
                               Time.time >= _downUntil && Time.time >= _noSuppressUntil && (State is Tac.InCover or Tac.Peek or Tac.Hold);
    public int MagSize => Util.Alive(Gun) ? Gun.AmmoCount : 0;
    public float AmmoFrac => Util.Alive(Gun) && Gun.AmmoCount > 0 ? (float)Gun.CurrentAmmoCount / Gun.AmmoCount : 1f;

    public static bool Eligible(EnemyController ec)
    {
        if (ec.status != EnemyController.AIStatus.attacking || Topielec.Is(ec)) return false;
        if (!ec.hasGun || !Util.Alive(ec.attachedGun)) return false;
        var ag = ec.agent;
        if (!Util.Alive(ag) || !ag.isActiveAndEnabled || !ag.isOnNavMesh) return false;
        var hp = ec.health;
        if (Util.Alive(hp) && (hp.dead || hp.unconcious)) return false;
        if (Util.Alive(ec.tankComponent)) return false;        // vehicles fight their own way
        if (Util.Alive(ec.SniperOverwatchZone)) return false;  // placed snipers have their own overwatch logic
        return true;
    }

    private void RefreshGun()
    {
        var g = Ec.attachedGun;
        if (!Util.Alive(g))
        {
            Gun = null;
            W = null;
            _gunPtr = IntPtr.Zero;
            return;
        }
        if (g.Pointer == _gunPtr) return;
        _gunPtr = g.Pointer;
        Gun = g;
        W = Weapons.Get(g);
        _lastAmmo = g.CurrentAmmoCount;
        // The gun's spread is scaled per shot (Shots.Pre), not through its recoil.
    }

    // ------------------------------------------------------------------ per frame (from the gunBehaviour prefix)

    public void FrameTick()
    {
        float now = Time.time;
        LastActive = now;
        RefreshGun();
        _leanWanted = false; // set again below while it peeks round a corner
        _leanOut = _leanLow = false; // ...and these when it leans out there, and crouched
        SpeedOverride = 0f;  // set again below while it searches
        if (W == null || Squad == null || now < _dryUntil)
        {
            _wantFire = true;
            _hasDest = false;
            _handsOff = true;
            Holds = GunHold.Rest;
            // The game moves it around now (out of ammo, switching weapons): not in a crouch.
            if (_crouchState) StandUpNow(now);
            return;
        }
        _handsOff = false;
        Track(now);
        Squad.Refresh();
        var me = Feet;
        Dist = Util.FlatDist(me, Squad.ThreatFeet);
        if (Blade)
        {
            if (Ec.suspicionIncrease > 0f) _gamePerceived = now;
            UpdateVisibility(now);
            BladeFight(now, me);
            return;
        }
        CurrentBand = Nearer(Weapons.BandFor(RoleW ?? W, Squad, Dist, Aggressive));
        if (Ec.suspicionIncrease > 0f) _gamePerceived = now;
        UpdateVisibility(now);
        TrackShots(now);
        if (Visible && State is Tac.Peek or Tac.Suppress) _peekSaw += Time.deltaTime;
        UpdatePin(now);
        UpdateWatched(now);
        if (!Visible) Corner.Update(this, now);

        _wantFire = false;
        _held = Held.Busy;
        _look = UseCorner ? Corner.AimPoint : Squad.ThreatCenter;

        if (Immobile) StandYourGround(now, me);
        else UpdateClose(now);
        if (!Immobile)
        switch (State)
        {
            case Tac.Close: Close(now, me); break;
            case Tac.Search: SearchState(now, me); break;
            case Tac.Engage: Engage(now, me); break;
            case Tac.MoveToCover: MoveToCover(now, me); break;
            case Tac.InCover: InCover(now); break;
            case Tac.Peek: Peek(now); break;
            case Tac.Suppress: Suppress(now); break;
            case Tac.Reload: Reload(now, me); break;
            case Tac.Skirmish: Skirmish(now, me); break;
            case Tac.Hold: Hold(now, me); break;
            case Tac.Throw: ThrowGrenade(now, me); break;
            case Tac.Blade: Go(Tac.Engage, now); break; // it has put its blade away for a gun
        }

        // Close enough to be a danger: shoot back whatever it's doing (except reloading).
        if (!_wantFire && State != Tac.Reload && Visible && (Dist < Plugin.SelfDefense.Value || ShootsOnHisWay()))
        {
            AimAtTarget(false);
            bool overWall = Cover == null || Cover.Kind != CoverKind.Low || !GunHitsCover(now);
            _wantFire = Settled(now, 0.15f) && overWall && BurstAllows(now, false);
            if (!overWall) _held = Held.Cover;
        }

        // Not into something right in front of its gun. (At its cover GunHitsCover sees to that.)
        if (_wantFire && Visible && (Cover == null || State == Tac.MoveToCover) && GunShut(now))
        {
            _wantFire = false;
            _held = Held.Cover;
        }

        // A shotgun does nothing at range: hold the trigger until the target is within reach.
        if (_wantFire && W.Class == WClass.Shotgun && Dist > Plugin.ShotgunFireRange + 2f)
            _wantFire = false;

        TurnTowardFire(now);
        AvoidGrenades(now, me);

        // Up close nobody hides in a crouch: they stand to fight or move (2 m of hysteresis so they don't bob at the edge).
        // Leaning out to its left round a corner it still crouches (StandAtPeek).
        float standWithin = Plugin.StandUpWithin.Value;
        if (standWithin <= 0f) _closeStand = false;
        else if (Dist < standWithin) _closeStand = true;
        else if (Dist > standWithin + 2f) _closeStand = false;
        if (_closeStand && !_leanLow) _crouch = false;

        // Shuffling out from a corner its gun hit, or back in behind one (see GunHitsCover and FitCorner).
        if (_shuffleLeft > 0f && Util.Alive(Agent))
        {
            float step = Mathf.Min(_shuffleLeft, 1.2f * Time.deltaTime);
            Agent.Move(_shuffleDir * step);
            _shuffleLeft -= step;
            if (_shuffleLeft <= 0f && Cover != null) Cover.PeekPos = Feet; // this spot's peek is right here from now on
        }

        Acrobatics(now, me);
        HoldGun(now);
    }

    // ------------------------------------------------------------------ up and down

    /// <summary>Seconds it takes to get up from a crouch, and to go down into one.</summary>
    private const float RiseTime = 0.6f, DropTime = 0.25f;
    /// <summary>The enemies' animator: the layer that moves the whole body, on its feet and crouched.</summary>
    private const int BodyLayer = 1;
    private const string AnimStand = "LegLayer.Blend Tree", AnimCrouch = "LegLayer.New State 1";
    /// <summary>Seconds after which its head has to be on its way (CheckPosture).</summary>
    private const float PostureCheck = 0.35f;
    private static int _risesTold, _posturesTold;
    private bool _riseTimed;
    private float _nextPosture;
    private int _postureTries = 3;

    /// <summary>
    /// Has it crouch or get up. By itself the game's animation takes 3.9 s to get up: behind a wall it had ducked again
    /// before its gun was over it, and it ran off still half crouched. So the animator is told to go to its standing state in
    /// RiseTime. While it gets up it doesn't react to the game's crouch switch, so going down is told as well.
    /// </summary>
    private void SetCrouch(bool down, float now)
    {
        var anim = Ec.anim;
        if (!Util.Alive(anim)) return;
        anim.SetBool(Ec.crouchHash, down);
        if (!down && !_crouchState) return;
        _nextPosture = now + PostureCheck;
        _postureTries = 0;
        GoToPosture(anim, down, down ? DropTime : RiseTime);
    }

    private void GoToPosture(Animator anim, bool down, float time)
    {
        if (!anim.isActiveAndEnabled) return;
        int state = Animator.StringToHash(down ? AnimCrouch : AnimStand);
        if (anim.layerCount > BodyLayer && Engine.HasState(anim, BodyLayer, state))
            anim.CrossFadeInFixedTime(state, time, BodyLayer);
        else
            Util.InfoOnce("rise-state", $"[{Label}] has another animator: it gets up as slowly as the game has it.");
    }

    /// <summary>
    /// Now and then the animator doesn't take that (seen in game: one in six got up in 3.6 s after all, and couldn't crouch
    /// until it was up). So a moment later its head has to be on its way, or it's told again.
    /// </summary>
    private void CheckPosture(float now)
    {
        if (_postureTries >= 3 || now < _nextPosture) return;
        var anim = Ec.anim;
        if (!Upright(out float up) || !Util.Alive(anim) || (_crouchState ? up < 0.5f : up > 0.3f))
        {
            _postureTries = 3;
            return;
        }
        _postureTries++;
        _nextPosture = now + PostureCheck;
        if (_posturesTold++ < 8)
            Plugin.L.LogInfo($"[{Label}] didn't {(_crouchState ? "crouch" : "get up")} when told to (head {up * 100f:0} % up, animator " +
                             $"{(anim.IsInTransition(BodyLayer) ? "between two states" : "in one state")}, crouch switch " +
                             $"{anim.GetBool(Ec.crouchHash)}): told again.");
        GoToPosture(anim, _crouchState, _crouchState ? DropTime : 0.35f);
    }

    /// <summary>Where its head is between crouched (0) and standing height (1). False = no head bone.</summary>
    private bool Upright(out float up)
    {
        up = 0f;
        var hb = Ec.hitBoxes;
        if (!Util.Alive(hb) || !Util.Alive(hb.head)) return false;
        up = ((hb.head.position.y - Feet.y) / Size - BodyHeights.Crouch) / (BodyHeights.Stand - BodyHeights.Crouch);
        return true;
    }

    /// <summary>Its head is most of the way up (or, without a head bone, 0.35 s have passed).</summary>
    private bool HeadUp(float now) => Upright(out float up) ? up >= 0.7f : now - _standUpAt >= 0.35f;

    /// <summary>It has crouched and its head is nearly all the way down (or 0.8 s have passed, 0.4 s without a head bone).</summary>
    private bool HeadDown(float now) =>
        _crouchState && (Upright(out float up) ? up <= 0.15f || now - _crouchSince >= 0.8f : now - _crouchSince >= 0.4f);

    /// <summary>For the log: the first times one gets up, how long that took; and once per size, whether it's as tall as the cover tests think.</summary>
    private void TellHeights(float now)
    {
        if (_riseTimed && now - _standUpAt > 0.1f && !_crouchState && Upright(out float up) && up >= 0.8f)
        {
            _riseTimed = false;
            if (_risesTold++ < 6) Plugin.L.LogInfo($"[{Label}] got up from its crouch in {now - _standUpAt:0.0} s.");
        }
        if (now < _nextHeight || _speed != 0 || LeanAmount > 0f || now - _crouchSince < (_crouchState ? 1.5f : 4.5f)) return;
        _nextHeight = now + 5f;
        var hb = Ec.hitBoxes;
        var mz = Util.Alive(Gun) ? Gun.muzzle : null;
        if (!Util.Alive(hb) || !Util.Alive(hb.head) || !Util.Alive(mz)) return;
        float feet = Feet.y;
        Util.InfoOnce($"height:{_crouchState}:{Size:0.0}",
            $"[{Label}] {(_crouchState ? "crouched" : "standing")}, size {Size:0.00}: head {hb.head.position.y - feet:0.00} m up " +
            $"(the cover tests count on {(_crouchState ? BodyHeights.Crouch : BodyHeights.Stand) * Size:0.00} m), gun {mz.position.y - feet:0.00} m.");
    }

    private void StandUpNow(float now)
    {
        try { SetCrouch(false, now); }
        catch (Exception e) { Util.Warn("stand-up", e); }
        _crouch = false;
        _crouchState = false;
        _standUpAt = now;
        _crouchSince = now;
    }

    /// <summary>True = let the game's gunBehaviour run (it fires, or reloads/switches an empty gun).</summary>
    public bool AllowGameFire()
    {
        if (W == null || _handsOff) return Allies.LetGameFire(Ec);
        if (Blade && _wantFire)
        {
            // Its blow: to the game a shot (nothing comes out), and the "reload" after it.
            Ec.reactionTimer = 0f;
            Moves.PointGun(this);
            return true;
        }
        if (_wantFire)
        {
            // The game waits out a 0.7 s "reaction" before every first shot, but only counts it down while this code
            // runs - and it's reset whenever its senses think a friendly is in the way - so most peeks ended before a
            // shot. The mod's own settle time is the reaction now; a friendly in the line of fire still holds the trigger.
            float dt = Time.deltaTime;
            bool friendly = Ec.targetingFriendly;
            if (!friendly) Ec.reactionTimer = 0f;
            _wantTime += dt;
            if (friendly) _blockFriendly += dt;
            else if (Ec.raiseTimer < 1f) _blockLowered += dt;
            else if (!Ec.canshoot) _blockAlign += dt;
            else if (Util.Alive(Gun) && Gun.ShotTimer > 0f) _blockCycling += dt;
            _held = friendly ? Held.Mate : Ec.raiseTimer < 1f ? Held.Raising : !Ec.canshoot ? Held.Turning : Held.Firing;
            // The game fires along Shoot.shootDirection, last set at the end of the previous frame: point it at this
            // frame's aim point first, so the bullet goes where the soldier aims now, not where it aimed a frame ago.
            Moves.PointGun(this);
            // The game only checks its eyes' line to the target for friendlies, now and then; the shot goes from the
            // muzzle to wherever the mod aims (a predicted point, or where the target was last seen when covering).
            if (Plugin.AvoidFriendlyFire.Value && Util.Alive(Gun) && Self != null)
            {
                var mz = Gun.muzzle;
                var from = Util.Alive(mz) ? mz.position : Eye();
                if (Self.Line.Hold(Self, Gun, from, Gun.shootDirection, Squad?.Target?.Raw, Visible))
                {
                    _blockMate += dt;
                    _held = Held.Mate;
                    Gun.releaseTrigger();
                    return false;
                }
            }
            return true;
        }
        if (Util.Alive(Gun)) Gun.releaseTrigger();
        return false;
    }

    /// <summary>After the game's attack code: what it should path to, how fast, where to turn and aim, crouch or stand.</summary>
    public void Apply()
    {
        if (W == null || _handsOff || !Usable) return;
        float now = Time.time;
        if (!_crouchApplied || _crouch != _crouchState)
        {
            SetCrouch(_crouch, now);
            if (_crouchState && !_crouch) _standUpAt = now;
            _riseTimed = _crouchState && !_crouch;
            _crouchState = _crouch;
            _crouchApplied = true;
            _crouchSince = now;
        }
        CheckPosture(now);
        // Get up before moving off: an enemy that set off at once slid away at full speed still crouched. It waits until
        // its head is most of the way up.
        int speed = _speed;
        if (speed > 0 && now - _standUpAt < RiseTime && !HeadUp(now)) speed = 0;
        if (_hasDest) Ec.goToPosition = _dest;
        Ec.speedMode = speed;
        Ec.lookAtTarger = _look;
        if (Visible)
        {
            TurnBody();
            TurnGun();
            if (Agile) Acro.Spent.Sees(_held, Time.deltaTime);
        }
        if (Acro is not { Busy: true }) TellHeights(now);
    }

    /// <summary>Degrees it looks to the side of its body before that turns along.</summary>
    private const float TurnFrom = 15f;
    private float _turnedAt = -9f;

    /// <summary>
    /// While it stands still, the game leaves its body as it is until it looks 70 degrees past it (BackTwistValue). The gun goes
    /// straight to where it aims while the body faces there to within 25 (Moves.PointGun). In between it only turned after you, always
    /// a little late: a metre behind you at a walk, two at a run. So the body turns along while it sees you, as the game does it for
    /// one on the move.
    /// </summary>
    private void TurnBody()
    {
        var to = Util.Flat(_look - Tr.position);
        if (to.sqrMagnitude < 0.25f || Vector3.Angle(Util.Flat(Tr.forward), to) <= TurnFrom) return;
        Ec.YRotation = Quaternion.LookRotation(to).eulerAngles.y; // 0 to 360, as the game compares it
        if (_speed == 0 && Time.time - _turnedAt > 1f) Stats.Turns++;
        _turnedAt = Time.time;
    }

    /// <summary>Before the game's update: while the squad holds after losing the target, keep it in its attack state.</summary>
    public void BeforeGameUpdate()
    {
        KeepsOn();
        // (Not when the squad's target lies knocked out or dead: then it stands down, see Patches.GunPre.)
        if (Squad != null && Squad.Holding && Squad.TargetUp && Ec.status == EnemyController.AIStatus.attacking && Ec.suspicionLevel < 0.65f)
            Ec.suspicionLevel = 0.65f;
        // Searching runs longer than the game's attack timer (15 s): keep it from running out.
        if (Squad != null && Squad.Search.Active && Squad.TargetUp && Ec.status == EnemyController.AIStatus.attacking && Ec.AttackTimer < 5f)
            Ec.AttackTimer = 5f;
        // After a hit the game lowers the gun and raises it again at 1.5 per second (0.67 s) before it will fire:
        // trained shooters get back on target twice as fast.
        // (The CIA agent far quicker in his moves: he shoots in them, and a side step is over in 0.3 s.)
        if (Ec.HurtTimer <= 0f && Ec.raiseTimer < 1f && Ec.suspicionLevel >= 0.6f)
            Ec.raiseTimer = Mathf.Min(1f, Ec.raiseTimer + Time.deltaTime * (Acro is { Busy: true } ? 6.5f : 1.5f));
    }

    // ------------------------------------------------------------------ states

    private void Engage(float now, Vector3 me)
    {
        Stay(me, false);
        if (!Plugin.UseCover.Value)
        {
            Go(Tac.Skirmish, now);
            return;
        }
        if (_query == null) Search(Calm ? ModeForDistance() : SafeMode(), true);
        if (Visible && !Plugin.CoverOnlyFire.Value)
        {
            AimAtTarget(false);
            _wantFire = Settled(now) && BurstAllows(now, false);
        }
    }

    private void MoveToCover(float now, Vector3 me)
    {
        if (Cover == null)
        {
            Go(Tac.Engage, now);
            return;
        }
        float d = Util.FlatDist(me, Cover.Pos);
        // A calm move in the open while you look elsewhere: it stops to shoot for a moment first.
        if (!_moveUrgent && StandWhileUnwatched(now))
        {
            Stay(me, false);
            AimAtTarget(false);
            _wantFire = Settled(now) && BurstAllows(now, false);
            return;
        }
        MoveTo(Cover.Pos, d > 5f || _moveUrgent ? 3 : 2);
        if (_speed == 3 && !Visible) _look = Ahead();
        if (!Plugin.CoverOnlyFire.Value && Visible && d < 3f)
        {
            AimAtTarget(false);
            _wantFire = Settled(now) && BurstAllows(now, false);
        }
        if (Arrived(Cover.Pos, 0.45f))
        {
            _stuckRuns = 0;
            if (Cover.Transit)
            {
                // A bound across open ground: now look for cover from here.
                FreeCover();
                Go(Tac.Engage, now);
                if (Agile)
                {
                    Search(CoverMode.Hold, true);
                    _query.Within = Dist + 2f; // not back to where he came from
                }
            }
            else if (_reloadAfterMove) Go(Tac.Reload, now);
            else
            {
                Go(Tac.InCover, now);
                // The CIA agent takes a breath before he looks round the corner when he has just got out of the way.
                _hideUntil = now + (Acro != null && now - Mathf.Max(Acro.HidAt, _onHisWay) < 2f ? Util.Rand(0.3f, 0.7f) : Util.Rand(0.15f, 0.5f));
            }
        }
        else if (Stuck(now))
        {
            // Three times in a row without getting anywhere: it can't move here, so it stops trying.
            if (++_stuckRuns >= 3)
            {
                SetImmobile("stuck on the way to cover 3 times in a row");
                return;
            }
            Plugin.Decision($"[{Label}] stuck on the way to cover, looking again");
            FreeCover();
            Search(ModeForDistance(), true);
            Go(Tac.Engage, now);
        }
    }

    private void InCover(float now)
    {
        if (Cover == null)
        {
            Go(Tac.Engage, now);
            return;
        }
        BackToCover(true);
        if (NeedReload(true))
        {
            Go(Tac.Reload, now);
            return;
        }
        if (Exposed(now))
        {
            if (!CrouchInsteadOfLeaving()) Relocate("exposed", SafeMode(), true);
            return;
        }
        if (SuppressUntil > now && Cover.CanShoot && HeldDown < 3 && Squad.TargetUp)
        {
            Go(Tac.Suppress, now);
            return;
        }
        if (FlankOrder(now)) return;
        if (_lkpOrdered)
        {
            if (_query == null) Search(CoverMode.Lkp, false);
            return;
        }
        if (Restless(now, Feet)) return;
        // Behind cover nobody may see the target: it's still probably where it was for a few seconds, so keep peeking.
        if (Squad.LostFor > 6f && !Visible)
        {
            Go(Tac.Hold, now);
            return;
        }
        CheckBand(now);
        if (_blindPeeks >= 2 && Calm && _query == null && now >= _relocateCooldown && Squad.MayMove(this))
        {
            _blindPeeks = 0;
            Relocate("can't see or hit the target from this spot", CoverMode.Hold, false);
            return;
        }
        if (_matePeeks >= 2 && Calm && _query == null && now >= _relocateCooldown && Squad.MayMove(this))
        {
            _matePeeks = 0;
            Relocate("a squadmate keeps getting into its line of fire", CoverMode.Hold, false);
            return;
        }
        if (now >= _hideUntil && Cover.CanShoot)
        {
            // Pinned down hard: it stays down until the fire lets up.
            if (HeldDown >= 3)
            {
                Stats.PeeksSkipped++;
                _hideUntil = now + Util.Rand(0.4f, 0.8f);
                return;
            }
            Go(Tac.Peek, now);
            _peekUntil = now + Plugin.PeekTime.Value * Util.Rand(0.7f, 1.3f) * (HeldDown >= 2 ? 0.65f : 1f);
        }
    }

    private void Peek(float now)
    {
        if (Cover == null)
        {
            Go(Tac.Engage, now);
            return;
        }
        if (HeldDown >= 3)
        {
            Duck(now, 1.2f); // the fire got too heavy: back down
            return;
        }
        StandAtPeek(now);
        AimAtTarget(false);
        if (_leanOut) FitCorner(now);
        _wantFire = Visible && Settled(now) && GunClear(now) && BurstAllows(now, false);
        if (Util.Alive(Gun) && Gun.CurrentAmmoCount <= 0)
        {
            Go(Tac.Reload, now);
            return;
        }
        if (DamagedAt > _stateSince + 0.05f && now - DamagedAt < 0.25f)
        {
            Duck(now, 1.6f);
            return;
        }
        if (Agile && _peekShots == 0 && _peekSaw > DudAfter)
        {
            // He sees you all the time and doesn't get to fire, whatever the reason: he looks for another place.
            Acro.Spent.Dud();
            Duck(now, 0.5f);
            _blindPeeks = 2;
            return;
        }
        // Not seeing the target soon after peeking: back down (leaning out takes a moment longer, crouched longer still).
        float give = Cover.LeanSide == Vector3.zero ? 0.9f : 1.3f + (_leanLow ? LowLean : 0f);
        // Longer while you look elsewhere, shorter once you look this way.
        if (now > PeekEnd(now) || (!Visible && now - _stateSince > give)) Duck(now, 1f);
    }

    private void Suppress(float now)
    {
        if (Cover == null || now > SuppressUntil || HeldDown >= 3 || !Squad.TargetUp)
        {
            Duck(now, HeldDown >= 3 ? 1.2f : 0.6f);
            return;
        }
        StandAtPeek(now);
        AimAtTarget(true);
        if (_leanOut) FitCorner(now);
        Stats.CoverSeconds += Time.deltaTime;
        _wantFire = Settled(now, 0.25f) && GunClear(now) && GetsThere(now) && BurstAllows(now, true) && AmmoFrac > 0.12f;
        bool wall = _blockWall > 1.2f && now - LastShotAt > 1.2f;
        if (wall) Stats.CoverWalls++;
        if (wall || (_peekShots == 0 && _blockCover > 1.2f))
        {
            // Its own cover or another wall is in the way from here: no use standing there. Somebody else can do it.
            _noSuppressUntil = now + 12f;
            SuppressUntil = 0f;
            Duck(now, 0.6f);
            return;
        }
        if (AmmoFrac <= 0.12f)
        {
            SuppressUntil = 0f;
            Go(Tac.Reload, now);
        }
    }

    /// <summary>Ready to shoot: is its own cover out of the way? (The time it isn't goes to the log.)</summary>
    private bool GunClear(float now)
    {
        if (!GunHitsCover(now)) return true;
        _blockCover += Time.deltaTime;
        _held = Held.Cover;
        return false;
    }

    private float _nextWallCheck;
    private bool _wallBefore;

    /// <summary>
    /// Covering fire at a place it doesn't see: does the shot get there, or at least to the cover right in front of it (4 m)?
    /// Not if it would only hit a wall long before that. (The time it doesn't goes to the log.)
    /// </summary>
    private bool GetsThere(float now)
    {
        if (Visible) return true;
        var mz = Util.Alive(Gun) ? Gun.muzzle : null;
        if (now >= _nextWallCheck && Util.Alive(mz) && Rays.Spend(1))
        {
            _nextWallCheck = now + 0.15f;
            var from = mz.position;
            _wallBefore = Rays.Blocked(from, _look, out float free) && Vector3.Distance(from, _look) - free > 4f;
        }
        if (!_wallBefore) return true;
        _blockWall += Time.deltaTime;
        _held = Held.Cover;
        return false;
    }

    private void Reload(float now, Vector3 me)
    {
        bool inCover = Cover != null && Util.FlatDist(me, Cover.Pos) < 1.1f;
        if (inCover) BackToCover(true);
        else if (OnTheRun && Cover != null) MoveTo(Cover.Pos, 3); // the CIA agent, on his way out of your sight
        else Stay(me, false);
        if (!Util.Alive(Gun))
        {
            Go(Tac.Engage, now);
            return;
        }
        if (Acro is { Now: AgentMove.Roll }) return; // once he's back on his feet
        if (!_reloadStarted)
        {
            _reloadStarted = true;
            _reloadAt = now;
            _reloadCalls = 0;
            if (Gun.CurrentAmmoCount < Gun.AmmoCount)
            {
                Ec.reloadin = true;
                _reloadCalls = 1;
                Squad.RequestCover(this, Mathf.Max(1.5f, Gun.ReloadTime) + 0.8f);
                Squad.Bark(this, "reload");
                Plugin.Decision($"[{Label}] reloading {(inCover ? "in cover" : "in the open")} ({Gun.CurrentAmmoCount}/{Gun.AmmoCount})");
            }
            return;
        }
        float limit = Mathf.Max(5f, Gun.ReloadTime * 2.5f);
        if (now - _reloadAt > 0.4f && !Gun.reloading)
        {
            // Guns that load a few rounds per reload (shotguns...) get more reloads until full.
            if (Gun.CurrentAmmoCount < Gun.AmmoCount && _reloadCalls < 12 && now - _stateSince < limit &&
                !(Visible && Dist < Plugin.SelfDefense.Value && Gun.CurrentAmmoCount > 0))
            {
                Ec.reloadin = true;
                _reloadCalls++;
                _reloadAt = now;
                return;
            }
            if (Gun.CurrentAmmoCount <= 0)
            {
                // Nothing left to load: the game's own code switches weapons or does what it does without ammo.
                _dryUntil = now + 4f;
                Plugin.Decision($"[{Label}] out of ammo, leaving it to the game for a moment");
            }
            Go(Tac.InCover, now);
            _hideUntil = now + Util.Rand(0.1f, 0.35f);
            return;
        }
        if (now - _stateSince > limit + 2f) Go(Tac.InCover, now);
    }

    private void Skirmish(float now, Vector3 me)
    {
        if (now >= _nextSkirmish || (_hasDest && Arrived(_skirmishDest, 0.4f) && now >= _nextSkirmish - 0.8f)) PickSkirmishSpot(now, me);
        MoveTo(_skirmishDest, 2);
        // In the open they stay on their feet (they used to kneel at each stop, which looks like sitting: the enemies
        // have a crouch pose but no kneeling one).
        if (Arrived(_skirmishDest, 0.4f)) Stay(_skirmishDest, false);
        // You looking elsewhere: it stops sidestepping and takes its shots.
        if (StandWhileUnwatched(now)) Stay(me, false);
        if (Util.Alive(Gun) && Gun.CurrentAmmoCount <= 0)
        {
            // Dry in the open: find something to reload behind first (reloads where it stands if there's nothing).
            if (Plugin.ReloadInCover.Value && Plugin.UseCover.Value)
            {
                if (!_reloadAfterMove)
                {
                    _reloadAfterMove = true;
                    Search(CoverMode.Reload, true);
                }
            }
            else Go(Tac.Reload, now);
            return;
        }
        AimAtTarget(false);
        _wantFire = Visible && Settled(now) && BurstAllows(now, false);
        if (FlankOrder(now)) return; // keeps shooting on the move while it looks for the way round
        if (Plugin.UseCover.Value && _query == null && now >= _nextRetry)
        {
            // Pinned down in the open: get into cover, quick.
            bool pinned = HeldDown >= 3;
            _nextRetry = now + (pinned ? 2f : 3f);
            if (pinned) Plugin.Decision($"[{Label}] pinned down in the open: running for cover");
            Search(pinned ? CoverMode.Hold : ModeForDistance(), pinned);
        }
        if (!Squad.InContact && Squad.LostFor > 2.5f) Go(Tac.Hold, now);
    }

    private void Hold(float now, Vector3 me)
    {
        if (Squad.InContact)
        {
            Go(Cover != null ? Tac.InCover : Tac.Engage, now);
            return;
        }
        if (Cover != null) BackToCover(true);
        else Stay(me, false);
        if (NeedReload(true))
        {
            Go(Tac.Reload, now);
            return;
        }
        if (Cover != null && Exposed(now))
        {
            if (!CrouchInsteadOfLeaving()) Relocate("exposed while holding", CoverMode.Hold, true);
            return;
        }
        if (FlankOrder(now)) return;
        if (_lkpOrdered)
        {
            if (_query == null) Search(CoverMode.Lkp, false);
            return;
        }
        if (Restless(now, me)) return;
        if (Visible && Cover != null && Cover.CanShoot && HeldDown < 3)
        {
            Go(Tac.Peek, now);
            _peekUntil = now + Plugin.PeekTime.Value;
            return;
        }
        // Now and then take a careful look over or round the cover.
        if (Cover != null && Cover.CanShoot && now >= _nextLookout && now - _stateSince > 1.5f && HeldDown < 3)
        {
            _nextLookout = now + Util.Rand(1.5f, 3f);
            Go(Tac.Peek, now);
            _peekUntil = now + Util.Rand(0.8f, 1.3f);
        }
    }

    // ------------------------------------------------------------------ helpers

    private void Go(Tac s, float now)
    {
        if (State == s) return;
        Plugin.Decision($"[{Label}] {State} -> {s}{(Cover != null && s is Tac.MoveToCover or Tac.InCover ? $" ({Cover})" : "")}");
        State = s;
        _stateSince = now;
        _stuckSince = -1f;
        if (Cover != null && Cover.LeanSide != Vector3.zero) _shuffleLeft = 0f; // its peek spot is already where this shuffle was going
        if (s is Tac.Peek or Tac.Suppress)
        {
            Aim.Reset(now);
            _peekShots = 0;
            _peekSaw = 0f;
            _wantTime = _blockFriendly = _blockLowered = _blockAlign = _blockCycling = _blockMate = _blockCover = _blockWall = 0f;
            _wallBefore = false;
            _nextWallCheck = 0f;
            _gunBlocked = Cover != null && Cover.Kind == CoverKind.Low; // until it's up and its gun is over the wall
            _nextGunCheck = 0f;
            _lookAwayExtra = 0f;
            _duckedEarly = false;
            _missSum = 0f;
            _missCount = 0;
            _leanTime = 0f;
            _leanHeadOut = 0f;
            _leanGunOut = 0f;
            _peekNudged = 0f;
            _peekTucked = 0f;
            _nextTuck = 0f;
            _peekClosest = float.MaxValue;
        }
        if (s == Tac.Reload)
        {
            _reloadStarted = false;
            _reloadAfterMove = false;
        }
        if (s == Tac.Suppress) Stats.Covers++;
        if (s == Tac.Hold) _nextLookout = now + Util.Rand(1.5f, 3f);
        if (s == Tac.Skirmish) _nextSkirmish = 0f;
    }

    private void Duck(float now, float factor)
    {
        // Peeking and not seeing a target the squad can see, or only with its own cover in front of its gun: this spot
        // doesn't work (counted for InCover). For the CIA agent also if he saw it for a while and didn't get to fire.
        if (State == Tac.Peek)
        {
            if (_peekSaw > 0.05f && (_peekShots > 0 || (_blockCover < 0.6f && !(Agile && _peekSaw > 0.4f)))) _blindPeeks = 0;
            else if (Squad != null && Squad.InContact) _blindPeeks++;
        }
        // Most of the peek spent waiting for a squadmate to get out of the line: twice in a row = find another spot.
        if (State is Tac.Peek or Tac.Suppress)
        {
            if (_blockMate > 0.6f) _matePeeks++;
            else if (_peekShots > 0) _matePeeks = 0;
        }
        if (State is Tac.Peek or Tac.Suppress)
            Plugin.Decision($"[{Label}] back down after {(State == Tac.Peek ? "peeking" : "covering fire")}: {_peekShots} shot(s), " +
                            $"saw the target for {_peekSaw:0.0} s of {now - _stateSince:0.0} s, trigger wanted {_wantTime:0.0} s " +
                            $"(held by: a squadmate in its line of fire {_blockMate:0.0} s" +
                            (_blockMate > 0f && Self?.Line.Who != null ? $" ({Self.Line.Who.Label}, {Self.Line.Along:0} m out)" : "") +
                            (_blockCover > 0f ? $", its own cover {_blockCover:0.0} s" : "") +
                            (_blockWall > 0f ? $", a wall long before that place {_blockWall:0.0} s" : "") +
                            $", the game's friendly check {_blockFriendly:0.0} s, gun lowered {_blockLowered:0.0} s, " +
                            $"not lined up {_blockAlign:0.0} s, gun cycling {_blockCycling:0.0} s)" +
                            (_missCount > 0 ? $", bullets passed {_missSum / _missCount:0.00} m from the chest on average" : "") +
                            (Cover != null && Cover.LeanSide != Vector3.zero
                                ? $"; corner peek {Cover.LeanText}: got within {(_peekClosest < 100f ? _peekClosest.ToString("0.00") : "?")} m of the spot, " +
                                  $"leaned out for {_leanTime:0.0} s, head {_leanHeadOut:0.00} m out, gun {_leanGunOut:0.00} m out" +
                                  (_peekNudged > 0f ? $", gun hit the corner: stepped out {_peekNudged:0.00} m more" : "") +
                                  (_peekTucked > 0f ? $", moved back in {_peekTucked:0.00} m" : "") +
                                  (Util.Alive(_spine) ? "" : $" (no spine bone: {_boneProblem})")
                                : "") +
                            (_preAimed && _peekSaw > 0f ? "; it was already aiming where you came round" : "") +
                            (UseCorner ? $"; watching the corner {Corner.FromLkp:0} m from where you were last seen" : "") +
                            (PinTier > 0 ? $"; pinned down: {PinMeter.Names[PinTier]}" : "") +
                            (_lookAwayExtra > 0.05f ? $"; you looked away: it kept shooting {_lookAwayExtra:0.0} s longer" : "") +
                            (_duckedEarly ? "; you looked at it: it ducked early" : ""));
        if (State == Tac.Peek)
        {
            if (_lookAwayExtra > 0.05f)
            {
                Stats.LookAwayPeeks++;
                Stats.LookAwaySeconds += _lookAwayExtra;
            }
            if (_duckedEarly) Stats.EarlyDucks++;
        }
        Go(Tac.InCover, now);
        float pressure = HeldDown >= 2 ? 2f : Ec.suppressionTimer > 0f || now - DamagedAt < 2f ? 1.6f : 1f;
        float hide = factor * pressure;
        if (Agile) hide = BackFor * Mathf.Min(hide, 1.5f);
        _hideUntil = now + Plugin.HideTime.Value * Util.Rand(0.7f, 1.4f) * hide;
    }

    private void Stay(Vector3 at, bool crouch)
    {
        _dest = at;
        _hasDest = true;
        _speed = 0;
        _crouch = crouch && CanCrouch && Plugin.CrouchInCover.Value;
    }

    private void MoveTo(Vector3 at, int speed)
    {
        _dest = at;
        _hasDest = true;
        _speed = speed;
        _crouch = false;
    }

    /// <summary>Back behind the cover (from the peek position beside it), then crouch.</summary>
    /// <summary>
    /// Back behind the cover (from the peek position beside it). Crouched only where that's what hides it: behind
    /// low cover, or full cover that turned out to show a standing head. Behind full cover it stands, ready to step
    /// out (crouching there all the time made enemies look like they sat through the fight).
    /// </summary>
    private void BackToCover(bool crouch)
    {
        if (Arrived(Cover.Pos, 0.3f)) Stay(Cover.Pos, crouch && (Cover.Kind == CoverKind.Low || _crouchHere || HeldDown >= 3));
        else MoveTo(Cover.Pos, 2);
    }

    private void StandAtPeek(float now)
    {
        bool lean = Cover.Kind == CoverKind.Full && Cover.LeanSide != Vector3.zero && Plugin.Lean.Value;
        _leanOut = lean;
        // To its left it leans out crouched (LeanGeom.Way), as the spot was planned: it gets there on its feet, goes down,
        // and leans out once it's down. A little more room to stay put once it's down, or shuffling along the wall
        // (FitCorner), so it doesn't bob up and down or run those few steps.
        _leanLow = lean && LeanGeom.Crouched(Cover.LeanWay);
        bool settled = lean && (ShuffledHere || (_leanLow && _crouchState));
        bool there = Cover.Kind == CoverKind.Low || Arrived(Cover.PeekPos, settled ? 0.45f : 0.25f);
        if (there) Stay(Cover.Kind == CoverKind.Low ? Cover.Pos : Cover.PeekPos, false);
        else MoveTo(Cover.PeekPos, 2);
        if (_leanLow && there) _crouch = true;
        // At a corner it leans out instead of stepping all the way out: standing from the last half metre on.
        if (lean)
        {
            float d = Util.FlatDist(Tr.position, Cover.PeekPos);
            if (d < _peekClosest) _peekClosest = d;
            if (_leanLow ? there && HeadDown(now) : d < 0.6f)
            {
                _leanWanted = true;
                _leanSide = Cover.LeanSide;
                if (LeanAmount <= 0f) LeanDir = _leanSide; // from there on LeanGun keeps it square to the gun
                _leanDeg = Cover.LeanDeg > 0f ? Cover.LeanDeg : LeanGeom.Degrees(Cover.LeanWay);
                _leanWay = Cover.LeanWay;
            }
        }
    }

    private Vector3 Ahead()
    {
        if (Agent.hasPath)
        {
            var st = Agent.steeringTarget;
            if (Util.FlatDist(st, Tr.position) > 0.5f) return st + Vector3.up * 1.4f;
        }
        var v = Agent.velocity;
        return v.sqrMagnitude > 0.1f ? Feet + v.normalized * 5f + Vector3.up * 1.5f : Squad.ThreatCenter;
    }

    public Vector3 Eye()
    {
        var hb = Ec.hitBoxes;
        if (Util.Alive(hb) && Util.Alive(hb.head)) return hb.head.position + Vector3.up * 0.05f;
        return Feet + Vector3.up * ((_crouchState ? BodyHeights.Crouch : BodyHeights.Stand) * Size + 0.05f);
    }

    private void AimAtTarget(bool suppress)
    {
        var tgt = Squad.Target;
        Vector3 basePoint;
        var vel = Vector3.zero;
        if (Visible && tgt != null)
        {
            bool neck = W.Class == WClass.Sniper && Time.time - Aim.Since > 1.5f && Util.Flat(tgt.Velocity).magnitude < 1f;
            basePoint = tgt.Predict(HeadOnly ? tgt.Head : neck ? tgt.Neck : tgt.Center, Plugin.TrackingDelay.Value * W.Handling.Late(Dist));
            vel = tgt.Velocity;
        }
        // Out of sight: the corner it would come round (covering fire only when that's near where it was last seen),
        // else where it was last seen.
        else if (UseCorner && (!suppress || Corner.FireOk)) basePoint = Corner.AimPoint;
        else basePoint = Squad.Lkp + Vector3.up * 1.05f;
        _look = Aim.Point(this, Eye(), basePoint, vel, suppress || !Visible, out _);
    }

    private bool Settled(float now, float min = -1f)
    {
        float need = min >= 0f ? min : 0.2f + W.FirstShot;
        need /= Mathf.Sqrt(Mathf.Max(0.2f, Plugin.AimSkill.Value));
        need *= PinMeter.SettleMul[PinTier]; // pinned down: slower to get on target
        need *= SettleScale;                  // up close: quicker
        if (now - Aim.Since >= need) return true;
        _held = Held.Aim;
        return false;
    }

    /// <summary>When it last wanted to fire, had it been its turn or not.</summary>
    private float _burstAsked = -9f;

    private bool BurstAllows(float now, bool suppress)
    {
        _held = Held.Pause;
        // A burst that was cut short (you were gone, it was hit or had to reload) is over, and so is the pause after it. Else its
        // time is up when it sees you again, and it begins with that pause: in a short look round a corner that was often all it did.
        if (_bursting && now - _burstAsked >= W.PauseMin) _bursting = false;
        _burstAsked = now;
        if (now < _pauseEnd) return false;
        if (W.Semi)
        {
            if (now < _semiNext) return false;
            if (!_bursting)
            {
                _bursting = true;
                _burstShots = 0;
                _burstShotsMax = UnityEngine.Random.Range(W.SemiShotsMin, W.SemiShotsMax + 1) + (suppress ? 1 : 0);
            }
            if (_burstShots >= _burstShotsMax)
            {
                _bursting = false;
                _pauseEnd = now + Util.Rand(W.PauseMin, W.PauseMax);
                return false;
            }
            return true;
        }
        if (!_bursting)
        {
            _bursting = true;
            _burstEnd = now + Util.Rand(W.BurstMin, W.BurstMax) * (suppress ? 1.4f : 1f);
        }
        if (now > _burstEnd)
        {
            _bursting = false;
            _pauseEnd = now + Util.Rand(W.PauseMin, W.PauseMax) * (suppress ? 0.8f : 1f);
            return false;
        }
        return true;
    }

    private void TrackShots(float now)
    {
        if (!Util.Alive(Gun)) return;
        int a = Gun.CurrentAmmoCount;
        if (_lastAmmo >= 0 && a < _lastAmmo)
        {
            _burstShots += _lastAmmo - a;
            _peekShots += _lastAmmo - a;
            Acro?.Spent.Shot(_lastAmmo - a);
            if (W.Semi) _semiNext = now + Util.Rand(W.SemiMin, W.SemiMax);
            if (State == Tac.Suppress)
            {
                Stats.CoverShots += _lastAmmo - a;
                if (UseCorner && Corner.FireOk) Stats.CornerShots += _lastAmmo - a;
            }
            LastShotAt = now;
        }
        _lastAmmo = a;
    }

    private void UpdateVisibility(float now)
    {
        if (now < _nextVis) return;
        var tgt = Squad.Target;
        if (tgt == null || !tgt.Alive)
        {
            Visible = HeadOnly = false;
            _nextVis = now + 0.3f;
            return;
        }
        if (!Rays.Spend(2)) return;
        float interval = State is Tac.Peek or Tac.Suppress or Tac.Skirmish or Tac.Engage || Acro is { Busy: true } ? 0.12f : 0.3f;
        _nextVis = now + interval * Util.Rand(0.8f, 1.25f);
        var eye = Eye();
        bool chest = Rays.Clear(eye, tgt.Center, tgt.Root, Tr);
        bool los = chest || Rays.Clear(eye, tgt.Head, tgt.Root, Tr);
        // Respect the game's stealth: once the squad has lost you for a while, a clear line of sight only counts again
        // when the game's own senses (light, distance, view cone) perceive you, or you're within arm's reach.
        // [Stealth]: for the player a clear line isn't enough by itself any more. While the squad was in contact it used to
        // keep the contact alive on its own, so darkness and camo did nothing until the line broke.
        bool dark = tgt.Player is not null && Stealth.On;
        bool perceived = Knows || now - _gamePerceived < (dark ? 3f : 5f) || Util.FlatDist(Tr.position, tgt.Feet) < 7f ||
                         (dark ? los && Stealth.MakesOut(Ec, eye, tgt, Visible, now) : Squad.InContact);
        bool vis = los && perceived;
        if (vis && !Visible)
        {
            Aim.Reset(now);
            _visSince = now;
            // Came round the very corner it was holding: it's already on target.
            _preAimed = Corner.CaughtAt(this, tgt.Feet, now);
            if (_preAimed)
            {
                Aim.Since -= 0.45f;
                Stats.PreAimed++;
            }
        }
        bool again = vis && !Visible, wasHead = HeadOnly;
        Visible = vis;
        HeadOnly = vis && !chest;
        if (HeadOnly && !wasHead) Stats.HeadLooks++;
        if (vis)
        {
            LastSaw = now;
            Squad.ReportContact();
            if (again && Agile)
            {
                // The CIA agent may jump in this very frame: by where you are, not by where you were last seen.
                Squad.Refresh(true);
                Dist = Util.FlatDist(Feet, Squad.ThreatFeet);
            }
        }
    }

    /// <summary>How pinned down it is this frame; tier changes go to the log.</summary>
    private void UpdatePin(float now)
    {
        PinTier = Plugin.SuppressionOn.Value ? Pin.Tier(now) : 0;
        if (PinTier == _lastTier) return;
        if (PinTier > _lastTier)
        {
            Stats.TierHits[PinTier]++;
            if (_lastTier < 2 && PinTier >= 2) _pinnedSince = now;
            if (PinTier >= 2)
                Plugin.Decision($"[{Label}] pinned down by your fire: {PinMeter.Names[PinTier]} ({Pin.Level(now):0} points; the last " +
                                $"bullet passed {Pin.LastPass:0.0} m from its head)");
        }
        else if (_lastTier >= 2 && PinTier < 2)
            Plugin.Decision($"[{Label}] no longer pinned down (after {now - _pinnedSince:0.0} s)");
        _lastTier = PinTier;
    }

    private bool Exposed(float now)
    {
        if (now < _nextExposure || _speed != 0) return false;
        _nextExposure = now + 0.6f;
        if (!Squad.InContact && Squad.LostFor > 4f)
        {
            _exposedCount = 0;
            return false;
        }
        if (!Rays.Spend(1)) return false;
        var myEye = Eye(); // the real head: most enemies' is 1.0 m up crouched, 1.84 m standing
        bool open = !Rays.Blocked(Squad.ThreatEye, myEye, out _);
        _exposedCount = open ? _exposedCount + 1 : 0;
        return _exposedCount >= 2;
    }

    private bool NeedReload(bool inCover)
    {
        if (!Util.Alive(Gun) || Gun.reloading || Gun.AmmoCount <= 0) return false;
        if (Gun.CurrentAmmoCount <= 0) return true;
        return inCover && Gun.CurrentAmmoCount < Gun.AmmoCount && AmmoFrac < Plugin.TacticalReload.Value;
    }

    private void CheckBand(float now)
    {
        if (now < _nextBand || now < _relocateCooldown || _query != null) return;
        _nextBand = now + 1.2f;
        var b = CurrentBand;
        // [Ranges] min and max are where it acts: closer than min it backs off, farther than max it moves up.
        if (Dist < b.Min)
        {
            bool urgent = Dist < b.Min * 0.6f || Dist < 4f;
            if (urgent || Squad.MayMove(this)) Relocate($"too close ({Dist:0} m, wants {b})", CoverMode.Retreat, urgent);
        }
        else if (Dist > b.Max && Squad.InContact)
        {
            // Pinned down: nobody moves up under fire.
            if (Calm && Squad.MayMove(this)) Relocate($"too far ({Dist:0} m, wants {b})", CoverMode.Advance, false);
        }
        else if (!Cover.CanShoot && Squad.InContact && now - _stateSince > 3f && HeldDown < 3 && Squad.MayMove(this))
            Relocate("no line of fire from here", CoverMode.Hold, false);
    }

    /// <summary>
    /// Where to go when it has to leave its cover right now (exposed, hit): the nearest cover hidden from the threat,
    /// backing off when it's too close, never toward the threat (it used to sprint closer when it was beyond its range).
    /// </summary>
    private CoverMode SafeMode() => Dist < CurrentBand.Min ? CoverMode.Retreat : CoverMode.Hold;

    private CoverMode ModeForDistance()
    {
        var b = CurrentBand;
        if (Dist < b.Min) return CoverMode.Retreat;
        if (Dist > b.Max) return CoverMode.Advance;
        return CoverMode.Hold;
    }

    private void Relocate(string why, CoverMode mode, bool urgent)
    {
        if (_query != null) return;
        Plugin.Decision($"[{Label}] relocating: {why}");
        Search(mode, urgent);
    }

    private void Search(CoverMode mode, bool urgent, Vector3? from = null)
    {
        if (_query != null) _query.Cancelled = true;
        _queryMode = mode;
        _query = CoverSearch.Start(this, mode, urgent, from);
    }

    /// <summary>
    /// The CIA agent is getting behind something (a dive or a side step): that's his cover from now on, so he stays there and fights
    /// from it instead of walking back out. If it's no good as one, he looks for the next best from there. Reloading, he goes on with
    /// that.
    /// </summary>
    private void CoverAt(Vector3 spot)
    {
        if (!Plugin.UseCover.Value) return;
        _flankOrdered = _lkpOrdered = false;
        var c = CoverSearch.At(this, spot);
        if (c == null && CloserIn(spot, out var closer)) c = CoverSearch.At(this, closer);
        Plugin.Decision($"[{Label}] gets behind something: {(c != null ? $"his cover from now on is {c}" : "not good enough as cover, looking around from there")}");
        if (c == null)
        {
            if (State != Tac.Reload) Search(_reloadAfterMove ? CoverMode.Reload : CoverMode.Hold, true, spot);
            return;
        }
        if (_query != null)
        {
            _query.Cancelled = true;
            _query = null;
        }
        _queryMode = CoverMode.Hold;
        TakeCover(c);
        _relocateCooldown = Time.time + DiveStay; // not off again right away because it's too close to you or has no line of fire
        _moveUrgent = true;
        if (State != Tac.Reload) Go(Tac.MoveToCover, Time.time);
    }

    /// <summary>He'd stand behind low cover instead of crouching there, so it doesn't hide him.</summary>
    public bool StaysUp => _closeStand || !CanCrouch || !Plugin.CrouchInCover.Value;

    /// <summary>A cover search finished (null = nothing usable).</summary>
    public void OnCover(CoverQuery q, CoverPoint c)
    {
        if (q != _query) return;
        _query = null;
        if (Blade)
        {
            BladeCover(c);
            return;
        }
        float now = Time.time;
        if (c == null)
        {
            switch (_queryMode)
            {
                case CoverMode.Flank:
                    _flankOrdered = false;
                    Plugin.Decision($"[{Label}] found no way round the flank");
                    return;
                case CoverMode.Lkp:
                    _lkpOrdered = false;
                    return;
            }
            if (_reloadAfterMove)
            {
                _reloadAfterMove = false;
                Go(Tac.Reload, now);
                return;
            }
            // Pushers that can't get closer from cover to cover cross the open ground in a bound (covered).
            // A shotgunner with a pistol doesn't cross open ground: it stays in its cover and uses the pistol (Sidearm).
            if (_queryMode == CoverMode.Advance && Aggressive && RoleW == null && Squad.InContact && Dist > Weapons.BandFor(W, Squad, Dist, Aggressive).Max && TryBound(now))
                return;
            if (Agile && _queryMode == CoverMode.Advance && State == Tac.Engage)
            {
                Search(CoverMode.Hold, true); // nothing nearer to you: then any cover will do
                return;
            }
            if (_queryMode == CoverMode.Advance && RoleW != null)
                Plugin.Decision($"[{Label}] no cover closer in: stays put with its pistol");
            if (State == Tac.Engage || Cover == null)
            {
                Go(Tac.Skirmish, now);
                _nextRetry = now + 3f;
            }
            else if (Agile && !Cover.CanShoot && Squad.InContact)
            {
                FreeCover(); // nowhere near to shoot from: he comes out from behind there
                Go(Tac.Skirmish, now);
                _nextRetry = now + 3f;
            }
            else _relocateCooldown = now + 6f; // nothing better around: stay put for a while before looking again
            return;
        }
        if (_queryMode == CoverMode.Flank) _flankOrdered = false;
        if (_queryMode == CoverMode.Lkp) _lkpOrdered = false;
        TakeCover(c);
        _moveUrgent = q.Emergency;
        if (Util.FlatDist(Tr.position, c.Pos) < 0.5f)
        {
            if (_reloadAfterMove) Go(Tac.Reload, now);
            else Go(Tac.InCover, now);
            return;
        }
        if (_reloadAfterMove) Plugin.Decision($"[{Label}] out of ammo, moving to cover to reload");
        Go(Tac.MoveToCover, now);
        if (q.Mode != CoverMode.Reload) Squad.RequestCover(this, Util.FlatDist(Tr.position, c.Pos) / 3.5f + 1f);
        if (q.Mode is CoverMode.Advance or CoverMode.Retreat or CoverMode.Flank) Squad.Bark(this, "move");
    }

    /// <summary>A sprint of 5-8 m toward the target across open ground, with squadmates covering it.</summary>
    private bool TryBound(float now)
    {
        var me = Feet;
        var dir = Util.FlatDir(me, Squad.ThreatFeet);
        float step = Mathf.Clamp(Dist - CurrentBand.Ideal, 5f, 8f);
        if (!NavMesh.SamplePosition(me + dir * step, out NavMeshHit hit, 2f, Agent.areaMask)) return false;
        if (Util.FlatDist(hit.position, Squad.ThreatFeet) < 3f) return false;
        TakeCover(new CoverPoint { Pos = hit.position, PeekPos = hit.position, Threat = Squad.ThreatFeet, Kind = CoverKind.Full, Transit = true });
        _moveUrgent = true;
        Go(Tac.MoveToCover, now);
        Squad.RequestCover(this, step / 4f + 1f);
        Squad.Bark(this, "move");
        Plugin.Decision($"[{Label}] no cover closer in: bounding {step:0} m across open ground");
        return true;
    }

    private void TakeCover(CoverPoint c)
    {
        FreeCover();
        Cover = c;
        c.Owner = this;
        _crouchHere = c.HeadShows;
        _blindPeeks = 0;
    }

    /// <summary>
    /// Exposed in cover. Standing behind full cover that turns out to show its head (the cover is a little low, or the
    /// target is higher up): crouch there instead of leaving. Otherwise it has to find better cover.
    /// </summary>
    private bool CrouchInsteadOfLeaving()
    {
        if (_crouchHere || _crouchState || _closeStand || !CanCrouch || !Plugin.CrouchInCover.Value || Cover == null ||
            Cover.Kind != CoverKind.Full)
            return false;
        _crouchHere = true;
        _exposedCount = 0;
        Plugin.Decision($"[{Label}] standing shows its head over this cover: crouching here");
        return true;
    }

    private void FreeCover()
    {
        _shuffleLeft = 0f;
        if (Cover != null && Cover.Owner == this) Cover.Owner = null;
        Cover = null;
    }

    private void PickSkirmishSpot(float now, Vector3 me)
    {
        _nextSkirmish = now + Util.Rand(1.5f, 2.8f);
        var toThreat = Util.FlatDir(me, Squad.ThreatFeet);
        var side = Vector3.Cross(Vector3.up, toThreat) * (Util.Rand(0f, 1f) < 0.5f ? -1f : 1f);
        // A squadmate in its line of fire: sidestep away from it, to get a clear shot.
        var line = Self?.Line;
        if (line != null && line.Blocked && line.Who != null && Vector3.Dot(side, line.Who.Feet - me) > 0f) side = -side;
        var b = CurrentBand;
        float corr = Dist < b.Min ? -3f : Dist > b.Max ? 3f : 0f;
        var p = me + side * Util.Rand(2.5f, 4f) + toThreat * corr;
        _skirmishDest = NavMesh.SamplePosition(p, out NavMeshHit hit, 2f, Agent.areaMask) ? hit.position : me;
    }

    private bool Arrived(Vector3 p, float tol)
    {
        float d = Util.FlatDist(Tr.position, p);
        if (d < tol + 0.05f) return true;
        return d < 1.5f && Agent.hasPath && !Agent.pathPending && Agent.remainingDistance < tol;
    }

    private bool Stuck(float now)
    {
        if (_speed > 0 && Agent.velocity.sqrMagnitude < 0.02f)
        {
            if (_stuckSince < 0f) _stuckSince = now;
            else if (now - _stuckSince > 1.6f)
            {
                _stuckSince = -1f;
                return true;
            }
        }
        else _stuckSince = -1f;
        return false;
    }

    // ------------------------------------------------------------------ events and orders

    public void OnDamaged()
    {
        float now = Time.time;
        DamagedAt = now;
        if (Immobile) return; // it has no cover to go to
        if (State is Tac.Peek or Tac.Suppress)
        {
            Duck(now, 1.5f);
            // Someone else gives the covering fire while it's down.
            SuppressUntil = 0f;
            _downUntil = _hideUntil;
            return;
        }
        if (State is Tac.InCover or Tac.Hold)
        {
            _exposedCount = 2;
            Relocate("hit while in cover", SafeMode(), true);
        }
    }

    public void OrderSuppress(float until)
    {
        SuppressUntil = until;
        if (State is Tac.InCover or Tac.Hold && Cover != null && Cover.CanShoot) Go(Tac.Suppress, Time.time);
    }

    private float _flankOrderAt;

    public void OrderFlank()
    {
        _flankOrdered = true;
        _flankOrderAt = Time.time;
    }

    /// <summary>
    /// Ordered round the flank: look for the way round (from cover, in the open or while holding). Pinned down, or
    /// still not under way after 8 s, it gives the order up (it used to keep it for good when it was in the open, which
    /// also kept it from any other order or grenade). True = it's busy with the flank this frame.
    /// </summary>
    private bool FlankOrder(float now)
    {
        if (!_flankOrdered) return false;
        if (!Calm || (_query == null && now - _flankOrderAt > 8f))
        {
            _flankOrdered = false;
            Plugin.Decision($"[{Label}] gives up the flank ({(!Calm ? "pinned down" : "couldn't get started")})");
            return false;
        }
        if (_query == null) Search(CoverMode.Flank, true);
        return true;
    }

    public void OrderCheckLkp() => _lkpOrdered = true;

    // ------------------------------------------------------------------ grenades

    public int GrenadesLeft => Mathf.Max(0, (Self is { Grenades: > 0 } n ? n.Grenades : Plugin.GrenadesPerEnemy.Value) - _kit.GrenadesThrown);
    public float NadeFailedAt = -999f;
    /// <summary>Why the last grenade order was turned down for its own side's safety (null = it wasn't).</summary>
    public string NadeWhyNot;
    private Vector3 _nadeTarget;
    private Vector3 _fleeDest;
    private int _fleeNade = -1;
    private float _nextFlee;

    /// <summary>
    /// Its own side's grenade is about to go off near it (with nothing in between to stop the blast): run clear,
    /// away from it. On its way somewhere that's about to blow: wait where it is until it has gone off.
    /// </summary>
    private void AvoidGrenades(float now, Vector3 me)
    {
        if (!Grenades.AnyLive) return;
        var self = Self;
        if (!Plugin.AvoidFriendlyFire.Value && self.Grenades <= 0) return;
        if (Grenades.Danger(self, me, out var c, out int id, NadeSpace))
        {
            if (id != _fleeNade || now >= _nextFlee)
            {
                if (id != _fleeNade) Plugin.Decision($"[{Label}] gets clear of its own side's grenade ({Vector3.Distance(c, me):0.0} m away)");
                _fleeNade = id;
                _nextFlee = now + 0.5f;
                _fleeDest = FleePoint(me, c);
            }
            MoveTo(_fleeDest, 3);
            if (!Visible) _look = _fleeDest + Vector3.up * 1.4f;
            _wantFire = false;
            _stuckSince = -1f;
            return;
        }
        if (_hasDest && _speed > 0 && Util.FlatDist(_dest, me) > 0.5f && Grenades.Near(self, _dest, NadeSpace))
        {
            if (Blade) Sidle(now, me, 3.5f); // (he doesn't stand about in the open for it)
            else Stay(me, false);
            _stuckSince = -1f;
        }
    }

    private Vector3 FleePoint(Vector3 me, Vector3 nade)
    {
        var away = Util.FlatDir(nade, me);
        float want = Grenades.SafeDistance + 1.5f;
        // Straight away first, then turning off to either side.
        float[] turns = { 0f, 40f, -40f, 80f, -80f, 120f, -120f };
        foreach (float a in turns)
        {
            var dir = Quaternion.AngleAxis(a, Vector3.up) * away;
            var p = nade + dir * want;
            if (NavMesh.SamplePosition(p, out NavMeshHit hit, 2f, Agent.areaMask) &&
                Vector3.Distance(hit.position, nade) > Grenades.SafeDistance &&
                !NavMesh.Raycast(me, hit.position, out _, Agent.areaMask))
                return hit.position;
        }
        // Nowhere in a straight line: as far as the navmesh goes straight away from it.
        NavMesh.Raycast(me, me + away * want, out NavMeshHit edge, Agent.areaMask);
        return edge.position;
    }

    public bool CanThrow => Usable && W != null && _query == null && !_flankOrdered && HeldDown < 3 && !Immobile &&
                            (State is Tac.InCover or Tac.Hold or Tac.Peek or Tac.Suppress or Tac.Engage or Tac.Skirmish) &&
                            GrenadesLeft > 0;

    /// <summary>Where it throws from: its right hand above its head, an overarm throw.</summary>
    private Vector3 ThrowPoint() => Eye() + Tr.right * 0.25f + Tr.forward * 0.3f + Vector3.up * 0.25f;

    // How far it is with working out a throw (Grenades.Plan): for which place, whether that's the spot itself or just short
    // of it, and when it was last asked.
    private Vector3 _planFor;
    private bool _planShort;
    private int _planStep;
    private float _planAt = -999f;

    /// <summary>
    /// The squad wants a grenade at <paramref name="target"/>. Clear: there's a lob from here that clears the cover, and it
    /// gets up to throw. Later: it's still working that out (the frame's rays ran out), to be asked again.
    /// </summary>
    public Arc OrderGrenade(Vector3 target)
    {
        if (!CanThrow || !Grenades.Available) return Arc.None;
        float now = Time.time;
        if (now - _planAt > 1f || (target - _planFor).sqrMagnitude > 2.25f)
        {
            _planFor = target;
            _planShort = false;
            _planStep = 0;
        }
        _planAt = now;
        // Plan from where the hand will be once it stands up (ThrowPoint).
        var from = Feet + Vector3.up * (BodyHeights.Stand * Size + 0.3f) + Tr.right * 0.25f;
        var arc = Arc.None;
        if (!_planShort)
        {
            arc = Grenades.Plan(from, target + Vector3.up * 0.15f, ref _planStep, out _, out _);
            if (arc == Arc.None)
            {
                _planShort = true;
                _planStep = 0;
            }
        }
        if (_planShort)
        {
            // Can't drop it on the spot (a ceiling, a wall right behind): land it just short, in front of the cover.
            target += Util.FlatDir(target, Feet) * 1.5f;
            arc = Grenades.Plan(from, target + Vector3.up * 0.15f, ref _planStep, out _, out _);
        }
        if (arc == Arc.Later) return arc;
        _planAt = -999f; // done: the next order starts over
        if (arc == Arc.None) return arc;
        // Nobody of its own side (itself included) where it would go off, or on the way there.
        if (Plugin.AvoidFriendlyFire.Value && Allies.BlastWouldHit(Self, target, Grenades.SafeDistance, out string who))
        {
            NadeWhyNot = who;
            return Arc.None;
        }
        _nadeTarget = target;
        _planStep = 0; // ThrowGrenade works it out again from where the hand really is
        Go(Tac.Throw, now);
        return arc;
    }

    private void ThrowGrenade(float now, Vector3 me)
    {
        Stay(Cover != null && Arrived(Cover.Pos, 0.6f) ? Cover.Pos : me, false); // stand up to throw
        _look = _nadeTarget + Vector3.up;
        if (DamagedAt > _stateSince)
        {
            Duck(now, 1.2f); // hit while winding up: keep the grenade
            return;
        }
        if (now - _stateSince < RiseTime || Acro is { Busy: true }) return; // up, turned, arm back
        // Someone of its own side got near the spot while it wound up: keep the grenade.
        if (Plugin.AvoidFriendlyFire.Value && Allies.BlastWouldHit(Self, _nadeTarget, Grenades.SafeDistance, out string who))
        {
            Plugin.Decision($"[{Label}] kept its grenade: {who}");
            Duck(now, 1f);
            return;
        }
        var from = ThrowPoint();
        var arc = Grenades.Plan(from, _nadeTarget + Vector3.up * 0.15f, ref _planStep, out var v, out float t);
        if (arc == Arc.Later && now - _stateSince < 2.5f) return; // no rays left this frame: the next one goes on
        if (arc == Arc.Clear && Grenades.Throw(this, from, v, t, _nadeTarget))
        {
            _kit.GrenadesThrown++;
            Squad.Bark(this, "grenade");
            Plugin.Decision($"[{Label}] threw a grenade {Util.FlatDist(me, _nadeTarget):0} m to flush the target out " +
                            $"(flight {t:0.0} s, {GrenadesLeft} left)");
        }
        else Plugin.Decision($"[{Label}] couldn't get a grenade over from here after all");
        Duck(now, 1.3f);
    }

    public void Release()
    {
        if (Released) return;
        Released = true;
        Unlean();
        FreeCover();
        if (_query != null) _query.Cancelled = true;
        try
        {
            if (_crouchState && Util.Alive(Ec)) SetCrouch(false, Time.time);
        }
        catch { }
        try
        {
            if (_origStopping >= 0f && Util.Alive(Agent)) Agent.stoppingDistance = _origStopping;
            if (_origAccel > 0f && Util.Alive(Agent)) Agent.acceleration = _origAccel;
        }
        catch { }
    }

    public bool StillValid(float now)
    {
        // gunBehaviour only runs while the game keeps it in its attack state: a second without it = it's doing something
        // else (searching, fleeing, a hurt reaction), so it goes back to the game.
        // (Iskander doesn't forget you over it: Soldier.Track.cs.)
        if (!Usable || now - LastActive > (Knows && Ec.status is EnemyController.AIStatus.flinching or EnemyController.AIStatus.shaking ? FlinchFor : 1f)) return false;
        var hp = Ec.health;
        return !(Util.Alive(hp) && (hp.dead || hp.unconcious));
    }

    public string Describe()
    {
        string cover = Cover == null ? "no cover" : Cover.Kind == CoverKind.Low ? "low cover" : "full cover";
        string ammo = Util.Alive(Gun) ? $"{Gun.CurrentAmmoCount}/{Gun.AmmoCount}" : "-";
        string space = Squad == null ? "" : Squad.Cqb ? $"CQB {Squad.Space:0}m" : $"open {Squad.Space:0}m";
        return $"{W?.Class.ToString() ?? "?"} · {Role}\n{State}{(State == Tac.Blade ? $" ({Duel})" : "")}{(LeanAmount > 0.5f ? " (leaning)" : Acro is { Busy: true } ? $" ({Acro.Now})" : "")} · {cover}{(Visible ? " · sees you" : "")}" +
               $"{(PinTier > 0 ? $" · pinned {PinMeter.Names[PinTier]}" : "")}{(UseCorner ? " · watching a corner" : "")}" +
               $"{(Watched ? " · you're looking" : "")}{(Aggressive ? " · aggressive" : NeverPushes ? " · holds" : "")}\n" +
               $"{Dist:0} m (wants {CurrentBand}) · {space} · {ammo}";
    }
}
