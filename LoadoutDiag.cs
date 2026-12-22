using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace EnhancedCombatAI;

/// <summary>
/// Diagnostics for the loadout, written only with [General] LogDecisions on (LeftBehind always):
///  - Holsters: each kind of NPC's holster points (GunPoints) and back point, where they sit on the body, and what
///    hangs there - to put rifles on the back and pistols on the belt.
///  - Added: the save component on the guns the mod adds, next to one of the NPC's own guns - to make them saved.
///  - AfterLoad: what an NPC that was armed before carries after a save is loaded, and where the mod's guns are.
///  - LeftBehind: a dead NPC's gun that is still in the air although its guns were let go, and why.
/// Everything goes to the log with "LoadoutDiag:", a limited number of lines per kind.
/// </summary>
internal static class LoadoutDiag
{
    private sealed class AddedGun
    {
        public EnemyController Ec;
        public ItemInfo Item;
        public string Kind;
    }

    private static readonly HashSet<string> KindsSeen = new();
    private static readonly List<AddedGun> AddedGuns = new();
    private static int _holsterLines, _saveLines, _loadLines, _leftLines;

    private static bool On => Plugin.LogDecisions.Value;

    public static void Holsters(EnemyController ec)
    {
        if (!On) return;
        try
        {
            string kind = Kind(ec);
            if (_holsterLines >= 12 || !KindsSeen.Add(kind)) return;
            _holsterLines++;
            var root = ec.transform;
            var sb = new StringBuilder($"LoadoutDiag: holsters of '{kind}':");
            var back = ec.backPoint;
            sb.Append($" backPoint {Where(root, back)};");
            var points = ec.GunPoints;
            if (points is null || points.Length == 0) sb.Append(" no GunPoints.");
            else
                for (int i = 0; i < points.Length; i++)
                {
                    var p = points[i];
                    if (!Util.Alive(p)) { sb.Append($" [{i}] missing;"); continue; }
                    var item = p.GetComponentInChildren<ItemInfo>();
                    string what = Util.Alive(item) ? $"holds '{item.gameObject.name}'" : "empty";
                    sb.Append($" [{i}] {Where(root, p)} {what};");
                }
            Plugin.L.LogInfo(sb.ToString());
        }
        catch (Exception e) { Util.Warn("loadout-diag-holsters", e); }
    }

    public static void Added(EnemyController ec, ItemInfo item, string kind)
    {
        if (!On) return;
        try
        {
            if (AddedGuns.Count < 200) AddedGuns.Add(new AddedGun { Ec = ec, Item = item, Kind = kind });
            if (_saveLines >= 8) return;
            _saveLines++;
            var own = ec.attachedGun;
            string ownText = "none";
            if (Util.Alive(own) && Util.Alive(own.itemInfo) && own.itemInfo.Pointer != item.Pointer)
                ownText = $"'{own.itemInfo.gameObject.name}' {Save(own.itemInfo.gameObject)}";
            Plugin.L.LogInfo($"LoadoutDiag: '{Name(ec)}' added {kind} '{item.gameObject.name}': {Save(item.gameObject)}; " +
                             $"its own gun in hand: {ownText}.");
        }
        catch (Exception e) { Util.Warn("loadout-diag-added", e); }
    }

