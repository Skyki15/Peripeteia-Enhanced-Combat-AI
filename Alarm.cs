using System;
using System.Collections.Generic;
using UnityEngine;

namespace EnhancedCombatAI;

/// <summary>
/// [Stealth] AlarmRange: who learns of it when a guard raises the alarm.
///
/// In the game a guard who spots the player, survives a hit or finds a body tells every member of its squad, however far
/// away and through any wall, and for as long as it sees her they know exactly where she is (squadAIController's
/// informSquadMembers and sawBody). But nobody hears a squadmate's gun: the game's hearing check only knows her noises.
///
/// Here the alarm is a shout. It reaches squadmates within AlarmRange with a clear line to the one shouting, and a third of
/// that through walls and floors. Up to twice AlarmRange away the squad hears it shoot, unless the gun is suppressed: they go
/// there to look and join in once they see her or are close enough to be told. Those further off stay where they are. Fights
/// between NPCs stay as they are in the game.
/// </summary>
internal static class Alarm
{
    private const float ThroughWalls = 1f / 3f;
    /// <summary>How far a guard's gunfire brings its squad, in AlarmRanges (never past the reach of the shot itself).</summary>
    private const float GunfireRange = 2f;

    /// <summary>The enemy whose code the game is running: its call to the squad doesn't say who makes it.</summary>
    public static EnemyController Current;
    /// <summary>The gun going off (Shoot.Fire), for the noise it makes.</summary>
    public static Shoot Gun;
    /// <summary>Set while a squadmate's gunfire is passed to the game's hearing.</summary>
    public static bool Passing;

    private static Npc _caller, _finder;
    private static IntPtr _target;
    private static float _value, _next;
    private static int _frame, _near, _far, _logged, _heardLogged;
    private static bool _new;
    private static readonly List<string> Near = new(), Far = new();
    private static readonly Dictionary<(IntPtr, IntPtr), (float At, bool Ok)> Lines = new();
    private static readonly Dictionary<int, EnemyController> Owners = new();

    // ------------------------------------------------------------------ the shout

    /// <summary>squadAIController.informSquadMembers prefix: someone is about to tell its squad about its target.</summary>
    public static void Call(Transform target, float value)
    {
        _caller = null;
        if (!Stealth.On || !Util.Alive(Current) || !Allies.IsPlayer(target)) return;
        _caller = Allies.Of(Current);
        _target = target.Pointer;
        _value = value;
        _frame = Time.frameCount;
        Count(Time.time - _caller.AlarmAt > 10f);
    }

    /// <summary>
    /// Senses.seeTarget prefix: the game makes a squad member "see" the target by this. False = it's out of earshot. What it
    /// sees with its own eyes comes this way too and is never touched.
    /// </summary>
    public static bool Told(Senses senses, float value, Transform target)
    {
        var c = _caller;
        if (c == null || value != _value || target is null || target.Pointer != _target || Time.frameCount != _frame) return true;
        var ec = Owner(senses);
        if (ec is null || ec.Pointer == c.Key) return true;
        var n = Allies.Of(ec);
        bool ok = Reaches(c, n);
        if (ok && Stealth.Told(ec) && !_new && _logged++ < 150) // it came into earshot of an alarm going on
            Plugin.L.LogInfo($"Stealth: '{ec.gameObject.name}' hears the alarm of '{c.Ec.gameObject.name}', {Distance(c, n):0} m away.");
        Note(n, c, ok);
        return ok;
    }

    /// <summary>squadAIController.informSquadMembers postfix.</summary>
    public static void Called()
    {
        var c = _caller;
        _caller = null;
        if (c == null || _near + _far == 0) return;
        c.AlarmAt = Time.time;
        Report(c, "raises the alarm");
    }

    /// <summary>EnemyController.sawBody prefix: it found a body itself (first), or its squad tells it of one. False = out of earshot.</summary>
    public static bool Body(EnemyController ec, bool first)
    {
        if (!Stealth.On) return true;
        var n = Allies.Of(ec);
        if (first)
        {
            _finder = n;
            Count(true);
            Stealth.Body(ec);
            return true;
        }
        if (_finder == null || n.Key == _finder.Key) return true;
        bool ok = Reaches(_finder, n);
        if (ok) Stealth.Body(ec);
        Note(n, _finder, ok);
        return ok;
    }

    /// <summary>EnemyController.sawBody postfix.</summary>
    public static void BodyDone(bool first)
    {
        if (!first || _finder == null) return;
        Report(_finder, "found a body and raises the alarm");
        _finder = null;
    }

    private static bool Reaches(Npc from, Npc to)
    {
        float d = Distance(from, to), range = Plugin.AlarmRange.Value, now = Time.time;
        if (d > range) return false;
        if (d <= range * ThroughWalls) return true;
        var key = (from.Key, to.Key);
        if (Lines.TryGetValue(key, out var l) && now - l.At < 0.5f) return l.Ok;
        bool ok = Stealth.Open(to.Ec, from.Feet, true, from.Tr);
        if (Lines.Count > 1000) Lines.Clear();
        Lines[key] = (now, ok);
        return ok;
    }

