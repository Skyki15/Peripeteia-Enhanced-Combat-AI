using System.Collections.Generic;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.AI;

namespace EnhancedCombatAI;

/// <summary>
/// A squad's search after it has lost the target for [Squad] HoldAfterLosingTarget, instead of handing it straight to
/// the game's own search (which mostly walks to the last known position and looks around). Inspired by SAIN.
/// <list type="bullet">
/// <item>Places to check: where the target was last seen, then a few hiding places near it: reachable from there,
/// out of the squad's sight, preferably the way the target was running when it was lost, and away from the squad.</item>
/// <item>One leader (an aggressive one if there is one) walks the route there. Coming to a corner it stops short and
/// looks round it first ("slicing the pie"). Followers trail a few metres behind, each watching a different side (the
/// first one flank, the second the other, a third the rear). Machine gunners and snipers stay in cover on overwatch.</item>
/// <item>A place is cleared when a searcher gets there, or sees it from close by. Seeing the target ends the search
/// (they fight); all places cleared or [Search] Duration up hands the target to the game's own search.</item>
/// </list>
/// </summary>
internal sealed class SquadSearch
{
    private readonly TacSquad _sq;
    public bool Active, Done;
    public float Started;
    public TacSoldier Leader;
    public readonly List<Vector3> Places = new();
    public readonly List<string> Why = new();
    public int Index;
    private float _nextClearCheck;

    public SquadSearch(TacSquad sq) => _sq = sq;

    public Vector3 Goal => Places[Mathf.Clamp(Index, 0, Places.Count - 1)];

    public void Start(float now, TacSoldier pointMan)
    {
        Done = true; // one search per loss of contact (a new contact makes the next one possible)
        // Who searches: everyone who pushes at all; machine gunners and snipers keep watch from cover.
        var searchers = new List<TacSoldier>();
        foreach (var m in _sq.Members)
            if (m.Usable && m.W != null && !m.NeverPushes && m.State is not (Tac.Reload or Tac.Throw or Tac.Close)) searchers.Add(m);
        if (searchers.Count == 0)
        {
            Plugin.Decision($"[squad {_sq.Faction}/{_sq.Id}] lost you, but nobody can search (only gunners or snipers left)");
            return;
        }
        Leader = pointMan != null && searchers.Contains(pointMan) ? pointMan : null;
        if (Leader == null)
        {
            float best = float.MinValue;
            foreach (var m in searchers)
            {
                float sc = (m.Aggressive ? 2f : 0f) - Util.FlatDist(m.Feet, _sq.Lkp) * 0.05f;
                if (sc > best) { best = sc; Leader = m; }
            }
        }
        BuildPlaces();
        if (Places.Count == 0)
        {
            Plugin.Decision($"[squad {_sq.Faction}/{_sq.Id}] lost you, but where you were can't be reached: no search");
            Leader = null;
            return;
        }
        Active = true;
        Done = false;
        Started = now;
        Index = 0;
        _stuckSkips = 0;
        int k = 0;
        foreach (var m in searchers)
        {
            if (m == Leader) m.JoinSearch(0, 0);
            else
            {
                k++;
                m.JoinSearch(k, k % 2 == 1 ? 1 : -1);
            }
        }
        int watch = _sq.Members.Count - searchers.Count;
        Stats.Searches++;
        Plugin.Decision($"[squad {_sq.Faction}/{_sq.Id}] lost you {_sq.LostFor:0} s ago: searching. {Leader.Label} leads, " +
                        $"{k} follow{(watch > 0 ? $", {watch} on overwatch" : "")}; places to check: {string.Join(", ", Why)}");
    }

