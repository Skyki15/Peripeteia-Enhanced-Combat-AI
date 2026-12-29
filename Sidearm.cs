using System;
using System.Collections.Generic;
using UnityEngine;

namespace EnhancedCombatAI;

/// <summary>
/// Which gun an NPC with a primary and a pistol holds.
///
/// The game on its own swaps to whichever gun has the most rounds in its magazine whenever the one in hand runs dry
/// (EnemyController.findBestWeapon, called from gunBehaviour), so a full pistol was drawn every time the primary ran
/// out, and a pistol with a bigger magazine than the primary was kept for good. Ammo is endless (reloads are free).
///
/// [Loadout] SidearmWhenPushed, for an NPC carrying a primary and a pistol:
///  - the primary runs dry: findBestWeapon answers "the primary", so the game reloads it (in cover, with the mod's
///    own reload-in-cover);
///  - while it's empty or reloading, its target comes within PushedDistance: it drops the reload and draws the
///    pistol (if that has rounds);
///  - the target is back out past that distance for a few seconds, or the pistol runs dry: it holsters the pistol
///    (topped up again, as if reloaded on the way) and goes back to the primary, which then reloads.
///
/// Always, for a shotgunner carrying a pistol (it fights by the shotgun's distances throughout, see
/// TacSoldier.RoleW):
///  - target within Plugin.ShotgunFireRange: the shotgun - swapped to at once when the target pushes in;
///  - moving up to a cover closer in: the shotgun, ready for when it gets there;
///  - target beyond it and no cover closer in: it stays in its cover with the pistol (the shotgun is
///    topped up in the holster after a few seconds, as if reloaded there);
///  - the shotgun runs dry within range: reloads it, drawing the pistol only when pushed, as above.
/// </summary>
internal static class Sidearm
{
    private sealed class Pair
    {
        public Shoot Primary, Secondary;
        public float ClearSince = -1f; // when the target was last seen to be out of reach
        public float SwappedAt = -10f;
        public float FarSince = -1f;   // shotgunner: since when it has held the pistol at range
    }

    private static readonly Dictionary<IntPtr, Pair> Pairs = new();
    private const float Release = 2f;     // metres past PushedDistance before the push counts as over
    private const float CalmTime = 3f;    // seconds out of reach before going back to the primary
    private const float SwapGap = 1f;     // shotgunner: least time between two swaps that aren't urgent
    private const float ShotgunRefill = 3f; // shotgunner: seconds at range before its holstered shotgun counts as reloaded
    private const float Hysteresis = 2f;  // shotgunner: metres past ShotgunFireRange before it puts the shotgun away
    private static int _logged;

    public static bool On => Plugin.Enabled.Value && Plugin.LoadoutOn.Value && Plugin.SidearmWhenPushed.Value;
    private static bool ShotgunOn => Plugin.Enabled.Value; // always on (no setting): see the summary above

    /// <summary>EnemyController.findBestWeapon prefix: which gun the game should hold when the one in hand is dry.</summary>
    public static bool Choose(EnemyController ec, out Shoot result)
    {
        result = null;
        if (!On && !ShotgunOn) return false;
        var pair = Get(ec);
        if (pair is null) return false;
        var held = ec.attachedGun;
        if (!Util.Alive(held)) return false; // the game's own first pick
        bool onPistol = held.Pointer == pair.Secondary.Pointer;
        var s = Soldier(ec);
        if (ShotgunRole(pair) && s != null)
            // A shotgunner keeps the pistol it holds at range (or when pushed) and reloads it there.
            result = onPistol && (Far(s, true) || Pushed(ec, pair)) ? pair.Secondary : pair.Primary;
        else if (!On) return false;
        else if (onPistol && Pushed(ec, pair) && held.CurrentAmmoCount > 0)
            result = pair.Secondary;
        else
            result = pair.Primary; // stay on the primary (or go back to it): the game reloads it
        ec.usedUpGuns = false;
        return true;
    }

