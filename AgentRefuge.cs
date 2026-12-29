using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace EnhancedCombatAI;

/// <summary>
/// For the CIA agent out in the open: the nearest place on foot where whoever he's fighting couldn't see him any more, also if
/// that's further away than one side step or roll takes him. When he has to get out of the way he goes there. It tries spots all
/// round him, the nearest first, a few of them a frame, and over and over again while you both move.
/// </summary>
internal sealed class Refuge
{
    /// <summary>How far away it may be at most (metres, as the crow flies).</summary>
    public const float Farthest = 12f;
    private const float Nearest = 0.7f, Apart = 1.1f;
    /// <summary>How many spots it tries in a frame, and how many of them get a closer look. The same if he needs an answer right now.</summary>
    private const int AFrame = 24, Closer = 2, AtOnce = 130, CloserAtOnce = 4;
    /// <summary>After this many of those it takes the best one.</summary>
    private const int Enough = 14;
    /// <summary>So much further he goes (metres) for a place he can fight from, not only hide, and for every metre it takes him closer to them.</summary>
    private const float Worse = 3f, Closing = 0.5f;
    /// <summary>The spots, seen from where he is, and how far away each of them is.</summary>
    private static readonly Vector3[] Spots;
    private static readonly float[] Far;

    private readonly AgentBody _b;
    /// <summary>The places it has had a closer look at: once is enough for all the spots around them.</summary>
    private readonly List<Vector3> _seen = new();
    private Eyes _eyes;
    private Vector3 _me;
    private int _next;
    private bool _running, _nothing;
    private float _best, _doneAt = -99f, _askedAt = -99f, _openAt = -99f;
    private Quaternion _turn; // not the same spots every time
    // The best place so far, and the one from the time before.
    private Vector3 _at, _was;
    private bool _found, _had;

    static Refuge()
    {
        var spots = new List<Vector3>();
        var far = new List<float>();
        for (float r = Nearest; r <= Farthest; r += 1f)
        {
            int n = Mathf.CeilToInt(2f * Mathf.PI * r / Apart);
            for (int i = 0; i < n; i++)
            {
                float a = 2f * Mathf.PI * i / n;
                spots.Add(new Vector3(Mathf.Sin(a) * r, 0f, Mathf.Cos(a) * r));
                far.Add(r);
            }
        }
        Spots = spots.ToArray();
        Far = far.ToArray();
    }

    public Refuge(AgentBody b) => _b = b;

    /// <summary>The nearest one it knows of so far.</summary>
    public Vector3? Known => _found ? _at : _had ? _was : null;

    /// <summary>Find's answer in this frame was: not yet. Ask again in the next one.</summary>
    public bool Looking => _openAt == Time.time;
    /// <summary>That was only just now.</summary>
    public bool WasLooking => Time.time - _openAt < 0.1f;

    /// <summary>Every frame he's in the open: it goes on looking, and starts over as soon as somebody has moved.</summary>
    public void Tick(TacSoldier s, Vector3 me, in Eyes eyes)
    {
        if (!_running)
        {
            if (Time.time - _doneAt < 0.5f && !Moved(me, eyes, 0.75f)) return;
            Start(me, eyes);
        }
        Look(s, AFrame, Closer, true);
    }

    /// <summary>
    /// Right now: the nearest place, less than <paramref name="within"/> metres away on foot, and how far that is (OnFoot has the way).
    /// <paramref name="cover"/> = the cover he has there (null = he can only hide). False = there's none, or it can't tell yet (Looking).
    /// </summary>
    public bool Find(TacSoldier s, Vector3 me, in Eyes eyes, float within, out Vector3 at, out CoverPoint cover, out float way)
    {
        float now = Time.time;
        cover = null;
        if (now - _askedAt > 0.4f) _askedAt = now;
        for (int look = 0; ; look++)
        {
            if (Best(s, me, eyes, out at, out way))
            {
                if (s != null) cover = CoverSearch.At(s, at);
                return way < within;
            }
            if (look > 0) break;
            if (!_running)
            {
                if (_nothing && now - _doneAt < 0.6f && !Moved(me, eyes, 1f)) return false; // it has just looked everywhere
                Start(me, eyes);
            }
            Look(s, AtOnce, CloserAtOnce, false);
        }
        if (_running && now - _askedAt < 0.2f) _openAt = now;
        return false;
    }

