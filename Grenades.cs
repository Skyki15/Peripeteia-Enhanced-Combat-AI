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

    /// <summary>Set while an explosion deals its damage (Explosion.OnTriggerEnter), for the friendly fire log.</summary>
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
        public bool Down;
    }

    private static readonly List<Live> LiveOnes = new();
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
            // Coming down or rolling: from now on it's where it is that counts, not where it was meant to land.
            if (!g.Down && (now - g.ThrownAt > g.Flight || (now - g.ThrownAt > g.Flight * 0.6f && Util.Alive(g.Rb) && g.Rb.velocity.magnitude < 6f)))
                g.Down = true;
        }
    }

    /// <summary>
    /// Is <paramref name="who"/> (of this side) standing where one of its own side's grenades will go off, with nothing
    /// in between to stop the blast? <paramref name="center"/> is the grenade (or where it's meant to land).
    /// </summary>
    public static bool Danger(Npc who, Vector3 feet, out Vector3 center, out int id)
    {
        center = default;
        id = -1;
        if (who == null) return false;
        float r = SafeDistance;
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
    public static bool Near(Npc who, Vector3 spot)
    {
        if (who == null) return false;
        float r = SafeDistance;
        foreach (var g in LiveOnes)
            if (Allies.SameSide(g.Side, who) && Vector3.Distance(g.Down ? g.Pos : g.Planned, spot) < r) return true;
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
    public static Arc Plan(Vector3 from, Vector3 to, ref int step, out Vector3 velocity, out float flight)
    {
        velocity = Vector3.zero;
        flight = 0f;
        var d = to - from;
        float flat = Util.Flat(d).magnitude;
        if (flat < MinRange || flat > MaxRange) return Arc.None;
        var g = Physics.gravity;
        // Start with a fairly high lob (over cover), then higher ones; then flatter ones, which get under a ceiling or
        // through a doorway (close quarters).
        float t0 = Mathf.Clamp(flat / 12f + 0.6f, 0.9f, 2f);
        for (; step < FlightSteps.Length; step++)
        {
            float t = t0 + FlightSteps[step];
            if (t < 0.4f) continue;
            var v = d / t - 0.5f * t * g;
            if (v.magnitude > MaxSpeed) continue;
            if (!Rays.Spend(10)) return Arc.Later;
            if (!ArcClear(from, v, g, t, to)) continue;
            velocity = v;
            flight = t;
            return Arc.Clear;
        }
        return Arc.None;
    }

    private static bool ArcClear(Vector3 from, Vector3 v, Vector3 g, float t, Vector3 to)
    {
        const int Steps = 9;
        var prev = from;
        for (int k = 1; k <= Steps; k++)
        {
            float tau = t * k / Steps;
            var p = from + v * tau + 0.5f * tau * tau * g;
            if (Rays.Blocked(prev, p, out float hd))
            {
                var hit = prev + (p - prev).normalized * hd;
                return Vector3.Distance(hit, to) < 2.5f; // landing (or bouncing) next to the target is fine
            }
            prev = p;
        }
        return true;
    }

    public static bool Throw(TacSoldier s, Vector3 from, Vector3 velocity, float flight, Vector3 target)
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
        float fuse = flight + Plugin.FuseAfterLanding.Value * Util.Rand(0.8f, 1.2f);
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
            ThrownAt = now, Flight = flight, BlowsAt = now + fuse,
        });
        return true;
    }
}