    /// <summary>Where the target was last seen, then up to [Search] HidingSpots hiding places around it.</summary>
    private void BuildPlaces()
    {
        Places.Clear();
        Why.Clear();
        int mask = Util.Alive(Leader.Agent) ? Leader.Agent.areaMask : NavMesh.AllAreas;
        if (!NavMesh.SamplePosition(_sq.Lkp, out NavMeshHit lk, 2.5f, mask)) return;
        var lkp = lk.position;
        Places.Add(lkp);
        Why.Add("where you were last seen");
        int want = Plugin.SearchSpots.Value;
        if (want <= 0) return;

        var eye = _sq.Centroid + Vector3.up * 1.5f;
        var fromSquad = Util.FlatDir(_sq.Centroid, lkp);
        var fled = Util.Flat(_sq.LastSeenVelocity);
        bool ran = fled.sqrMagnitude > 1f;
        if (ran) fled.Normalize();
        var path = new NavMeshPath();
        var cands = new List<(Vector3 p, float score, string why)>();
        float[] radii = { 6f, 11f };
        for (int r = 0; r < radii.Length; r++)
            for (int i = 0; i < 12; i++)
            {
                var dir = Quaternion.AngleAxis(i * 30f + r * 15f, Vector3.up) * Vector3.forward;
                if (!NavMesh.SamplePosition(lkp + dir * radii[r], out NavMeshHit h, 2f, mask)) continue;
                var p = h.position;
                if (Mathf.Abs(p.y - lkp.y) > 3.5f) continue;
                path.ClearCorners();
                if (!NavMesh.CalculatePath(lkp, p, mask, path) || path.status != NavMeshPathStatus.PathComplete) continue;
                Rays.Spend(1);
                bool hidden = Rays.Blocked(eye, p + Vector3.up * 1.2f, out _);
                float sc = (hidden ? 2f : 0f) + Vector3.Dot(dir, fromSquad);
                string why = hidden ? "a hiding place" : "an open spot";
                if (ran)
                {
                    float along = Vector3.Dot(dir, fled);
                    sc += along * 2f;
                    if (along > 0.7f) why = hidden ? "a hiding place where you were heading" : "where you were heading";
                }
                cands.Add((p, sc, why));
            }
        cands.Sort((a, b) => b.score.CompareTo(a.score));
        foreach (var c in cands)
        {
            if (Places.Count > want) break;
            bool near = false;
            foreach (var q in Places)
                if (Vector3.Distance(q, c.p) < 4f) { near = true; break; }
            if (near) continue;
            Places.Add(c.p);
            Why.Add(c.why);
        }
    }

    public void Tick(float now)
    {
        if (!Active) return;
        if (_sq.InContact)
        {
            Stats.FoundInSearch++;
            End(now, "found you");
            return;
        }
        if (now - Started > Plugin.SearchTime.Value)
        {
            End(now, $"gave up after {now - Started:0} s ({Index} of {Places.Count} places checked)");
            return;
        }
        if (Leader == null || !Leader.Usable || Leader.State != Tac.Search)
        {
            TacSoldier next = null;
            foreach (var m in _sq.Members)
                if (m.Usable && m.State == Tac.Search) { next = m; break; }
            if (next == null)
            {
                End(now, "nobody left searching");
                return;
            }
            Leader = next;
            next.JoinSearch(0, 0);
            Plugin.Decision($"[{next.Label}] takes the lead of the search");
        }
        if (now < _nextClearCheck) return;
        _nextClearCheck = now + 0.3f;
        // Cleared: a searcher got there, or sees it from close by.
        var goal = Goal;
        bool cleared = false;
        foreach (var m in _sq.Members)
        {
            if (!m.Usable || m.State != Tac.Search) continue;
            float d = Util.FlatDist(m.Feet, goal);
            if (d < 2f) { cleared = true; break; }
            if (d < 7f && Mathf.Abs(m.Feet.y - goal.y) < 2.5f && Rays.Spend(1) && !Rays.Blocked(m.Eye(), goal + Vector3.up * 1.2f, out _))
            {
                cleared = true;
                break;
            }
        }
        if (!cleared) return;
        Stats.PlacesCleared++;
        _stuckSkips = 0;
        Plugin.Decision($"[squad {_sq.Faction}/{_sq.Id}] cleared {Why[Index]} ({Index + 1} of {Places.Count})");
        Index++;
        if (Index >= Places.Count) End(now, $"searched all {Places.Count} places, no sign of you");
    }

    private int _stuckSkips;

    /// <summary>The leader can't get any closer to the current place (stuck): skip it; twice in a row ends the search.</summary>
    public void Unreachable(float now, TacSoldier leader)
    {
        if (!Active) return;
        Plugin.Decision($"[{leader.Label}] can't get to {Why[Index]}: skipping it");
        _stuckSkips++;
        Index++;
        if (_stuckSkips >= 2) End(now, "the leader can't get anywhere (stuck)");
        else if (Index >= Places.Count) End(now, $"no more places it can reach ({Places.Count} in all)");
    }

    public void End(float now, string why)
    {
        if (!Active) return;
        Active = false;
        Done = true;
        Leader = null;
        Plugin.Decision($"[squad {_sq.Faction}/{_sq.Id}] search over: {why}" +
                        (_sq.InContact ? "" : "; the game's own search takes over"));
    }
}

internal sealed partial class TacSoldier
{
    /// <summary>Walking pace for this frame (m/s; 0 = the game's / the mod's usual speeds). Set while searching.</summary>
    public float SpeedOverride;

    private int _searchSlot, _searchSide;
    private float _sliceUntil, _nextSliceCheck, _leadStuckSince = -1f;
    private Vector3 _sliceLook, _lastSliced = new(9999f, 0f, 9999f);
    private static Il2CppStructArray<Vector3> _pathBuf;

