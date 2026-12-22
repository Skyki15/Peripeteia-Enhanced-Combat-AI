using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace EnhancedCombatAI;

/// <summary>
/// [Debug] ShowRangeRings: rings on the ground around the player every 10 m out to 100 m (the farthest SightRange),
/// with their distance written on the left and right of each, for tuning [Ranges].
///
/// Each ring is a LineRenderer under one holder that follows the player every frame; the ring points are dropped onto
/// the ground below them (raycasts) a few times a second. The material is a copy of one of the game's own HDRP/Unlit
/// materials (a new one from Shader.Find as a fallback), plain colour, no texture.
/// </summary>
internal static class RangeRings
{
    private const int Step = 10, Count = 10, Points = 128;
    private const float GroundEvery = 0.2f;

    private static GameObject _holder;
    private static readonly List<LineRenderer> Lines = new();
    private static readonly Vector3[][] Local = new Vector3[Count][];
    private static PlayerMovement _player;
    private static float _nextFind, _nextGround;
    private static Vector3 _groundedAt = new(float.MaxValue, 0f, 0f);
    private static Material _white, _blue;
    private static bool _failed;
    private static GUIStyle _style, _shadow;

    public static bool On => Plugin.ShowRangeRings.Value;

    /// <summary>From Director.Update, every frame (whether or not the mod's AI is on).</summary>
    public static void Tick()
    {
        if (!On || _failed)
        {
            if (Util.Alive(_holder) && _holder.activeSelf) _holder.SetActive(false);
            return;
        }
        var pm = Player();
        if (pm is null)
        {
            if (Util.Alive(_holder)) _holder.SetActive(false);
            return;
        }
        if (!Util.Alive(_holder) && !Build()) return;
        if (!_holder.activeSelf) _holder.SetActive(true);

        var feet = pm.transform.position;
        _holder.transform.position = feet;
        float now = Time.unscaledTime;
        if (now >= _nextGround && (feet - _groundedAt).sqrMagnitude > 0.04f)
        {
            _nextGround = now + GroundEvery;
            _groundedAt = feet;
            Ground(feet, pm.transform);
        }
    }

    /// <summary>From OverlayView.OnGUI (repaint): the distance of each ring on its left and right.</summary>
    public static void Labels(Camera cam)
    {
        if (!On || !Util.Alive(_holder) || !_holder.activeSelf || !Util.Alive(cam)) return;
        if (_style == null)
        {
            _style = new GUIStyle(GUI.skin.label) { fontSize = 13, alignment = TextAnchor.MiddleCenter, wordWrap = false };
            _style.normal.textColor = Color.white;
            _shadow = new GUIStyle(_style);
            _shadow.normal.textColor = new Color(0f, 0f, 0f, 0.85f);
        }
        var right = cam.transform.right;
        right.y = 0f;
        if (right.sqrMagnitude < 1e-4f) return;
        right.Normalize();
        float angle = Mathf.Atan2(right.z, right.x);
        var origin = _holder.transform.position;
        for (int r = 0; r < Count; r++)
        {
            var pts = Local[r];
            if (pts == null) continue;
            string text = $"{(r + 1) * Step} m";
            foreach (float a in new[] { angle, angle + Mathf.PI })
            {
                int i = Mathf.RoundToInt(Mod(a, 2f * Mathf.PI) / (2f * Mathf.PI) * Points) % Points;
                var sp = cam.WorldToScreenPoint(origin + pts[i] + Vector3.up * 0.15f);
                if (sp.z < 0.3f) continue;
                var rect = new Rect(sp.x - 30f, Screen.height - sp.y - 10f, 60f, 20f);
                GUI.Label(new Rect(rect.x + 1f, rect.y + 1f, rect.width, rect.height), text, _shadow);
                GUI.Label(rect, text, _style);
            }
        }
    }

    private static float Mod(float a, float m) => a - m * Mathf.Floor(a / m);

    private static PlayerMovement Player()
    {
        if (Util.Alive(_player) && _player.gameObject.activeInHierarchy) return _player;
        _player = null;
        float now = Time.unscaledTime;
        if (now < _nextFind) return null;
        _nextFind = now + 1f;
        var found = Object.FindObjectOfType<PlayerMovement>();
        if (Util.Alive(found)) _player = found;
        return _player;
    }

