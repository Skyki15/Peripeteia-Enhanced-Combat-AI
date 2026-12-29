using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace EnhancedCombatAI;

/// <summary>
/// [Loadout] Every armed NPC carries a primary (assault rifle, sniper rifle, SMG, shotgun or machine gun) and a
/// secondary (one fixed pistol, SecondaryPistol).
///
/// How the game arms its NPCs: an NPC's inventory (EnemyController.inv, an EnemyInventory, which is a game
/// container) holds the guns it carries; findBestWeapon picks the one with the most ammo in it, and gunBehaviour,
/// when the gun in hand runs dry, draws another with ammo (attachGun puts the empty one away in the inventory) or
/// else reloads. So a second gun only has to be in that inventory to be used.
///
/// A couple of seconds after an NPC has started (time for a loaded save to put its own things back), its guns are
/// counted, the gun in hand and those in its inventory:
///  - no pistol: the secondary pistol is made, added to its inventory and hung on a free holster point
///    (EnemyController.GunPoints), where it can be seen and stolen like the game's own holstered guns;
///  - no primary: one is made at random from the PrimaryWeapons (low-tier guns: AK, TOZ, Mosin, SKS, 9x18 SMGs), put in its hands
///    (attachGun), which puts the pistol it held away, and that pistol is hung on a holster point.
/// The new guns are full. Only NPCs with a gun in their hands are armed: NPCs without any gun (traders, civilians),
/// with only a cigarette or nothing in their hands (guns in their inventory are loot), and scripted characters
/// whose gun the game keeps hidden until a scene brings it out (ScriptedGun) are left alone, and so are traders and
/// barmen (Trader: their inventory is a shop's stock). Each NPC is armed once; a
/// saved game keeps what they carry, so they aren't armed twice, but not where they carry it (see HangBack).
///
/// The Topielecs are the exception: whatever one has in its hands is swapped for an FK COWS, and it carries nothing else
/// (since 2026-12-29, because they fight at close quarters). The Impalers' Mosin with its bayonet is swapped too.
/// </summary>
internal static class Loadout
{
    private struct Pending
    {
        public EnemyController Ec;
        public float At;
    }

    private static readonly List<Pending> Queue = new();
    // By instance id, not by address: an NPC of the next level can get the address of one that's gone.
    private static readonly HashSet<int> Done = new();
    private static readonly List<GameObject> Primaries = new();
    private static readonly List<GameObject> Replacements = new(); // for excluded guns (ExcludeReplacements)
    private static GameObject _pistol, _cows;
    private const string Cows = "COWS"; // its prefab; "FK COWS" in the game
    private static string _catalogScene, _catalogFor;
    private static int _logged, _unbanLogged;
    private const float Delay = 2.5f;

    // Every NPC seen, checked each second for an excluded gun in its hands (1.19.1): one whose gun the game hid at
    // first (a Topielec in the water), a gun a loaded save put back, or one it drew later is swapped once it shows.
    private static readonly List<EnemyController> Watch = new();
    private static readonly HashSet<int> Watched = new(), Kept = new(); // by instance id too
    private static float _nextWatch;

    /// <summary>EnemyController.onStart / onLoad postfix.</summary>
    public static void Started(EnemyController ec)
    {
        if (ec is null) return;
        if (Plugin.Enabled.Value) Fresh.Add(new Pending { Ec = ec, At = 0f });
        if (!Plugin.LoadoutOn.Value) return;
        int id = ec.GetInstanceID();
        if (Watched.Add(id)) Watch.Add(ec);
        if (Done.Contains(id))
        {
            LoadoutDiag.AfterLoad(ec); // with LogDecisions on: what a loaded save left it carrying
            return;
        }
        Queue.Add(new Pending { Ec = ec, At = Time.time + Delay });
    }

    /// <summary>From the director, every frame: arm the NPCs whose wait is over.</summary>
    public static void Tick(float now)
    {
        if (Fresh.Count > 0) HangBack(now);
        if (!Plugin.LoadoutOn.Value) return;
        try { CheckOwners(now); }
        catch (Exception e) { Util.Warn("loadout-owners", e); }
        try { CheckExcluded(now); }
        catch (Exception e) { Util.Warn("loadout-excluded", e); }
        if (Queue.Count == 0) return;
        for (int i = Queue.Count - 1; i >= 0; i--)
        {
            var p = Queue[i];
            if (now < p.At) continue;
            Queue.RemoveAt(i);
            if (!Util.Alive(p.Ec) || !Done.Add(p.Ec.GetInstanceID())) continue;
            try { Arm(p.Ec); }
            catch (Exception e) { Util.Warn("loadout", e); }
        }
    }