    /// <summary>Joins its squad's search: slot 0 leads, the others follow in that order on alternating sides.</summary>
    public void JoinSearch(int slot, int side)
    {
        _searchSlot = slot;
        _searchSide = side;
        if (_query != null)
        {
            _query.Cancelled = true;
            _query = null;
        }
        _lkpOrdered = false;
        _flankOrdered = false;
        _sliceUntil = 0f;
        FreeCover();
        Go(Tac.Search, Time.time);
    }

    private void SearchState(float now, Vector3 me)
    {
        var srch = Squad.Search;
        if (Squad.InContact || !srch.Active)
        {
            Go(Blade ? Tac.Blade : Squad.InContact ? Tac.Engage : Tac.Hold, now);
            return;
        }
        // A pause to reload (topping up a low magazine) before going on.
        if (Util.Alive(Gun) && !Blade)
        {
            if (!Gun.reloading && Gun.CurrentAmmoCount < Gun.AmmoCount && AmmoFrac < 0.35f) Ec.reloadin = true;
            if (Gun.reloading)
            {
                Stay(me, false);
                _leadStuckSince = -1f; // a pause, not stuck
                return;
            }
        }
        if (srch.Leader == this) Lead(now, me, srch);
        else Follow(now, me, srch);
    }

    private void Lead(float now, Vector3 me, SquadSearch srch)
    {
        var goal = srch.Goal;
        SpeedOverride = Aggressive ? 3.4f : 2.2f;
        if (now < _sliceUntil)
        {
            Stay(me, false);
            _look = _sliceLook;
            _leadStuckSince = -1f; // a pause, not stuck
            return;
        }
        MoveTo(goal, 2);
        _look = Ahead();
        if (Util.FlatDist(me, goal) < 6f) _look = goal + Vector3.up * 1.2f;
        // Not getting anywhere (stuck on the navmesh): skip this place rather than stand there for the whole search.
        if (Util.Alive(Agent) && Agent.velocity.sqrMagnitude < 0.04f)
        {
            if (_leadStuckSince < 0f) _leadStuckSince = now;
            else if (now - _leadStuckSince > 3f)
            {
                _leadStuckSince = -1f;
                srch.Unreachable(now, this);
                return;
            }
        }
        else _leadStuckSince = -1f;
        // Corners: stop short of a turn and look round it before going on.
        if (now < _nextSliceCheck || !Util.Alive(Agent) || !Agent.hasPath) return;
        _nextSliceCheck = now + 0.2f;
        _pathBuf ??= new Il2CppStructArray<Vector3>(16);
        int n = Agent.path.GetCornersNonAlloc(_pathBuf);
        if (n < 3) return;
        var c1 = _pathBuf[1];
        var c2 = _pathBuf[2];
        var inDir = Util.FlatDir(me, c1);
        var outDir = Util.FlatDir(c1, c2);
        if (Vector3.Angle(inDir, outDir) < 35f || Util.FlatDist(me, c1) > 2.8f || Util.FlatDist(c1, _lastSliced) < 1f) return;
        _lastSliced = c1;
        _sliceUntil = now + Util.Rand(0.6f, 1.1f);
        _sliceLook = c1 + outDir * 4f + Vector3.up * 1.3f;
        Stats.CornersSliced++;
        Stay(me, false);
        _look = _sliceLook;
    }

    private void Follow(float now, Vector3 me, SquadSearch srch)
    {
        var lead = srch.Leader;
        if (lead == null || !lead.Usable)
        {
            Stay(me, false);
            return;
        }
        var lf = Util.Flat(lead.Agent.velocity);
        var fwd = lf.sqrMagnitude > 0.2f ? lf.normalized : Util.FlatDir(lead.Feet, srch.Goal);
        var side = Vector3.Cross(Vector3.up, fwd);
        int k = Mathf.Max(1, _searchSlot);
        var want = lead.Feet - fwd * (3.5f * k) + side * (_searchSide * 1.5f);
        if (NavMesh.SamplePosition(want, out NavMeshHit hit, 2f, Agent.areaMask)) want = hit.position;
        else want = lead.Feet;
        float d = Util.FlatDist(me, want);
        if (d > 1.2f)
        {
            MoveTo(want, d > 20f ? 3 : 2);
            SpeedOverride = d > 20f ? 0f : lead.SpeedOverride + 0.4f;
        }
        else Stay(me, false);
        // Each one watches a different way: the first one flank, the second the other, a third behind.
        var watch = k >= 3 ? -fwd : Quaternion.AngleAxis(_searchSide * 70f, Vector3.up) * fwd;
        _look = Eye() + watch * 8f - Vector3.up * 0.2f;
    }
}