    /// <summary>gunBehaviour prefix (attacking NPCs): which of its two guns it should have in its hands now.</summary>
    public static void Tick(EnemyController ec)
    {
        var s = Soldier(ec);
        if (!On && !ShotgunOn)
        {
            if (s != null) s.RoleW = null;
            return;
        }
        var pair = Get(ec);
        bool shotgunner = pair is not null && ShotgunRole(pair);
        if (s != null) s.RoleW = shotgunner ? Weapons.Get(pair.Primary) : null;
        if (pair is null) return;
        var held = ec.attachedGun;
        if (!Util.Alive(held)) return;
        if (shotgunner && s != null)
        {
            ShotgunTick(ec, pair, s, held);
            return;
        }
        if (!On) return;
        bool pushed = Pushed(ec, pair);

        if (held.Pointer == pair.Primary.Pointer)
        {
            bool empty = held.CurrentAmmoCount <= 0 || ec.reloadin || held.reloading;
            if (!empty || !pushed || pair.Secondary.CurrentAmmoCount <= 0) return;
            if (held.CurrentAmmoCount <= 0) s?.RanDry();
            Swap(ec, pair, held, pair.Secondary, false);
            Log($"Sidearm: '{Name(ec)}' was reloading with you {Distance(ec):F1} m away: draws its pistol.");
            return;
        }
        if (held.Pointer != pair.Secondary.Pointer) return;
        bool calm = pair.ClearSince >= 0f && Time.time - pair.ClearSince >= CalmTime;
        if (!calm && held.CurrentAmmoCount > 0) return;
        Swap(ec, pair, held, pair.Primary, false); // the primary (still empty) reloads next
        Log($"Sidearm: '{Name(ec)}' holsters its pistol and goes back to its primary ({(calm ? "you backed off" : "pistol empty")}).");
    }

    private static void ShotgunTick(EnemyController ec, Pair pair, TacSoldier s, Shoot held)
    {
        bool onShotgun = held.Pointer == pair.Primary.Pointer;
        bool onPistol = held.Pointer == pair.Secondary.Pointer;
        if (!onShotgun && !onPistol) return;
        float now = Time.time;
        bool far = Far(s, onPistol);
        bool pushed = Pushed(ec, pair);

        // At range with the pistol out: after a while the shotgun in the holster counts as reloaded.
        if (onPistol && far)
        {
            if (pair.FarSince < 0f) pair.FarSince = now;
            else if (now - pair.FarSince >= ShotgunRefill && pair.Primary.CurrentAmmoCount < pair.Primary.AmmoCount)
                pair.Primary.CurrentAmmoCount = pair.Primary.AmmoCount;
        }
        else pair.FarSince = -1f;

        bool shotgunReady = pair.Primary.CurrentAmmoCount > 0 && !(onShotgun && (ec.reloadin || held.reloading));
        Shoot want;
        string why;
        bool urgent = false;
        if (s.Advancing)
        {
            want = pair.Primary;
            why = "moves up to cover closer in";
        }
        else if (far)
        {
            want = pair.Secondary.CurrentAmmoCount > 0 || onPistol ? pair.Secondary : pair.Primary;
            why = $"you're {s.Dist:F0} m away, out of shotgun range";
        }
        else if (shotgunReady)
        {
            want = pair.Primary;
            urgent = onPistol; // pushed in on: the shotgun comes out at once
            why = $"you came within shotgun range ({s.Dist:F0} m)";
        }
        else if (onPistol)
        {
            // Within range with an empty shotgun: the pistol while pushed, the shotgun (to reload) once it's calm.
            bool calm = pair.ClearSince >= 0f && now - pair.ClearSince >= CalmTime;
            want = !calm && held.CurrentAmmoCount > 0 ? pair.Secondary : pair.Primary;
            why = "its shotgun is empty and you backed off";
        }
        else
        {
            want = pushed && pair.Secondary.CurrentAmmoCount > 0 ? pair.Secondary : pair.Primary;
            why = $"was reloading its shotgun with you {s.Dist:F1} m away";
        }

        if (want.Pointer == held.Pointer) return;
        if (!urgent && now - pair.SwappedAt < SwapGap) return;
        Swap(ec, pair, held, want, onShotgun && far);
        Log($"Shotgunner: '{Name(ec)}' {(want.Pointer == pair.Primary.Pointer ? "takes its shotgun" : "draws its pistol")}: {why}.");
    }

