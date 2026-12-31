using System;
using System.Collections.Generic;
using UnityEngine;

namespace EnhancedCombatAI;

internal enum WClass { Pistol, SMG, Shotgun, Rifle, MachineGun, Sniper, Launcher, Melee }

internal enum PushStyle { Aggressive, Careful, Never }

/// <summary>How a weapon class is fought with: preferred distance, aim error, trigger discipline.</summary>
internal sealed class WeaponProfile
{
    public WClass Class;
    public string Name = "?";
    public bool Semi;
    /// <summary>Aim error radius (metres at the target) = BaseErr + ErrPerM * distance, before the situation multipliers.</summary>
    public float BaseErr, ErrPerM;
    /// <summary>Automatic fire: burst length and pause between bursts (seconds).</summary>
    public float BurstMin, BurstMax, PauseMin, PauseMax;
    /// <summary>Semi-automatic fire: time between shots and shots per "burst" before a pause.</summary>
    public float SemiMin, SemiMax;
    public int SemiShotsMin, SemiShotsMax;
    /// <summary>Extra time to settle the aim (on top of the Aim.SettleTime curve) before the first shot.</summary>
    public float FirstShot;
    /// <summary>The closest it will set its preferred distance to in close quarters.</summary>
    public float CqbFloor;
    /// <summary>Short-range weapons push in; long-range ones keep their distance.</summary>
    public bool Pusher;
    /// <summary>
    /// How its users fight: shotguns and SMGs push (close in, bound across open ground, flank); rifles and pistols are
    /// careful (keep their distance; [Squad] AggressiveShare of them push anyway, and they flank now and then); snipers,
    /// launchers and machine guns never push (a machine gunner keeps the target's head down so the others can).
    /// </summary>
    public PushStyle Push;
    /// <summary>
    /// Widest the gun's own spread may get (degrees from the aim point to the cone's edge; 0 = no limit). The game's
    /// cone grows with every shot of a burst (recoil) and enemy guns add their AimSpread on top: a machine gunner's
    /// bursts went 4-6 m wide at 30 m even at a third of the game's spread.
    /// </summary>
    public float MaxSpreadDeg;
    /// <summary>How well its user keeps up with someone who moves.</summary>
    public Handling Handling;

    /// <summary>[Ranges] min and max for this class: closer than min it backs off, farther than max it moves up.</summary>
    public (float Min, float Max) Ranges
    {
        get
        {
            if (Class == WClass.Melee) return (0f, 3f); // (Soldier.Melee sets its own)
            var (lo, hi) = Class switch
            {
                WClass.Shotgun => (Plugin.MinShotgun, Plugin.MaxShotgun),
                WClass.SMG => (Plugin.MinSmg, Plugin.MaxSmg),
                WClass.Pistol => (Plugin.MinPistol, Plugin.MaxPistol),
                WClass.Rifle => (Plugin.MinRifle, Plugin.MaxRifle),
                WClass.MachineGun => (Plugin.MinMg, Plugin.MaxMg),
                WClass.Sniper => (Plugin.MinSniper, Plugin.MaxSniper),
                _ => (Plugin.MinLauncher, Plugin.MaxLauncher),
            };
            float min = lo.Value;
            return (min, Math.Max(hi.Value, min + 2f)); // a max set below the min: 2 m above it
        }
    }
}

/// <summary>Distances a soldier wants to keep right now.</summary>
internal struct Band
{
    public float Min, Ideal, Max;
    public override string ToString() => $"{Min:0}-{Ideal:0}-{Max:0}";
}

internal static class Weapons
{
    /// <summary>A scoped rifle's cone edge (degrees): about 0.1 m at 50 m. Also used for the game's own snipers.</summary>
    public const float SniperSpreadDeg = 0.12f;

    private static readonly Dictionary<int, WeaponProfile> Cache = new(); // by instance id, see Loadout.Done
    private static readonly HashSet<string> Logged = new();

    public static void ClearCache() => Cache.Clear();

