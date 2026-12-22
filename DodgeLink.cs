using System;
using System.Reflection;

namespace EnhancedCombatAI;

/// <summary>
/// The mod Dodge, if it's there, for [Stealth]: her rolls are a noise, and a hard landing is quieter if she
/// rolls out of it in time. Found by name (DodgeMod.Api), so neither mod needs the other.
/// </summary>
internal static class DodgeLink
{
    private delegate bool RollCall(out float damage);

    private static RollCall _roll;
    private static bool _looked;

    /// <summary>
    /// Has she just rolled out of a hard landing in time (this frame)? <paramref name="damage"/> is what that left of the
    /// fall's damage, 0 = unhurt. Only good once Dodge has had its say: in a later postfix of CanTakeFallDamage than its own.
    /// </summary>
    public static bool LandingRoll(out float damage)
    {
        damage = 0f;
        return _roll is not null && _roll(out damage);
    }

    /// <summary>Every frame: looks for it once, when all mods are loaded.</summary>
    public static void Tick()
    {
        if (_looked) return;
        _looked = true;
        foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
        {
            if (asm.GetName().Name != "DodgeMod") continue;
            var api = asm.GetType("DodgeMod.Api");
            var landing = api?.GetMethod("LandingRoll", BindingFlags.Public | BindingFlags.Static);
            if (landing is not null) _roll = (RollCall)Delegate.CreateDelegate(typeof(RollCall), landing, false);
            var rolls = api?.GetEvent("Roll", BindingFlags.Public | BindingFlags.Static);
            rolls?.AddEventHandler(null, new Action<PlayerMovement, bool>(Stealth.Rolled));
            Plugin.L.LogInfo($"Stealth: Dodge is there: rolls {(rolls is not null ? "are heard" : "aren't heard (this version doesn't tell)")}, " +
                             $"rolling out of a hard landing in time {(_roll is not null ? "is quieter" : "isn't quieter (this version doesn't tell)")}.");
            return;
        }
    }
}
