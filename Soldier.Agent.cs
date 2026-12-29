using System.Text;
using UnityEngine;
using UnityEngine.AI;

namespace EnhancedCombatAI;

/// <summary>
/// When the CIA agent side steps, rolls and jumps. AgentBody does the moves, LeapSearch finds the jumps.
/// <list type="bullet">
/// <item>Side step: out of his cover, when you look his way with a gun in your hands and he sees it (the closer your crosshair is
/// to him, the sooner), when a bullet of yours just passed him close, or when he was hit (that one is AgentBody.Hurt's: he may not
/// be in a fight yet, or something made him flinch). With something to hide behind right beside him he steps behind that, best back to where
/// he came from. If it's further away (Refuge) he steps that way, runs on to it, and fights on from there; with nothing near he
/// steps to the side. He shoots all the while.</item>
/// <item>Dive roll: only into cover, to where you can't see him any more. If there's something to hide behind within one roll, but
/// not right beside him, he takes it instead of most side steps once you're shooting, on his way into cover under fire, with an
/// empty magazine, and away from a grenade. No shot in it, so in the open, where he'd come up right in front of you, he never
/// rolls.</item>
/// <item>Jump: only when you're right in front of him (JumpWithin), and then always, if there's room for it: to the side, as high as
/// the player and shooting all the way through the air, also out from behind his corner instead of looking round it; up behind cover
/// that's too high to shoot over, just as high, to shoot over it; and, lower, wherever he's going, if that saves him a detour (over low
/// walls, across gaps, down from ledges).</item>
/// </list>
/// There's a pause between two of them (Plugin.DodgePause), a shorter one under fire and none from a grenade.
/// <para>
/// He also fights harder than the others with the same gun: your fire spoils his aim but doesn't keep him down, he's soon back out
/// from behind his cover, and he comes for you when you hide or reload ("back into the fight" below).
/// </para>
/// </summary>
internal sealed partial class TacSoldier
{
    /// <summary>His side steps, rolls and jumps (null for everyone else).</summary>
    public readonly AgentBody Acro;

    private bool AgentReloading => Util.Alive(Gun) && Gun.reloading;

    /// <summary>
    /// The last thing every frame, after everything else has been decided: he starts a move, or is in the middle of one. That takes
    /// him where it goes; whatever else he was up to waits.
    /// </summary>
    private void Acrobatics(float now, Vector3 me)
    {
        if (Acro == null) return;
        Acro.FoughtAt = now;
        if (!Acro.Busy)
        {
            if (LeanAmount <= 0f) GunHome(); // the gun is where it belongs, also right after a lean
            if (!Plugin.AgentMoves)
            {
                _wentAt = -1f;
                return;
            }
            if (Immobile || Acro.OffFloor)
            {
                Acro.Lull.Barred(Immobile ? "he can't walk here" : "he's not on the floor map, or on a link between two pieces of it", Time.deltaTime);
                Acro.Lull.Tell(Label);
                return;
            }
            Choose(now, me);
            if (!Acro.Busy) return;
        }
        _hasDest = false;
        _speed = 0;
        _crouch = false;
        _leanWanted = _leanOut = _leanLow = false;
        _shuffleLeft = 0f;
        _stuckSince = -1f;
        if (_move != Acro.Count) NewMove();
        _held = Held.Busy;
        _wantFire = Acro.Now != AgentMove.Roll && (Acro.Hopping ? OverHisCover() : OnTheMove(now));
        Acro.Spent.Add(State, Visible, PinTier >= 3, true, Time.deltaTime);
    }

    private void Choose(float now, Vector3 me)
    {
        Notice(now, me);
        // On his feet and not leaning out.
        bool up = HeadUp(now), ready = LeanAmount <= 0f && !_crouchState && up, open = InTheOpen(me);
        NoteLull(now, up, open);
        OnHisWay(now, me);
        if (open && _wentAt < 0f && (now > Acro.NextEscape - 0.6f || Away(me) < JumpWithin + 2f) && Squad.TargetUp && Squad.LostFor < 3f)
            Acro.Refuge.Tick(this, me, new Eyes(Squad.ThreatEye));
        if (FromGrenade(now, me, ready)) return;
        if (JumpNear(now, me, ready)) return;
        if (!ready) return;
        if (now < _runUpUntil)
        {
            RunUp(now, me);
            return;
        }
        if (!open)
        {
            if (now >= Acro.NextDodge && Hop(now, me)) return;
        }
        else if (now >= Acro.NextEscape)
        {
            bool shot = _dodgeAt >= 0f && now >= _dodgeAt;
            if (RollDry(now, me) || RollIntoCover(now, me)) return;
            if ((shot || _menace >= _reaction) && now >= _nextTry && Dodge(now, me, shot)) return;
        }
        LookForLeap(now, me);
    }

    /// <summary>He isn't at a cover spot of his, or you've come round it.</summary>
    private bool InTheOpen(Vector3 me) => Cover == null || Cover.Transit || Util.FlatDist(me, Cover.Pos) > 1.2f ||
                                          (Visible && !Protects(Cover, Squad.ThreatFeet));

    private void NoteLull(float now, bool up, bool open)
    {
        float dt = Time.deltaTime;
        var l = Acro.Lull;
        l.Fought += dt;
        if (Visible) l.Saw += dt;
        if (_eyed > 0f) l.Eyed += dt;
        if (_eyed >= 1f) l.AimedAt += dt;
        if (Squad.Target is { Reloading: true }) l.Reloading += dt;
        if (LeanAmount > 0f) l.Leaning += dt;
        if (_crouchState) l.Crouched += dt;
        else if (!up) l.Bent += dt;
        if (!open) l.AtCover += dt;
        if (now < Acro.NextDodge) l.Paused += dt;
        l.Tell(Label);
        Acro.Spent.Add(State, Visible, PinTier >= 3, false, dt);
    }

