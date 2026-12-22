using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

namespace EnhancedCombatAI;

/// <summary>An arena enemy on its rounds (Patrol). Places are given by their index, -1 = none.</summary>
internal sealed class Walker
{
    public EnemyController Ec;
    public Npc N;
    /// <summary>Where it's going: an empty object that is moved from place to place. Its route is this one, twice.</summary>
    public Transform Goal;
    public Il2CppReferenceArray<Transform> Route, Own;
    /// <summary>The place it's at, on its way to, came from, and one it couldn't get to.</summary>
    public int At = -1, To = -1, Prev = -1, Avoid = -1;
    /// <summary>EnemyController.NodeNumber as last seen: the game counts it on when the enemy arrives.</summary>
    public int Node;
    public bool Calm, Looking;
    public float Pace, StartAt, SetOff, MovedAt;
    public Vector3 MovedFrom;
}

/// <summary>
/// [Arena] Patrol: enemies in the arena walk around while they haven't noticed anything.
///
/// The arena's spawner (ArenaModeSpawning) gives them no patrol points. The game then makes the place an enemy comes in at
/// its only one, and one with a single point stands there until it notices something. What got them moving all the same was a
/// slip in the spawner: it names each new enemy's squad the one that came in before it as a target, so they went after each
/// other (stopped by Allies.MayTarget).
///
/// Here the arena gets places to patrol, found on its walkable floor: where the enemies come in, along the ways between those,
/// and all around. Each enemy goes from place to place, always on to one nearby where nobody has been for longest, so they
/// spread over the whole arena; it stops at most of them to look round. Where the player is plays no part in it. The walking,
/// looking and noticing is the game's own patrol and look-around.
/// </summary>
internal static class Patrol
{
    /// <summary>Metres between places; between those along a way; to the ones tried around each; to the next one, straight and on foot.</summary>
    private const float Gap = 13f, Step = 20f, Ring = 18f, Reach = 42f, MaxWay = 70f;
    private const int MaxPlaces = 80;
    private const float StopShare = 0.65f;
    /// <summary>Above this the game takes a patrolling enemy off its round (EnemyController.Update).</summary>
    private const float Uneasy = 0.05f;

    private sealed class Place
    {
        public Vector3 Pos;
        /// <summary>When someone was last there or set off for it.</summary>
        public float Visited = -9999f;
        public readonly List<(int To, float Way)> Near = new();
    }

    private static readonly List<Place> Places = new();
    private static readonly List<Vector3> Spawns = new(), Corners = new();
    private static readonly List<(float Dist, int I)> Order = new();
    private static NavMeshPath _path;
    private static IEnumerator<bool> _build;
    private static int _scene, _looks, _tries, _checks, _frames, _searched;
    private static long _spent;
    private static float _nextLook, _nextSummary;
    private static bool _ready;
    // For the log.
    private static int _set, _told, _reached, _cutShort, _gaveUp;

    // ------------------------------------------------------------------ the places

    /// <summary>Every frame: finds out whether this level is the arena, and its places (a bit of a millisecond per frame).</summary>
    public static void Tick(float now)
    {
        int scene = SceneManager.GetActiveScene().handle; // another one every time a level loads
        if (scene != _scene)
        {
            _scene = scene;
            _ready = false;
            _build = null;
            Places.Clear();
            Spawns.Clear();
            _looks = _tries = _set = _told = _reached = _cutShort = _gaveUp = 0;
            _nextLook = now;
        }
        if (!Plugin.ArenaPatrol.Value) return;
        if (_ready)
        {
            if (now >= _nextSummary) Summary(now);
        }
        else if (_build != null) Work(now);
        else if (_looks < 3 && now >= _nextLook)
        {
            _looks++;
            _nextLook = now + 5f;
            FindArena();
        }
    }

    private static void FindArena()
    {
        var arena = Object.FindObjectOfType<ArenaModeSpawning>();
        if (!Util.Alive(arena)) return;
        var zones = arena.spawnzones;
        Spawns.Clear();
        for (int i = 0; zones != null && i < zones.Length; i++)
            if (Util.Alive(zones[i])) Spawns.Add(zones[i].position);
        if (Spawns.Count == 0) return;
        Places.Clear();
        _checks = _frames = 0;
        _spent = 0;
        _path ??= new NavMeshPath();
        _build = Build();
    }