    /// <summary>The nearer one of the two places it knows of, as long as they can't see him there now.</summary>
    private bool Best(TacSoldier s, Vector3 me, in Eyes eyes, out Vector3 at, out float way)
    {
        at = me;
        way = -1f;
        float before = _had && Hidden(s, _was, eyes) ? Way(me, _was, eyes.Now) : -1f;
        _had = before >= 0f && before < Farthest + 6f;
        if (_found)
        {
            at = _at;
            way = Hidden(s, _at, eyes) ? Way(me, _at, eyes.Now) : -1f;
            if (way < 0f) _found = _running = false; // it has left out whatever is further away than this one
        }
        if (!_had || (way >= 0f && way <= before)) return way >= 0f;
        at = _was;
        way = Way(me, at, eyes.Now);
        return way >= 0f;
    }

    private int Mask => _b.Ec.agent.areaMask;

    /// <summary>How far he has to walk to get there. Less than 0 = he can't, or only right past them.</summary>
    private float Way(Vector3 me, Vector3 to, Vector3 eye)
    {
        float way = OnFoot.Length(me, to, Mask);
        return way >= 0f && OnFoot.Passes(eye) >= Mathf.Min(2.5f, Util.FlatDist(me, eye) - 0.5f) ? way : -1f;
    }

    private bool Moved(Vector3 me, in Eyes eyes, float far) => Util.FlatDist(me, _me) > far || Util.FlatDist(eyes.Now, _eyes.Now) > 2f * far;

    private void Start(Vector3 me, in Eyes eyes)
    {
        if (_found) (_was, _had) = (_at, true);
        else if (_nothing) _had = false;
        _me = me;
        _eyes = eyes;
        _next = 0;
        _turn = Quaternion.AngleAxis(Util.Rand(0f, 360f), Vector3.up);
        _best = Farthest + 6f;
        _found = _nothing = false;
        _running = true;
        _seen.Clear();
    }

    private void Look(TacSoldier s, int most, int closer, bool sparing)
    {
        closer += _seen.Count;
        for (int i = 0; i < most && _seen.Count < closer; i++)
        {
            // No spot further out can be nearer on foot than the one it has.
            if (_next >= Spots.Length || Far[_next] >= _best || _seen.Count >= Enough)
            {
                _running = false;
                _nothing = !_found;
                _doneAt = Time.time;
                return;
            }
            if (sparing && !Rays.Spend(1)) return;
            Try(s, _me + _turn * Spots[_next++]);
        }
    }

    private void Try(TacSoldier s, Vector3 p)
    {
        var body = Vector3.up * (s is { StaysUp: false } ? 0.7f : 1.2f);
        if (!Rays.Blocked(p + body, _eyes.Now, out float off) || off > 4f) return;
        // Too far behind whatever it is to fight from there: better right behind it.
        if (off <= 2f || !Take(s, p + Util.FlatDir(p, _eyes.Now) * (off - 1.1f))) Take(s, p);
    }

    /// <summary>Remembers this place if it's the best so far. False = he can't hide there.</summary>
    private bool Take(TacSoldier s, Vector3 p)
    {
        if (Util.FlatDist(p, _eyes.Now) < 3f) return false;
        if (Util.FlatDist(_me, p) >= _best) return true;
        foreach (var been in _seen)
            if (Util.FlatDist(been, p) < 0.8f) return true;
        if (!NavMesh.SamplePosition(p, out NavMeshHit at, 0.7f, Mask)) return false;
        var floor = at.position;
        if (!Hidden(s, floor, _eyes) || Taken(s, floor)) return false;
        _seen.Add(p);
        float way = Way(_me, floor, _eyes.Now);
        if (way < 0f) return true;
        way += Closing * Mathf.Max(0f, Util.FlatDist(_me, _eyes.Now) - Util.FlatDist(floor, _eyes.Now));
        if (way >= _best) return true;
        if (s != null && CoverSearch.At(s, floor) == null) way += Worse;
        if (way >= _best) return true;
        _best = way;
        _at = floor;
        _found = true;
        return true;
    }

    /// <summary>He's out of their sight there (behind something low he'd crouch, if they aren't close).</summary>
    private bool Hidden(TacSoldier s, Vector3 floor, in Eyes eyes) => _b.Hides(eyes.Now, floor) || (s is { StaysUp: false } && CoverSearch.At(s, floor) != null);

    /// <summary>Somebody else is there or on their way there, or a grenade.</summary>
    private bool Taken(TacSoldier s, Vector3 floor)
    {
        foreach (var o in Director.List)
            if (o != s && o.Ec.Pointer != _b.Ec.Pointer && o.Cover != null && Util.FlatDist(o.Cover.Pos, floor) < 1.2f) return true;
        foreach (var n in Allies.List)
            if (n.Key != _b.Ec.Pointer && Vector3.Distance(n.Feet, floor) < 1f && !n.Dead) return true;
        return Grenades.Near(Allies.Of(_b.Ec), floor);
    }
}