    // ------------------------------------------------------------------ what he notices

    // How much you look at him: right now, and added up. When it reaches the reaction (seconds, new after every pause) he moves.
    private float _eyed, _menace, _reaction = Util.Rand(0.25f, 0.5f);
    private float _dodgeAt = -1f, _nearMissAt = -99f, _nextTry;
    private Vector3 _aimOff;

    private void Notice(float now, Vector3 me)
    {
        _eyed = Eyed(me);
        if (now < Acro.NextDodge)
        {
            _menace = 0f;
            _reaction = Util.Rand(0.25f, 0.5f);
        }
        else _menace = Mathf.Clamp01(_menace + (_eyed > 0f ? _eyed : -1f) * Time.deltaTime);
        if (_dodgeAt >= 0f && now - _dodgeAt > 0.5f) _dodgeAt = -1f; // it was in the pause: too late now
    }

    /// <summary>
    /// How threatened he feels by where you look, as far as he sees it: 1 with your crosshair on him, less the further it's off,
    /// and 0 when you look elsewhere (from 35 degrees off up close, 11 at 25 m), while you reload, or when there's no gun in your
    /// hands and you're more than 4 m away.
    /// </summary>
    private float Eyed(Vector3 me)
    {
        var tgt = Squad.Target;
        if (!Visible || tgt?.Player is null || tgt.Reloading) return 0f;
        var ps = tgt.Player.playerShoot;
        var view = tgt.View;
        if (!Util.Alive(ps) || !Util.Alive(view) || (Dist > 4f && !Weapons.IsRealGun(ps.AttachedGun))) return 0f;
        Vector3 from = view.position, dir = view.forward, head = Eye();
        // Where your crosshair passes him, and the nearest bit of him: from his knees up to his head.
        float along = Vector3.Dot(head - from, dir);
        var p = from + dir * along;
        var q = new Vector3(Tr.position.x, Mathf.Clamp(p.y, me.y + 0.5f * Size, head.y + 0.1f), Tr.position.z);
        _aimOff = q - p;
        if (along > 1.5f && _aimOff.magnitude < 0.4f + 0.008f * along) return 1f;
        var to = q - from;
        float off = Vector3.Angle(dir, to), wide = Mathf.Min(35f, 280f / Mathf.Max(1f, to.magnitude));
        return off < wide ? Mathf.Lerp(0.8f, 0.25f, off / wide) : 0f;
    }

    /// <summary>A bullet of the player's passed this far from his head (Suppression.OnPlayerShot).</summary>
    public void Passed(float d, float now, bool quiet)
    {
        if (Acro == null || d > 1.6f || !FightingPlayer || (quiet && !Visible)) return;
        _nearMissAt = now;
        Acro.Lull.Misses++;
        if (_dodgeAt < 0f) _dodgeAt = now + Util.Rand(0.12f, 0.28f);
    }

    // ------------------------------------------------------------------ out of the way

    private bool Dodge(float now, Vector3 me, bool shot)
    {
        if (Evade(me, Squad.ThreatFeet, shot ? 0.7f : 0.35f, shot ? "a bullet passed him" : _eyed >= 1f ? "you aimed at him" : "you looked his way")) return true;
        _nextTry = Acro.Refuge.Looking ? 0f : now + (shot ? 0.1f : 0.3f);
        return false;
    }

    /// <summary>
    /// Out of someone's line. Right in front of him he jumps, if there's room. Else with something to hide behind right beside him,
    /// his cover or anything else, a quick step there, or he stays if he's at his cover already. If it's further away, a dive roll there
    /// (<paramref name="rolls"/> = how likely): nothing hurts him in that, but he can't shoot until he's up again. Or a side step that
    /// way, and he runs on. Only with nothing near just a side step, and he shoots in those. False = he stays as he is.
    /// </summary>
    public bool Evade(Vector3 me, Vector3 from, float rolls, string why)
    {
        if (LeanAmount > 0f || _crouchState || Immobile || State == Tac.Throw) return false;
        bool reloading = AgentReloading;
        var c = Cover is { Transit: false } ? Cover : null;
        // Up close he doesn't crouch: then a low one is no cover.
        if (c != null && ((c.Kind == CoverKind.Low && _closeStand) || !Protects(c, from))) c = null;
        float left = c != null ? Util.FlatDist(me, c.Pos) : 99f;
        bool near = left < AgentBody.StepLong + 0.2f;
        // Does it hide all of him? If you've come round it a little he goes further in.
        bool good = near && (c.Kind == CoverKind.Low || Acro.Hides(EyeOf(from), c.Pos)), looksRound = near && State is Tac.Peek or Tac.Suppress;
        if (good && left < 0.5f && !looksRound) return false; // he's there
        if (Vector3.Distance(me, from) <= JumpWithin && (JustThere || from != Squad.ThreatFeet) && JumpAway(me, from, 0f, why)) return true;
        if (looksRound)
        {
            // He has stepped out from behind it to shoot: a quick step back. (Leaning, or about to, he's behind it in no time.)
            if (!good || left < 0.5f || !StepBack(me, from, left, why)) return false;
            Duck(Time.time, 1.3f);
            GotOut();
            return true;
        }
        bool gone = (good && StepBack(me, from, left, why)) ||
                    Acro.IntoCover(me, EyesOf(from), reloading ? 0f : rolls, why + ", into cover",
                                   () => _hasDest && _speed >= 2 && RollAlong(me, _dest, from, why + ", into cover on his way")) ||
                    (near && !good && left >= 0.5f && StepBack(me, from, left, why));
        if (!gone && near) return false; // there, or nearly and round a corner
        if (!gone)
        {
            bool runs = Util.Flat(Agent.velocity).sqrMagnitude > 25f;
            if (runs && c != null && State == Tac.MoveToCover) return false; // running has to do
            if (!ToCover(me, from, c, why, out gone))
            {
                if (runs || Acro.Refuge.Looking) return false; // (in the next frame or two he knows)
                // Away from the crosshair.
                float side = _eyed > 0f ? Vector3.Dot(_aimOff, Vector3.Cross(Vector3.up, Util.FlatDir(from, me))) : 0f;
                gone = Acro.Aside(me, from, side, why + AgentBody.NothingNear);
            }
        }
        if (gone) GotOut();
        return gone;
    }