    public static void AfterLoad(EnemyController ec)
    {
        if (!On) return;
        try
        {
            if (_loadLines >= 12) return;
            _loadLines++;
            var sb = new StringBuilder($"LoadoutDiag: after a load, '{Name(ec)}'");
            var hp = ec.health;
            if (Util.Alive(hp) && hp.dead) sb.Append(" (dead)");
            var held = ec.attachedGun;
            sb.Append($" holds {(Util.Alive(held) && Util.Alive(held.itemInfo) ? $"'{held.itemInfo.gameObject.name}'" : "nothing")};");
            var inv = ec.inv;
            var items = Util.Alive(inv) ? inv.objectsContained : null;
            sb.Append(" inventory:");
            if (items is null || items.Count == 0) sb.Append(" empty;");
            else
                for (int i = 0; i < items.Count; i++)
                    sb.Append(Util.Alive(items[i]) ? $" '{items[i].gameObject.name}'" : " (destroyed)");
            foreach (var a in AddedGuns)
            {
                if (!Util.Alive(a.Ec) || a.Ec.Pointer != ec.Pointer) continue;
                if (!Util.Alive(a.Item)) { sb.Append($" | its added {a.Kind}: destroyed"); continue; }
                var t = a.Item.transform;
                string where = t.IsChildOf(ec.transform) ? $"on it ({(Util.Alive(t.parent) ? t.parent.name : "?")})"
                    : $"{Vector3.Distance(t.position, ec.transform.position):F1} m away, parent '{(Util.Alive(t.parent) ? t.parent.name : "none")}'";
                var sh = a.Item.shootScript;
                string owner = Util.Alive(sh) && Util.Alive(sh.owner) ? sh.owner.name : "none";
                sb.Append($" | its added {a.Kind} '{a.Item.gameObject.name}': {where}, owner {owner}");
            }
            Plugin.L.LogInfo(sb.ToString());
        }
        catch (Exception e) { Util.Warn("loadout-diag-load", e); }
    }

    /// <summary>An NPC died and its guns were let go (Loadout.DropHolstered): one that's still frozen in the open is logged.</summary>
    public static void LeftBehind(EnemyController ec)
    {
        var inv = ec.inv;
        var items = Util.Alive(inv) ? inv.objectsContained : null;
        if (items is null) return;
        for (int i = 0; i < items.Count && _leftLines < 5; i++)
        {
            var item = items[i];
            if (!Util.Alive(item) || !item.gameObject.activeInHierarchy || !Weapons.IsRealGun(item.GetComponent<Shoot>())) continue;
            var t = item.transform;
            var rb = item.GetComponent<Rigidbody>();
            var off = t.position - ec.transform.position;
            if (Mathf.Abs(off.y) > 1000f || !Util.Alive(rb) || !rb.isKinematic) continue;
            _leftLines++;
            var store = item.storageContainer;
            Plugin.L.LogInfo($"LoadoutDiag: '{Name(ec)}' died, but its '{item.gameObject.name}' stays where it is: {off.magnitude:F1} m " +
                             $"away, {off.y:F1} m up, on '{(Util.Alive(t.parent) ? t.parent.name : "nothing")}', " +
                             $"stored with '{(Util.Alive(store) ? store.gameObject.name : "nobody")}'.");
        }
    }

    private static string Save(GameObject go)
    {
        var sc = go.GetComponent<SaveSystemComponent>();
        if (!Util.Alive(sc)) return "no SaveSystemComponent";
        return $"save prefabID {sc.prefabID}, instanceID {sc.instanceID}, assignID {sc.assignID}, dontSave {sc.dontSave}, " +
               $"spawnedBySaveHandler {sc.spawnedBySaveHandler}, killOnLoad {sc.killOnLoad}, scene '{sc.originalSceneName}'";
    }

    /// <summary>A point on the NPC: its name, its parent bone and where it is in the NPC's own space (x right, y up, z forward).</summary>
    private static string Where(Transform root, Transform t)
    {
        if (!Util.Alive(t)) return "none";
        var p = root.InverseTransformPoint(t.position);
        string parent = Util.Alive(t.parent) ? t.parent.name : "-";
        return $"'{t.name}' on '{parent}' at ({p.x:F2}, {p.y:F2}, {p.z:F2})";
    }

    private static string Kind(EnemyController ec)
    {
        string n = Name(ec);
        int i = n.IndexOf("(Clone)", StringComparison.Ordinal);
        return i > 0 ? n.Substring(0, i).Trim() : n;
    }

    private static string Name(EnemyController ec)
    {
        try { return ec.gameObject.name; }
        catch { return "?"; }
    }
}
