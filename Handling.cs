using System;
using System.Collections.Generic;
using UnityEngine;

namespace EnhancedCombatAI;

/// <summary>
/// How easily a gun is wielded, from pistols (1) to machine guns (7): how well its user keeps up with someone who moves. The heavier the
/// gun, the further its aim falls behind them, the later it follows when they change direction, and the slower it comes round. All of
/// it is easier the closer they are: a fight up close is dangerous, at range it's the ones who keep moving who are safe. Someone who
/// stands still is hit as well with one gun as with another; there only the aim error and the spread count (WeaponProfile).
/// </summary>
internal sealed class Handling
{
    public readonly int Rank;
    public readonly string Name;

    /// <summary>Metres the aim falls behind for every m/s of the target: right in front of the gun, and more with every metre.</summary>
    private readonly float _near, _far;
    /// <summary>How late it follows a change of direction ([Aim] TrackingDelay times this, at 20 m).</summary>
    private readonly float _late;
    /// <summary>How much faster than the game has it the gun comes round to a new target (per second; the game's own is 3.6).</summary>
    public readonly float Swing;
    /// <summary>How fast it can follow a target it's on (degrees a second). Someone running round it 3 m away: 134, sprinting 200.</summary>
    public readonly float Follow;

    private Handling(int rank, string name, float near, float far, float late, float swing, float follow)
    {
        Rank = rank;
        Name = name;
        _near = near;
        _far = far;
        _late = late;
        Swing = swing;
        Follow = follow;
    }

    private static readonly Handling
        Pistol = new(1, "pistol", 0.004f, 0.0020f, 0.70f, 3.0f, 420f),
        Smg = new(2, "SMG", 0.007f, 0.0030f, 0.85f, 2.0f, 360f),
        Rifle = new(3, "assault rifle", 0.012f, 0.0046f, 1.00f, 1.0f, 300f),
        Shotgun = new(4, "shotgun", 0.017f, 0.0060f, 1.15f, 0.5f, 280f),
        Sniper = new(5, "sniper rifle", 0.022f, 0.0090f, 1.40f, 0.0f, 250f),
        Launcher = new(6, "launcher", 0.026f, 0.0110f, 1.55f, 0.0f, 230f),
        MachineGun = new(7, "machine gun", 0.030f, 0.0130f, 1.70f, 0.0f, 210f);

    /// <summary>All of them in order, for the log.</summary>
    public static readonly Handling[] All = { Pistol, Smg, Rifle, Shotgun, Sniper, Launcher, MachineGun };

    /// <summary>
    /// How far (metres) the aim is behind a target that moves across the line of fire, at the most. At a walk it's less than its share,
    /// at a sprint more: 7 m/s is the player's normal run.
    /// </summary>
    public float Behind(float speed, float dist) => speed * Mathf.Clamp(speed / 7f, 0.4f, 1.3f) * (_near + _far * dist);

    /// <summary>How late it follows a change of direction, as a multiple of [Aim] TrackingDelay.</summary>
    public float Late(float dist) => _late * Mathf.Lerp(0.4f, 1.3f, dist / 30f);

    public static Handling Of(WClass c) => c switch
    {
        WClass.Pistol or WClass.Melee => Pistol,
        WClass.SMG => Smg,
        WClass.Shotgun => Shotgun,
        WClass.Sniper => Sniper,
        WClass.Launcher => Launcher,
        WClass.MachineGun => MachineGun,
        _ => Rifle,
    };

    /// <summary>By what the gun is, if it's one of the game's own; else by its class.</summary>
    public static Handling Of(Shoot gun, string name, WClass c)
    {
        try { if (Known.TryGetValue(Prefab(gun.gameObject.name), out var h)) return h; } catch { }
        return Known.TryGetValue(name, out var n) ? n : Of(c);
    }

    /// <summary>"AK74(Clone)" and "AK74 (1)" are an AK74.</summary>
    public static string Prefab(string name)
    {
        int i = name.IndexOf("(Clone)", StringComparison.Ordinal);
        if (i > 0) name = name.Substring(0, i);
        name = name.Trim();
        i = name.LastIndexOf(" (", StringComparison.Ordinal);
        return i > 0 && name.EndsWith(")") && int.TryParse(name.Substring(i + 2, name.Length - i - 3), out _) ? name.Substring(0, i) : name;
    }