    private static void Work(float now)
    {
        long start = Stopwatch.GetTimestamp(), limit = Stopwatch.Frequency / 1500;
        bool more = true;
        try
        {
            while (more && Stopwatch.GetTimestamp() - start < limit) more = _build.MoveNext();
        }
        catch
        {
            _build = null; // Tick tries again
            throw;
        }
        _spent += Stopwatch.GetTimestamp() - start;
        _frames++;
        if (more) return;
        _build = null;
        if (Places.Count(p => p.Near.Count > 0) < 3)
        {
            Plugin.L.LogWarning($"[patrol] Only {Places.Count} places to patrol found around {Spawns.Count} spawn places" +
                                (++_tries < 4 ? ": trying again." : ": arena enemies stay where they come in."));
            if (_tries < 4) _looks = 0;
            return;
        }
        _ready = true;
        _nextSummary = now + 60f;
        var floors = Places.GroupBy(p => Mathf.RoundToInt(p.Pos.y / 5f) * 5).OrderBy(g => g.Key).Select(g => $"{g.Count()} at {g.Key} m");
        Plugin.L.LogInfo($"[patrol] This is the arena: {Places.Count} places to patrol around {Spawns.Count} spawn places, " +
                         $"{Places.Sum(p => p.Near.Count) / 2} ways between them, {Places.Count(p => p.Near.Count == 0)} places cut off; " +
                         $"by height: {string.Join(", ", floors)}. Took {_checks} path checks, {_spent * 1000f / Stopwatch.Frequency:0} ms over {_frames} frames.");
    }

    /// <summary>Step by step, so that no frame has to wait for it.</summary>
    private static IEnumerator<bool> Build()
    {
        // Where the enemies come in (the markers hang up to 2.4 m above the floor)...
        foreach (var s in Spawns)
            if (Snap(s, 4f, out var p) && Apart(p, 8f)) Places.Add(new Place { Pos = p });
        int spawns = Places.Count;
        yield return true;
        // ...along the ways from each of those to the others: this brings in the stairs...
        for (int i = 0; i < spawns; i++)
        for (int j = i + 1; j < spawns; j++)
        {
            if (Way(Places[i].Pos, Places[j].Pos, true) >= 0f) // even one that ends short of it shows where they can walk
            {
                float next = Step;
                for (int k = 0; k + 1 < Corners.Count; k++)
                {
                    var d = Corners[k + 1] - Corners[k];
                    float len = d.magnitude;
                    for (; next <= len; next += Step) Add(Corners[k] + d * (next / len));
                    next -= len;
                }
            }
            yield return true;
        }
        // ...and all around every place found so far.
        for (int i = 0; i < Places.Count; i++)
        for (int a = 0; a < 10 && Places.Count < MaxPlaces; a++)
        {
            float turn = (a * 36f + i * 40f) * Mathf.Deg2Rad;
            var from = Places[i].Pos;
            if (Snap(from + new Vector3(Mathf.Cos(turn), 0f, Mathf.Sin(turn)) * Ring, 2f, out var p) && Apart(p, Gap))
            {
                float way = Way(from, p);
                if (way >= 0f && way < Ring * 2.2f) Places.Add(new Place { Pos = p });
            }
            yield return true;
        }
        // Which ones can be reached from which.
        for (int i = 0; i < Places.Count; i++)
        for (int j = i + 1; j < Places.Count; j++)
        {
            if (Vector3.Distance(Places[i].Pos, Places[j].Pos) > Reach) continue;
            float way = Way(Places[i].Pos, Places[j].Pos);
            if (way >= 0f && way <= MaxWay)
            {
                Places[i].Near.Add((j, way));
                Places[j].Near.Add((i, way));
            }
            yield return true;
        }
    }

    private static void Add(Vector3 at)
    {
        if (Places.Count < MaxPlaces && Snap(at, 2f, out var p) && Apart(p, Gap)) Places.Add(new Place { Pos = p });
    }

    private static bool Apart(Vector3 p, float gap)
    {
        foreach (var q in Places)
            if ((q.Pos - p).sqrMagnitude < gap * gap) return false;
        return true;
    }