    private static void Arm(EnemyController ec)
    {
        var hp = ec.health;
        if (Util.Alive(hp) && hp.dead) return;
        var inv = ec.inv;
        if (!Util.Alive(inv)) return;
        if (Trader(ec, inv))
        {
            Log($"Loadout: '{Name(ec)}' left as it is: a trader (its inventory is a shop).");
            return;
        }
        if (ScriptedGun(ec, out string why))
        {
            Log($"Loadout: '{Name(ec)}' left as it is: {why}.");
            return;
        }

        // Guns in the Exclude setting it spawned with: swapped for another (1.19.0).
        if (Util.Alive(ec.attachedGun) && Swaps(ec, ec.attachedGun)) Unban(ec, inv);

        // What it carries now: the gun in hand and the guns in its inventory.
        bool primary = false, pistol = false;
        int guns = 0;
        Shoot held = Util.Alive(ec.attachedGun) ? ec.attachedGun : null;
        if (held is not null && Weapons.IsRealGun(held))
        {
            guns++;
            if (IsPistol(held)) pistol = true; else primary = true;
        }
        var items = inv.objectsContained;
        if (items is not null)
        {
            for (int i = 0; i < items.Count; i++)
            {
                var it = items[i];
                if (!Util.Alive(it)) continue;
                var g = it.shootScript;
                if (!Weapons.IsRealGun(g) || (held is not null && g.Pointer == held.Pointer)) continue;
                guns++;
                if (IsPistol(g)) pistol = true; else primary = true;
            }
        }
        if (guns == 0) return; // unarmed: a trader or a civilian
        // Nothing in its hands, or something that isn't a gun (a cigarette...): a guard on a break, a station
        // dweller, a trader. Guns it only carries in its inventory are loot, so it isn't armed by the mod.
        if (held is null || !Weapons.IsRealGun(held))
        {
            Log($"Loadout: '{Name(ec)}' left as it is: no gun in its hands" +
                (held is not null && Util.Alive(held.itemInfo) ? $" (holding '{Label(held.itemInfo)}')." : "."));
            return;
        }
        // Caught stealing one of its guns (the game's own check: you're seen taking a gun it owns), it turns hostile
        // instead of only looking round (EnemyController.hatesThieves, read in Interaction.Interact).
        ec.hatesThieves = true;
        if (Armed.Count < 500) Armed.Add(ec);
        LoadoutDiag.Holsters(ec);
        if ((primary && pistol) || Drowned(ec)) return;

        Catalog();
        string who = Name(ec);
        var exclude = ExcludeList();

        if (!pistol)
        {
            if (!Util.Alive(_pistol))
            {
                Log($"Loadout: no pistol named '{Plugin.SecondaryPistol.Value}' in the game's items; '{who}' keeps only its primary.");
            }
            else if (!Allowed(_pistol, exclude, who))
            {
                Log($"Loadout: '{who}' keeps only its primary: the pistol '{_pistol.name}' is excluded for it.");
            }
            else
            {
                var gun = Make(_pistol, ec);
                if (gun is not null)
                {
                    inv.addItem(gun);
                    Holster(ec, gun);
                    LoadoutDiag.Added(ec, gun, "secondary");
                    Log($"Loadout: '{who}' gets a '{Label(gun)} [{_pistol.name}]' as its secondary.");
                }
            }
        }
        if (!primary)
        {
            if (Primaries.Count == 0)
            {
                Log("Loadout: none of the game's guns match the PrimaryWeapons setting; NPCs keep their pistols only.");
                return;
            }
            var prefab = Pick(Primaries, exclude, who);
            if (prefab is null)
            {
                Log($"Loadout: '{who}' keeps only its pistol: every primary is excluded for it.");
                return;
            }
            var gun = Make(prefab, ec);
            if (gun is null) return;
            var before = held;
            ec.attachGun(gun.gameObject); // in her hands; the pistol goes into the inventory
            LoadoutDiag.Added(ec, gun, "primary");
            if (before is not null && Util.Alive(before) && Util.Alive(before.itemInfo)) Holster(ec, before.itemInfo);
            Log($"Loadout: '{who}' gets a '{Label(gun)}' as its primary" + (before is not null ? $" and holsters its '{Label(before.itemInfo)}'." : "."));
        }
    }

    /// <summary>Once a second: NPCs that were armed (or skipped) with an excluded gun now showing in their hands.</summary>
    private static void CheckExcluded(float now)
    {
        if (now < _nextWatch || Watch.Count == 0) return;
        _nextWatch = now + 1f;
        var exclude = ExcludeList();
        for (int i = Watch.Count - 1; i >= 0; i--)
        {
            var ec = Watch[i];
            if (!Util.Alive(ec))
            {
                Watch.RemoveAt(i);
                continue;
            }
            int id = ec.GetInstanceID();
            if (!Done.Contains(id) || Kept.Contains(id)) continue; // not armed yet / nothing to swap in
            var hp = ec.health;
            if (Util.Alive(hp) && (hp.dead || hp.unconcious)) continue;
            var held = ec.attachedGun;
            if (!Util.Alive(held) || !held.gameObject.activeInHierarchy || !ec.gameObject.activeInHierarchy) continue;
            var item = Util.Alive(held.itemInfo) ? held.itemInfo : held.GetComponent<ItemInfo>();
            if (!Util.Alive(item) || !Swaps(ec, held) || !Wrong(ec, item, exclude)) continue;
            var inv = ec.inv;
            if (!Util.Alive(inv) || Trader(ec, inv) || Scripted(ec)) continue;
            Unban(ec, inv);
        }
    }

    /// <summary>A scripted character (NPCForceAnims holds its gun): its gun is left to the game's script.</summary>
    private static bool Scripted(EnemyController ec)
    {
        foreach (var fa in Body(ec).GetComponentsInChildren<NPCForceAnims>(true))
        {
            if (!Util.Alive(fa) || !Util.Alive(fa.gun)) continue;
            var c = fa.controller;
            if (!Util.Alive(c) || c.Pointer == ec.Pointer) return true;
        }
        return false;
    }

    private static void UnbanLog(string line)
    {
        if (_unbanLogged >= 200) return;
        _unbanLogged++;
        Plugin.L.LogInfo(line);
    }