    // What the game's own guns are, by prefab name and, where it's another one, the name shown in the game. Nothing in the game says it. A
    // gun's class (Weapons.Classify) comes from its numbers and decides how it's fought with; in the hand some are something else: the
    // PDW 9.0 and the UMP count as rifles there, the PKM too. (The Cheat Menu shows the same types.) The anti-tank rifles weigh more than a
    // machine gun and are listed with them; of a flamethrower only the light nozzle is in the hand.
    private static readonly Dictionary<string, Handling> Known = List(
        (Pistol, new[] { "1911", "M1911", "GB", "Enns GB", "Glock", "Clock", "Makarov", "SuicideMakarov", "mauser1910", "Mauser 1910",
            "ortgies", "P7", "FK Covert", "SOCOMSaveTest", "Mk.23", "Stetchkin", "StetchkinSaveTest", "tokarev", "VAG-72", "Welrod",
            "RussianToploader", "4,2 Lin. Model 3", "TOZ-36", "Unica 6", "Matever 6" }),
        (Smg, new[] { "Dual PP-2000", "Dual PP2000", "JSDF", "Kikan Kenju 9", "Kiparis", "MAC10", "Ingram 10", "MP5_K", "MP5K", "p90",
            "PDW 9.0", "PP90", "PP-90", "pp2000", "PPS-43", "PPSH-41", "rak", "SuperV", "Super V", "TEC", "TEC 9", "UMP", "UMP 45",
            "Veresk", "SR-2 Veresk", "Vladas" }),
        (Rifle, new[] { "AAI ACR", "AAL ACR", "Absolute Dogshit Gun", "Dogshit 747", "AK", "AK Clone", "cutscene AK", "OKO cannon",
            "stoner", "AK74", "APS", "AS Val", "ASM", "AUG", "Enns AUG", "CACR", "Calico", "Helico", "em2", "Rifle No. 9 Mk I", "FALSKS",
            "Fal... SKS?", "Fedorov", "Fedorov Avtomat", "FM FAL", "FM/1961 FAL", "G1 FAL", "L1A1 FAL", "L1A1 joyFAL", "T48 FAL", "G3",
            "G11", "FK G11", "Galil", "Groza", "OC-14 Groza", "KEK Revolver", "KEK Silenced Revolver Rifle", "Lantan", "M16", "M16A2",
            "OICW KE module", "Polon Karibinek", "Karabinek Polon", "steyr_acr", "Enns ACR", "Tantal", "FB Tantal", "TKB-011",
            "TKB-0146", "TKB-022", "TKB-022P", "TKB-059", "TOZ-99", "Type81", "Type 81", "vz58", "Samopal vzor 58" }),
        (Shotgun, new[] { "Auto 5", "Kurt's Bane", "Auto 5 short", "Kurtz Bane", "Communist Party Shotgun", "COWS", "FK COWS",
            "Kiln Gun", "KS23", "KS-23M", "KS23 long Variant", "KS-23", "RMB93", "RMB-93 Lynx", "Spas 12", "SPAS-12", "TOZ34", "TOZ-34",
            "TOZ34 obrez Variant", "TOZ-34 Obrez", "Flamer", "LPO-50", "Meshachs Flamer", "Meshach's LPO-50" }),
        (Sniper, new[] { "SKS", "Mosin Nagant", "Mosin Nagant m91/30", "Type 38", "VSS Vintorez", "VSSK Vychlop", "wa2000",
            "Werther WE2000" }),
        (Launcher, new[] { "Pallad M", "RWGL1", "RWGL1SaveTest", "RPG-7" }),
        (MachineGun, new[] { "Belt Bren", "Kord", "LMG11", "NPC MINIGUN", "pkm", "pkm tank", "SPIDERWEAPON", "RPD", "RPD short Variant",
            "RPD (shortened)", "RPK", "Yugoslav M53", "PTRS", "PTRS 41 (Shortened)", "PTRS Final", "PTRS 41", "Lahti", "Norsupyssy" }));

    private static Dictionary<string, Handling> List(params (Handling How, string[] Guns)[] all)
    {
        var d = new Dictionary<string, Handling>(StringComparer.OrdinalIgnoreCase);
        foreach (var (how, guns) in all)
            foreach (string g in guns) d[g] = how;
        return d;
    }
}

internal sealed partial class TacSoldier
{
    private Quaternion _gunWas;
    private float _gunWasAt = -9f;

    /// <summary>
    /// The game turns every gun after its target at the same, rather slow pace: someone who ran round an enemy right in front of it was
    /// never where the gun pointed, and it didn't get to fire at all. Now the gun goes along with what it aims at, as fast as it can be
    /// swung, and a light one also comes round to a new target sooner. (The CIA agent's does so about twice as fast as the game has it.)
    /// </summary>
    private void TurnGun()
    {
        // From where the game points it too: the gun itself, and within 3 m what it hangs on.
        var pivot = Ec.distanceToTarget < 3f ? Ec.EnemyWeaponPivot : Ec.attachedGunTransform;
        if (!Util.Alive(pivot)) pivot = Ec.EnemyWeaponChestPivot;
        if (!Util.Alive(pivot)) return;
        var to = _look - pivot.position;
        if (to.sqrMagnitude < 0.01f) return;
        float now = Time.time, since = now - _gunWasAt;
        var want = Quaternion.LookRotation(to);
        // (Unity calls two turns less than 0.16 degrees apart the same: at many frames a second it takes a few to get past that.)
        float step = since < 0.1f ? Quaternion.Angle(_gunWas, want) : 0f;
        if (step > 0.2f)
        {
            var along = Quaternion.Slerp(Quaternion.identity, want * Quaternion.Inverse(_gunWas), Mathf.Min(1f, W.Handling.Follow * since / step));
            Ec.lookrot = Quaternion.LookRotation(along * (Ec.lookrot * Vector3.forward));
        }
        if (step > 0.2f || since >= 0.1f)
        {
            _gunWas = want;
            _gunWasAt = now;
        }
        float swing = Agile ? Mathf.Max(W.Handling.Swing, 4f) : W.Handling.Swing;
        if (swing > 0f) Ec.lookrot = Quaternion.Slerp(Ec.lookrot, want, swing * Time.deltaTime);
    }
}
