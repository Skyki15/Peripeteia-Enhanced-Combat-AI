using System;
using System.Collections.Generic;
using UnityEngine;

namespace EnhancedCombatAI;

/// <summary>Keeps the fighting soldiers and squads, runs cover searches and squad decisions every frame.</summary>
public class Director : MonoBehaviour
{
    public Director(IntPtr ptr) : base(ptr) { }

    internal static readonly Dictionary<IntPtr, TacSoldier> Soldiers = new();
    internal static readonly List<TacSoldier> List = new();
    /// <summary>Soldiers by their IKControl (EnemyController.Ik), for the lean in the IK pass.</summary>
    internal static readonly Dictionary<IntPtr, TacSoldier> ByIk = new();

    internal static TacSoldier FindByIk(IKControl ik)
    {
        if (ik is null) return null;
        var ec = ik.ec;
        var s = ec is null ? null : Find(ec);
        if (s != null) return s;
        return ByIk.TryGetValue(ik.Pointer, out s) && s.Usable ? s : null;
    }
    private static bool _wasEnabled = true;

    private void Update()
    {
        long t = Prof.Start();
        try
        {
            Tick();
        }
        catch (Exception e)
        {
            Util.Warn("director", e);
        }
        Prof.Stop(Prof.Director, t);
    }

    /// <summary>After the game's animation: soldiers peeking round corners lean out.</summary>
    public void LateUpdate()
    {
        long t = Prof.Start();
        try
        {
            Util.InfoOnce("late-pass", "Lean pass is running after the game's animation (LateUpdate).");
            float dt = Time.deltaTime;
            for (int i = 0; i < List.Count; i++) List[i].LatePose(dt);
        }
        catch (Exception e)
        {
            Util.Warn("lean", e);
        }
        Prof.Stop(Prof.Late, t);
    }

    private static void Tick()
    {
        try { RangeRings.Tick(); }
        catch (Exception e) { Util.Warn("range-rings", e); }
        var key = Plugin.OverlayKey.Value;
        if (key != KeyCode.None && Input.GetKeyDown(key)) Plugin.ShowOverlay.Value = !Plugin.ShowOverlay.Value;

        Rays.NewFrame();
        Sight.Tick();
        bool enabled = Plugin.Enabled.Value;
        if (!enabled)
        {
            if (_wasEnabled)
            {
                ReleaseAll();
                AgentBody.StopAll();
                Posture.StopAll();
            }
            _wasEnabled = false;
            return;
        }
        _wasEnabled = true;

        float now = Time.time;
        try { Patrol.Tick(now); }
        catch (Exception e) { Util.Warn("patrol", e); }
        Loadout.Tick(now);
        SightLog.Tick(now);
        Allies.Tick(now);
        try { Topielec.HerReload(now); }
        catch (Exception e) { Util.Warn("topielec-reload", e); }
        Alarm.Tick(now);
        AgentBody.Watch();
        DodgeLink.Tick();
        MeleeLink.Tick();
        BulletDamage.Tick();
        Grenades.Tick(now);
        Stats.Tick(now);
        for (int i = List.Count - 1; i >= 0; i--)
        {
            var s = List[i];
            if (!s.StillValid(now)) Release(s);
        }
        for (int i = TacSquad.All.Count - 1; i >= 0; i--)
        {
            var sq = TacSquad.All[i];
            if (sq.Members.Count == 0) TacSquad.All.RemoveAt(i);
            else sq.Tick(now);
        }
        CoverSearch.Run();
    }

    internal static TacSoldier Find(EnemyController ec)
    {
        if (ec is null) return null;
        return Soldiers.TryGetValue(ec.Pointer, out var s) && s.Usable ? s : null;
    }

    /// <summary>The soldier for this enemy, taking it over if it's now fighting with a gun.</summary>
    internal static TacSoldier Take(EnemyController ec)
    {
        if (Soldiers.TryGetValue(ec.Pointer, out var s))
        {
            if (s.Usable) return s;
            Release(s);
        }
        if (!TacSoldier.Eligible(ec)) return null;
        s = new TacSoldier(ec);
        Soldiers[ec.Pointer] = s;
        try
        {
            var ik = ec.Ik;
            if (ik is not null) ByIk[ik.Pointer] = s;
        }
        catch { }
        List.Add(s);
        TacSquad.Join(s);
        Plugin.Decision($"[{s.Label}] {(s.Blade ? "comes with a blade" : "takes cover tactics")} ({s.W?.Class.ToString() ?? "?"}, faction '{ec.Faction}', " +
                        $"squad {s.Squad.Faction}/{s.Squad.Id}, {s.Squad.Members.Count} in the fight)");
        return s;
    }

    internal static void Release(TacSoldier s)
    {
        s.Release();
        Soldiers.Remove(s.Key);
        foreach (var kv in ByIk)
            if (kv.Value == s)
            {
                ByIk.Remove(kv.Key);
                break;
            }
        List.Remove(s);
        s.Squad?.Remove(s);
    }

    internal static void ReleaseAll()
    {
        for (int i = List.Count - 1; i >= 0; i--) Release(List[i]);
        TacSquad.All.Clear();
    }
}