    /// <summary>
    /// Takes away the guns in the Exclude setting an armed NPC spawned with: a pistol in its hands is swapped for the
    /// SecondaryPistol, a long gun (or a pistol whose replacement is excluded for this NPC too) for a random one from
    /// ExcludeReplacements (the assault rifles; PrimaryWeapons if none of those will do). One in its inventory or on a
    /// holster point is removed (the counting after this adds what's then missing). It's never given a gun that's
    /// excluded for it; with nothing to swap in, it keeps its own.
    /// </summary>
    private static void Unban(EnemyController ec, EnemyInventory inv)
    {
        var exclude = ExcludeList();
        string who = Name(ec);

        var held = ec.attachedGun;
        var heldItem = Util.Alive(held.itemInfo) ? held.itemInfo : held.GetComponent<ItemInfo>();
        if (Util.Alive(heldItem) && Wrong(ec, heldItem, exclude))
        {
            Catalog();
            var prefab = Drowned(ec) ? _cows
                : IsPistol(held) && Allowed(_pistol, exclude, who) ? _pistol
                : Pick(Replacements, exclude, who) ?? Pick(Primaries, exclude, who);
            var gun = prefab is not null ? Make(prefab, ec) : null;
            if (gun is null)
            {
                Kept.Add(ec.GetInstanceID());
                UnbanLog($"Loadout: '{who}' keeps its '{Label(heldItem)}' (not for it): no other gun to give it.");
            }
            else
            {
                ec.attachGun(gun.gameObject); // the excluded one goes into its inventory, then away below
                LoadoutDiag.Added(ec, gun, "replacement");
                UnbanLog($"Loadout: '{who}' had a '{Label(heldItem)}' (not for it) and gets a '{Label(gun)}' instead.");
            }
        }

        // The excluded guns now in its inventory or on its holster points.
        var drop = new List<ItemInfo>();
        var items = inv.objectsContained;
        if (items is not null)
            for (int i = 0; i < items.Count; i++)
            {
                var it = items[i];
                if (Util.Alive(it) && Swaps(ec, GunOf(it)) && Wrong(ec, it, exclude)) drop.Add(it);
            }
        var points = ec.GunPoints;
        if (points is not null)
            for (int i = 0; i < points.Length; i++)
            {
                if (!Util.Alive(points[i])) continue;
                var it = points[i].GetComponentInChildren<ItemInfo>();
                if (Util.Alive(it) && Swaps(ec, GunOf(it)) && Wrong(ec, it, exclude) && !drop.Exists(d => d.Pointer == it.Pointer))
                    drop.Add(it);
            }
        var inHand = ec.attachedGun;
        foreach (var it in drop)
        {
            if (Util.Alive(inHand) && GunOf(it)?.Pointer == inHand.Pointer) continue; // nothing to swap in: kept
            if (InInventory(inv, it))
                try { inv.removeItem(it); }
                catch (Exception e) { Util.Warn("loadout-unban", e); }
            UnbanLog($"Loadout: '{who}' carried a '{Label(it)}' (not for it); taken away.");
            Object.Destroy(it.gameObject);
        }
    }

    /// <summary>A Topielec, and there's an FK COWS in the game's items (Exclude can take it away: then it's armed like everyone).</summary>
    private static bool Drowned(EnemyController ec)
    {
        if (!Topielec.Fits(Name(ec), ec.CharacterName ?? "")) return false;
        Catalog();
        return Util.Alive(_cows);
    }

    /// <summary>A gun, or an Impaler's bayonet (to the game a gun without damage): something that can be swapped or taken away here.</summary>
    private static bool Swaps(EnemyController ec, Shoot gun) => Weapons.IsRealGun(gun) || (Weapons.IsBlade(gun) && Drowned(ec));

    /// <summary>
    /// The game's own script on an Impaler (wardencontroller) runs its bayonet: the charge, and what becomes of it when he dies.
    /// With another gun in his hands it finds nothing it needs and stops with an error in every step. So it's switched off then.
    /// </summary>
    public static bool NoBayonet(wardencontroller script, EnemyController ec)
    {
        if (!script.swordsman) return false;
        var held = ec.attachedGun;
        bool none = !Util.Alive(held);
        if (none ? Util.Alive(script.gun) : !Weapons.IsRealGun(held)) return false; // (Iskander and his sword too)
        if (!Topielec.Fits(Name(ec), ec.CharacterName ?? "")) return false;
        if (none) return true; // nothing in his hands (yet)
        script.enabled = false;
        Util.InfoOnce("no-bayonet", $"Loadout: '{Name(ec)}' has no bayonet any more: the game's script for it is off.");
        return true;
    }

    /// <summary>A gun this NPC shouldn't carry: for a Topielec every one but the FK COWS, for the others those in the Exclude setting.</summary>
    private static bool Wrong(EnemyController ec, ItemInfo ii, List<string> exclude) =>
        Drowned(ec) ? !IsCows(ii) : exclude.Count > 0 && Banned(ii, exclude, Name(ec));

    private static bool IsCows(ItemInfo ii) =>
        ii.gameObject.name.Replace("(Clone)", "").Trim().Equals(Cows, StringComparison.OrdinalIgnoreCase) || Label(ii).IndexOf(Cows, StringComparison.OrdinalIgnoreCase) >= 0;

    /// <summary>May this NPC be given that gun: it's there, and not excluded for it.</summary>
    private static bool Allowed(GameObject prefab, List<string> exclude, string enemy)
    {
        if (!Util.Alive(prefab)) return false;
        var item = prefab.GetComponent<ItemInfo>();
        return Util.Alive(item) && !Banned(item, exclude, enemy);
    }

    /// <summary>A random gun of these that this NPC may be given (null: there is none).</summary>
    private static GameObject Pick(List<GameObject> guns, List<string> exclude, string enemy)
    {
        var fit = guns.FindAll(g => Allowed(g, exclude, enemy));
        return fit.Count > 0 ? fit[UnityEngine.Random.Range(0, fit.Count)] : null;
    }

    /// <summary>
    /// The Exclude setting: comma separated, part of the item name or [Prefab] for exactly that prefab; "Enemy=gun"
    /// excludes the gun only for enemies whose name has that in it (Impaler Topielec=[Mosin Nagant]).
    /// </summary>
    private static List<string> ExcludeList()
    {
        var list = new List<string>();
        foreach (var part in Plugin.LoadoutExclude.Value.Split(','))
            if (part.Trim().Length > 0) list.Add(part.Trim());
        return list;
    }