    /// <summary>
    /// In the open, with nothing to hide behind in reach of a side step or a roll: he side steps toward the nearest place where there
    /// is, and runs on to it. If no step brings him closer he just runs (<paramref name="stepped"/> = false). <paramref name="mine"/> = the
    /// cover he's on his way to: he only changes his mind for something a good deal nearer. False = there's nothing near.
    /// </summary>
    private bool ToCover(Vector3 me, Vector3 from, CoverPoint mine, string why, out bool stepped)
    {
        stepped = false;
        if (!Plugin.UseCover.Value) return false;
        int mask = Agent.areaMask;
        float way = mine != null ? OnFoot.Length(me, mine.Pos, mask) : -1f;
        if (way < 0f) mine = null;
        // From someone else, or from quite somewhere else than he thought: just out of their sight.
        bool known = Util.FlatDist(from, Squad.ThreatFeet) < 5f;
        if (Acro.Refuge.Find(known ? this : null, me, EyesOf(from), mine != null ? way - 2f : 99f, out var at, out var c, out float there))
        {
            way = there;
            c ??= new CoverPoint { Pos = at, PeekPos = at, Threat = from, Kind = CoverKind.Full, Transit = !known };
        }
        else if (mine == null) return false;
        else
        {
            c = mine;
            OnFoot.Length(me, mine.Pos, mask);
        }
        stepped = Acro.Toward(me, from, way, $"{why}, toward cover {way:0.0} m away");
        _wentAt = Time.time;
        _wentFar = way;
        _changes = 0;
        GoTo(c, way);
        return true;
    }

    private void GoTo(CoverPoint c, float way)
    {
        float now = Time.time;
        if (c != Cover)
        {
            _flankOrdered = _lkpOrdered = false;
            if (_query != null)
            {
                _query.Cancelled = true;
                _query = null;
            }
            _queryMode = CoverMode.Hold;
            TakeCover(c);
        }
        _wentTo = c;
        _goingUntil = now + 1.5f + way / 4f;
        _relocateCooldown = _goingUntil + (c.CanShoot ? DiveStay : 0f);
        _moveUrgent = true;
        if (State != Tac.Reload) Go(Tac.MoveToCover, now);
    }

    // On his way to cover because he had to get out of the way: since when (less than 0 = he isn't), how far it was, and when he gives up.
    private float _wentAt = -1f, _wentFar, _goingUntil;
    private bool OnTheRun => _wentAt >= 0f && Time.time < _goingUntil + 0.5f;
    /// <summary>Where to, and how often he has changed his mind because you came round it.</summary>
    private CoverPoint _wentTo;
    private int _changes;
    private float _thereAt = -1f;
    /// <summary>When he last was on his way there.</summary>
    private float _onHisWay = -99f;

    /// <summary>
    /// Is he there yet? If you've come round it before he gets there, or by the time he does, he goes on to the next one right away
    /// (twice at most: then he turns and fights).
    /// </summary>
    private void OnHisWay(float now, Vector3 me)
    {
        if (_wentAt < 0f) return;
        bool his = Cover != null && Cover == _wentTo;
        float left = his ? Util.FlatDist(me, Cover.Pos) : 99f;
        bool safe = left < 0.8f && (Cover.Kind == CoverKind.Low ? Protects(Cover, Squad.ThreatFeet) : Acro.Hides(Squad.ThreatEye, me));
        if (left > 0.3f) _thereAt = -1f;
        else if (_thereAt < 0f) _thereAt = now;
        bool there = safe || (left <= 0.3f && now - _thereAt > 0.3f);
        if (his && !there && now < _goingUntil)
        {
            _onHisWay = now;
            return;
        }
        if (!safe && (there || Cover == null) && now < _goingUntil && _changes < 2)
        {
            if (Acro.Refuge.Find(this, me, EyesOf(Squad.ThreatFeet), 8f, out var at, out var c, out float way))
            {
                _changes++;
                _wentFar += way;
                GoTo(c ?? new CoverPoint { Pos = at, PeekPos = at, Threat = Squad.ThreatFeet, Kind = CoverKind.Full }, way);
                Acro.Say($"you came round that cover before he was behind it: on to the next one, {way:0.0} m away");
                return;
            }
            if (Acro.Refuge.Looking) return;
        }
        Acro.Say($"on his way to cover ({_wentFar:0.0} m{(_changes > 0 ? $", changed his mind {_changes} x" : "")}) for {now - _wentAt:0.0} s: " +
                 (safe ? "he's there, out of your sight" : there ? "he's there, you can still see him" : his ? "not there yet" : Cover == null ? "gave up on it, you came round it" : "got behind something else"));
        _wentAt = -1f;
    }

    /// <summary>A quick step back to his cover spot, if there's a straight way.</summary>
    private bool StepBack(Vector3 me, Vector3 from, float left, string why)
    {
        var there = Util.FlatDir(me, Cover.Pos);
        if (Acro.Room(me, there, left, from) < left - 0.1f) return false;
        Acro.Step(there, left, why + ", back into his cover", true);
        return true;
    }

    /// <summary>
    /// He doesn't jump at all with you further away than this (metres), and always when you're closer. Once he's off the floor he can't
    /// change his way for a second: right in front of him you have to swing your aim up after him, but from afar you hardly have to
    /// move it, and he's easy to hit.
    /// </summary>
    public const float JumpWithin = 5f;

