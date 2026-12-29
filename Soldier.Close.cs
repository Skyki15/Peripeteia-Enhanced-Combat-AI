using UnityEngine;
using UnityEngine.AI;

namespace EnhancedCombatAI;

/// <summary>
/// Three ideas from SAIN (Solarint's AI for SPT Tarkov), written for this game:
/// <list type="bullet">
/// <item>Close quarters: within [CloseRange] Distance of the target, freshly seen, a soldier drops the
/// cover-and-peek routine. Pushers walk in shooting (and close in quickly when the target is out of sight or
/// reloading); careful ones back off a few metres right after spotting it or when it's inside their minimum
/// distance, and otherwise stand and shoot; support gunners and marksmen hold and shoot. Aim settles faster up close.</item>
/// <item>Turn toward fire: a bullet of the player's passing within 2.5 m of a soldier that can't see the player makes
/// it look where the shot came from; it counts as noticing the player (a clear line now counts as seeing), and a squad
/// that had lost the player learns roughly where the fire comes from.</item>
/// <item>Look-away window: a peeking soldier keeps shooting while the player looks elsewhere (up to 4 s longer) and
/// ducks sooner when the player looks at it; caught in the open, it stops and shoots for up to 3 s while the player
/// looks away, then gets on with it.</item>
/// </list>
/// </summary>
internal sealed partial class TacSoldier
{
    // ------------------------------------------------------------------ is the player looking at it?

    /// <summary>The player (its target) is looking right at it (within about 30 degrees; let go past 42).</summary>
    public bool Watched;
    private float _watchedSince, _nextWatch;
    private float _visSince = -999f;

    private bool FightingPlayer => Squad?.Target?.Player is not null;

    private void UpdateWatched(float now)
    {
        if (!Visible || !FightingPlayer)
        {
            Watched = false;
            return;
        }
        if (now < _nextWatch) return;
        _nextWatch = now + 0.1f;
        float dot = Squad.Target.LookDot(Eye() - Vector3.up * 0.35f);
        bool w = Watched ? dot > 0.74f : dot > 0.87f;
        if (w && !Watched) _watchedSince = now;
        Watched = w;
    }

    // ------------------------------------------------------------------ the look-away window

    private float _lookAwayExtra, _openStandSince = -1f, _openStandBlockUntil, _nextOpenLog;
    private bool _duckedEarly;

    /// <summary>When this peek ends: later while the player looks elsewhere, sooner once it looks this way.</summary>
    private float PeekEnd(float now)
    {
        float end = _peekUntil + (_leanLow ? LowLean : 0f);
        if (Agile && Visible && YouReload(now)) return Mathf.Max(end, now + 0.2f);
        if (!Plugin.LookAway.Value || !Visible || !FightingPlayer) return end;
        if (!Watched)
        {
            // Still shooting at someone who isn't looking: carry on, up to 4 s past the planned end.
            if (now > _peekUntil && now < _peekUntil + 4f)
            {
                _lookAwayExtra += Time.deltaTime;
                end = now + 0.2f;
            }
        }
        else
        {
            // Being looked at: get down soon (after a moment, and after at least half a second up).
            float early = Mathf.Max(_stateSince + 0.5f + (_leanLow ? LowLean : 0f), _watchedSince + 0.6f * Plugin.PeekTime.Value);
            if (early < end)
            {
                end = early;
                if (now > end) _duckedEarly = true;
            }
        }
        return end;
    }

    /// <summary>
    /// Out in the open (moving to cover, sidestepping) with the player in sight but looking elsewhere: stop and shoot,
    /// for up to 3 s at a time (then it moves on for 4 s). Not while pinned down or out of range.
    /// </summary>
    private bool StandWhileUnwatched(float now)
    {
        if (!Plugin.LookAway.Value || !Visible || Watched || !FightingPlayer || HeldDown >= 2 || Dist > CurrentBand.Max ||
            now < _openStandBlockUntil)
        {
            _openStandSince = -1f;
            return false;
        }
        if (_openStandSince < 0f)
        {
            _openStandSince = now;
            Stats.OpenStands++;
            if (now >= _nextOpenLog)
            {
                _nextOpenLog = now + 5f;
                Plugin.Decision($"[{Label}] caught in the open while you looked away: stops to shoot ({State})");
            }
        }
        if (now - _openStandSince > 3f)
        {
            _openStandBlockUntil = now + 4f;
            _openStandSince = -1f;
            return false;
        }
        return true;
    }

    // ------------------------------------------------------------------ turning toward fire

    private Vector3 _fireFrom;
    private float _turnUntil = -1f, _nextTurnLog;

    /// <summary>
    /// A bullet of the player's passed <paramref name="pass"/> m from its head (Suppression.OnPlayerShot). From a suppressed gun
    /// (<paramref name="quiet"/>: no bang, no flash) it only gets the rough direction, not where you are. A squad in a fight
    /// with someone else keeps to them: where you shoot from isn't where they are.
    /// </summary>
    public void ShotAt(Vector3 origin, float pass, float now, bool quiet)
    {
        if (Visible || pass > 2.5f) return;
        if (Squad is { TargetUp: true } && !FightingPlayer) return;
        float dist = Vector3.Distance(origin, Tr.position);
        // Where it thinks the shot came from: roughly (a metre or two off at range).
        bool fresh = now >= _turnUntil;
        if (!quiet) _fireFrom = origin + Random.insideUnitSphere * Mathf.Min(3f, dist / 15f);
        else if (fresh)
        {
            var off = Random.insideUnitSphere * (dist / 4f);
            off.y *= 0.2f;
            _fireFrom = origin + off;
        }
        _turnUntil = now + 2f;
        if (!quiet) _gamePerceived = now; // it knows where you are: a clear line now counts as seeing you
        _nextVis = now;       // and it looks right away
        if (fresh)
        {
            Stats.TurnedToFire++;
            if (now >= _nextTurnLog)
            {
                _nextTurnLog = now + 5f;
                Plugin.Decision($"[{Label}] under fire it can't see ({pass:0.0} m away, from {dist:0} m{(quiet ? ", suppressed" : "")}): turns toward it");
            }
        }
        if (!quiet) Squad?.ShotsFrom(_fireFrom, now);
    }