    private static bool Build()
    {
        Lines.Clear();
        _white ??= MakeMaterial(new Color(1f, 1f, 1f, 0.85f));
        _blue ??= MakeMaterial(new Color(0.45f, 0.7f, 1f, 0.85f));
        if (!Util.Alive(_white) || !Util.Alive(_blue))
        {
            _failed = true;
            Plugin.L.LogWarning("Range rings: no material to draw them with; they stay off.");
            return false;
        }
        _holder = new GameObject("ECAI range rings") { hideFlags = HideFlags.HideAndDontSave };
        Object.DontDestroyOnLoad(_holder);
        for (int r = 0; r < Count; r++)
        {
            var go = new GameObject($"ring {(r + 1) * Step} m") { hideFlags = HideFlags.HideAndDontSave };
            go.transform.SetParent(_holder.transform, false);
            var lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = false;
            lr.loop = true;
            lr.positionCount = Points;
            float radius = (r + 1) * Step;
            lr.widthMultiplier = 0.05f + radius * 0.0022f; // thicker further out, so the far ones stay visible
            lr.sharedMaterial = r % 2 == 0 ? _white : _blue;
            lr.shadowCastingMode = ShadowCastingMode.Off;
            lr.receiveShadows = false;
            Lines.Add(lr);
            var pts = new Vector3[Points];
            for (int i = 0; i < Points; i++)
            {
                float a = i * 2f * Mathf.PI / Points;
                pts[i] = new Vector3(Mathf.Cos(a) * radius, 0.06f, Mathf.Sin(a) * radius);
            }
            Local[r] = pts;
            Apply(r);
        }
        _groundedAt = new Vector3(float.MaxValue, 0f, 0f);
        Plugin.L.LogInfo($"Range rings: drawn every {Step} m out to {Count * Step} m with '{_white.shader.name}'.");
        return true;
    }

    /// <summary>Drops every ring point onto the ground below it (from 1.5 m above the player's feet to 4 m below).</summary>
    private static void Ground(Vector3 feet, Transform player)
    {
        int mask = Physics.DefaultRaycastLayers & ~(1 << player.gameObject.layer);
        for (int r = 0; r < Count; r++)
        {
            var pts = Local[r];
            if (pts == null) continue;
            for (int i = 0; i < Points; i++)
            {
                var p = pts[i];
                var from = feet + new Vector3(p.x, 1.5f, p.z); // below a ceiling indoors
                float y = 0.06f;
                if (Physics.Raycast(from, Vector3.down, out RaycastHit hit, 5.5f, mask, QueryTriggerInteraction.Ignore))
                    y = hit.point.y - feet.y + 0.06f;
                pts[i] = new Vector3(p.x, y, p.z);
            }
            Apply(r);
        }
    }

    private static void Apply(int r)
    {
        if (r >= Lines.Count || !Util.Alive(Lines[r])) return;
        var lr = Lines[r];
        var pts = Local[r];
        for (int i = 0; i < Points; i++) lr.SetPosition(i, pts[i]);
    }

    private static readonly string[] TextureSlots = { "_UnlitColorMap", "_BaseColorMap", "_MainTex" };
    private static readonly string[] ColorSlots = { "_UnlitColor", "_BaseColor", "_Color" };

    private static Material MakeMaterial(Color c)
    {
        Material source = null;
        foreach (var obj in Resources.FindObjectsOfTypeAll(Il2CppType.Of<Material>()))
        {
            var mat = obj?.TryCast<Material>();
            if (!Util.Alive(mat) || !Util.Alive(mat.shader) || mat.shader.name != "HDRP/Unlit") continue;
            source = mat;
            if (mat.renderQueue >= 3000) break; // a see-through one if there is one
        }
        Material m;
        if (source is not null) m = new Material(source);
        else
        {
            var shader = Shader.Find("HDRP/Unlit");
            if (!Util.Alive(shader)) return null;
            m = new Material(shader);
        }
        m.name = "ECAI range ring";
        m.hideFlags = HideFlags.HideAndDontSave;
        var white = new Texture2D(1, 1, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
        white.SetPixel(0, 0, Color.white);
        white.Apply();
        foreach (var p in TextureSlots)
            if (m.HasProperty(p)) m.SetTexture(p, white);
        foreach (var p in ColorSlots)
            if (m.HasProperty(p)) m.SetColor(p, c);
        if (m.HasProperty("_AlphaCutoffEnable")) m.SetFloat("_AlphaCutoffEnable", 0f);
        m.DisableKeyword("_ALPHATEST_ON");
        if (m.HasProperty("_EmissiveColor")) m.SetColor("_EmissiveColor", Color.black);
        return m;
    }
}