    /// <summary>Whether the gun is excluded (for this enemy; null = only the entries for every enemy count).</summary>
    private static bool Banned(ItemInfo ii, List<string> exclude, string enemy = null)
    {
        string label = Label(ii);
        string prefab = ii.gameObject.name.Replace("(Clone)", "").Trim();
        foreach (var entry in exclude)
        {
            string x = entry;
            int eq = x.IndexOf('=');
            if (eq >= 0)
            {
                string who = x.Substring(0, eq).Trim();
                x = x.Substring(eq + 1).Trim();
                if (enemy is null || who.Length == 0 || enemy.IndexOf(who, StringComparison.OrdinalIgnoreCase) < 0) continue;
            }
            if (x.Length == 0) continue;
            bool hit = x.Length > 2 && x[0] == '[' && x[x.Length - 1] == ']'
                ? prefab.Equals(x.Substring(1, x.Length - 2).Trim(), StringComparison.OrdinalIgnoreCase)
                : label.IndexOf(x, StringComparison.OrdinalIgnoreCase) >= 0;
            if (hit) return true;
        }
        return false;
    }

    private static readonly HashSet<int> ShopContainers = new(); // by instance id
    private static int _shopsScene;

    /// <summary>
    /// Traders and barmen (the barman in the chasm level got a rifle): the game's shop script sells what is in its
    /// wareContainer, a container marked isShop, which is the trader's inventory. Guns in there are wares, not the
    /// trader's own weapons, and the Makarov would have gone into the stock.
    /// </summary>
    private static bool Trader(EnemyController ec, EnemyInventory inv)
    {
        try { if (inv.isShop) return true; } catch { }
        foreach (var sh in Body(ec).GetComponentsInChildren<shop>(true))
            if (Util.Alive(sh)) return true;
        int scene = SceneManager.GetActiveScene().handle; // another one every time a level loads
        if (_shopsScene != scene)
        {
            _shopsScene = scene;
            ShopContainers.Clear();
            try
            {
                foreach (var obj in Resources.FindObjectsOfTypeAll(Il2CppType.Of<shop>()))
                {
                    var sh = obj?.TryCast<shop>();
                    if (Util.Alive(sh) && Util.Alive(sh.wareContainer)) ShopContainers.Add(sh.wareContainer.GetInstanceID());
                }
            }
            catch (Exception e) { Util.Warn("loadout-shops", e); }
        }
        return ShopContainers.Contains(inv.GetInstanceID());
    }

    /// <summary>
    /// Scripted characters whose gun the game keeps hidden until a scene calls for it, like Jakub (memorial tower
    /// level), who only smokes until a conversation goes wrong: NPCForceAnims plays the idle and holds the NPC's gun
    /// (NPCForceAnims.gun) switched off, then switches it on with the armed animations when the NPC turns hostile
    /// (FixedUpdate). Arming such an NPC put a second gun in its hands next to the one the script brings out, so
    /// they keep exactly what the game gave them. Same for any NPC whose gun in hand is switched off.
    /// </summary>
    private static bool ScriptedGun(EnemyController ec, out string why)
    {
        why = null;
        foreach (var fa in Body(ec).GetComponentsInChildren<NPCForceAnims>(true))
        {
            if (!Util.Alive(fa) || !Util.Alive(fa.gun)) continue;
            var c = fa.controller;
            if (Util.Alive(c) && c.Pointer != ec.Pointer) continue;
            why = "a scripted character whose gun the game brings out itself";
            return true;
        }
        var held = ec.attachedGun;
        if (Util.Alive(held) && ec.gameObject.activeInHierarchy && !held.gameObject.activeInHierarchy)
        {
            why = "its gun is hidden by the game for now";
            return true;
        }
        return false;
    }

    /// <summary>
    /// The NPC's own object: the highest parent of its EnemyController that holds no other NPC. Levels group their
    /// NPCs under shared parents, so transform.root is often the whole group: searching from there found the bar's
    /// shop or a scripted NPC's idle and left every NPC of the level without its extra gun (1.18.5 - 1.18.7).
    /// </summary>
    private static Transform Body(EnemyController ec)
    {
        var body = ec.transform;
        try
        {
            for (var p = body.parent; p is not null && Util.Alive(p); p = p.parent)
            {
                if (p.GetComponentsInChildren<EnemyController>(true).Length > 1) break;
                body = p;
            }
        }
        catch (Exception e) { Util.Warn("loadout-body", e); }
        return body;
    }

    /// <summary>A new full gun from a prefab, at the NPC.</summary>
    private static ItemInfo Make(GameObject prefab, EnemyController ec)
    {
        var obj = Object.Instantiate(prefab.Cast<Object>(), ec.transform.position + Vector3.up, Quaternion.identity);
        var go = obj?.TryCast<GameObject>();
        if (!Util.Alive(go)) return null;
        go.name = prefab.name;
        var item = go.GetComponent<ItemInfo>();
        if (!Util.Alive(item)) return null;
        // A new item's references (shootScript, attachedRB...) are only filled in by its own start-up, a frame later:
        // until then setting its owner or freezing its rigidbody went nowhere, so the gun was a free pick-up and fell off
        // the holster to the floor. The game's own NPC inventory starts each item it makes at once, the same way.
        try { item.onStart(); }
        catch (Exception e) { Util.Warn("loadout-item-start", e); }
        var gun = GunOf(item);
        if (Util.Alive(gun))
        {
            gun.CurrentAmmoCount = gun.AmmoCount;
            gun.owner = ec.transform; // the NPC's from the start: taking it is a theft (see Holster)
        }
        var rb = BodyOf(item);
        if (Util.Alive(rb)) rb.isKinematic = true; // doesn't drop while it's being put on the NPC
        return item;
    }