    private static bool Snap(Vector3 p, float radius, out Vector3 floor)
    {
        bool ok = NavMesh.SamplePosition(p, out NavMeshHit hit, radius, NavMesh.AllAreas);
        floor = hit.position;
        return ok;
    }

    /// <summary>How far it is on foot (-1 = no way there); leaves the way itself in Corners.</summary>
    private static float Way(Vector3 from, Vector3 to, bool partly = false)
    {
        _checks++;
        Corners.Clear();
        if (!NavMesh.CalculatePath(from, to, NavMesh.AllAreas, _path)) return -1f;
        var end = _path.status;
        if (end != NavMeshPathStatus.PathComplete && !(partly && end == NavMeshPathStatus.PathPartial)) return -1f;
        var c = _path.corners;
        float len = 0f;
        for (int i = 0; c != null && i < c.Length; i++)
        {
            Corners.Add(c[i]);
            if (i > 0) len += Vector3.Distance(Corners[i - 1], Corners[i]);
        }
        return len;
    }

    // ------------------------------------------------------------------ the rounds

    /// <summary>
    /// EnemyController.statusChange prefix, for one who looks around. In the game that always ends in a search: when the time is
    /// up, but also at the first glimpse of anything, and one who searches sees better and goes after it at once. One on its
    /// round goes back to walking instead, where it gets suspicious first like any calm guard. True = done, no search.
    /// </summary>
    public static bool LookedRound(EnemyController ec)
    {
        if (!_ready) return false;
        var w = Allies.Of(ec).Walk;
        if (w == null || !w.Looking) return false;
        WalkOn(w, ec.suspicionIncrease > 0f);
        return true;
    }

    /// <summary>EnemyController.heardSound prefix, for a noise it hears: someone who looks around would run there at once.</summary>
    public static void Hears(EnemyController ec)
    {
        if (!_ready || ec.status != EnemyController.AIStatus.lookingaround) return;
        var w = Allies.Of(ec).Walk;
        if (w != null && w.Looking) WalkOn(w, true);
    }

    private static void WalkOn(Walker w, bool noticed)
    {
        w.Looking = false;
        w.Ec.status = EnemyController.AIStatus.patrolling;
        if (!noticed) return;
        // It thought there was something: it stays a moment, facing that way, before it goes on.
        _cutShort++;
        w.StartAt = Time.time + 2f;
    }

    /// <summary>EnemyController.Update postfix; <paramref name="s"/> is its soldier while it fights.</summary>
    public static void After(EnemyController ec, Npc n, TacSoldier s)
    {
        if (!_ready) return;
        var w = n.Walk;
        if (!Plugin.ArenaPatrol.Value)
        {
            if (w != null) Release(w);
            return;
        }
        var st = ec.status;
        bool calm = s == null && ec.suspicionLevel <= Uneasy &&
                    (st is EnemyController.AIStatus.standing or EnemyController.AIStatus.patrolling ||
                     (st == EnemyController.AIStatus.lookingaround && w != null && w.Looking));
        if (!calm)
        {
            if (w != null) w.Calm = w.Looking = false;
            return;
        }
        float now = Time.time;
        if (w == null)
        {
            if (!Takes(ec)) return;
            float size = Mathf.Clamp(n.Tr.lossyScale.y / 1.14f, 0.85f, 1.5f); // most are scaled 1.14, Wardens 1.7
            n.Walk = w = new Walker { Ec = ec, N = n, Pace = Util.Rand(1.3f, 1.6f) * size };
        }
        if (!w.Calm)
        {
            // Just come in, or done with what it was after: its round starts from wherever it is now.
            w.Calm = true;
            w.At = w.To = w.Prev = -1;
            w.StartAt = now + Util.Rand(0.5f, 2f);
        }
        w.Looking &= st == EnemyController.AIStatus.lookingaround;
        if (w.Looking || now < w.StartAt) return;
        if (!Util.Alive(n.Agent) || !n.Agent.isActiveAndEnabled || !n.Agent.isOnNavMesh) return;
        if (w.To < 0)
        {
            Plan(w, now);
            return;
        }
        if (ec.NodeNumber != w.Node)
        {
            // The game's patrol is at the end of the way (which may stop short of the place) and goes on to the next point.
            w.Node = ec.NodeNumber;
            // Right after setting off, the distance can still be the one of the way before.
            if (There(w)) Arrive(w, now);
            else if (now - w.SetOff > 1f) GiveUp(w, "the way there ends too early");
            return;
        }
        if ((n.Pos - w.MovedFrom).sqrMagnitude > 1f)
        {
            w.MovedFrom = n.Pos;
            w.MovedAt = now;
        }
        else if (now - w.MovedAt > 5f)
        {
            if (There(w)) Arrive(w, now);
            else GiveUp(w, "something is in the way");
            return;
        }
        // The game's patrols do 1 m/s, a stroll. Its walk animation keeps up with the speed up to 2 m/s.
        if (st == EnemyController.AIStatus.patrolling && ec.speedMode == 1 && ec.agentSpeed > 0.01f) n.Agent.speed = w.Pace;
    }