    private static float Distance(Npc a, Npc b) => Vector3.Distance(Place(a), Place(b));

    /// <summary>Npc.Pos is only kept up to date while the game runs its AI.</summary>
    private static Vector3 Place(Npc n) => Time.time - n.Seen < 0.5f || !Util.Alive(n.Tr) ? n.Pos : n.Pos = n.Tr.position;

    public static EnemyController Owner(Senses s)
    {
        int id = s.GetInstanceID();
        if (Owners.TryGetValue(id, out var ec) && Util.Alive(ec)) return ec;
        ec = s.GetComponent<EnemyController>();
        if (!Util.Alive(ec)) ec = s.GetComponentInParent<EnemyController>();
        if (!Util.Alive(ec)) return null;
        if (Owners.Count > 1000) Owners.Clear();
        return Owners[id] = ec;
    }

    // ------------------------------------------------------------------ gunfire

    /// <summary>An NPC's gun went off (from Stealth.Sound, once the range is what the suppressor leaves of it).</summary>
    public static void Shot(float range, float threat)
    {
        if (range <= 1f || !Stealth.On || !Util.Alive(Gun)) return;
        var n = Allies.ShooterOf(Gun);
        if (n == null) return;
        n.BangAt = Time.time;
        n.BangRange = range;
        n.BangThreat = threat;
    }

    /// <summary>
    /// Five times a second: squadmates near someone shooting at the player hear it, as loud as the game makes a shot behind a
    /// wall. After about a second of it they go there to look, like after any other noise.
    /// </summary>
    public static void Tick(float now)
    {
        if (now < _next && _next - now < 1f) return;
        _next = now + 0.2f;
        if (!Stealth.On) return;
        var all = Allies.List;
        for (int i = 0; i < all.Count; i++)
        {
            var s = all[i];
            if (s.Squad <= 0 || now - s.BangAt > 0.4f || s.Dead) continue;
            // Covering fire counts too: the squad's target, even when it has no line to her itself.
            if (!Allies.IsPlayer(Director.Find(s.Ec)?.Squad?.Target?.Raw ?? s.Ec.currentTarget)) continue;
            float reach = Mathf.Min(s.BangRange, Plugin.AlarmRange.Value * GunfireRange);
            for (int j = 0; j < all.Count; j++)
            {
                var n = all[j];
                if (n.Squad != s.Squad || n.FactionNo != s.FactionNo || n.Key == s.Key || now - n.Seen > 0.5f) continue;
                float d = Vector3.Distance(n.Pos, s.Pos);
                if (d < reach && !n.Dead) Hear(n, s, d);
            }
        }
    }

    private static void Hear(Npc n, Npc s, float d)
    {
        var ec = n.Ec;
        if (ec.status is EnemyController.AIStatus.following or EnemyController.AIStatus.attacking or EnemyController.AIStatus.flinching
            or EnemyController.AIStatus.shaking or EnemyController.AIStatus.fleeing or EnemyController.AIStatus.possessed
            or EnemyController.AIStatus.sniping or EnemyController.AIStatus.panic) return;
        float before = ec.suspicionLevel;
        if (before >= 0.6f) return;
        Passing = true;
        try
        {
            ec.heardSound(s.Tr, StealthModel.Loudness(d, s.BangRange, s.BangThreat, true), false);
        }
        finally
        {
            Passing = false;
        }
        float limit = Mathf.Max(before, StealthModel.NoiseLimit), after = ec.suspicionLevel;
        if (after > limit) ec.suspicionLevel = after = limit;
        Stealth.Gunfire(ec, after - before);
        if (before < 0.4f && after >= 0.4f && _heardLogged++ < 100)
            Plugin.L.LogInfo($"Stealth: '{ec.gameObject.name}' hears '{s.Ec.gameObject.name}' shooting {d:0} m away and goes to look.");
    }

    // ------------------------------------------------------------------ log

    private static void Count(bool fresh)
    {
        _new = fresh;
        _near = _far = 0;
        Near.Clear();
        Far.Clear();
    }

    private static void Note(Npc n, Npc from, bool ok)
    {
        if (ok) _near++;
        else _far++;
        if (_new) (ok ? Near : Far).Add($"'{n.Ec.gameObject.name}' {Distance(n, from):0} m");
    }

    /// <summary>One line per alarm (a guard calls every frame while it sees her).</summary>
    private static void Report(Npc from, string what)
    {
        if (!_new || _near + _far == 0 || _logged++ >= 150) return;
        Plugin.L.LogInfo($"Stealth: '{from.Ec.gameObject.name}' {what}: " +
                         $"heard by {(Near.Count == 0 ? "nobody" : string.Join(", ", Near))}{(Far.Count == 0 ? "" : "; not by " + string.Join(", ", Far))}.");
    }
}
