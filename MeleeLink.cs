using System;
using System.Reflection;

namespace EnhancedCombatAI;

/// <summary>
/// The mod Melee Overhaul, if it's there: some enemies strike, guard and leap with its moves instead of the game's own swing, and
/// only it knows what they're doing just now. Found by name (MeleeOverhaul.Api), so neither mod needs the other.
/// </summary>
internal static class MeleeLink
{
    /// <summary>What it answers. None: that enemy strikes as the game has it (or the mod isn't there).</summary>
    public const int None = 0, Ready = 1, Pausing = 2, Striking = 3, Guarding = 4, Leaping = 5;

    /// <summary>What he sees in you. AtGuard: your guard is up, he waits before he strikes. Missed: you have just swung past him.</summary>
    public const int AtGuard = 1, Missed = 2;

    private delegate bool AsksLeap(EnemyController ec, out float from, out float wait);

    private static Func<EnemyController, int> _doing, _sees;
    private static AsksLeap _leap;
    private static Func<EnemyController, UnityEngine.Vector3, float, float, bool> _throws;
    private static Action<EnemyController, float> _holds;
    private static Func<int> _left;
    private static bool _looked;

    public static int Doing(EnemyController ec)
    {
        if (_doing is null) return None;
        try { return _doing(ec); }
        catch (Exception e)
        {
            Util.Warn("melee-link", e);
            return None;
        }
    }

    public static int Sees(EnemyController ec)
    {
        if (_sees is null) return 0;
        try { return _sees(ec); }
        catch (Exception e)
        {
            Util.Warn("melee-link-sees", e);
            return 0;
        }
    }

    /// <summary>He can leap at you from more than so many metres away (fewer while you aren't looking at him), in so many seconds at the earliest.</summary>
    public static bool Leap(EnemyController ec, out float from, out float wait)
    {
        from = wait = 0f;
        if (_leap is null) return false;
        try { return _leap(ec, out from, out wait); }
        catch (Exception e)
        {
            Util.Warn("melee-link-leap", e);
            return false;
        }
    }

    /// <summary>The pistol in your left hand, next to a blade in the right one. None: there's none (or the mod isn't there).</summary>
    public static Arms LeftGun()
    {
        if (_left is null) return Arms.None;
        try { return _left() switch { 1 => Arms.Ready, 2 => Arms.Empty, _ => Arms.None }; }
        catch (Exception e)
        {
            Util.Warn("melee-link-left", e);
            return Arms.None;
        }
    }

    /// <summary>
    /// He begins to throw a grenade there and lets go of it in <paramref name="release"/> seconds: it moves his arm, and he doesn't
    /// leap for <paramref name="noLeap"/> seconds. False: he's busy (a blow, a leap, his guard). True too when it can't move his arm.
    /// </summary>
    public static bool Throws(EnemyController ec, UnityEngine.Vector3 to, float release, float noLeap)
    {
        if (_throws is null) return true;
        try { return _throws(ec, to, release, noLeap); }
        catch (Exception e)
        {
            Util.Warn("melee-link-throw", e);
            return true;
        }
    }

    /// <summary>He doesn't leap for so many seconds from now on; 0: he may, right away.</summary>
    public static void HoldLeap(EnemyController ec, float seconds)
    {
        if (_holds is null) return;
        try { _holds(ec, seconds); }
        catch (Exception e) { Util.Warn("melee-link-hold", e); }
    }

    /// <summary>Every frame: looks for it once, when all mods are loaded.</summary>
    public static void Tick()
    {
        if (_looked) return;
        _looked = true;
        foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
        {
            if (asm.GetName().Name != "MeleeOverhaul") continue;
            var tells = asm.GetType("MeleeOverhaul.Api")?.GetMethod("EnemyBlade", BindingFlags.Public | BindingFlags.Static);
            if (tells is not null) _doing = (Func<EnemyController, int>)Delegate.CreateDelegate(typeof(Func<EnemyController, int>), tells, false);
            var sees = asm.GetType("MeleeOverhaul.Api")?.GetMethod("EnemySees", BindingFlags.Public | BindingFlags.Static);
            if (sees is not null) _sees = (Func<EnemyController, int>)Delegate.CreateDelegate(typeof(Func<EnemyController, int>), sees, false);
            var leaps = asm.GetType("MeleeOverhaul.Api")?.GetMethod("EnemyLeap", BindingFlags.Public | BindingFlags.Static);
            if (leaps is not null) _leap = (AsksLeap)Delegate.CreateDelegate(typeof(AsksLeap), leaps, false);
            var throws = asm.GetType("MeleeOverhaul.Api")?.GetMethod("EnemyThrows", BindingFlags.Public | BindingFlags.Static);
            if (throws is not null)
                _throws = (Func<EnemyController, UnityEngine.Vector3, float, float, bool>)Delegate.CreateDelegate(typeof(Func<EnemyController, UnityEngine.Vector3, float, float, bool>), throws, false);
            var holds = asm.GetType("MeleeOverhaul.Api")?.GetMethod("EnemyHoldsLeap", BindingFlags.Public | BindingFlags.Static);
            if (holds is not null) _holds = (Action<EnemyController, float>)Delegate.CreateDelegate(typeof(Action<EnemyController, float>), holds, false);
            var left = asm.GetType("MeleeOverhaul.Api")?.GetMethod("LeftGun", BindingFlags.Public | BindingFlags.Static);
            if (left is not null) _left = (Func<int>)Delegate.CreateDelegate(typeof(Func<int>), left, false);
            Plugin.L.LogInfo("Melee: Melee Overhaul is there; " + (_doing is not null
                ? "it tells when an enemy strikes, guards or leaps with its moves" + (_leap is not null ? ", and when he could leap" : "") + (_throws is not null ? "; it moves his arm when he throws a grenade." : ".")
                : "this version doesn't tell when an enemy strikes, so he's led by the game's own swings."));
            return;
        }
    }
}