    /// <summary>
    /// He or one of his squad has just seen them there. A second later they may be 10 m away: he doesn't jump because of a place where
    /// they were.
    /// </summary>
    private bool JustThere => Squad.LostFor < 0.6f;

    /// <summary>How far that is from whoever he's fighting (or from where they were last seen).</summary>
    public float Away(Vector3 at) => Vector3.Distance(at, Squad.ThreatFeet);

    /// <summary>Behind this cover they couldn't hit him (or it can't be told right now).</summary>
    private bool Protects(CoverPoint c, Vector3 from) => !Rays.Spend(1) || Rays.Blocked(EyeOf(from), c.Pos + Middle(c), out _);

    /// <summary>
    /// A roll that ends here ends in his cover: on his spot, or, if it's a low one, close to it (he gets down behind it right away).
    /// </summary>
    private bool AtCover(Vector3 end, in Eyes eyes)
    {
        if (Cover is not { Transit: false } || Util.FlatDist(end, Cover.Pos) > (Cover.Kind == CoverKind.Low ? 2.2f : 0.6f)) return false;
        var body = end + Middle(Cover);
        return Rays.Blocked(eyes.Now, body, out _) && Rays.Blocked(eyes.Later, body, out _);
    }

    private static Vector3 Middle(CoverPoint c) => Vector3.up * (c.Kind == CoverKind.Low ? 0.6f : 1.2f);

    private bool IsTarget(Vector3 from) => Util.FlatDist(from, Squad.ThreatFeet) < 1.5f;
    private Vector3 EyeOf(Vector3 from) => IsTarget(from) ? Squad.ThreatEye : AgentBody.EyesOver(from);

    /// <summary>
    /// A roll takes him almost a second, and you run on in that time: what hides him from you now may not when he's up again. So he
    /// looks at where you'll be by then as well, if he sees you. (A side step takes him less than half of that.)
    /// </summary>
    private Eyes EyesOf(Vector3 from)
    {
        var eye = EyeOf(from);
        if (!IsTarget(from) || !Visible || Squad.Target == null) return new Eyes(eye);
        var run = Util.Flat(Squad.Target.Velocity) * AgentBody.RollTime;
        float far = Mathf.Min(run.magnitude, 6f);
        if (far < 0.3f) return new Eyes(eye);
        float soon = far * AgentBody.StepTime / AgentBody.RollTime;
        run = run.normalized;
        if (Rays.Blocked(eye, eye + run * (far + 0.4f), out float wall)) far = Mathf.Max(0f, wall - 0.4f);
        return new Eyes(eye, eye + run * Mathf.Min(soon, far), eye + run * far);
    }

    /// <summary>He has just got out of the way.</summary>
    private void GotOut()
    {
        _dodgeAt = -1f;
        _menace = 0f;
        _nextSkirmish = 0f;
        _runUpUntil = 0f;
    }

    // ------------------------------------------------------------------ shooting on the move

    private int _move;
    // For the log: what kept him from shooting in this move (seconds).
    private float _unseen, _unloaded, _unsettled, _notFree, _pausing;
    private float _friendlyWas, _loweredWas, _alignWas;

    /// <summary>
    /// A move has begun. In a side step and a jump he shoots, also if he was just waiting for his next burst. Where one takes him
    /// behind something he takes cover, unless that's his cover already.
    /// </summary>
    private void NewMove()
    {
        _move = Acro.Count;
        if (Acro.Now != AgentMove.Roll)
        {
            _pauseEnd = 0f;
            _bursting = false;
        }
        if (Acro.Hiding && (Cover is not { Transit: false } || Util.FlatDist(Acro.Goal, Cover.Pos) > (Acro.Now == AgentMove.Roll ? RollRest : 0.25f)))
            CoverAt(Acro.Goal);
        ForgetHeldBack();
    }

    /// <summary>
    /// Hidden there, but too far behind what hides him to fight from it: where he's right behind it, straight on toward you. They
    /// don't see him on the way there either.
    /// </summary>
    private bool CloserIn(Vector3 spot, out Vector3 closer)
    {
        closer = spot;
        if (!Rays.Blocked(spot + Vector3.up * 1.2f, Squad.ThreatEye, out float off) || off < 1.6f || off > 4.5f) return false;
        int mask = Agent.areaMask;
        if (!NavMesh.SamplePosition(spot + Util.FlatDir(spot, Squad.ThreatFeet) * (off - 1.1f), out NavMeshHit at, 0.8f, mask) ||
            NavMesh.Raycast(spot, at.position, out _, mask)) return false;
        closer = at.position;
        return true;
    }

    private void ForgetHeldBack()
    {
        _unseen = _unloaded = _unsettled = _notFree = _pausing = 0f;
        _friendlyWas = _blockFriendly + _blockMate;
        _loweredWas = _blockLowered;
        _alignWas = _blockAlign;
    }

    /// <summary>In a side step, in the air and while he lands: he shoots at you if he sees you, also far from any cover.</summary>
    private bool OnTheMove(float now)
    {
        float dt = Time.deltaTime;
        if (!Visible)
        {
            _unseen += dt;
            return false;
        }
        if (!Util.Alive(Gun) || Gun.reloading || Gun.CurrentAmmoCount <= 0 || State == Tac.Throw ||
            (W.Class == WClass.Shotgun && Dist > Plugin.ShotgunFireRange + 2f))
        {
            _held = Held.Empty;
            _unloaded += dt;
            return false;
        }
        AimAtTarget(false);
        if (Acro.InAir) _pauseEnd = 0f; // up there he doesn't stop between two bursts
        _held = Held.Gun;
        if (!Settled(now, W.Class is WClass.Sniper or WClass.Launcher ? -1f : 0.1f)) _unsettled += dt;
        else if (!GunFree()) _notFree += dt;
        else if (!BurstAllows(now, false)) _pausing += dt;
        else return true;
        return false;
    }