    /// <summary>
    /// Hangs a gun the NPC has put away on a free holster point, where it can be seen and stolen.
    /// The game only treats a gun as an NPC's (so taking it is a theft, see Interaction.Interact) when its Shoot.owner
    /// is that NPC, which attachGun sets; a gun added straight to the inventory has none, so it was a free pick-up.
    /// And picking an item up takes it out of the container in ItemInfo.storageContainer (clearContainer), which
    /// container.addItem doesn't set: a taken gun stayed in the NPC's loot list, where it could be taken again.
    /// </summary>
    public static void Holster(EnemyController ec, ItemInfo item)
    {
        var sh = GunOf(item);
        if (Util.Alive(sh) && !Util.Alive(sh.owner)) sh.owner = ec.transform;
        var inv = ec.inv;
        if (Util.Alive(inv) && !Util.Alive(item.storageContainer) && InInventory(inv, item)) item.storageContainer = inv;
        // The holster points are named after where they sit (GunBack on the spine, GunRThigh, GunLThigh): a pistol goes on
        // a thigh, the left one first; a long gun on the back.
        bool pistolGun = Util.Alive(sh) && IsPistol(sh);
        var points = ec.GunPoints;
        Transform free = null;
        int bestRank = int.MaxValue;
        if (points is not null)
        {
            for (int i = 0; i < points.Length; i++)
            {
                var p = points[i];
                if (!Util.Alive(p) || p.GetComponentsInChildren<ItemInfo>(true).Length > 0) continue; // taken
                int rank = HolsterRank(p.name, pistolGun);
                if (rank < bestRank) { free = p; bestRank = rank; }
            }
        }
        var t = item.transform;
        var rb0 = BodyOf(item);
        if (free is null)
        {
            // No free holster point: put away out of sight like the game's own put-away guns (attachGun moves them 10 km
            // up). Left where it was made, it fell to the floor at the NPC's feet, a free pick-up.
            t.SetParent(ec.transform, true);
            t.position = ec.transform.position + Vector3.up * 10000f;
            if (Util.Alive(rb0))
            {
                rb0.isKinematic = true;
                rb0.detectCollisions = false;
            }
            return;
        }
        t.SetParent(free, true); // keeps its own size whatever the holster point's scale
        t.localPosition = Vector3.zero;
        t.localRotation = Quaternion.identity;
        item.gameObject.SetActive(true);
        var rb = rb0;
        if (Util.Alive(rb))
        {
            rb.isKinematic = true;
            rb.detectCollisions = true;
        }
    }

    /// <summary>How well a holster point suits the gun, by its name (lower is better).</summary>
    private static int HolsterRank(string name, bool pistol)
    {
        bool thigh = name.IndexOf("Thigh", StringComparison.OrdinalIgnoreCase) >= 0;
        bool left = thigh && name.IndexOf("LThigh", StringComparison.OrdinalIgnoreCase) >= 0;
        bool back = name.IndexOf("Back", StringComparison.OrdinalIgnoreCase) >= 0
                    || name.IndexOf("Spine", StringComparison.OrdinalIgnoreCase) >= 0;
        bool belt = name.IndexOf("Belt", StringComparison.OrdinalIgnoreCase) >= 0
                    || name.IndexOf("Hip", StringComparison.OrdinalIgnoreCase) >= 0;
        if (pistol) return left ? 0 : thigh ? 1 : belt ? 2 : back ? 9 : 5;
        return back ? 0 : belt || thigh ? 8 : 5;
    }

    // ------------------------------------------------------------------ after a saved game is loaded

    // NPCs that just started or were just loaded: their guns are looked at on the next frame, when a load is over.
    private static readonly List<Pending> Fresh = new();

    /// <summary>
    /// A saved game keeps where a gun was, but not what it hung on. On loading, the game puts one gun back in an NPC's hands
    /// and its best gun back on its body (EnemySaveAdapter.ReassociateGunsAfterLoad). Any other gun in its inventory, like
    /// the pistol from this mod, only went back to its old spot, frozen and on nobody: it stayed there in the air while the
    /// NPC walked off or died, and no longer counted as its own (Sidearm.Owns), so it wasn't drawn either. So the living
    /// get those back on a holster, and those of the dead fall to the floor.
    /// </summary>
    private static void HangBack(float now)
    {
        int hung = 0, dropped = 0;
        for (int i = Fresh.Count - 1; i >= 0; i--)
        {
            var p = Fresh[i];
            if (now < p.At) continue;
            bool done = true;
            try { done = !Util.Alive(p.Ec) || HangBack(p.Ec, ref hung, ref dropped); }
            catch (Exception e) { Util.Warn("loadout-hang", e); }
            if (done) Fresh.RemoveAt(i);
            else Fresh[i] = new Pending { Ec = p.Ec, At = now + 0.5f };
        }
        if (hung + dropped > 0)
            Log($"Loadout: after loading a saved game, {hung} guns hang on their owners' holsters again and {dropped} of dead " +
                "enemies are let go (the game leaves them in the air where they were).", true);
    }

    /// <returns>False: not yet. It's dead in a room that's switched off, and so is the floor its gun would fall on.</returns>
    private static bool HangBack(EnemyController ec, ref int hung, ref int dropped)
    {
        var loose = Loose(ec);
        var worn = OnHolsters(ec);
        if (loose.Count + worn.Count == 0) return true;
        bool Shop() => Util.Alive(ec.inv) && Trader(ec, ec.inv); // its guns are wares
        var hp = ec.health;
        if (Util.Alive(hp) && hp.dead)
        {
            if (!ec.gameObject.activeInHierarchy) return false;
            if (Shop()) return true;
            loose.AddRange(worn);
            dropped += LetGo(loose);
            return true;
        }
        // Loaded within the same level, a gun still on its holster was moved to its saved spot too, off the holster.
        foreach (var item in worn)
            if (Util.Alive(item.storageContainer)) BackOnHolster(item.transform);
        if (loose.Count == 0 || Shop()) return true;
        foreach (var item in loose) Holster(ec, item);
        hung += loose.Count;
        return true;
    }

