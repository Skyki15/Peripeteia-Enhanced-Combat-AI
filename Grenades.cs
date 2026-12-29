using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime;
using UnityEngine;
using Object = UnityEngine.Object;

namespace EnhancedCombatAI;

/// <summary>What Grenades.Plan found: no clear lob, a clear one, or it isn't through yet (the frame's rays ran out).</summary>
internal enum Arc { None, Clear, Later }

/// <summary>
/// Enemy grenades. The game's grenades (grenadeexplosion) arm when "primed" and go off when their fuse runs out;
/// their Explosion damages every hitbox in range that it has a line to, credited to its "dealer". An enemy grenade is a
/// copy of a frag grenade prefab loaded in the level, primed, with its fuse set through baseTimer (its onStart copies
/// that into timeLeft), thrown from the enemy's hand on a lob that's checked with rays to clear the cover in between.
/// </summary>
internal static class Grenades
{
    private static GameObject _template;
    private static float _nextScan;
    private static bool _logged;

    public const float MinRange = 5f, MaxRange = 30f, MaxSpeed = 21f;

    public static bool Available => Template() != null;

    /// <summary>The grenade's blast (Explosion.ExplosionRange of the one they throw; 6 m until it's known).</summary>
    public static float BlastRange = 6f;
    /// <summary>How far their own side keeps from where one of their grenades goes off.</summary>
    public static float SafeDistance => Mathf.Max(6f, BlastRange + 0.5f);

    /// <summary>Set while an explosion deals its damage (Explosion.OnTriggerEnter).</summary>
    public static bool Blasting;

    // ------------------------------------------------------------------ grenades in the air or on the ground

    private sealed class Live
    {
        public int Id;
        public GameObject Obj;
        public Rigidbody Rb;
        public Npc Side;
        public string Thrower;
        public Vector3 Planned, Pos;
        public float ThrownAt, Flight, BlowsAt;
        public bool Down, Impact;
        public grenadeexplosion Nade;
        public Vector3 From, V, Mid;
        public float VAt;
        public Vector3 Body => Obj.transform.TransformPoint(Mid);
    }

    private static readonly List<Live> LiveOnes = new();
    private const float Thick = 0.13f;     // metres: half of what the grenade measures across
    private const float ClearOfHim = 1.2f; // metres from his hand
    private static int _impacts;
    private static int _serial;

    public static bool AnyLive => LiveOnes.Count > 0;

    /// <summary>Every frame: where each live grenade is, and which have gone off.</summary>
    public static void Tick(float now)
    {
        for (int i = LiveOnes.Count - 1; i >= 0; i--)
        {
            var g = LiveOnes[i];
            if (now > g.BlowsAt + 0.3f || !Util.Alive(g.Obj))
            {
                LiveOnes.RemoveAt(i);
                continue;
            }
            g.Pos = g.Obj.transform.position;
            if (g.Impact) g.Pos = g.Body;
            if (g.Impact && !Flies(g, now))
            {
                LiveOnes.RemoveAt(i);
                continue;
            }
            // Coming down or rolling: from now on it's where it is that counts, not where it was meant to land.
            if (!g.Down && (now - g.ThrownAt > g.Flight || (now - g.ThrownAt > g.Flight * 0.6f && Util.Alive(g.Rb) && g.Rb.velocity.magnitude < 6f)))
                g.Down = true;
        }
    }

    /// <summary>
    /// A grenade that goes off where it hits. The game does that itself (onImpact), but only above 10 m/s; so when something has
    /// changed its way (more than gravity does), its time is up, too. False: it has gone off.
    /// </summary>
    private static bool Flies(Live g, float now)
    {
        if (!g.Obj.activeInHierarchy)
        {
            if (_impacts++ < 30)
                Plugin.L.LogInfo($"{g.Thrower}'s grenade went off {Vector3.Distance(g.Pos, g.Planned):0.0} m from where it was meant to, {Util.Flat(g.Pos - g.From).magnitude:0.0} m " +
                                 $"from his hand after {now - g.ThrownAt:0.00} s (planned: {Util.Flat(g.Planned - g.From).magnitude:0.0} m, {g.Flight:0.00} s).");
            return false;
        }
        if (!Util.Alive(g.Rb) || !Util.Alive(g.Nade)) return true;
        // (It touches nothing until it's clear of him: his arm, his sword.)
        float far = Vector3.Distance(g.Pos, g.From);
        if (far > ClearOfHim && !g.Rb.detectCollisions) g.Rb.detectCollisions = true;
        var v = g.Rb.velocity;
        float turned = (v - g.V - Physics.gravity * (now - g.VAt)).magnitude;
        (g.V, g.VAt) = (v, now);
        if (turned > 4f && far > ClearOfHim) g.Nade.timeLeft = 0f;
        return true;
    }