    /// <summary>
    /// He shoots at you from any distance on his way to cover too, and when you see him behind it, as soon as his gun points at you.
    /// (The others don't, unless you're close. He was silent for a fifth of the time in which he saw you.)
    /// </summary>
    private bool ShootsOnHisWay()
    {
        if (!Agile || KeepsAway || Acro.Busy || State is not (Tac.MoveToCover or Tac.InCover)) return false;
        _held = Held.Gun;
        return GunFree();
    }

    /// <summary>His gun points where he aims, and there's nothing right in front of it.</summary>
    private bool GunFree()
    {
        if (GunLine(out var from, out var to)) return Rays.Spend(1) && !Rays.Blocked(from, to, out _);
        return Util.Alive(Gun.muzzle) && Vector3.Distance(Gun.muzzle.position, _look) < 1f; // right on top of you
    }

    /// <summary>For the log: did the roll or the step into cover he has just done get him out of your sight, and what is he behind now?</summary>
    public string AfterHiding() => (Acro.Hides(Squad.ThreatEye, Acro.Goal) ? "; now out of your sight" : "; you can still see him") +
                                 (Cover is { Transit: false } ? $", {Util.FlatDist(Acro.Goal, Cover.Pos):0.0} m from his cover spot" : ", no cover spot yet");

    /// <summary>For the log: what kept him from shooting in the side step or jump he has just done.</summary>
    public string HeldBack(float flinched)
    {
        var b = new StringBuilder();
        void Add(string what, float s)
        {
            if (s > 0.015f) b.Append(b.Length == 0 ? "; no shot while: " : ", ").Append(what).Append($" {s:0.00} s");
        }
        Add("flinching", flinched);
        if (_move != Acro.Count) return b.Append("; he didn't get to fight in it").ToString();
        Add("he didn't see you", _unseen);
        Add("empty, reloading or out of range", _unloaded);
        Add("settling", _unsettled);
        Add("his gun wasn't on you yet or something was in front of it", _notFree);
        Add("between two bursts", _pausing);
        Add("a friend in the way", _blockFriendly + _blockMate - _friendlyWas);
        Add("his gun wasn't up yet", _blockLowered - _loweredWas);
        Add("his gun was still turning", _blockAlign - _alignWas);
        ForgetHeldBack();
        return b.ToString();
    }

    // ------------------------------------------------------------------ dive roll

    /// <summary>What may be left of the way to his cover spot after a roll. (He's behind something by then.)</summary>
    private const float RollRest = 3f;

    private float _nextRollLook;

    /// <summary>
    /// The last metres into cover, when he's under fire or you're aiming at him: as soon as one straight roll gets him out of your
    /// sight.
    /// </summary>
    private bool RollIntoCover(float now, Vector3 me)
    {
        if (State != Tac.MoveToCover || Cover == null || Cover.Transit || _speed < 2 || AgentReloading || now < _nextRollLook) return false;
        if (Util.FlatDist(me, Cover.Pos) > AgentBody.RollLong + RollRest) return false;
        if (now - _nearMissAt > 2f && now - DamagedAt > 2f && PinTier < 1 && _eyed < 0.6f) return false;
        _nextRollLook = now + 0.1f;
        return RollAlong(me, Cover.Pos, Squad.ThreatFeet, "into cover", AgentBody.RollLong + RollRest) ||
               Acro.RollBehind(me, EyesOf(Squad.ThreatFeet), "into cover", Cover.Pos);
    }

    /// <summary>
    /// Rolls along his way to somewhere, as far as one straight roll takes him, but only if that ends in cover from
    /// <paramref name="threat"/>.
    /// </summary>
    private bool RollAlong(Vector3 me, Vector3 to, Vector3 threat, string why, float longest = 999f)
    {
        float way = OnFoot.Length(me, to, Agent.areaMask);
        if (way < AgentBody.RollShort || way > longest) return false;
        var eyes = EyesOf(threat);
        for (float on = Mathf.Min(way, AgentBody.RollLong); ; on -= 0.75f)
        {
            var end = OnFoot.BeforeEnd(way - on);
            float d = Util.FlatDist(me, end);
            if (d < AgentBody.RollShort) return false;
            if (!Acro.Shelters(eyes, end, out _) && !AtCover(end, eyes)) continue;
            if (Acro.Room(me, Util.FlatDir(me, end), d, threat) < d - 0.05f) continue;
            Acro.Roll(Util.FlatDir(me, end), d, why);
            return true;
        }
    }

    /// <summary>How long he fights from what he got behind, at least (seconds, the roll or side step there included).</summary>
    private const float DiveStay = 2.5f;

    /// <summary>
    /// He has just got behind something, or is on his way there: he fights from there for a while, also up close, where the others
    /// drop their cover and go at you (Soldier.Close.cs). Until you come round it.
    /// </summary>
    private bool StaysDown(float now)
    {
        if (Acro == null) return false;
        if (Acro.Hiding) return true;
        bool stays = OnTheRun || (now - Mathf.Max(Acro.HidAt, _onHisWay) < DiveStay && Cover != null && Util.FlatDist(Feet, Cover.Pos) < RollRest + 0.6f);
        return stays && Cover is { Transit: false } && Protects(Cover, Squad.ThreatFeet);
    }

    // ------------------------------------------------------------------ back into the fight

    /// <summary>He's a CIA agent.</summary>
    public bool Agile => Acro != null && Plugin.AgentMoves;

    /// <summary>
    /// How far your fire keeps it down (tiers as in PinTier). Not the CIA agent: it spoils his aim, and he gets out of its way, but he
    /// goes on shooting back. (One burst used to keep all of them near it behind their cover for ten seconds.)
    /// </summary>
    private int HeldDown => Agile ? Mathf.Min(PinTier, 1) : PinTier;

    /// <summary>So long (seconds) he looks at you from his cover without getting to fire before he gives the place up.</summary>
    private const float DudAfter = 1.2f;