    /// <summary>A gun that shoots: not a melee item or a prop that happens to carry a Shoot (batons, bayonets, brooms).</summary>
    public static bool IsRealGun(Shoot g)
    {
        if (!Util.Alive(g)) return false;
        try
        {
            if (g.DMG <= 0 || g.AmmoCount <= 0) return false;
            if (g.GetComponent<meleeWeapon>() is not null) return false;
            var info = g.itemInfo;
            if (Util.Alive(info) && info.GetComponent<meleeWeapon>() is not null) return false;
        }
        catch { return false; }
        return true;
    }

    /// <summary>
    /// A sword, a bayonet: to the game it's a gun without damage, and the part of it that hurts is a damagearea of its own.
    /// </summary>
    public static bool IsBlade(Shoot g)
    {
        if (!Util.Alive(g) || IsRealGun(g)) return false;
        try
        {
            if (g.GetComponent<meleeWeapon>() is not null || g.GetComponentInChildren<damagearea>(true) is not null) return true;
            var info = g.itemInfo;
            return Util.Alive(info) && info.GetComponent<meleeWeapon>() is not null;
        }
        catch { return false; }
    }

    public static WeaponProfile Get(Shoot g)
    {
        int id = g.GetInstanceID();
        if (Cache.TryGetValue(id, out var p)) return p;
        p = Classify(g);
        if (Cache.Count > 500) Cache.Clear();
        Cache[id] = p;
        return p;
    }