    private void TurnTowardFire(float now)
    {
        if (Visible || now >= _turnUntil || _speed >= 3) return;
        _look = _fireFrom;
    }

    // ------------------------------------------------------------------ close quarters

    private float _nextBack;
    private Vector3 _backDest;
    private bool _backing;

    /// <summary>Aim settles faster up close (half the time at 10 m or less, the normal time from 20 m).</summary>
    public float SettleScale => State == Tac.Close ? Mathf.Clamp(Dist / 20f, 0.5f, 1f) : 1f;

    private void UpdateClose(float now)
    {
        float range = Plugin.CloseRange.Value;
        var tgt = Squad.Target;
        bool on = Plugin.CloseQuarters.Value && range > 0f && tgt != null && tgt.Alive;
        if (State == Tac.Close)
        {
            if (!on) LeaveClose(now, "switched off");
            else if (Pushing) return;
            else if (Dist > range + 5f) LeaveClose(now, $"{Dist:0} m away now");
            else if (now - LastSaw > 4f) LeaveClose(now, "lost sight of you");
            return;
        }
        if (!on || Dist > range || !(Visible || now - LastSaw < 1.5f) || State is Tac.Reload or Tac.Throw || StaysDown(now)) return;
        if (_query != null)
        {
            _query.Cancelled = true;
            _query = null;
        }
        _flankOrdered = false;
        _lkpOrdered = false;
        _backing = false;
        FreeCover();
        Stats.CloseFights++;
        string style = Aggressive ? "pushes in" : NeverPushes ? "holds and shoots" : "keeps its distance";
        Plugin.Decision($"[{Label}] close quarters at {Dist:0} m: {style}");
        Go(Tac.Close, now);
    }

    private void LeaveClose(float now, string why)
    {
        Plugin.Decision($"[{Label}] out of close quarters ({why})");
        _backing = false;
        Go(Tac.Engage, now); // finds cover from where it is
    }

    private void Close(float now, Vector3 me)
    {
        if (Util.Alive(Gun) && Gun.CurrentAmmoCount <= 0)
        {
            Go(Tac.Reload, now);
            return;
        }
        AimAtTarget(false);
        var tgt = Squad.Target;
        bool reloading = tgt != null && tgt.Reloading;
        if (PushOn(now, me)) return;
        if (Visible && GunShut(now) && now - _shutSince > 0.3f)
        {
            // Something is right in front of its gun: a few steps back it can shoot over it or past it. A pusher, and one
            // with no room behind it, goes round.
            if (!Aggressive) BackStep(now, me);
            if (Aggressive || !_backing) MoveTo(Toward(me, 2.5f), 2);
            _wantFire = Settled(now) && BurstAllows(now, false);
            return;
        }
        if ((Aggressive || (Agile && reloading && !KeepsAway)) && HeldDown < 3)
        {
            // Pushers, and every CIA agent while you reload: in while it can't shoot back or can't be seen, otherwise walk in shooting, to about 4 m.
            if (!Visible || reloading) MoveTo(Toward(me, 2.5f), Visible ? 1 : 2);
            else if (Dist > 4.5f) MoveTo(Toward(me, 4f), 1);
            else Stay(me, false);
        }
        else if (NeverPushes)
        {
            if (Dist < 4f) BackStep(now, me);
            else Stay(me, false);
        }
        else
        {
            // Careful ones (and pinned-down pushers): a few steps back right after spotting the target or when it's
            // too close, otherwise stand and shoot.
            if (now - _visSince < 1f || Dist < CurrentBand.Min || HeldDown >= 3) BackStep(now, me);
            else Stay(me, false);
        }
        _wantFire = Visible && Settled(now) && BurstAllows(now, false);
    }

    /// <summary>A point on the way to the target, <paramref name="stopAt"/> m short of it (the agent paths there).</summary>
    private Vector3 Toward(Vector3 me, float stopAt)
    {
        var threat = Squad.ThreatFeet;
        var p = threat - Util.FlatDir(me, threat) * stopAt;
        return NavMesh.SamplePosition(p, out NavMeshHit hit, 1.5f, Agent.areaMask) ? hit.position : threat;
    }

    /// <summary>About 3 m back from the target (and a little to one side), somewhere it can walk straight to.</summary>
    private void BackStep(float now, Vector3 me)
    {
        if (!_backing || now >= _nextBack || Arrived(_backDest, 0.4f))
        {
            _backing = false;
            var threat = Squad.ThreatFeet;
            var away = Util.FlatDir(threat, me);
            var side = Vector3.Cross(Vector3.up, away);
            for (int i = 0; i < 5; i++)
            {
                var p = me + away * 3f + side * Util.Rand(-2f, 2f);
                if (!NavMesh.SamplePosition(p, out NavMeshHit hit, 1.5f, Agent.areaMask)) continue;
                if (NavMesh.Raycast(me, hit.position, out _, Agent.areaMask)) continue;
                if (Util.FlatDist(hit.position, threat) < Dist + 1f) continue;
                _backDest = hit.position;
                _backing = true;
                break;
            }
            _nextBack = now + 1.2f;
        }
        if (_backing) MoveTo(_backDest, Visible ? 1 : 2);
        else Stay(me, false);
    }
}
