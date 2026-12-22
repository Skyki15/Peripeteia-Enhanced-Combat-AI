using System;
using System.Diagnostics;
using System.Text;
using UnityEngine;

namespace EnhancedCombatAI;

/// <summary>
/// [Debug] Profile: how much frame time each of the mod's hooks takes, written to the log every 5 seconds
/// (milliseconds per frame on average and in the worst frame, calls per frame), with the game's own frame times,
/// spikes (frames over twice the average), garbage collections, how many soldiers the mod runs and how many
/// line-of-sight rays it casts per frame. Hook times include anything the game does inside them that runs
/// another hook (a shot fired from gunBehaviour counts in both).
/// </summary>
internal static class Prof
{
    // 0..8 are the Reentry ids of the hooks in Patches.cs.
    public const int Director = 9, Late = 10, Count = 11;

    private static readonly string[] Names =
    {
        "fire-gate", "lean-IK", "gun-pre", "gun-post", "status", "update-pre", "shots", "update-post", "damage",
        "director", "lean-late",
    };

    private static readonly long[] Frame = new long[Count], Total = new long[Count], Worst = new long[Count];
    private static readonly int[] Calls = new int[Count];
    private static int _frame = -1, _frames, _gc0;
    private static float _since, _sumDt, _maxDt;
    private static readonly float[] Dts = new float[2048];
    public static int RaysSpent;

    public static bool On => Plugin.Profile.Value;

    public static long Start() => On ? Stopwatch.GetTimestamp() : 0L;

    public static void Stop(int section, long start)
    {
        if (start == 0L || section < 0 || section >= Count) return;
        Roll();
        Frame[section] += Stopwatch.GetTimestamp() - start;
        Calls[section]++;
    }

    private static void Roll()
    {
        int f = Time.frameCount;
        if (f == _frame) return;
        _frame = f;
        for (int i = 0; i < Count; i++)
        {
            Total[i] += Frame[i];
            if (Frame[i] > Worst[i]) Worst[i] = Frame[i];
            Frame[i] = 0;
        }
        float dt = Time.unscaledDeltaTime;
        if (_frames < Dts.Length) Dts[_frames] = dt;
        _frames++;
        _sumDt += dt;
        if (dt > _maxDt) _maxDt = dt;
        _since += dt;
        if (_since < 5f) return;

        double ms = 1000.0 / Stopwatch.Frequency;
        float avg = _sumDt / Math.Max(1, _frames);
        int spikes = 0, n = Math.Min(_frames, Dts.Length);
        for (int i = 0; i < n; i++)
            if (Dts[i] > avg * 2f) spikes++;
        int gc = GC.CollectionCount(0);
        double mod = 0;
        for (int i = 0; i < Count; i++)
            if (i != 6 && i != 0) mod += Total[i] * ms / Math.Max(1, _frames); // shots/fire-gate run inside gun-pre
        var sb = new StringBuilder();
        sb.Append($"Profile: {_frames} frames, {1f / Math.Max(1e-4f, avg):F0} fps average, worst frame {_maxDt * 1000f:F1} ms, " +
                  $"{spikes} spikes (over {avg * 2000f:F1} ms), {gc - _gc0} managed GCs; {EnhancedCombatAI.Director.List.Count} soldiers, " +
                  $"{RaysSpent / (float)Math.Max(1, _frames):F1} rays per frame; about {mod:F2} ms per frame in all. " +
                  "Per frame (avg / worst ms, calls):");
        for (int i = 0; i < Count; i++)
        {
            if (Total[i] == 0 && Calls[i] == 0) continue;
            sb.Append($" {Names[i]} {Total[i] * ms / Math.Max(1, _frames):F3}/{Worst[i] * ms:F2} ({Calls[i] / (float)Math.Max(1, _frames):F1})");
        }
        Plugin.L.LogInfo(sb.ToString());
        Array.Clear(Total, 0, Count);
        Array.Clear(Worst, 0, Count);
        Array.Clear(Calls, 0, Count);
        _frames = 0;
        RaysSpent = 0;
        _since = _sumDt = _maxDt = 0f;
        _gc0 = gc;
    }
}
