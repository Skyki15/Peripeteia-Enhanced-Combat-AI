using System;

namespace EnhancedCombatAI;

/// <summary>
/// The [Stealth] sight formula on its own: plain numbers in, plain numbers out (no Unity), so it can be checked
/// outside the game.
///
/// The rule behind it: when in doubt, they see you. Darkness shortens the distance they notice you from and makes them
/// slower to be sure, but it never makes you invisible in front of someone. The result is only ever used to raise the
/// game's own value (see Stealth), so nobody becomes blinder than in the base game.
/// </summary>
internal static class StealthModel
{
    public struct View
    {
        /// <summary>Metres from its eyes to you.</summary>
        public float Distance;
        /// <summary>Light on you, 0-1 (the game's own light meter value).</summary>
        public float Light;
        /// <summary>Light around you or behind you as it sees you, 0-1: you stand out against it.</summary>
        public float Behind;
        /// <summary>Your speed in m/s.</summary>
        public float Speed;
        /// <summary>You're crouched.</summary>
        public bool Crouched;
        /// <summary>How much of your body it can see, 0-1.</summary>
        public float Share;
        /// <summary>Degrees above or below its level.</summary>
        public float Elevation;
        /// <summary>Degrees to the side of where it faces.</summary>
        public float Side;
        /// <summary>0 = calm, 0.5 = looking for you, 1 = fighting you.</summary>
        public float Alert;
        /// <summary>How far it can see at all.</summary>
        public float SightRange;
        /// <summary>[Stealth] Difficulty.</summary>
        public float Difficulty;
        /// <summary>Muzzle flash of a shot you just fired, 0-1: 1 = all of it, 0 = none or a suppressor that takes it away.</summary>
        public float Flash;
    }

    /// <summary>The game drops anything at or below this ("nothing there").</summary>
    public const float GameCutoff = 0.2f;
    private const float DimRange = 30f;  // the base game's sight range, reached at DimLight
    private const float DimLight = 0.4f;
    private const float FullLight = 0.8f;
    private const float MuzzleRange = 45f;

    // Her own speeds in the game: standing, crouch-walking, normal, sprinting (characterSpeed 7, x0.5 crouched, x1.5 sprinting).
    private static readonly float[] Speeds = { 0f, 3.5f, 7f, 10.5f };
    private static readonly float[] DarkRanges = { 4f, 8f, 15f, 30f };
    private static readonly float[] LitRanges = { 30f, 30f, 35f, 45f };
    private static readonly float[] StepRanges = { 5f, 5f, 8f, 20f };
    private const float MaxStepRange = 35f;
    // The same for a Topielec: blind, but it hears far better. Sneaking helps against it as much as against anyone.
    private static readonly float[] BlindStepRanges = { 5f, 5f, 16f, 35f };
    private const float MaxBlindStepRange = 50f;
    /// <summary>How much farther a Topielec hears everything else that isn't a gunshot or a blast.</summary>
    public const float BlindHears = 1.5f;
    /// <summary>A silenced shot, which nobody else hears: only from this near, and by this many metres per metre in the wrong place.</summary>
    public const float BlindSilenced = 15f, BlindMuddle = 0.25f;

    /// <summary>
    /// How far a Topielec hears her jump (nobody else does): as far as the game itself makes the noise of it carry, which is between
    /// her running and her sprinting.
    /// </summary>
    public static float BlindJumpRange(float loudness) => 20f * Math.Max(0f, loudness);

    /// <summary>How far it hears her reload: magazines and bolts click, but that's quieter than a silenced shot.</summary>
    public const float BlindReload = 12f;

    /// <summary>How far away a calm enemy notices you in complete darkness at this speed.</summary>
    public static float DarkRange(float speed) => At(DarkRanges, speed);

    /// <summary>
    /// How far a step of yours is heard with nothing in between: by speed, times the root of how loud the floor is (the
    /// game's own values: concrete 1, metal 2, wood 1.5, grass 0.5, carpet 0.3), times the setting (0 = not at all). The
    /// game has one range for everything: the reach of the sound clip, which for her steps was left at 500 m.
    /// </summary>
    public static float StepRange(float speed, float floor, bool crouched, float loudness)
    {
        float r = crouched ? StepRanges[0] : At(StepRanges, speed);
        return Math.Min(r * (float)Math.Sqrt(Math.Max(0f, Math.Min(3f, floor))) * Math.Max(0f, loudness), MaxStepRange);
    }

