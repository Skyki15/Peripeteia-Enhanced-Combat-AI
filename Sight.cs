using System.Collections.Generic;
using UnityEngine;

namespace EnhancedCombatAI;

/// <summary>
/// [Perception] SightRange: how far NPCs can spot you.
///
/// The game (read from the disassembly): when an NPC registers with the AIController (AddNPC, called from
/// EnemyController.onStart and when it switches faction), it copies max(sightRange + 1, snipperRange) into its
/// perception record, and the vision check only runs for targets within that distance. Inside it, the notice rate
/// is full up to 12 m and falls to half at sightRange (AIController.calculateThreat, which reads it live); light, view
/// cone and line of sight still count as before. Most NPCs have the default sightRange of 30 m.
///
/// So the range is raised right before AddNPC (changing it later doesn't reach the copy). onStart also sets the
/// NPC's voice falloff from sightRange (x 1.5); that is put back afterwards, so voices carry no farther than before.
/// Dead bodies are looked for within sightRange too; they keep the game's own distance (BodyTooFar).
///
/// While the mod is switched off, sightRange goes back to the NPC's own. The copy can't be made again in the middle of a
/// level (the game only takes an NPC off its list some time later), so anything past the NPC's own limit is cut (TooFar).
/// </summary>
internal static class Sight
{
    /// <summary>An NPC with a raised range, and the range it had.</summary>
    private struct Raised
    {
        public EnemyController Ec;
        public float Own;
    }

    /// <summary>The game looks this far for bodies, however short the sight range (AIController.checkBodies).</summary>
    private const float BodyRange = 30f;

    private static readonly Dictionary<int, Raised> All = new(); // by instance id, see Loadout.Done
    private static bool _wasOn = true;
    private static int _logged;

    public static bool On => Plugin.Enabled.Value && Plugin.SightRange.Value > 0f;

    /// <summary>AIController.AddNPC prefix: the NPC's sight range before its perception record is made.</summary>
    public static void Raise(EnemyController ec)
    {
        if (!On || !Util.Alive(ec)) return;
        float want = Plugin.SightRange.Value;
        float had = ec.sightRange;
        if (had >= want) return;
        int id = ec.GetInstanceID();
        if (!All.ContainsKey(id))
        {
            if (All.Count >= 300) DropGone();
            All[id] = new Raised { Ec = ec, Own = had };
        }
        ec.sightRange = want;
        if (_logged++ < 3)
            Plugin.L.LogInfo($"Sight: '{Name(ec)}' sight range {had:F0} m -> {want:F0} m.");
    }

    /// <summary>EnemyController.onStart / onLoad postfix: keep it raised, and the voice falloff as the game had it.</summary>
    public static void AfterStart(EnemyController ec)
    {
        if (!On || !Util.Alive(ec)) return;
        if (!All.TryGetValue(ec.GetInstanceID(), out var r)) return;
        var voice = ec.sound;
        if (Util.Alive(voice)) voice.maxDistance = r.Own * 1.5f;
        if (ec.sightRange < Plugin.SightRange.Value) ec.sightRange = Plugin.SightRange.Value;
    }

    /// <summary>From the director, every frame: the mod was switched off or on again.</summary>
    public static void Tick()
    {
        bool on = On;
        if (on == _wasOn) return;
        _wasOn = on;
        int n = 0;
        foreach (var r in All.Values)
        {
            if (!Util.Alive(r.Ec)) continue;
            r.Ec.sightRange = on ? Mathf.Max(r.Own, Plugin.SightRange.Value) : r.Own;
            n++;
        }
        if (n > 0)
            Plugin.L.LogInfo($"Sight: the mod was switched {(on ? "on" : "off")}: {n} NPCs {(on ? "can see as far as SightRange again" : "see only as far as in the game")}.");
    }

    /// <summary>Its sight range as the game had it.</summary>
    public static float Own(EnemyController ec) => All.TryGetValue(ec.GetInstanceID(), out var r) ? r.Own : ec.sightRange;

    /// <summary>With a raised range: farther away than the game's own vision check goes for this NPC.</summary>
    public static bool TooFar(EnemyController ec, float distance) =>
        Util.Alive(ec) && All.TryGetValue(ec.GetInstanceID(), out var r) && distance > Mathf.Max(r.Own + 1f, ec.snipperRange);

    /// <summary>
    /// EnemyController.sawBody prefix, for a body it found itself: with a raised range, farther away than the game lets this
    /// NPC find one. That's 30 m or its own sight range, whichever is longer, but never past what it registered with (its
    /// range + 1 m). The distance is the one the game has just measured for this pair.
    /// </summary>
    public static bool BodyTooFar(EnemyController ec)
    {
        if (!All.TryGetValue(ec.GetInstanceID(), out var r)) return false;
        var ai = ec.AIC;
        return Util.Alive(ai) && ai.distance >= Mathf.Min(Mathf.Max(BodyRange, r.Own), r.Own + 1f);
    }

    private static void DropGone()
    {
        var gone = new List<int>();
        foreach (var kv in All)
            if (!Util.Alive(kv.Value.Ec)) gone.Add(kv.Key);
        foreach (int id in gone) All.Remove(id);
    }

    private static string Name(EnemyController ec)
    {
        try { return ec.gameObject.name; }
        catch { return "?"; }
    }
}
