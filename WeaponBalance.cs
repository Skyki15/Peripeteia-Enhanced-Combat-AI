using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace EnhancedCombatAI;

/// <summary>
/// One fixed damage for every kind of ammo, whichever gun fires it (the user's wish, 2026-12-31: a KS-23M did 1000 a shell and killed
/// Iskander with two). In the game damage and pellets belong to the gun, not to the ammo, so shotguns with the same shell fired 7, 10 or
/// 15 pellets for 105 to 250 damage, and the same rifle round did 30 out of a PKM and 50 out of a Mosin.
/// Shells: 12 gauge 9 pellets, 23x75 20 pellets, 10 damage each (the user's numbers). Bullets: see <see cref="Bullets"/>.
///
/// The numbers go into the gun itself (Shoot.DMG, Shoot.ShotNumber), so they're the same whoever fires it and whatever it hits. The game
/// never writes or saves them: a save stays as it is, and without the mod every gun has its old damage again.
///
/// Shoot.Fire adds the gun's recoil (Shoot.RecoilGain) once for every pellet. Set does that number over, so the whole shell kicks as before.
/// </summary>
internal static class WeaponBalance
{
    // The game's ammo numbers (ammobox.ammoNumber).
    private const int Gauge12 = 5, Anti145 = 15, KilnShell = 20, Shot23 = 28, Anti20 = 34;

    public const int Pellets12 = 9, Damage12 = 10;  // = 90 to the body
    public const int Pellets23 = 20, Damage23 = 10; // = 200

    /// <summary>
    /// The damage of one bullet, by the ammo's number. In the order of the real muzzle energies (in joules, behind each), with a little
    /// more for wide, heavy bullets. An enemy has 100 health. Ammo that isn't here (grenades, fuel, blanks, the APS's darts) stays.
    /// </summary>
    private static readonly Dictionary<int, int> Bullets = new()
    {
        [8] = 10,       // .22 Long Rifle: 190
        [2] = 15,       // 9x18: 290
        [10] = 15,      // 8 mm Nagant: 160 to 390
        [16] = 18,      // 9x19: 460
        [24] = 18,      // 5.7x28: 540
        [25] = 18,      // 7.62 caseless (VAG-72): not known, as in the game
        [17] = 20,      // .45 ACP: 500
        [35] = 20,      // .44 Russian: 440
        [29] = 20,      // 7.62x25: up to 880
        [26] = 20,      // .30 telescoping (the silenced revolver rifle): about 500, slower than sound
        [22] = 20,      // 5.56 flechette: 670
        [3] = 25,       // 9x39: 680 to 960, 16 g
        [14] = 25,      // 5.45x39: 1430
        [23] = 25,      // 4.73x33 caseless: 1400
        [13] = 28,      // 5.56x45: 1620
        [1] = 30,       // 7.62x39: 2060
        [27] = 30,      // 7x41 Marszyt: not known, taken for a round like the 7.62x39
        [30] = 40,      // .44 Magnum: 1350, 16 g
        [32] = 40,      // 6.5x50SR: 2670
        [18] = 40,      // .280 British: 2740
        [6] = 50,       // 7.62x51: 3400 to 4060
        [12] = 50,      // 7.62x54R: 3680
        [19] = 50,      // 8 mm Mauser: 3950
        [4] = 60,       // 12.7x55: 2100 to 3300, 48 to 76 g
        [36] = 100,     // .50 BMG: 17900
        [Anti145] = 500, // 14.5x114: 33200
        [Anti20] = 500, // 20x138B: 47000
    };

    /// <summary>What one shot of a gun is to be: its pellets and the damage of each. The same numbers back = it stays as it is.</summary>
    /// <param name="ammo">the kind of ammo it takes, -1 if it takes several</param>
    public static (int Pellets, int Damage) Of(int ammo, int pellets, int damage)
    {
        if (damage <= 0) return (pellets, damage); // a blade
        if (pellets > 1)
            switch (ammo)
            {
                case Gauge12: return (Pellets12, Damage12);
                case Shot23: return (Pellets23, Damage23); // KS-23M, KS-23: 5 x 200
                case KilnShell: return (100, 5);  // Kiln Gun: 100 x 40
            }
        // Several barrels at once (TKB-059, Dual PP2000): that many bullets.
        return (pellets, Bullets.TryGetValue(ammo, out int bullet) ? bullet : damage);
    }

    private static readonly Dictionary<string, int> Before = new(); // by the gun's prefab
    private static int _scene = -1;

    /// <summary>Shoot.onStart postfix: a gun has come into the level (in someone's hands, on the ground, out of the inventory).</summary>
    public static void Started(Shoot gun)
    {
        if (!Plugin.Enabled.Value) return;
        Templates();
        Set(gun);
    }

    /// <summary>
    /// The guns' templates too, once a level: what shows a gun's numbers without a real one in the level (the Cheat Menu) reads them there.
    /// </summary>
    private static void Templates()
    {
        int scene = SceneManager.GetActiveScene().handle; // another one every time a level loads
        if (scene == _scene) return;
        _scene = scene;
        int guns = 0, changed = 0;
        foreach (var obj in Resources.FindObjectsOfTypeAll(Il2CppType.Of<Shoot>()))
        {
            var gun = obj?.TryCast<Shoot>();
            if (!Util.Alive(gun)) continue;
            guns++;
            if (Set(gun)) changed++;
        }
        if (changed > 0) Plugin.L.LogInfo($"[weapon balance] {changed} of {guns} guns in memory have new damage.");
    }

    private static bool Set(Shoot gun)
    {
        if (!Util.Alive(gun)) return false;
        string name = Handling.Prefab(gun.gameObject.name);
        int pellets = gun.ShotNumber, damage = gun.DMG;
        var (p, d) = Of(Ammo(gun), pellets, damage);
        if (p == pellets && d == damage) return false;
        if (p != pellets) gun.RecoilGain *= (float)pellets / p;
        gun.ShotNumber = p;
        gun.DMG = d;
        if (Before.TryAdd(name, damage)) Plugin.L.LogInfo($"[weapon balance] '{name}': {Say(pellets, damage)} -> {Say(p, d)}.");
        return true;
    }

    /// <summary>
    /// The damage the gun has in the base game. What enemies make of a gun (a submachine gun or a rifle, how much it pins them down) goes
    /// by this one, so new numbers here don't change how they fight.
    /// </summary>
    public static int OwnDamage(Shoot gun) =>
        Before.TryGetValue(Handling.Prefab(gun.gameObject.name), out int damage) ? damage : gun.DMG;

    private static string Say(int pellets, int damage) => pellets > 1 ? $"{pellets} pellets x {damage} = {pellets * damage}" : $"{damage}";

    /// <summary>The number of the ammo it takes; -1 if there is none, or more than one kind.</summary>
    private static int Ammo(Shoot gun)
    {
        var types = gun.MagazineTypes;
        if (types is null) return -1;
        int ammo = -1;
        for (int i = 0; i < types.Length; i++)
        {
            var box = types[i];
            if (!Util.Alive(box)) continue;
            if (ammo >= 0 && box.ammoNumber != ammo) return -1;
            ammo = box.ammoNumber;
        }
        return ammo;
    }
}