    /// <summary>The same as a Topielec hears it (or anyone else's step, by how fast they go).</summary>
    public static float BlindStepRange(float speed, float floor, bool crouched, float loudness)
    {
        float r = crouched ? BlindStepRanges[0] : At(BlindStepRanges, speed);
        return Math.Min(r * (float)Math.Sqrt(Math.Max(0f, Math.Min(3f, floor))) * Math.Max(0f, loudness), MaxBlindStepRange);
    }

    /// <summary>
    /// How far a roll on the ground is heard (Dodge mod): she throws herself on the floor at a run, so as far as sprinting on it.
    /// </summary>
    public static float RollRange(float floor, float loudness) => StepRange(Speeds[3], floor, false, loudness);

    /// <summary>
    /// How suspicious a noise alone can make them. The game's steps: from 0.05 they turn to it, from 0.4 they come and look,
    /// from 0.6 they attack, whether they see anyone or not.
    /// </summary>
    public const float NoiseLimit = 0.45f;

    /// <summary>The game's own limits: a fall hurts from this damage on (10 = about 9 m down), and from this many metres.</summary>
    public const float FallHurts = 10f, FallHeight = 3f;

    /// <summary>
    /// How far you're heard coming down hard (the thud and Marie's cry), by the damage of the fall: from 20 m, as far as her
    /// sprinting, for the lightest one that hurts, to 40 m at 40 damage (about 23 m down). Rolling out of it in time leaves
    /// less than that (DodgeLink), down to nothing: then it's only her body going over the floor, 10 m, and so is the roll after
    /// any other dolphin dive. Times the setting.
    /// </summary>
    public static float FallRange(float damage, float loudness) =>
        (damage < FallHurts ? Lerp(10f, 20f, damage / FallHurts) : Lerp(20f, 40f, (damage - FallHurts) / 30f)) * Math.Max(0f, loudness);

    /// <summary>
    /// How suspicious that makes them. It's heard once, not again and again like the game's noises: enough to come and look up
    /// to four fifths of its range, from further away they only turn to it. A fifth of it with something in between.
    /// </summary>
    public static float FallLoudness(float distance, float range, bool wall) =>
        range <= 0f ? 0f : Math.Min(NoiseLimit, 2f * Clamp01(1f - distance / range)) * (wall ? 0.2f : 1f);

    /// <summary>
    /// A shot of which at least this much gets through the suppressor is a gunshot: walls don't stop it, and it's enough to
    /// make them attack. With less it's a noise like any other.
    /// </summary>
    public const float Gunshot = 0.5f;

    /// <summary>
    /// How loud a noise is to the game (AIController.checkSuspiciousSounds): falls off in a straight line to nothing at its
    /// range, times how alarming it is (steps 1, shots 7), a fifth of it with something in between.
    /// </summary>
    public static float Loudness(float distance, float range, float threat, bool wall) =>
        range <= 0f ? 0f : Clamp01(1f - distance / range) / 5f * threat * (wall ? 0.2f : 1f);

    private static float At(float[] table, float speed)
    {
        if (speed <= Speeds[0]) return table[0];
        for (int i = 1; i < Speeds.Length; i++)
            if (speed <= Speeds[i])
                return Lerp(table[i - 1], table[i], (speed - Speeds[i - 1]) / (Speeds[i] - Speeds[i - 1]));
        return table[table.Length - 1];
    }

    /// <summary>
    /// Crouched you're a smaller shape: noticed from a third less far. Up to a sneaking pace (4.5 m/s); from there it fades
    /// out until 7 m/s, so a fast slide isn't sneaking.
    /// </summary>
    private static float Crouch(float speed) => Lerp(0.67f, 1f, (speed - 4.5f) / 2.5f);

    /// <summary>The light that counts: what falls on you, or how much you stand out against something bright.</summary>
    public static float SeenLight(float light, float behind)
    {
        light = Clamp01(light);
        return Math.Max(light, 0.8f * Math.Max(0f, Clamp01(behind) - light));
    }