    /// <summary>
    /// The guns in an NPC's inventory that are in the open but not on the NPC, frozen: where a saved game put them. Not the
    /// one in its hands, none put away out of sight (10 km off), and none you took: that isn't stored with the NPC any more.
    /// </summary>
    private static List<ItemInfo> Loose(EnemyController ec)
    {
        var loose = new List<ItemInfo>();
        var inv = ec.inv;
        var items = Util.Alive(inv) ? inv.objectsContained : null;
        if (items is null) return loose;
        var held = ec.attachedGun;
        int home = inv.gameObject.GetInstanceID();
        float y = ec.transform.position.y;
        for (int i = 0; i < items.Count; i++)
        {
            var item = items[i];
            if (!Util.Alive(item) || !item.gameObject.activeInHierarchy) continue;
            var gun = GunOf(item);
            if (!Weapons.IsRealGun(gun) || (Util.Alive(held) && gun.Pointer == held.Pointer)) continue;
            var store = item.storageContainer;
            if (!Util.Alive(store) || store.gameObject.GetInstanceID() != home) continue;
            var t = item.transform;
            if (t.IsChildOf(ec.transform) || Mathf.Abs(t.position.y - y) > 1000f) continue;
            var rb = BodyOf(item);
            if (Util.Alive(rb) && rb.isKinematic) loose.Add(item);
        }
        return loose;
    }

    /// <summary>The guns on an NPC's holster points.</summary>
    private static List<ItemInfo> OnHolsters(EnemyController ec)
    {
        var worn = new List<ItemInfo>();
        var points = ec.GunPoints;
        if (points is null) return worn;
        for (int i = 0; i < points.Length; i++)
        {
            var p = points[i];
            if (!Util.Alive(p)) continue;
            for (int k = 0; k < p.childCount; k++)
            {
                var item = p.GetChild(k).GetComponent<ItemInfo>();
                if (Util.Alive(item) && item.gameObject.activeSelf && Util.Alive(GunOf(item))) worn.Add(item);
            }
        }
        return worn;
    }

    /// <summary>Lets these guns fall, the way the game drops an NPC's. Returns how many.</summary>
    private static int LetGo(List<ItemInfo> guns)
    {
        int n = 0;
        foreach (var item in guns)
        {
            var gun = GunOf(item);
            var rb = BodyOf(item);
            if (!Util.Alive(gun) || !Util.Alive(rb)) continue;
            item.transform.SetParent(null, true);
            gun.owner = null; // a plain pick-up
            rb.detectCollisions = true;
            rb.isKinematic = false;
            rb.WakeUp();
            n++;
        }
        return n;
    }

    // ------------------------------------------------------------------ dead and knocked-out NPCs

    private static readonly List<EnemyController> Armed = new();
    private static float _nextCheck;
    private static int _dropLogged;

    /// <summary>
    /// The game never clears a gun's owner when its NPC dies, so the guns on a body still read "steal" and taking one
    /// could fail as if the body had caught you. Once an NPC is dead or knocked out, its guns are no longer its own (a
    /// plain pick-up); if it comes round, the guns still on it are its own again.
    /// </summary>
    private static void CheckOwners(float now)
    {
        if (now < _nextCheck || Armed.Count == 0) return;
        _nextCheck = now + 0.5f;
        for (int i = Armed.Count - 1; i >= 0; i--)
        {
            var ec = Armed[i];
            if (!Util.Alive(ec)) { Armed.RemoveAt(i); continue; }
            var hp = ec.health;
            bool down = Util.Alive(hp) && (hp.dead || hp.unconcious);
            var me = ec.transform;
            void Fix(Shoot g)
            {
                if (!Util.Alive(g)) return;
                if (down) { if (Util.Alive(g.owner) && g.owner.Pointer == me.Pointer) g.owner = null; }
                else if (!Util.Alive(g.owner) && g.transform.IsChildOf(me)) g.owner = me;
            }
            Fix(ec.attachedGun);
            var inv = ec.inv;
            var items = Util.Alive(inv) ? inv.objectsContained : null;
            if (items is not null)
                for (int k = 0; k < items.Count; k++)
                    if (Util.Alive(items[k])) Fix(GunOf(items[k]));
            var points = ec.GunPoints;
            if (points is not null)
                for (int k = 0; k < points.Length; k++)
                {
                    if (!Util.Alive(points[k])) continue;
                    var it = points[k].GetComponentInChildren<ItemInfo>();
                    if (!Util.Alive(it)) continue;
                    Fix(GunOf(it));
                    if (down && !hp.dead && it.transform.parent == points[k]) BackOnHolster(it.transform);
                }
            if (hp is not null && Util.Alive(hp) && hp.dead) Armed.RemoveAt(i); // dead for good: done with it
        }
    }

    /// <summary>
    /// An NPC died: the guns on its holsters fall to the floor. The game itself only drops the gun in its hands and the one
    /// with the most rounds; any other would stay on the body.
    /// </summary>
    public static void DropHolstered(EnemyController ec)
    {
        if (!Plugin.LoadoutOn.Value || !Util.Alive(ec) || !ec.gameObject.activeInHierarchy) return;
        try
        {
            var guns = OnHolsters(ec);
            var loose = Loose(ec);
            guns.AddRange(loose);
            int dropped = LetGo(guns);
            LoadoutDiag.LeftBehind(ec);
            if (dropped == 0 || _dropLogged++ >= 10) return;
            Plugin.L.LogInfo($"Loadout: '{Name(ec)}' died and drops its holstered '{string.Join("', '", guns.ConvertAll(Label))}'" +
                             (loose.Count > 0 ? $" ({loose.Count} hung in the air)." : "."));
        }
        catch (Exception e) { Util.Warn("loadout-drop", e); }
    }