    private static WeaponProfile Classify(Shoot g)
    {
        string name = "?";
        try { var info = g.itemInfo; if (Util.Alive(info) && !string.IsNullOrEmpty(info.ItemName)) name = info.ItemName; } catch { }
        if (name == "?") try { name = g.gameObject.name; } catch { }

        if (IsBlade(g))
        {
            var blade = Profile(WClass.Melee, true);
            blade.Name = name;
            blade.Handling = Handling.Of(WClass.Melee);
            if (Logged.Add(name + "|" + WClass.Melee)) Plugin.L.LogInfo($"Weapon '{name}' -> Melee (a blade: whoever holds it fights with it, not like a gunman)");
            return blade;
        }

        bool semi = g.SemiAuto;
        int shots = g.ShotNumber, mag = g.AmmoCount, dmg = WeaponBalance.OwnDamage(g);
        float range = g.EffectiveRange, rof = g.RateofFire, zoom = g.ZoomFoV;
        bool pump = g.pumpAction, oneHanded = g.oneHanded, launcher = g.isLauncher;

        WClass c;
        string why;
        // Some launchers (Pallad M, RWGL-1, RPG-7) aren't flagged as launchers; their huge range gives them away.
        if (launcher || range >= 2000f) { c = WClass.Launcher; why = launcher ? "launcher" : "launcher range"; }
        // The game flags bolt actions (the Mosin) as pump actions: one bullet at long range is a rifle's, not a shotgun's.
        else if (pump && shots <= 1 && range >= 150f) { c = WClass.Sniper; why = "bolt action, long range"; }
        else if (pump || shots > 1) { c = WClass.Shotgun; why = pump ? "pump action" : $"{shots} projectiles per shot"; }
        // Pistols aren't flagged one-handed in this game (the Makarov isn't): a small magazine and short range give them away.
        else if (oneHanded || (semi && mag <= 17 && range > 0f && range <= 60f)) { c = WClass.Pistol; why = oneHanded ? "one-handed" : "semi-auto, small magazine, short range"; }
        // Iron sights zoom to a field of view of 30-80 here; scopes go much tighter.
        else if (semi && ((zoom > 0f && zoom <= 20f) || dmg >= 60 || range >= 150f)) { c = WClass.Sniper; why = "semi-auto, scoped or very heavy"; }
        else if (!semi && mag >= 60) { c = WClass.MachineGun; why = "automatic, big magazine"; }
        else if (!semi && ((range > 0f && range <= 35f) || (dmg > 0 && dmg <= 18))) { c = WClass.SMG; why = "automatic, short range or light rounds"; }
        else { c = WClass.Rifle; why = semi ? "semi-auto rifle" : "automatic rifle"; }

        var builtIn = BuiltIn(name);
        if (builtIn.HasValue) { c = builtIn.Value; why = "the mod's own list"; }
        var ov = Override(name);
        if (ov.HasValue) { c = ov.Value; why = "WeaponClasses setting"; }

        var p = Profile(c, semi);
        p.Name = name;
        p.Handling = ov.HasValue ? Handling.Of(c) : Handling.Of(g, name, c);
        if (Logged.Add(name + "|" + c))
            Plugin.L.LogInfo($"Weapon '{name}' -> {c} ({why}; damage {dmg}, effective range {range:0.#}, rate of fire {rof:0.#}, " +
                             $"magazine {mag}, semi-auto {semi}, projectiles {shots}, pump {pump}, one-handed {oneHanded}, zoom {zoom:0.#}; " +
                             $"recoil {g.MinRecoil:0.##}-{g.MaxRecoil:0.##} gain {g.RecoilGain:0.##} recovery {g.RecoilRecovery:0.##}, " +
                             $"cone {g.moddedConeRadius:0.##}+{g.playerConeRadius:0.##}, this enemy's recoilMod {g.recoilMod:0.##}; " +
                             $"spread limited to {(p.MaxSpreadDeg > 0f ? $"{p.MaxSpreadDeg:0.#} deg" : "nothing")}; " +
                             $"handled like {(p.Handling.Rank == 3 ? "an" : "a")} {p.Handling.Name}, {p.Handling.Rank} of {Handling.All.Length})");
        return p;
    }

    /// <summary>Guns whose stats don't say what they are (the setting WeaponClasses still overrides these).</summary>
    private static WClass? BuiltIn(string name)
    {
        // The SKS: a semi-automatic carbine, fought with like a marksman rifle.
        if (name.Equals("SKS", StringComparison.OrdinalIgnoreCase) || name.StartsWith("SKS ", StringComparison.OrdinalIgnoreCase))
            return WClass.Sniper;
        return null;
    }

    private static WClass? Override(string name)
    {
        var s = Plugin.WeaponClasses.Value;
        if (string.IsNullOrWhiteSpace(s) || string.IsNullOrEmpty(name)) return null;
        foreach (var pair in s.Split(';'))
        {
            int eq = pair.IndexOf('=');
            if (eq <= 0) continue;
            var key = pair.Substring(0, eq).Trim();
            var val = pair.Substring(eq + 1).Trim();
            if (key.Length == 0 || name.IndexOf(key, StringComparison.OrdinalIgnoreCase) < 0) continue;
            if (Enum.TryParse(val, true, out WClass c) && c != WClass.Melee) return c;
        }
        return null;
    }

    private static WeaponProfile Profile(WClass c, bool semi)
    {
        var p = new WeaponProfile { Class = c, Semi = semi };
        switch (c)
        {
            // Settled at their usual distance, the error is about a quarter metre (a torso is ~0.45 m wide) for most
            // guns; it's two to three times that right after peeking out, and grows with distance and movement.
            // Pistols keep a safe distance like rifles (no bounding in, no closing in rooms): only shotguns and SMGs push.
            case WClass.Pistol:
                Set(p, 0.06f, 0.007f, 0.3f, 0.6f, 0.35f, 0.7f, 0.28f, 0.45f, 2, 4, 0.08f, 6f, false); p.Semi = true; break;
            case WClass.SMG:
                Set(p, 0.07f, 0.006f, 0.40f, 0.90f, 0.25f, 0.50f, 0.15f, 0.25f, 3, 5, 0.04f, 4f, true); break;
            case WClass.Shotgun:
                Set(p, 0.05f, 0.005f, 0.2f, 0.3f, 0.40f, 0.75f, 0.60f, 0.90f, 1, 2, 0.04f, 3f, true); p.Semi = true; break;
            case WClass.Rifle:
                Set(p, 0.05f, 0.004f, 0.30f, 0.65f, 0.30f, 0.60f, 0.35f, 0.60f, 2, 4, 0.12f, 6f, false); break;
            case WClass.MachineGun:
                Set(p, 0.09f, 0.0055f, 0.70f, 1.50f, 0.30f, 0.60f, 0.20f, 0.30f, 3, 6, 0.15f, 7f, false); break;
            case WClass.Sniper:
                Set(p, 0.01f, 0.0005f, 0.2f, 0.3f, 0.90f, 1.40f, 1.00f, 1.60f, 1, 1, 0.40f, 10f, false); p.Semi = true; break;
            default:
                Set(p, 0.25f, 0.010f, 0.2f, 0.3f, 2.00f, 3.00f, 2.00f, 3.00f, 1, 1, 0.50f, 12f, false); p.Semi = true; break;
        }
        p.Push = c switch
        {
            WClass.SMG or WClass.Shotgun or WClass.Melee => PushStyle.Aggressive,
            WClass.Rifle or WClass.Pistol => PushStyle.Careful,
            _ => PushStyle.Never,
        };
        // Edge of the cone; a shot lands on average at about 0.6 of it. For shotguns this is where the pattern's centre
        // goes (the pellets spread around it by [Aim] ShotgunPattern); launchers keep their arc.
        p.MaxSpreadDeg = c switch
        {
            WClass.Pistol => 1.6f,
            WClass.SMG => 2.2f,
            WClass.Rifle => 1.4f,
            WClass.MachineGun => 2.2f,
            WClass.Shotgun => 0.8f,
            WClass.Sniper => SniperSpreadDeg,
            _ => 0f,
        };
        return p;
    }

    private static void Set(WeaponProfile p, float baseErr, float perM, float bMin, float bMax, float pMin, float pMax,
        float sMin, float sMax, int shotsMin, int shotsMax, float first, float cqbFloor, bool pusher)
    {
        p.BaseErr = baseErr; p.ErrPerM = perM;
        p.BurstMin = bMin; p.BurstMax = bMax; p.PauseMin = pMin; p.PauseMax = pMax;
        p.SemiMin = sMin; p.SemiMax = sMax; p.SemiShotsMin = shotsMin; p.SemiShotsMax = shotsMax;
        p.FirstShot = first; p.CqbFloor = cqbFloor; p.Pusher = pusher;
    }

    /// <summary>
    /// The distance band for this weapon in this squad's surroundings. In the open each class keeps its own distance;
    /// in close quarters (rooms, corridors) long distances aren't possible, so the band shrinks to the space there is.
    /// </summary>
    /// <param name="pusher">This soldier pushes in (shotgun and SMG users, and the aggressive few of the others).</param>
    public static Band BandFor(WeaponProfile w, TacSquad sq, float currentDist, bool pusher)
    {
        var (min, max) = w.Ranges;
        float ideal = (min + max) * 0.5f;
        // A rifleman or pistol user pushing in (one of the aggressive few, or moving up under its machine gunner's fire)
        // closes to half its usual distances: about 6-17 m with a rifle, 4-10 m with a pistol.
        if (pusher && w.Push == PushStyle.Careful)
        {
            float f = Mathf.Clamp(w.CqbFloor / Mathf.Max(1f, ideal), 0.5f, 1f);
            min *= f;
            max *= f;
            ideal *= f;
        }
        var b = new Band { Ideal = ideal, Min = min, Max = max };
        if (sq != null && sq.Cqb)
        {
            // Close quarters: nobody backs off until the target is really close (no retreating out of the building)...
            b.Min = Mathf.Min(b.Min, w.CqbFloor * (pusher ? 0.75f : 1f));
            // ...and careful ones fight from where they are as long as they can: a corridor can be 30 m long even though
            // its walls are close, so the room size isn't a distance to walk up to. Pushers still close in.
            if (!pusher) b.Ideal = Mathf.Clamp(currentDist, w.CqbFloor, ideal);
        }
        b.Min = Mathf.Max(b.Min, 2.5f);
        return b;
    }
}