    /// <summary>Everyone who isn't on the player's side and has no route of its own.</summary>
    private static bool Takes(EnemyController ec)
    {
        if (ec.friendly || Util.Alive(ec.tankComponent)) return false;
        var own = ec.PatrolNodes;
        if (own == null || own.Length <= 1 || Mine(own)) return true;
        Util.InfoOnce("patrol-own " + ec.gameObject.name, $"[patrol] '{ec.gameObject.name}' keeps the route it came with ({own.Length} points).");
        return false;
    }

    /// <summary>A route from Go: the same point twice.</summary>
    private static bool Mine(Il2CppReferenceArray<Transform> route) =>
        route.Length == 2 && Util.Alive(route[0]) && route[0].Pointer == route[1]?.Pointer;

    private static bool There(Walker w)
    {
        var d = Places[w.To].Pos - w.N.Feet;
        return Mathf.Abs(d.y) < 2.5f && Util.Flat(d).sqrMagnitude < 2.5f * 2.5f;
    }

    private static void Plan(Walker w, float now)
    {
        if (w.At < 0)
        {
            if (_searched == Time.frameCount) return; // one search per frame
            _searched = Time.frameCount;
            int near = Nearest(w, out float way);
            if (near < 0)
            {
                w.StartAt = now + 10f;
                w.Avoid = -1;
                if (_told++ < 20) Plugin.L.LogInfo($"[patrol] '{w.N.Label}' finds no way to any place from {w.N.Feet}: it stays there for now.");
                return;
            }
            if (_set++ < 12)
                Plugin.L.LogInfo($"[patrol] '{w.N.Label}' ({w.Ec.status}) goes on its round at {w.Pace:0.0} m/s, {way:0} m from the nearest place.");
            if (way > 4f)
            {
                Go(w, near, now);
                return;
            }
            w.At = near;
        }
        int next = Next(w, now);
        if (next >= 0)
        {
            Go(w, next, now);
            return;
        }
        w.StartAt = now + 10f;
        w.At = w.Avoid = -1;
    }

    /// <summary>The nearest place on foot, of the eight nearest as the crow flies.</summary>
    private static int Nearest(Walker w, out float way)
    {
        way = float.MaxValue;
        int best = -1;
        if (!Snap(w.N.Feet, 3f, out var from)) return best;
        Order.Clear();
        for (int i = 0; i < Places.Count; i++)
            if (i != w.Avoid && Places[i].Near.Count > 0) Order.Add((Vector3.Distance(from, Places[i].Pos), i));
        Order.Sort((a, b) => a.Dist.CompareTo(b.Dist));
        for (int k = 0; k < Order.Count && k < 8 && Order[k].Dist < way; k++)
        {
            float len = Way(from, Places[Order[k].I].Pos);
            if (len < 0f || len >= way) continue;
            way = len;
            best = Order[k].I;
        }
        return best;
    }

    /// <summary>On to where nobody has been for longest, rather not far and not straight back.</summary>
    private static int Next(Walker w, float now)
    {
        int best = -1;
        float top = float.MinValue;
        foreach (var (to, way) in Places[w.At].Near)
        {
            if (to == w.Avoid) continue;
            float score = Mathf.Min(900f, now - Places[to].Visited) * (to == w.Prev ? 0.3f : 1f) - way * 0.5f + Random.value * 40f;
            if (score <= top) continue;
            top = score;
            best = to;
        }
        return best;
    }