    /// <summary>
    /// A knocked-out NPC keeps the guns on its holsters: one that stayed behind in the air as it fell goes back on it.
    /// </summary>
    private static void BackOnHolster(Transform t)
    {
        if (t.localPosition.sqrMagnitude < 0.0025f) return;
        t.localPosition = Vector3.zero;
        t.localRotation = Quaternion.identity;
    }

    private static Shoot GunOf(ItemInfo item)
    {
        var g = item.shootScript;
        return Util.Alive(g) ? g : item.GetComponent<Shoot>();
    }

    private static Rigidbody BodyOf(ItemInfo item)
    {
        var rb = item.attachedRB;
        if (Util.Alive(rb)) return rb;
        rb = item.GetComponent<Rigidbody>();
        return Util.Alive(rb) ? rb : item.GetComponentInChildren<Rigidbody>();
    }

    private static bool InInventory(EnemyInventory inv, ItemInfo item)
    {
        var items = inv.objectsContained;
        if (items is null) return false;
        for (int i = 0; i < items.Count; i++)
            if (Util.Alive(items[i]) && items[i].Pointer == item.Pointer) return true;
        return false;
    }

    // ------------------------------------------------------------------ the game's guns

    private struct Candidate
    {
        public GameObject Go;
        public Shoot Gun;
        public string Label;
        public float Length; // metres, as the prefab is built (-1: no mesh to measure)
    }

    private static void Catalog()
    {
        string scene = SceneManager.GetActiveScene().name;
        string key = Plugin.SecondaryPistol.Value + "|" + Plugin.PrimaryWeapons.Value + "|" + Plugin.LoadoutExclude.Value + "|" +
                     Plugin.ExcludeReplacements.Value;
        if (scene == _catalogScene && key == _catalogFor && (Util.Alive(_pistol) || Primaries.Count > 0)) return;
        _catalogScene = scene;
        _catalogFor = key;
        Primaries.Clear();
        Replacements.Clear();
        _pistol = _cows = null;

        var exclude = ExcludeList();
        var wantedNames = new List<string>();
        bool want9x18 = false;
        foreach (var part in Plugin.PrimaryWeapons.Value.Split(';'))
        {
            var p = part.Trim();
            if (p.Length == 0) continue;
            if (p.Equals("9x18 SMG", StringComparison.OrdinalIgnoreCase)) want9x18 = true;
            else wantedNames.Add(p);
        }
        var replNames = new List<string>();
        foreach (var part in Plugin.ExcludeReplacements.Value.Split(';'))
            if (part.Trim().Length > 0) replNames.Add(part.Trim());
        string pistolName = Plugin.SecondaryPistol.Value.Trim();

        // Every real gun among the game's item prefabs.
        var all = new List<Candidate>();
        var seen = new HashSet<IntPtr>();
        foreach (var obj in Resources.FindObjectsOfTypeAll(Il2CppType.Of<ItemInfo>()))
        {
            var ii = obj?.TryCast<ItemInfo>();
            if (!Util.Alive(ii)) continue;
            var go = ii.gameObject;
            if (go.scene.IsValid() || ii.transform.parent != null || !seen.Add(go.Pointer)) continue; // prefabs only
            var gun = Util.Alive(ii.shootScript) ? ii.shootScript : go.GetComponent<Shoot>();
            if (!Weapons.IsRealGun(gun)) continue;
            string label = Label(ii);
            if (Banned(ii, exclude)) continue;
            if (go.name.Equals(Cows, StringComparison.OrdinalIgnoreCase)) _cows = go;
            float len = Length(go);
            all.Add(new Candidate { Go = go, Gun = gun, Label = label, Length = len });
            // Some prefabs of a gun are built at another size (display copies): not a gun to put in someone's hands,
            // unless the setting names that exact prefab.
            bool oddSize = len >= 0f && (len < 0.1f || len > 0.6f) && IsPistol(gun);
            int rank = pistolName.Length > 0 ? PistolRank(go, label, pistolName) : int.MaxValue;
            if (rank < PistolRank(_pistol, null, pistolName) && (rank == 0 || !oddSize))
                _pistol = go;
        }

        // The pistol's rounds (9x18 for the Makarov), to find the SMGs that take the same.
        var pistolRounds = new HashSet<int>();
        if (Util.Alive(_pistol)) AddRounds(_pistol.GetComponent<ItemInfo>()?.shootScript ?? _pistol.GetComponent<Shoot>(), pistolRounds);

        var names = new List<string>();
        var skipped = new List<string>();
        var replaced = new List<string>();
        foreach (var c in all)
        {
            // By its item name or its prefab name: several items share a name ("AK clone" is the AK74, the AK, the
            // cutscene AK, the OKO cannon and the stoner), the prefab name picks one of them.
            string prefab = c.Go.name;
            // "[Prefab]" picks exactly that prefab; a plain name takes the item or prefab name and its variants.
            bool Named(List<string> list) => list.Exists(n => n.Length > 2 && n[0] == '[' && n[n.Length - 1] == ']'
                ? prefab.Equals(n.Substring(1, n.Length - 2).Trim(), StringComparison.OrdinalIgnoreCase)
                : Matches(c.Label, n) || Matches(prefab, n));
            bool named = Named(wantedNames);
            bool sized = c.Length < 0f || (c.Length >= 0.3f && c.Length <= 2f);
            if (sized && Named(replNames))
            {
                Replacements.Add(c.Go);
                replaced.Add($"{c.Label} [{prefab}]");
            }
            bool smg = !named && want9x18 && !c.Gun.SemiAuto && Takes9x18(c.Gun, pistolRounds)
                       && Weapons.Get(c.Gun).Class is WClass.SMG or WClass.Rifle;
            if (!named && !smg) continue;
            if (c.Length >= 0f && (c.Length < 0.3f || c.Length > 2f))
            {
                skipped.Add($"{c.Label} [{c.Go.name}] {c.Length:F1} m");
                continue;
            }
            Primaries.Add(c.Go);
            names.Add($"{c.Label} [{prefab}] ({(c.Length >= 0f ? c.Length.ToString("F2") + " m" : "size unknown")})");
        }
        Log($"Loadout: secondary '{(Util.Alive(_pistol) ? Label(_pistol.GetComponent<ItemInfo>()) + " [" + _pistol.name + "]" : "none found")}', " +
            $"{Primaries.Count} primaries: {string.Join(", ", names)}" +
            (skipped.Count > 0 ? $"; left out for their size: {string.Join(", ", skipped)}." : "."), true);
        Log($"Loadout: {Replacements.Count} guns in place of excluded ones: {string.Join(", ", replaced)}" +
            (Replacements.Count == 0 ? " (none: the primaries are used)." : ".") +
            (Util.Alive(_cows) ? $" The Topielecs' gun: {Label(_cows.GetComponent<ItemInfo>())} [{_cows.name}]." : " No FK COWS for the Topielecs."), true);
    }