    /// <summary>
    /// Is <paramref name="who"/> (of this side) standing where one of its own side's grenades will go off, with nothing
    /// in between to stop the blast? <paramref name="center"/> is the grenade (or where it's meant to land).
    /// </summary>
    /// <param name="r">metres that he keeps away from it (0: SafeDistance)</param>
    public static bool Danger(Npc who, Vector3 feet, out Vector3 center, out int id, float r = 0f)
    {
        center = default;
        id = -1;
        if (who == null) return false;
        if (r <= 0f) r = SafeDistance;
        foreach (var g in LiveOnes)
        {
            if (!Allies.SameSide(g.Side, who)) continue;
            var c = g.Down ? g.Pos : g.Planned;
            if (Vector3.Distance(c, feet) > r) continue;
            Rays.Spend(1);
            if (Rays.Blocked(c + Vector3.up * 0.3f, feet + Vector3.up * 1.1f, out _)) continue;
            center = c;
            id = g.Id;
            return true;
        }
        return false;
    }

    /// <summary>Is <paramref name="spot"/> within reach of a live grenade of <paramref name="who"/>'s own side?</summary>
    public static bool Near(Npc who, Vector3 spot, float r = 0f)
    {
        if (who == null) return false;
        if (r <= 0f) r = SafeDistance;
        foreach (var g in LiveOnes)
            if (Allies.SameSide(g.Side, who) && Vector3.Distance(g.Down ? g.Pos : g.Planned, spot) < r) return true;
        return false;
    }

    // ------------------------------------------------------------------ anybody's grenades (for the CIA agent)

    private static readonly List<grenadeexplosion> Known = new();
    private static int _tidyAt = 300;

    /// <summary>grenadeexplosion.onStart postfix: every grenade there is, most of them lying around or in a pocket.</summary>
    public static void Started(grenadeexplosion g)
    {
        if (Known.Count >= _tidyAt)
        {
            Known.RemoveAll(k => !Util.Alive(k));
            _tidyAt = Mathf.Max(300, Known.Count * 2);
        }
        Known.Add(g);
    }

    /// <summary>
    /// Is an armed grenade, the player's too, about to go off within reach of <paramref name="feet"/>, with nothing in between to
    /// stop the blast? Not one that's still in a hand, nor one that goes off where it hits.
    /// </summary>
    public static bool Armed(Vector3 feet, out Vector3 at)
    {
        at = default;
        for (int i = Known.Count - 1; i >= 0; i--)
        {
            var g = Known[i];
            if (!Util.Alive(g))
            {
                Known.RemoveAt(i);
                continue;
            }
            if (!g.primed || g.isbarrel || g.onImpact) continue;
            var ex = g.explosion;
            if (!Util.Alive(ex) || ex.exploded || !g.gameObject.activeInHierarchy) continue;
            var p = g.transform.position;
            if (Vector3.Distance(p, feet) > Mathf.Max(5f, ex.ExplosionRange) + 0.5f) continue;
            var rb = g.GetComponent<Rigidbody>();
            if (!Util.Alive(rb) || rb.isKinematic) continue;
            Rays.Spend(1);
            if (Rays.Blocked(p + Vector3.up * 0.3f, feet + Vector3.up * 1.1f, out _)) continue;
            at = p;
            return true;
        }
        return false;
    }

    private static readonly float[] FlightSteps = { 0f, 0.3f, 0.6f, -0.3f, -0.5f, -0.7f };