    /// <summary>He's sooner back out from behind his cover than the others (share of [Cover] HideTime).</summary>
    private const float BackFor = 0.67f;

    /// <summary>A gun nobody goes at someone with, not even he.</summary>
    private bool KeepsAway => W.Class is WClass.Sniper or WClass.Launcher;

    /// <summary>
    /// The CIA agent fights from nearer than the others, whatever gun he has: from further away than Max he moves up, from cover to
    /// cover, and he doesn't back off because you're close.
    /// </summary>
    private Band Nearer(Band b) => !Agile || KeepsAway ? b
        : new Band { Min = Mathf.Min(b.Min, 4f), Ideal = Mathf.Min(b.Ideal, 15f), Max = Mathf.Min(b.Max, 24f) };

    private float _emptyAt = -1f;

    /// <summary>He has noticed that you're reloading.</summary>
    private bool YouReload(float now)
    {
        if (Squad.Target is not { Reloading: true })
        {
            _emptyAt = -1f;
            return false;
        }
        if (_emptyAt < 0f) _emptyAt = now + Util.Rand(0.2f, 0.45f);
        return now >= _emptyAt && Squad.LostFor < 3f;
    }

    private float _nextOut, _patience = Util.Rand(2f, 3.5f);

    /// <summary>
    /// The CIA agent behind his cover: he doesn't stay there for longer than he has to. He uses the time in which you reload, leaves a
    /// place he can't shoot from, and comes for you when you hide. True = he's off.
    /// </summary>
    private bool Restless(float now, Vector3 me)
    {
        if (!Agile) return false;
        bool chance = YouReload(now);
        if (chance) _hideUntil = Mathf.Min(_hideUntil, now);
        if (now < _hideUntil || _query != null) return false;
        if (Push(now, me, chance)) return true;
        if (Cover is { CanShoot: false } && now >= _nextOut && Squad.LostFor < 6f)
        {
            _nextOut = now + 1.5f;
            Search(CoverMode.Hold, true);
            _query.NeedLineOfFire = true;
        }
        return false;
    }

    private float _pushUntil = -1f, _nextPush;
    private Vector3 _pushTo;
    /// <summary>He's on his way to you.</summary>
    public bool Pushing => State == Tac.Close && Time.time < _pushUntil;

    /// <summary>
    /// He comes for you: when nobody has seen you for a while, when the others see you but he hasn't for even longer, or when you
    /// reload (<paramref name="chance"/>) and you're near. Two out of five of them at a time at most.
    /// </summary>
    private bool Push(float now, Vector3 me, bool chance)
    {
        if (now < _nextPush || KeepsAway || !Squad.HasLkp || !Squad.TargetUp || Squad.Search.Active || NeedReload(true)) return false;
        if (!Plugin.CloseQuarters.Value || Plugin.CloseRange.Value <= 0f) return false;
        // Up close and out in the open he comes after you as soon as you're round the corner.
        bool close = State == Tac.Close;
        float unseen = now - LastSaw, wait = close ? 0.8f : _patience;
        string why = Squad.LostFor > wait ? $"nobody has seen you for {Squad.LostFor:0.0} s"
            : unseen > wait + (close ? 0.7f : 3f) ? LastSaw < 0f ? "he hasn't seen you yet" : $"he hasn't seen you for {unseen:0.0} s"
            : chance && Dist < 15f ? "you're reloading" : null;
        if (why == null) return false;
        _nextPush = now + 1f; // if it doesn't work now
        int mask = Agent.areaMask;
        if (!Squad.MayPush(this) || !NavMesh.SamplePosition(Squad.ThreatFeet, out NavMeshHit at, 2.5f, mask)) return false;
        float way = OnFoot.Length(me, at.position, mask, true); // (you're up on something? As close as he gets)
        if (way < 2.5f || way > 60f) return false;
        if (_query != null)
        {
            _query.Cancelled = true;
            _query = null;
        }
        _flankOrdered = _lkpOrdered = _backing = false;
        FreeCover();
        _patience = Util.Rand(2f, 3.5f);
        _pushTo = OnFoot.BeforeEnd(0f);
        _pushUntil = now + 1.5f + way / 4f;
        _nextPush = _pushUntil + Util.Rand(1f, 2.5f);
        Acro.Spent.Comes(why, way);
        Squad.RequestCover(this, Mathf.Min(1f + way / 5f, 5f));
        Go(Tac.Close, now);
        return true;
    }

    /// <summary>
    /// On his way to you. When he sees you he fights; if you aren't there any more they look for you. True = that's all for this frame.
    /// </summary>
    private bool PushOn(float now, Vector3 me)
    {
        if (!Agile || (!Pushing && (Visible || !Push(now, me, false)))) return false;
        if (Visible)
        {
            _pushUntil = -1f;
            Acro.Spent.Came($"he sees you, {Dist:0} m away");
            return false;
        }
        if (Squad.InContact && NavMesh.SamplePosition(Squad.ThreatFeet, out NavMeshHit at, 2.5f, Agent.areaMask)) _pushTo = at.position;
        float left = Vector3.Distance(me, _pushTo);
        if (left > 1.5f)
        {
            MoveTo(_pushTo, 2);
            if (left > 8f) _look = Ahead();
            return true;
        }
        _pushUntil = -1f;
        Acro.Spent.Came("you aren't there any more");
        LeaveClose(now, "you aren't there any more");
        Squad.Gone(this);
        return true;
    }

    private float _dryAt = -1f, _nextDryLook;
    private bool _dry;

    /// <summary>His long gun just ran dry, and he drew his pistol for it (Sidearm).</summary>
    public void RanDry()
    {
        if (Acro != null) _dryAt = Time.time;
    }

