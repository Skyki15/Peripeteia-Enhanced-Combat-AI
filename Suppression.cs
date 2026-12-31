using System.Collections.Generic;
using UnityEngine;

namespace EnhancedCombatAI;

/// <summary>
/// How pinned down a soldier is by the player's fire. Every player bullet (a hitscan ray, Shoot.shotData) that passes
/// close to a fighting enemy's head, or smacks into the cover right in front of it, adds points: more for bigger guns,
/// half again within 0.5 m, full within 4 m, fading to nothing at 10 m. The points drain at [Suppression] Recovery per
/// second. Shotgun pellets of one shot count once.
/// <list type="bullet">
/// <item>light (1+): its aim is a little worse;</item>
/// <item>medium (6+): worse aim, shorter peeks, longer hides, no moving up, flanking or checking where you were;</item>
/// <item>heavy (15+): it stays down behind its cover (crouched), gives no covering fire, throws no grenade, and an
/// enemy caught in the open runs for cover; it still shoots back when you're closer than SelfDefenseDistance;</item>
/// <item>extreme (25+): as heavy, with its aim worse still.</item>
/// </list>
/// The CIA agent only aims worse; it doesn't keep him down (TacSoldier.HeldDown).
/// </summary>
internal sealed class PinMeter
{
    public static readonly string[] Names = { "none", "light", "medium", "heavy", "extreme" };
    /// <summary>Aim error and settle time multipliers per tier.</summary>
    public static readonly float[] AimMul = { 1f, 1.2f, 1.5f, 2f, 2.5f };
    public static readonly float[] SettleMul = { 1f, 1.15f, 1.4f, 1.8f, 2.3f };

    private float _level, _at;
    private int _frame = -1;
    private float _frameMax;
    public float LastPass = 99f;

    public float Level(float now) => Mathf.Max(0f, _level - Plugin.SuppressionRecovery.Value * (now - _at));

    public int Tier(float now)
    {
        float l = Level(now);
        return l >= 25f ? 4 : l >= 15f ? 3 : l >= 6f ? 2 : l >= 1f ? 1 : 0;
    }

    public void Add(float pts, float pass, float now)
    {
        float l = Level(now);
        int frame = Time.frameCount;
        if (frame == _frame)
        {
            // More pellets of the same shot: only the closest one counts.
            if (pts <= _frameMax)
            {
                _level = l;
                _at = now;
                return;
            }
            float extra = pts - _frameMax;
            _frameMax = pts;
            pts = extra;
        }
        else
        {
            _frame = frame;
            _frameMax = pts;
        }
        _level = Mathf.Min(30f, l + pts);
        _at = now;
        LastPass = pass;
    }
}

internal static class Suppression
{
    private static readonly HashSet<string> Logged = new();

    /// <summary>
    /// A bullet from the player (Shoot.shotData prefix): who did it pass close to? Behind a fence the ray starts at the
    /// fence; <paramref name="from"/> is where it was fired.
    /// </summary>
    public static void OnPlayerShot(Shoot gun, Ray ray, int layers, float range, Vector3 from)
    {
        bool pin = Plugin.SuppressionOn.Value;
        if (!Plugin.Enabled.Value || Director.List.Count == 0) return;
        var o = ray.origin;
        var dir = ray.direction;
        if (dir.sqrMagnitude < 1e-6f) return;
        dir.Normalize();
        float maxLen = range > 1f ? Mathf.Min(range, 400f) : 400f;
        // Where it stops (a wall, a body): the bullet goes no further than that.
        float len = Physics.Raycast(o, dir, out RaycastHit hit, maxLen, layers, QueryTriggerInteraction.Ignore) ? hit.distance : maxLen;
        float pts = Points(gun) * Plugin.SuppressionStrength.Value;
        float now = Time.time;
        bool any = false, quiet = Stealth.Quiet(gun);
        foreach (var s in Director.List)
        {
            if (!s.Usable) continue;
            var head = s.Eye();
            float t = Vector3.Dot(head - o, dir);
            if (t < 1f) continue; // beside or behind the shooter
            t = Mathf.Min(t, len);
            float d = Vector3.Distance(head, o + dir * t);
            float f = d < 0.5f ? 1.5f : d <= 4f ? 1f : d < 10f ? 1f - (d - 4f) / 6f : 0f;
            if (f <= 0f) continue;
            s.ShotAt(from, d, now, quiet); // a close one from someone it can't see: it looks that way
            s.Passed(d, now, quiet);       // the CIA agent gets out of the way of the next one
            if (!pin) continue;
            s.Pin.Add(pts * f, d, now);
            any = true;
        }
        if (any) Stats.PinShots++;
    }

    /// <summary>Points per shot from the gun's damage in the base game (all pellets together): a pistol about 1, a rifle about 2, a shotgun 3.5.</summary>
    private static float Points(Shoot gun)
    {
        int pellets = Mathf.Max(1, gun.ShotNumber);
        float pts = Mathf.Clamp(WeaponBalance.OwnDamage(gun) * pellets / 10f, 0.8f, 3.5f);
        string name = Util.Alive(gun.gameObject) ? gun.gameObject.name : "?";
        if (Logged.Add(name))
            Plugin.L.LogInfo($"Your '{name}' ({gun.DMG} damage{(pellets > 1 ? $" x {pellets} pellets" : "")}) pins enemies down with " +
                             $"{pts:0.0} points per shot that passes within 4 m of their head (medium at 6, heavy at 15, extreme at 25; " +
                             $"they recover {Plugin.SuppressionRecovery.Value:0.0} per second).");
        return pts;
    }
}