    /// <summary>
    /// The base game's own value at its own sight range: [Perception] SightRange stretches how the game's value falls off
    /// (full up to 12 m, half at the sight range, nothing at twice that less 12 m). That's meant for fights.
    /// </summary>
    public static float Unstretched(float game, float distance, float own, float now)
    {
        if (distance <= 12f || now <= own || own <= 12f) return game;
        float f0 = 1f - 0.5f * (distance - 12f) / (own - 12f), f1 = 1f - 0.5f * (distance - 12f) / (now - 12f);
        return f0 <= 0f || f1 <= 0f ? 0f : game * f0 / f1;
    }

    /// <summary>The distance it notices you from.</summary>
    public static float Range(in View v)
    {
        float alert = Clamp01(v.Alert), light = SeenLight(v.Light, v.Behind);
        // Calm or searching: how much of a shape you make in this light. Standing, moving and showing all of yourself is
        // noticed from far off; crouched and still, or only a head over a wall, from much closer.
        float lit = At(LitRanges, v.Speed) * v.Difficulty;
        float range = Lerp(DarkRange(v.Speed) * v.Difficulty, lit, light / FullLight);
        if (v.Crouched) range *= Crouch(v.Speed);
        range *= Lerp(0.3f, 1f, v.Share / 0.6f);
        // Looking for you, it makes out half as far again what's dark, small or half hidden. But it has no better eyes: it
        // sees no farther than a calm one sees all of you in full light.
        range = Math.Min(range * (1f + Math.Min(alert, 0.5f)), lit);
        if (alert > 0.5f) range = Lerp(range, Math.Max(range, FightRange(v, light)), (alert - 0.5f) * 2f);
        range = Math.Max(range, MuzzleRange * Clamp01(v.Flash));
        return Math.Min(range, Math.Max(v.SightRange, DimRange));
    }

    /// <summary>Fighting, it knows you're there and where to look: up to its whole sight range in good light.</summary>
    private static float FightRange(in View v, float light)
    {
        float dark = DarkRange(v.Speed) * v.Difficulty * 2f;
        float dim = Math.Max(dark, DimRange); // from here up crouching makes no difference
        if (v.Crouched) dark *= Crouch(v.Speed);
        float range = light < DimLight
            ? Lerp(dark, dim, light / DimLight)
            : Lerp(dim, Math.Max(dim, v.SightRange), (light - DimLight) / (FullLight - DimLight));
        return range * Lerp(0.5f, 1f, Clamp01(v.Share / 0.5f));
    }

    /// <summary>What it makes of you, on the game's scale: 0 = nothing, 1 = plain to see (attacks after 1.5 s: suspicion
    /// grows by 0.4 a second and 0.6 is enough).</summary>
    public static float Threat(in View v)
    {
        if (v.Share <= 0f) return 0f;
        float steep = Clamp01((65f - Math.Abs(v.Elevation)) / 20f); // full up to 45 degrees up or down, nothing past 65
        if (steep <= 0f) return 0f;
        float range = Range(v);
        if (v.Distance > range) return 0f;

        float r = v.Distance / range;
        float light = Math.Max(SeenLight(v.Light, v.Behind), Clamp01(v.Flash));
        float share = 0.5f + 0.5f * Clamp01(v.Share / 0.5f);
        float n = (0.25f + 0.75f * (1f - r * r))
                  * (0.35f + 0.65f * Clamp01(light / 0.5f))
                  * (0.85f + 0.35f * Clamp01(v.Speed / 6f))
                  * share
                  * Lerp(1f, 0.6f, Clamp01((Math.Abs(v.Side) - 45f) / 45f))
                  * (1f + 0.5f * Clamp01(v.Alert))
                  * (float)Math.Sqrt(v.Difficulty)
                  * Lerp(0.6f, 1f, v.Flash); // they attack at 0.6 suspicion already, not at 1
        if (v.Distance < 4f) n = Math.Max(n, 0.6f * share);
        // Always a little above the game's cut-off: within its range it does notice you, however slowly.
        return GameCutoff + 0.02f + (1f - GameCutoff - 0.02f) * Clamp01(n * steep);
    }

    private static float Clamp01(float x) => x < 0f ? 0f : x > 1f ? 1f : x;
    private static float Lerp(float a, float b, float t) => a + (b - a) * Clamp01(t);
}