    /// <summary>
    /// His magazine has just run empty and you're there: he rolls to where you can't see him, if there's such a place that near, or
    /// side steps there.
    /// </summary>
    private bool RollDry(float now, Vector3 me)
    {
        if (!Util.Alive(Gun) || Gun.AmmoCount <= 0) return false;
        if (Gun.CurrentAmmoCount > 0) _dry = false;
        else if (!_dry)
        {
            _dry = true;
            _dryAt = now;
        }
        if (_dryAt < 0f) return false;
        if (Gun.reloading || now - _dryAt > 1.5f)
        {
            _dryAt = -1f;
            return false;
        }
        if (now < _nextDryLook || !(Visible || now - LastSaw < 1.5f)) return false;
        _nextDryLook = now + 0.2f;
        if (Acro.Hides(Squad.ThreatEye, me)) return false;
        const string why = "empty magazine, into cover";
        var eyes = EyesOf(Squad.ThreatFeet);
        if (!Acro.RollBehind(me, eyes, why) && !Acro.IntoCover(me, eyes, 0f, why)) return false;
        _dryAt = -1f;
        GotOut();
        return true;
    }

    private float _nextNadeLook, _nadeSince = -1f, _nadeReaction, _nextNadeRun, _nextNadeRoll;
    private bool _nadeNear;
    private Vector3 _nadeAt, _nadeRun;

    /// <summary>
    /// A live grenade near him, anybody's: after a moment he dives behind something, away from it, or runs until he's clear. True =
    /// that's what he's doing now.
    /// </summary>
    private bool FromGrenade(float now, Vector3 me, bool ready)
    {
        if (now >= _nextNadeLook)
        {
            _nextNadeLook = now + 0.1f;
            _nadeNear = Grenades.Armed(me, out _nadeAt) || Grenades.Danger(Self, me, out _nadeAt, out _);
        }
        if (!_nadeNear)
        {
            _nadeSince = -1f;
            return false;
        }
        if (_nadeSince < 0f)
        {
            _nadeSince = now;
            _nadeReaction = Util.Rand(0.3f, 0.6f);
        }
        if (now - _nadeSince < _nadeReaction) return false;
        if (ready && now >= _nextNadeRoll && now - Acro.RolledAt > AgentBody.RollTime + 1f)
        {
            _nextNadeRoll = now + 0.15f;
            if (Acro.RollBehind(me, EyesOf(Squad.ThreatFeet), "away from a grenade, into cover", blast: _nadeAt)) return true;
        }
        if (now >= _nextNadeRun)
        {
            _nextNadeRun = now + 0.5f;
            _nadeRun = FleePoint(me, _nadeAt);
        }
        MoveTo(_nadeRun, 3);
        if (!Visible) _look = _nadeRun + Vector3.up * 1.4f;
        _wantFire = false;
        _stuckSince = -1f;
        return true;
    }

    // ------------------------------------------------------------------ jumps

    private float _nearSince = -1f, _nearReaction, _farSince = -1f, _nextJumpLook, _upFor;
    private bool _jumpedNear, _saidNoRoom;

    /// <summary>
    /// You're right in front of him: he jumps, always, if there's room for it (not in a corridor or under a low ceiling). The first time as
    /// soon as he has noticed, then after every pause for as long as you stay that close. From behind his corner he jumps out instead of
    /// looking round it. True = he does, or is getting up for it.
    /// </summary>
    private bool JumpNear(float now, Vector3 me, bool ready)
    {
        bool within = Squad.TargetUp && Away(me) <= JumpWithin;
        if (within) _farSince = -1f;
        else if (_farSince < 0f) _farSince = now;
        else if (now - _farSince > 1f) _jumpedNear = _saidNoRoom = false; // the next time is a new one
        bool corner = State is Tac.Peek or Tac.Suppress && Cover is { Transit: false, Kind: CoverKind.Full } && JustThere && Protects(Cover, Squad.ThreatFeet);
        if (!within || !JustThere || !(Visible || corner) || State == Tac.Throw)
        {
            _nearSince = -1f;
            return false;
        }
        if (_nearSince < 0f)
        {
            _nearSince = now;
            _nearReaction = corner && !Visible ? 0f : Util.Rand(0.15f, 0.35f); // about to look round it: he knows where you are
        }
        if (now - _nearSince < _nearReaction || now < _nextJumpLook) return false;
        bool shot = _dodgeAt >= 0f && now >= _dodgeAt;
        if (now < (!_jumpedNear ? Acro.DoneAt + 0.4f : shot ? Acro.NextEscape : Acro.NextDodge)) return false;
        var from = Squad.ThreatFeet;
        float side = 0f;
        if (corner)
        {
            var way = Cover.LeanSide != Vector3.zero ? Cover.LeanSide : Util.Flat(Cover.PeekPos - Cover.Pos);
            side = Vector3.Dot(way, Vector3.Cross(Vector3.up, Util.FlatDir(from, me)));
            if (Mathf.Abs(side) < 0.05f) return false;
        }
        string why = shot ? "a bullet passed him" : corner ? "out from behind his cover, you're close" : _jumpedNear ? "you're still close" : "you came close";
        AgentLull.Asked = !_saidNoRoom;
        bool can = ready ? JumpAway(me, from, side, why, corner) : now < _upFor || Acro.Jumps(me, EyesOf(from), side, corner, null) > 0f;
        AgentLull.Asked = false;
        if (can)
        {
            if (ready) return true;
            // Leaning out or crouched: up first.
            if (now >= _upFor) _upFor = now + 0.25f;
            _leanWanted = _leanOut = _leanLow = false;
            _crouch = false;
            _hasDest = false;
            _speed = 0;
            return true;
        }
        _nextJumpLook = now + 0.25f;
        if (!_saidNoRoom) Acro.Say($"you're {Away(me):0.0} m away, but there's no room for a jump ({Acro.Lull.Last})");
        _saidNoRoom = true;
        return false;
    }