    /// <summary>The name itself, or the name followed by a variant ("Mosin" takes "Mosin Nagant m91/30").</summary>
    private static bool Matches(string name, string wanted) =>
        name.Equals(wanted, StringComparison.OrdinalIgnoreCase) || name.StartsWith(wanted + " ", StringComparison.OrdinalIgnoreCase);

    /// <summary>The longest side of the prefab's biggest mesh, in metres as built.</summary>
    private static float Length(GameObject go)
    {
        float best = -1f;
        try
        {
            foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true))
            {
                if (!Util.Alive(mf) || !Util.Alive(mf.sharedMesh)) continue;
                var s = Vector3.Scale(mf.sharedMesh.bounds.size, Abs(mf.transform.lossyScale));
                best = Math.Max(best, Math.Max(s.x, Math.Max(s.y, s.z)));
            }
            foreach (var sm in go.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (!Util.Alive(sm) || !Util.Alive(sm.sharedMesh)) continue;
                var s = Vector3.Scale(sm.sharedMesh.bounds.size, Abs(sm.transform.lossyScale));
                best = Math.Max(best, Math.Max(s.x, Math.Max(s.y, s.z)));
            }
        }
        catch { }
        return best;
    }

    private static Vector3 Abs(Vector3 v) => new(Math.Abs(v.x), Math.Abs(v.y), Math.Abs(v.z));

    /// <summary>
    /// How well a prefab matches the SecondaryPistol setting (lower is better, int.MaxValue = no match):
    /// "[Prefab]" = that prefab only; otherwise a prefab named exactly that first (the plain [Makarov], not
    /// [SuicideMakarov], which shows the same item name), then the shortest item name, then the shortest prefab name.
    /// </summary>
    private static int PistolRank(GameObject go, string label, string wanted)
    {
        if (!Util.Alive(go)) return int.MaxValue;
        label ??= Label(go.GetComponent<ItemInfo>());
        string prefab = go.name;
        if (wanted.StartsWith("[") && wanted.EndsWith("]"))
            return prefab.Equals(wanted.Substring(1, wanted.Length - 2).Trim(), StringComparison.OrdinalIgnoreCase) ? 0 : int.MaxValue;
        if (prefab.Equals(wanted, StringComparison.OrdinalIgnoreCase)) return 0;
        if (label.IndexOf(wanted, StringComparison.OrdinalIgnoreCase) < 0) return int.MaxValue;
        return 1 + label.Length * 1000 + Math.Min(prefab.Length, 999);
    }

    private static void AddRounds(Shoot gun, HashSet<int> rounds)
    {
        if (!Util.Alive(gun)) return;
        var types = gun.MagazineTypes;
        if (types is null) return;
        for (int i = 0; i < types.Length; i++)
            if (Util.Alive(types[i])) rounds.Add(types[i].ammoNumber);
    }

    /// <summary>Takes 9x18 rounds: the same ammo as the secondary pistol, or ammo named 9x18.</summary>
    private static bool Takes9x18(Shoot gun, HashSet<int> pistolRounds)
    {
        var types = gun.MagazineTypes;
        if (types is null) return false;
        for (int i = 0; i < types.Length; i++)
        {
            var t = types[i];
            if (!Util.Alive(t)) continue;
            if (pistolRounds.Contains(t.ammoNumber)) return true;
            string n = "";
            try { n = (t.choice ?? "") + " " + t.gameObject.name; } catch { }
            if (n.IndexOf("9x18", StringComparison.OrdinalIgnoreCase) >= 0) return true;
        }
        return false;
    }

    private static bool IsPistol(Shoot g) => Weapons.Get(g).Class == WClass.Pistol;

    private static string Label(ItemInfo ii)
    {
        if (!Util.Alive(ii)) return "?";
        return string.IsNullOrWhiteSpace(ii.ItemName) ? ii.gameObject.name : ii.ItemName.Trim();
    }

    private static string Name(EnemyController ec)
    {
        try { return ec.gameObject.name; }
        catch { return "?"; }
    }

    private static void Log(string line, bool always = false)
    {
        if (!always && _logged >= 40) return;
        _logged++;
        Plugin.L.LogInfo(line);
    }
}