    private static void Go(Walker w, int to, float now)
    {
        var ec = w.Ec;
        var place = Places[to];
        place.Visited = now; // the others go elsewhere
        w.To = to;
        if (!Util.Alive(w.Goal))
        {
            w.Goal = new GameObject("ECAI patrol").transform;
            w.Route = null;
        }
        w.Goal.position = place.Pos;
        var route = ec.PatrolNodes;
        if (w.Route == null || route == null || route.Pointer != w.Route.Pointer)
        {
            // Two points make the game patrol. They're the same one, so that it's here where the next place is chosen: on
            // arrival the game only counts NodeNumber on. A save stores that number and nothing else of a route like this.
            if (route != null && !Mine(route)) w.Own ??= route;
            w.Route = new Il2CppReferenceArray<Transform>(new[] { w.Goal, w.Goal });
            ec.NodeNumber = 0;
            ec.PatrolNodes = w.Route;
        }
        w.Node = ec.NodeNumber;
        ec.goToPosition = place.Pos;
        ec.nextWaypoint = false; // not there yet, whatever the distance on the old way says
        w.MovedFrom = w.N.Pos;
        w.MovedAt = w.SetOff = now;
    }

    private static void Arrive(Walker w, float now)
    {
        var ec = w.Ec;
        _reached++;
        Places[w.To].Visited = now;
        w.Prev = w.At;
        w.At = w.To;
        w.To = w.Avoid = -1;
        // What it looks at should something make it uneasy (it was still the place it came in at), and how high it looks.
        ec.LKP = w.N.Pos + Util.Flat(w.N.Tr.forward).normalized * 5f;
        if (Random.value > StopShare) return;
        // Set directly: the game's statusChange would have it say something.
        ec.startLookingAroundVector = w.N.Tr.eulerAngles;
        ec.lookAroundTimer = Random.value < 0.25f ? 8f : 4f; // once to either side takes 4 s
        ec.status = EnemyController.AIStatus.lookingaround;
        w.Looking = true;
    }

    private static void GiveUp(Walker w, string why)
    {
        _gaveUp++;
        if (_told++ < 20)
            Plugin.L.LogInfo($"[patrol] '{w.N.Label}' gives up on a place {Vector3.Distance(w.N.Feet, Places[w.To].Pos):0} m away ({why}) and goes elsewhere.");
        w.Avoid = w.To;
        w.To = w.At = w.Prev = -1;
    }

    /// <summary>The setting was switched off: back to the place the game gave it.</summary>
    private static void Release(Walker w)
    {
        w.N.Walk = null;
        var ec = w.Ec;
        ec.NodeNumber = 0;
        if (Util.Alive(ec.homeNode)) ec.RestoreHomeNode(); // the game's own, for a loaded save
        else if (w.Own != null) ec.PatrolNodes = w.Own;
        if (ec.status == EnemyController.AIStatus.patrolling || w.Looking) ec.status = EnemyController.AIStatus.standing;
    }

    // ------------------------------------------------------------------ log

    private static void Summary(float now)
    {
        _nextSummary = now + 60f;
        int walking = 0, looking = 0, busy = 0, close = 0;
        float nearest = float.MaxValue;
        foreach (var n in Allies.List)
        {
            var w = n.Walk;
            if (w == null || now - n.Seen > 1f || n.Dead) continue;
            if (!w.Calm) busy++;
            else if (w.Looking) looking++;
            else walking++;
            var pm = n.Ec.controllerMovement;
            if (!Util.Alive(pm)) continue;
            float d = Vector3.Distance(n.Pos, pm.transform.position);
            nearest = Mathf.Min(nearest, d);
            if (d < 30f) close++;
        }
        if (walking + looking + busy == 0) return;
        Plugin.L.LogInfo($"[patrol] {walking} arena enemies walking, {looking} looking round, {busy} suspicious or fighting; {close} within 30 m of you" +
                         (nearest < 9999f ? $" (nearest {nearest:0} m)" : "") +
                         $". Last minute: {_reached} places reached, {_gaveUp} given up, {_cutShort} looks round cut short.");
        _reached = _gaveUp = _cutShort = 0;
    }
}