    private static GameObject Template()
    {
        if (Util.Alive(_template)) return _template;
        if (Time.time < _nextScan) return null;
        _nextScan = Time.time + 15f;
        GameObject prefab = null, instance = null;
        var names = new List<string>();
        try
        {
            foreach (var obj in Resources.FindObjectsOfTypeAll(Il2CppType.Of<grenadeexplosion>()))
            {
                var g = obj?.TryCast<grenadeexplosion>();
                if (!Util.Alive(g)) continue;
                var go = g.gameObject;
                string n = Util.Alive(g.iteminfo) && !string.IsNullOrEmpty(g.iteminfo.ItemName) ? g.iteminfo.ItemName : go.name;
                bool frag = !g.isbarrel && !g.Launchable && !Util.Alive(g.gas) && Util.Alive(g.explosion);
                bool asset = !go.scene.IsValid() && g.transform.parent == null;
                names.Add($"{n}{(asset ? "" : " (in the level)")}{(frag ? "" : g.isbarrel ? " [barrel]" : g.Launchable ? " [launcher]" : Util.Alive(g.gas) ? " [gas]" : " [no explosion]")}");
                if (!frag) continue;
                if (asset) { prefab ??= go; }
                else if (!g.primed && !g.hasNonDestructiveExploded) instance ??= go;
            }
        }
        catch (Exception e)
        {
            Util.Warn("grenade-scan", e);
        }
        _template = prefab ?? instance;
        if (_template != null)
        {
            try
            {
                var ex = _template.GetComponent<grenadeexplosion>()?.explosion;
                if (Util.Alive(ex) && ex.ExplosionRange > 0.5f) BlastRange = ex.ExplosionRange;
            }
            catch (Exception e)
            {
                Util.Warn("grenade-range", e);
            }
        }
        if (!_logged || _template != null)
        {
            _logged = true;
            Plugin.L.LogInfo($"Grenades loaded in this level: [{string.Join(", ", names)}]; enemies throw " +
                             (_template != null
                                 ? $"'{_template.name}' (blast range {BlastRange:0.0} m; their own side keeps {SafeDistance:0.0} m from it)"
                                 : "nothing (no frag grenade loaded yet, looking again later)"));
        }
        return _template;
    }

    /// <summary>
    /// A lob from <paramref name="from"/> landing at <paramref name="to"/> whose path the level doesn't block. It tries up to
    /// six, 10 rays each. When the frame has none left it returns Later, and the next call goes on at
    /// <paramref name="step"/> (0 to start).
    /// </summary>
    /// <param name="hard">Low or High: thrown hard and as low as it gets there, for one that goes off where it hits</param>
    public static Arc Plan(Vector3 from, Vector3 to, ref int step, out Vector3 velocity, out float flight, float[] hard = null)
    {
        velocity = Vector3.zero;
        flight = 0f;
        var d = to - from;
        float flat = Util.Flat(d).magnitude;
        if (flat < MinRange || flat > MaxRange) return Arc.None;
        var g = Physics.gravity;
        // Start with a fairly high lob (over cover), then higher ones; then flatter ones, which get under a ceiling or
        // through a doorway (close quarters).
        float t0 = hard != null ? HardFlight(flat) : Mathf.Clamp(flat / 12f + 0.6f, 0.9f, 2f);
        var steps = hard ?? FlightSteps;
        for (; step < steps.Length; step++)
        {
            float t = t0 + steps[step];
            if (t < 0.4f) continue;
            var v = d / t - 0.5f * t * g;
            if (v.magnitude > MaxSpeed) continue;
            if (!Rays.Spend(10)) return Arc.Later;
            if (!ArcClear(from, v, g, t, to, hard != null)) continue;
            velocity = v;
            flight = t;
            return Arc.Clear;
        }
        return Arc.None;
    }

    /// <summary>
    /// As Rays.Blocked, for something as thick as a grenade, with glass and the like in the way too: thrown low, it would catch on
    /// the edge of a crate or a railing that a line only just clears.
    /// </summary>
    private static bool Catches(Vector3 a, Vector3 b, out float hitDist)
    {
        var d = b - a;
        float len = hitDist = d.magnitude;
        if (len < 1e-3f || !Physics.SphereCast(a, Thick, d / len, out RaycastHit hit, len, Rays.BodyMask, QueryTriggerInteraction.Ignore)) return false;
        hitDist = hit.distance;
        return true;
    }

    /// <summary>Seconds more than the lowest throw takes: first Low, and High over something tall.</summary>
    public static readonly float[] Low = { 0f, 0.15f, 0.3f, 0.5f }, High = { 0.75f, 1.05f };

    /// <summary>How long a hard, low throw takes over that many metres.</summary>
    public static float HardFlight(float flat) => Mathf.Clamp(flat / 18f + 0.1f, 0.45f, 1.7f);