    /// <summary>Puts the gun in hand away and takes the other one.</summary>
    private static void Swap(EnemyController ec, Pair pair, Shoot held, Shoot want, bool topUpHeld)
    {
        ec.reloadin = false;
        held.reloading = false;
        ec.attachGun(want.gameObject);
        pair.SwappedAt = Time.time;
        bool pistol = held.Pointer == pair.Secondary.Pointer;
        // The pistol is reloaded on the way into the holster (and a shotgun put away at range, see ShotgunTick).
        if (pistol || topUpHeld) held.CurrentAmmoCount = held.AmmoCount;
        // The gun put away goes on a holster where it can be seen: the pistol on a thigh, a long gun on the back
        // (or out of sight in the inventory when that holster is taken).
        var info = held.itemInfo;
        if (Util.Alive(info)) Loadout.Holster(ec, info);
    }

    /// <summary>Beyond the shotgun's reach (2 m further before it puts the shotgun away than before it takes it back).</summary>
    private static bool Far(TacSoldier s, bool onPistol) =>
        s.Dist > Plugin.ShotgunFireRange + (onPistol ? 0f : Hysteresis);

    private static bool ShotgunRole(Pair pair) => ShotgunOn && Weapons.Get(pair.Primary).Class == WClass.Shotgun;

    private static TacSoldier Soldier(EnemyController ec) =>
        Director.Soldiers.TryGetValue(ec.Pointer, out var s) && s.Usable ? s : null;

    /// <summary>The NPC's primary and pistol, if it carries both.</summary>
    private static Pair Get(EnemyController ec)
    {
        if (Pairs.TryGetValue(ec.Pointer, out var p) && Owns(ec, p.Primary) && Owns(ec, p.Secondary)) return p;
        Shoot primary = null, secondary = null;
        void Consider(Shoot g)
        {
            if (!Weapons.IsRealGun(g)) return; // not batons, bayonets and the like
            if (!Owns(ec, g)) return;          // taken by the player (or lying on the floor): not this NPC's any more
            if (Weapons.Get(g).Class == WClass.Pistol) secondary ??= g;
            else primary ??= g;
        }
        Consider(ec.attachedGun);
        var inv = ec.inv;
        var items = Util.Alive(inv) ? inv.objectsContained : null;
        if (items is not null)
            for (int i = 0; i < items.Count; i++)
                if (Util.Alive(items[i])) Consider(items[i].shootScript);
        if (primary is null || secondary is null)
        {
            Pairs.Remove(ec.Pointer);
            return null;
        }
        p = new Pair { Primary = primary, Secondary = secondary };
        Pairs[ec.Pointer] = p;
        if (Pairs.Count > 400) Pairs.Clear();
        return p;
    }

    /// <summary>
    /// The gun is still on this NPC: in its hands, on its holster, or put away by the game (moved 10 km up, out of sight).
    /// A gun the player picked up stays in the NPC's inventory list, and drawing it would pull it out of the player's hands.
    /// </summary>
    private static bool Owns(EnemyController ec, Shoot g)
    {
        if (!Util.Alive(g)) return false;
        var t = g.transform;
        if (t.IsChildOf(ec.transform)) return true;
        return t.position.y - ec.transform.position.y > 5000f;
    }

    /// <summary>Its target within PushedDistance (out of it only past PushedDistance + Release).</summary>
    private static bool Pushed(EnemyController ec, Pair pair)
    {
        float d = Distance(ec);
        float near = Math.Max(1f, Plugin.PushedDistance.Value);
        if (d <= near)
        {
            pair.ClearSince = -1f;
            return true;
        }
        if (d > near + Release)
        {
            if (pair.ClearSince < 0f) pair.ClearSince = Time.time;
            return false;
        }
        return pair.ClearSince < 0f; // in between: as it was
    }

    private static float Distance(EnemyController ec)
    {
        var t = ec.currentTarget;
        if (!Util.Alive(t)) return float.MaxValue;
        return (t.position - ec.transform.position).magnitude;
    }

    private static string Name(EnemyController ec)
    {
        try { return ec.gameObject.name; }
        catch { return "?"; }
    }

    private static void Log(string line)
    {
        if (_logged++ < 60) Plugin.L.LogInfo(line);
    }
}
