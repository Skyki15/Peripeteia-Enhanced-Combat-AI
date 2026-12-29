using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime.InteropTypes;
using UnityEngine;
using Random = UnityEngine.Random;

namespace EnhancedCombatAI;

internal static class Util
{
    private static readonly Dictionary<string, float> LastWarn = new();
    private static readonly HashSet<string> Once = new();

    /// <summary>True if the wrapper is usable and (for Unity objects) not destroyed.</summary>
    public static bool Alive(Il2CppObjectBase o)
    {
        if (o is null) return false;
        try
        {
            if (o.WasCollected) return false;
            if (o is UnityEngine.Object u) return u != null;
            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>True if <paramref name="t"/> is <paramref name="root"/> or one of its descendants.</summary>
    public static bool IsUnder(Transform t, Transform root)
    {
        if (root is null) return false;
        for (int i = 0; i < 64 && t is not null; i++, t = t.parent)
            if (t.Pointer == root.Pointer) return true;
        return false;
    }

    /// <summary>Logs a warning at most once every 10 seconds per key (most of this runs every frame).</summary>
    public static void Warn(string key, Exception e)
    {
        float now = Time.realtimeSinceStartup;
        if (LastWarn.TryGetValue(key, out var last) && now - last < 10f) return;
        LastWarn[key] = now;
        Plugin.L.LogWarning($"[{key}] {e.GetType().Name}: {e.Message}");
    }

    /// <summary>Logs a message only the first time its key is seen.</summary>
    public static void InfoOnce(string key, string msg)
    {
        if (Once.Add(key)) Plugin.L.LogInfo(msg);
    }

    public static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

    public static float FlatDist(Vector3 a, Vector3 b)
    {
        float dx = a.x - b.x, dz = a.z - b.z;
        return Mathf.Sqrt(dx * dx + dz * dz);
    }

    /// <summary>Unit horizontal direction from a to b (forward if they're on top of each other).</summary>
    public static Vector3 FlatDir(Vector3 a, Vector3 b)
    {
        var d = Flat(b - a);
        float m = d.magnitude;
        return m < 1e-3f ? Vector3.forward : d / m;
    }

    public static float Rand(float a, float b) => Random.Range(a, b);

    /// <summary>Distance from p to the segment a-b, on the ground plane.</summary>
    public static float FlatSegmentDistance(Vector3 p, Vector3 a, Vector3 b)
    {
        var ab = Flat(b - a);
        var ap = Flat(p - a);
        float len2 = ab.sqrMagnitude;
        float t = len2 < 1e-4f ? 0f : Mathf.Clamp01(Vector3.Dot(ap, ab) / len2);
        return (ap - ab * t).magnitude;
    }
}

/// <summary>
/// Line-of-sight and cover rays. A shared per-frame budget keeps cover searches from costing frames; searches simply
/// continue next frame when the budget is used up.
/// </summary>
internal static class Rays
{
    public static int Budget;
    /// <summary>The game's own line-of-sight layers (AIController.raycastLayers).</summary>
    public static int SightMask = Physics.DefaultRaycastLayers;
    /// <summary>The same without glass and the layers characters live on: what bullets and eyes can hide behind.</summary>
    public static int EnvMask = Physics.DefaultRaycastLayers;
    /// <summary>What nobody gets through: that, and glass and the like.</summary>
    public static int BodyMask = Physics.DefaultRaycastLayers;
    public static bool Ready;

    private static readonly Dictionary<int, bool> CharacterColliders = new();

    public static void NewFrame() => Budget = Plugin.RaysPerFrame.Value;

    public static bool Spend(int n)
    {
        if (Budget < n) return false;
        Budget -= n;
        Prof.RaysSpent += n;
        return true;
    }

    /// <summary>Sets the masks up from the first fighting enemy (its controller's line-of-sight layers, its own layers, the player's).</summary>
    public static void Init(EnemyController ec)
    {
        if (Ready) return;
        Ready = true;
        try
        {
            int sight = Physics.DefaultRaycastLayers;
            var aic = ec.AIC;
            if (Util.Alive(aic)) sight = aic.raycastLayers.value;
            if (sight == 0) sight = Physics.DefaultRaycastLayers;
            int chars = 0;
            AddLayer(ref chars, ec.gameObject);
            var hb = ec.hitBoxes;
            if (Util.Alive(hb))
            {
                var cols = hb.colliders;
                if (cols != null)
                    for (int i = 0; i < cols.Length; i++)
                        if (Util.Alive(cols[i])) AddLayer(ref chars, cols[i].gameObject);
            }
            var pm = ec.controllerMovement;
            if (Util.Alive(pm))
            {
                AddLayer(ref chars, pm.gameObject);
                if (Util.Alive(pm.attachedCC)) AddLayer(ref chars, pm.attachedCC.gameObject);
            }
            // Layers that are people, bodies or gore by name (the player's layer is "player", ragdolls "ThrownBody",
            // blood "Gore1"; enemies "AI"/"AINoCollision"). The gun's glassLayer can't be used: it includes Default.
            int junk = 0, solid = 0;
            for (int i = 1; i < 32; i++)
            {
                var n = LayerMask.LayerToName(i);
                if (string.IsNullOrEmpty(n)) continue;
                var l = n.ToLowerInvariant();
                if (l.Contains("player") || l.Contains("gore") || l.Contains("thrown") || l.Contains("ragdoll") ||
                    l.Contains("ignore raycast") || l == "ai" || l.StartsWith("ai")) chars |= 1 << i;
                if (l.Contains("gore") || l.Contains("thrown") || l.Contains("ragdoll") || l.Contains("ignore raycast")) junk |= 1 << i;
                if (l.Contains("glass") || l.Contains("walkable") || l.Contains("transparent")) solid |= 1 << i;
            }
            chars &= ~1; // never drop Default: most of the level lives there (characters on it are filtered per hit)
            SightMask = sight & ~junk;
            EnvMask = sight & ~chars;
            BodyMask = EnvMask | solid;
            Plugin.L.LogInfo($"Line of sight uses layers [{Names(SightMask)}]; cover uses [{Names(EnvMask)}] " +
                             $"(left out of cover: [{Names(chars)}]).");
        }
        catch (Exception e)
        {
            Util.Warn("masks", e);
        }
    }

    private static void AddLayer(ref int mask, GameObject go)
    {
        if (Util.Alive(go)) mask |= 1 << go.layer;
    }

    private static string Names(int mask)
    {
        var parts = new List<string>();
        for (int i = 0; i < 32; i++)
            if ((mask & (1 << i)) != 0)
            {
                var n = LayerMask.LayerToName(i);
                parts.Add(string.IsNullOrEmpty(n) ? i.ToString() : n);
            }
        return string.Join(", ", parts);
    }

    /// <summary>
    /// Is the line from a to b blocked by the level (characters don't count)? <paramref name="hitDist"/> is how far
    /// from a the blocker is.
    /// </summary>
    public static bool Blocked(Vector3 a, Vector3 b, out float hitDist)
    {
        var d = b - a;
        float len = d.magnitude;
        hitDist = len;
        if (len < 1e-3f) return false;
        var dir = d / len;
        var origin = a;
        float travelled = 0f;
        for (int tries = 0; tries < 3; tries++)
        {
            if (!Physics.Raycast(origin, dir, out RaycastHit hit, len - travelled, EnvMask, QueryTriggerInteraction.Ignore)) return false;
            if (!IsCharacter(hit.collider))
            {
                hitDist = travelled + hit.distance;
                return true;
            }
            float step = hit.distance + 0.05f;
            travelled += step;
            origin += dir * step;
            if (travelled >= len) return false;
        }
        return false;
    }

    /// <summary>
    /// Would a bullet from a be stopped on its way to b? As Blocked, but the game lets bullets through fences, grates and railings
    /// (whatever is see-through in the picture on it), and so does this.
    /// </summary>
    public static bool Stops(Vector3 a, Vector3 b)
    {
        if (!Blocked(a, b, out _)) return false;
        try
        {
            var d = b - a;
            float len = d.magnitude;
            var solid = FootstepController.alphaRaycast(new Ray(a, d / len), len, EnvMask, true).collider;
            return Util.Alive(solid) && !IsCharacter(solid);
        }
        catch (Exception e)
        {
            Util.Warn("bars", e);
            return false;
        }
    }

    /// <summary>
    /// Can an eye at <paramref name="eye"/> see <paramref name="point"/>? Hitting the target itself counts as seeing it;
    /// the looker's own body and other characters are looked past.
    /// </summary>
    public static bool Clear(Vector3 eye, Vector3 point, Transform targetRoot, Transform selfRoot)
    {
        var d = point - eye;
        float len = d.magnitude;
        if (len < 0.05f) return true;
        var dir = d / len;
        var origin = eye;
        float travelled = 0f;
        for (int tries = 0; tries < 4; tries++)
        {
            if (!Physics.Raycast(origin, dir, out RaycastHit hit, len - travelled, SightMask, QueryTriggerInteraction.Ignore)) return true;
            var t = hit.transform;
            if (targetRoot is not null && Util.IsUnder(t, targetRoot)) return true;
            bool passThrough = (selfRoot is not null && Util.IsUnder(t, selfRoot)) || IsCharacter(hit.collider);
            if (!passThrough) return false;
            float step = hit.distance + 0.05f;
            travelled += step;
            origin += dir * step;
            if (travelled >= len - 0.1f) return true;
        }
        return true;
    }

    /// <summary>Does this collider belong to a person (enemy, the player, a ragdoll)? Cached per collider.</summary>
    public static bool IsCharacter(Collider c)
    {
        if (!Util.Alive(c)) return false;
        int id = c.GetInstanceID();
        if (CharacterColliders.TryGetValue(id, out bool v)) return v;
        v = false;
        var t = c.transform;
        for (int i = 0; i < 12 && t is not null; i++, t = t.parent)
        {
            if (Util.Alive(t.GetComponent<HitBoxes>()) || Util.Alive(t.GetComponent<EnemyController>()) ||
                Util.Alive(t.GetComponent<PlayerMovement>()) || Util.Alive(t.GetComponent<HitBox>()))
            {
                v = true;
                break;
            }
        }
        if (CharacterColliders.Count > 20000) CharacterColliders.Clear();
        CharacterColliders[id] = v;
        return v;
    }
}