    /// <summary>
    /// A jump out of their aim, best to where they can't see him or toward the nearest cover. <paramref name="corner"/> = out from behind his
    /// corner, to that <paramref name="side"/>.
    /// </summary>
    private bool JumpAway(Vector3 me, Vector3 from, float side, string why, bool corner = false)
    {
        if (side == 0f && _eyed > 0f) side = Vector3.Dot(_aimOff, Vector3.Cross(Vector3.up, Util.FlatDir(from, me)));
        if (!Acro.JumpAway(me, EyesOf(from), side, corner, Cover is { Transit: false } ? Cover.Pos : Acro.Refuge.Known, why)) return false;
        _jumpedNear = true;
        GotOut();
        return true;
    }

    private readonly LeapSearch _leaps = new();
    private Leap _leap;
    private float _nextLeapLook, _runUpUntil;

    /// <summary>On his way somewhere: is there a jump that saves him a detour?</summary>
    private void LookForLeap(float now, Vector3 me)
    {
        bool going = _hasDest && _speed > 0 && Vector3.Distance(me, _dest) > 2.5f && Away(me) <= JumpWithin;
        if (_leaps.Running)
        {
            if (!going || Vector3.Distance(_dest, _leaps.Goal) > 3f) _leaps.Stop();
            else if (Rays.Spend(12) && _leaps.Tick())
            {
                _leap = _leaps.Best;
                if (!Landable(_leap.To)) return;
                _runUpUntil = now + 0.8f + Util.FlatDist(me, _leap.From) / 4f;
                RunUp(now, me);
            }
            return;
        }
        if (!going || now < _nextLeapLook) return;
        _nextLeapLook = now + 0.6f;
        _leaps.Start(me, _dest, Agent.areaMask, Size);
    }

    /// <summary>Not on top of anybody, nor into a grenade.</summary>
    private bool Landable(Vector3 at)
    {
        if (Vector3.Distance(at, Squad.ThreatFeet) < 2f || Grenades.Near(Self, at)) return false;
        foreach (var n in Allies.List)
            if (n.Key != Key && Vector3.Distance(n.Feet, at) < 1f && !n.Dead) return false;
        return true;
    }

    /// <summary>Running to where he takes off. He jumps as soon as there's a clear arc from where he is.</summary>
    private void RunUp(float now, Vector3 me)
    {
        if (!_hasDest || Vector3.Distance(_dest, _leaps.Goal) > 3f || Away(me) > JumpWithin)
        {
            _runUpUntil = 0f;
            return;
        }
        float d = Util.FlatDist(me, _leap.From);
        if (d < 1.6f && Util.FlatDist(me, _leap.To) < LeapSearch.Longest + 0.3f && Landable(_leap.To))
            for (float over = _leap.Over; ; over += 0.2f)
            {
                var leap = new Leap(me, _leap.To, over);
                if (leap.Rise > LeapSearch.Highest + 0.1f || (d > 0.6f && over > _leap.Over)) break; // higher only at the last moment
                if (!leap.Clear(Size)) continue;
                _runUpUntil = 0f;
                _nextLeapLook = now + 1.5f;
                Acro.Jump(leap, Util.Flat(Agent.velocity).sqrMagnitude > 6f, $"saves him {_leaps.Saves:0} m on foot");
                return;
            }
        if (d < 0.35f)
        {
            _runUpUntil = 0f; // it doesn't work from here after all
            _nextLeapLook = now + 3f;
            return;
        }
        MoveTo(_leap.From, 3);
        _stuckSince = -1f;
    }

    private float _nextHop;

    /// <summary>
    /// Behind cover that's too high to shoot over, with you close to it, instead of looking round its corner, or if there's no such
    /// corner: he jumps up and shoots over it.
    /// </summary>
    private bool Hop(float now, Vector3 me)
    {
        if (Cover == null || Cover.Kind != CoverKind.Full || Cover.Transit || Util.FlatDist(me, Cover.Pos) > 0.6f) return false;
        bool instead = State == Tac.Peek && _stateSince >= now; // he's just about to go and look round the corner
        bool noCorner = State == Tac.InCover && !Cover.CanShoot && now >= _hideUntil && now >= _nextHop;
        if (!noCorner && !instead) return false;
        _nextHop = now + 1f;
        if (!Squad.TargetUp || Squad.LostFor > 4f || Away(me) > JumpWithin || Dist < 2f) return false;
        if (!Util.Alive(Gun) || Gun.reloading || AmmoFrac < 0.2f || !Rays.Spend(3)) return false;
        var to = Squad.ThreatCenter;
        float gun = BodyHeights.Shoot * Size;
        if (!Rays.Blocked(me + Vector3.up * gun, to, out _)) return false; // nothing to jump for
        float rise = Acro.Headroom(me);
        if (rise < 0.75f || Rays.Blocked(me + Vector3.up * (gun + rise - 0.25f), to, out _)) return false; // he wouldn't get over it for long enough
        Go(Tac.Peek, now);
        _peekUntil = now + Acro.Hop(me, rise, "a shot over his cover");
        return true;
    }

    /// <summary>
    /// In the air behind his cover: he shoots while his gun is over it, also if he'd rather be back behind it by now (hit, or
    /// watched): he hides when he's down.
    /// </summary>
    private bool OverHisCover()
    {
        if (!Acro.InAir || State == Tac.Throw || !Util.Alive(Gun) || Gun.reloading || Gun.CurrentAmmoCount <= 0) return false;
        if (Visible) AimAtTarget(false);
        else _look = Aim.Point(this, Eye(), Squad.ThreatCenter, Vector3.zero, true, out _);
        // Also not with the muzzle inside the wall: a line from there would see straight through it.
        var mz = Gun.muzzle;
        if (Util.Alive(mz) && Rays.Spend(2) && GunLine(out var from, out var to) && !Rays.Blocked(from, to, out _) &&
            !Rays.Blocked(mz.position, Squad.ThreatCenter, out _)) return true;
        _notFree += Time.deltaTime;
        return false;
    }
}
