using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace EnhancedCombatAI;

/// <summary>
/// [Debug] LogSightRange: writes each NPC's sight settings to the log once, a few seconds after it spawns
/// (the level sets them on load).
///
/// How the game uses them: the vision check only runs within max(sightRange + 1, snipperRange), copied when the NPC
/// registers (see Sight); within 12 m the distance doesn't lower the notice rate, at sightRange it is half.
/// angleCosine is the cosine of the full-strength view cone; the cone fades out towards 60 degrees either side.
/// </summary>
internal static class SightLog
{
    private struct Pending
    {
        public EnemyController Ec;
        public float At;
    }

    private static readonly List<Pending> Queue = new();
    private static readonly HashSet<int> Done = new(); // by instance id, see Loadout.Done
    private static string _scene;
    private static int _lines;
    private static float _min = float.MaxValue, _max;
    private static int _count;
    private static float _summaryAt = -1f;
    private const float Delay = 2.5f;
    private const int MaxLines = 80;

    public static bool On => Plugin.LogSightRange.Value;

    /// <summary>EnemyController.onStart / onLoad postfix.</summary>
    public static void Started(EnemyController ec)
    {
        if (!On || ec is null || Done.Contains(ec.GetInstanceID())) return;
        Queue.Add(new Pending { Ec = ec, At = Time.time + Delay });
    }

    /// <summary>From the director, every frame.</summary>
    public static void Tick(float now)
    {
        if (!On) return;
        string scene = SceneManager.GetActiveScene().name;
        if (scene != _scene)
        {
            _scene = scene;
            _lines = _count = 0;
            _min = float.MaxValue;
            _max = 0f;
            _summaryAt = -1f;
        }
        for (int i = Queue.Count - 1; i >= 0; i--)
        {
            var p = Queue[i];
            if (now < p.At) continue;
            Queue.RemoveAt(i);
            if (!Util.Alive(p.Ec) || !Done.Add(p.Ec.GetInstanceID())) continue;
            try { Write(p.Ec); }
            catch (Exception e) { Util.Warn("sight-log", e); }
            _summaryAt = now + 3f;
        }
        if (Done.Count > 2000) Done.Clear();
        if (_summaryAt > 0f && now >= _summaryAt && _count > 0)
        {
            _summaryAt = -1f;
            Plugin.L.LogInfo($"Sight: {_count} NPCs in '{_scene}' so far, can't spot you past {_min:F0}-{_max:F0} m.");
        }
    }

    private static void Write(EnemyController ec)
    {
        float range = ec.sightRange;
        float cutoff = Math.Max(range + 1f, ec.snipperRange);
        float cos = Mathf.Clamp(ec.angleCosine, -1f, 1f);
        _count++;
        _min = Math.Min(_min, cutoff);
        _max = Math.Max(_max, cutoff);
        if (_lines++ >= MaxLines) return;
        string name;
        try { name = ec.gameObject.name; }
        catch { name = "?"; }
        float cone = Mathf.Acos(cos) * Mathf.Rad2Deg;
        Plugin.L.LogInfo($"Sight: '{name}' sight range {range:F0} m (half notice rate there), " +
                         $"can't spot you past {cutoff:F0} m, full-strength view cone {cone:F0} deg either side.");
    }

}