    private static bool ArcClear(Vector3 from, Vector3 v, Vector3 g, float t, Vector3 to, bool impact)
    {
        const int Steps = 9;
        var prev = from;
        for (int k = 1; k <= Steps; k++)
        {
            float tau = t * k / Steps;
            var p = from + v * tau + 0.5f * tau * tau * g;
            if (impact ? Catches(prev, p, out float hd) : Rays.Blocked(prev, p, out hd))
            {
                var hit = prev + (p - prev).normalized * hd;
                // (Where it hits it goes off: that near, and nothing between there and whoever it's meant for.)
                if (impact) return Vector3.Distance(hit, to) < 1.5f && !Rays.Blocked(hit - (p - prev).normalized * 0.15f, to + Vector3.up * 0.5f, out _);
                return Vector3.Distance(hit, to) < 2.5f; // landing (or bouncing) next to the target is fine
            }
            prev = p;
        }
        return true;
    }

    /// <param name="impact">it goes off where it hits something (a second after it should have, at the latest)</param>
    public static bool Throw(TacSoldier s, Vector3 from, Vector3 velocity, float flight, Vector3 target, bool impact = false)
    {
        var template = Template();
        if (template == null) return false;
        var obj = Object.Instantiate(template.Cast<Object>(), from, UnityEngine.Random.rotation)?.TryCast<GameObject>();
        if (!Util.Alive(obj)) return false;
        var nade = obj.GetComponent<grenadeexplosion>();
        if (!Util.Alive(nade))
        {
            Object.Destroy(obj);
            return false;
        }
        float fuse = flight + (impact ? 1f : Plugin.FuseAfterLanding.Value * Util.Rand(0.8f, 1.2f));
        var mid = Vector3.zero;
        if (impact)
        {
            nade.onImpact = true;
            // Its body is a third of a metre beside the point it's placed by: that's what leaves his hand.
            var box = obj.GetComponentInChildren<BoxCollider>();
            if (Util.Alive(box))
            {
                mid = obj.transform.InverseTransformPoint(box.transform.TransformPoint(box.center));
                obj.transform.position += from - obj.transform.TransformPoint(mid);
            }
        }
        nade.baseTimer = fuse;
        nade.timeLeft = fuse;
        nade.primed = true;
        if (Util.Alive(nade.explosion)) nade.explosion.dealer = s.Tr;
        if (!obj.activeSelf) obj.SetActive(true);

        var rb = obj.GetComponent<Rigidbody>();
        if (Util.Alive(rb))
        {
            rb.isKinematic = false;
            rb.useGravity = true;
            rb.velocity = velocity;
            rb.angularVelocity = UnityEngine.Random.insideUnitSphere * 8f;
            if (impact)
            {
                rb.drag = 0f; // (the way was worked out without it: it would fall up to 1.6 m short)
                rb.detectCollisions = false;
                nade.distanceTravelled = 0.5f - ClearOfHim; // (the game switches them on again from 0.5 m on)
            }
        }
        // Don't let it bounce off the thrower's own body.
        try
        {
            var mine = obj.GetComponentsInChildren<Collider>();
            var hb = s.Ec.hitBoxes;
            var theirs = Util.Alive(hb) ? hb.colliders : null;
            if (mine != null && theirs != null)
                for (int i = 0; i < mine.Length; i++)
                    for (int j = 0; j < theirs.Length; j++)
                        if (Util.Alive(mine[i]) && Util.Alive(theirs[j])) Physics.IgnoreCollision(mine[i], theirs[j], true);
        }
        catch { }
        // Clean up once the explosion's effects are long over (the explosion detaches itself from the grenade).
        if (Util.Alive(nade.explosion) && nade.explosion.gameObject.Pointer != obj.Pointer) Object.Destroy(nade.explosion.gameObject, fuse + 10f);
        Object.Destroy(obj, fuse + 10f);
        float now = Time.time;
        LiveOnes.Add(new Live
        {
            Id = ++_serial, Obj = obj, Rb = rb, Side = s.Self, Thrower = s.Label, Planned = target, Pos = from,
            ThrownAt = now, Flight = flight, BlowsAt = now + fuse, Impact = impact, Nade = nade, From = from, V = velocity, VAt = now, Mid = mid,
        });
        return true;
    }
}