/// <summary>Enemy voice lines for callouts: the custom lines of each voice pack whose names fit (reload, cover, flank, move).</summary>
internal static class Voice
{
    private static readonly Dictionary<int, Dictionary<string, string>> Packs = new(); // by instance id, see Loadout.Done

    private static readonly Dictionary<string, string[]> Keywords = new()
    {
        ["reload"] = new[] { "reload", "mag", "ammo" },
        ["cover"] = new[] { "cover", "suppress", "pin" },
        ["flank"] = new[] { "flank", "around", "side" },
        ["move"] = new[] { "moving", "move", "go" },
        ["grenade"] = new[] { "grenade", "frag", "nade" },
    };

    public static bool Play(TacSoldier s, string kind)
    {
        try
        {
            var vp = s.Ec.voice;
            if (!Util.Alive(vp)) return false;
            int id = vp.GetInstanceID();
            if (!Packs.TryGetValue(id, out var map)) Packs[id] = map = Index(vp);
            if (!map.TryGetValue(kind, out var name)) return false;
            s.Ec.PlayVoice(name, false);
            return true;
        }
        catch (Exception e)
        {
            Util.Warn("voice", e);
            return false;
        }
    }

    private static Dictionary<string, string> Index(VoicePack vp)
    {
        var names = new List<string>();
        try
        {
            var dict = vp.customClips;
            if (dict != null)
                foreach (var k in dict.Keys)
                    if (!string.IsNullOrEmpty(k) && !names.Contains(k)) names.Add(k);
        }
        catch { }
        try
        {
            var list = vp.VoiceClips;
            if (list != null)
                for (int i = 0; i < list.Count; i++)
                {
                    var vc = list[i];
                    if (vc.custom && !string.IsNullOrEmpty(vc.voiceClipName) && !names.Contains(vc.voiceClipName)) names.Add(vc.voiceClipName);
                }
        }
        catch { }

        var map = new Dictionary<string, string>();
        foreach (var kv in Keywords)
            foreach (var n in names)
            {
                bool hit = false;
                foreach (var w in kv.Value)
                    if (n.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0) { hit = true; break; }
                if (!hit) continue;
                map[kv.Key] = n;
                break;
            }
        Plugin.L.LogInfo($"Voice pack '{vp.name}': custom lines [{string.Join(", ", names)}]; callouts used: " +
                         (map.Count == 0 ? "none" : string.Join(", ", map)));
        return map;
    }
}

/// <summary>Debug overlay: each fighting enemy's weapon class, role, tactic, distance and room, above its head.</summary>
public class OverlayView : MonoBehaviour
{
    public OverlayView(IntPtr ptr) : base(ptr) { }

    private static GUIStyle _style, _shadow;

    public void OnGUI()
    {
        try
        {
            if (Event.current.type != EventType.Repaint) return;
            if (_style == null)
            {
                _style = new GUIStyle(GUI.skin.label) { fontSize = 12, alignment = TextAnchor.LowerCenter, wordWrap = false };
                _style.normal.textColor = new Color(0.55f, 1f, 0.6f);
                _shadow = new GUIStyle(_style);
                _shadow.normal.textColor = new Color(0f, 0f, 0f, 0.85f);
            }
            if (Plugin.ShowStealth.Value && Stealth.On)
            {
                string line = Stealth.DebugLine();
                GUI.Label(new Rect(Screen.width * 0.5f - 449f, 41f, 900f, 24f), line, _shadow);
                GUI.Label(new Rect(Screen.width * 0.5f - 450f, 40f, 900f, 24f), line, _style);
            }
            var cam = Camera.main;
            if (!Util.Alive(cam) && Director.List.Count > 0)
            {
                var pm = Director.List[0].Ec.controllerMovement;
                if (Util.Alive(pm) && Util.Alive(pm.camPivot)) cam = pm.camPivot.AttachedCam;
            }
            if (!Util.Alive(cam)) return;
            RangeRings.Labels(cam);
            if (!Plugin.ShowOverlay.Value || Director.List.Count == 0) return;
            foreach (var s in Director.List)
            {
                if (!s.Usable) continue;
                var head = s.Tr.position + Vector3.up * 2.2f;
                var sp = cam.WorldToScreenPoint(head);
                if (sp.z < 0.5f || sp.z > 80f) continue;
                var r = new Rect(sp.x - 160f, Screen.height - sp.y - 60f, 320f, 60f);
                string text = s.Describe();
                GUI.Label(new Rect(r.x + 1f, r.y + 1f, r.width, r.height), text, _shadow);
                GUI.Label(r, text, _style);
                if (s.Cover != null)
                {
                    var cp = cam.WorldToScreenPoint(s.Cover.Pos + Vector3.up * 0.3f);
                    if (cp.z > 0.5f)
                    {
                        var cr = new Rect(cp.x - 40f, Screen.height - cp.y - 20f, 80f, 20f);
                        GUI.Label(new Rect(cr.x + 1f, cr.y + 1f, cr.width, cr.height), "[cover]", _shadow);
                        GUI.Label(cr, "[cover]", _style);
                    }
                }
            }
        }
        catch (Exception e)
        {
            Util.Warn("overlay", e);
        }
    }
}
