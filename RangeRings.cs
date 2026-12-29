using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace EnhancedCombatAI;

/// <summary>
/// [Debug] ShowRangeRings: rings on the ground around the player every 10 m out to 100 m (the farthest SightRange),
/// with their distance written on each where you look, for tuning [Ranges].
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

    /// <summary>
    /// From OverlayView.OnGUI (repaint): the distance of each ring, on the ring, where it's in the picture. One left and one
    /// right of the middle, each ring's further out than the one before, so that the far ones, close together on the
    /// screen, don't cover each other.
    /// </summary>
    public static void Labels(Camera cam)
    {
        if (!On || !Util.Alive(_holder) || !_holder.activeSelf || !Util.Alive(cam)) return;
        int size = Mathf.Max(12, Mathf.RoundToInt(Screen.height / 64f));
        if (_style == null || _style.fontSize != size)
        {
            _style = new GUIStyle(GUI.skin.label) { fontSize = size, alignment = TextAnchor.MiddleCenter, wordWrap = false };
            _shadow = new GUIStyle(_style);
            _shadow.normal.textColor = new Color(0f, 0f, 0f, 0.85f);
        }
        var view = new View(cam, _holder.transform.position);
        float now = Time.unscaledTime;
        if (now >= _nextPlace)
        {
            _nextPlace = now + PlaceEvery;
            Place(cam, view, size);
        }
        foreach (var (ring, column) in Spots)
        {
            if (!InPicture(cam, view, ring, column, size, out var rect, out _)) continue;
            string text = $"{(ring + 1) * Step} m";
            _style.normal.textColor = ring % 2 == 0 ? Color.white : new Color(0.6f, 0.8f, 1f);
            GUI.Label(new Rect(rect.x + 1f, rect.y + 1f, rect.width, rect.height), text, _shadow);
            GUI.Label(rect, text, _style);
        }
    }

    // Where the numbers stand: a ring and a column of the picture (0 = the middle, -1 and 1 = its edges).
    private const float FirstColumn = 0.08f, ColumnStep = 0.085f, PlaceEvery = 0.1f;
    private static readonly List<(int ring, float column)> Spots = new();
    private static readonly List<Rect> Taken = new();
    private static float _nextPlace;

    /// <summary>The camera, seen from the middle of the rings, flat.</summary>
    private readonly struct View
    {
        public readonly Vector3 Origin, From, Ahead, Right;
        public readonly float Wide;

        public View(Camera cam, Vector3 origin)
        {
            var t = cam.transform;
            Origin = origin;
            From = t.position - origin;
            From.y = 0f;
            var ahead = t.forward;
            if (Mathf.Abs(ahead.y) > 0.98f) ahead = ahead.y < 0f ? t.up : -t.up; // straight down or up
            ahead.y = 0f;
            Ahead = ahead.normalized;
            Right = new Vector3(Ahead.z, 0f, -Ahead.x);
            Wide = Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * Screen.width / Screen.height;
        }
    }

    /// <summary>Finds a place for each number: in the picture, not on another one, and not behind a wall.</summary>
    private static void Place(Camera cam, in View view, int size)
    {
        Spots.Clear();
        Taken.Clear();
        var eye = cam.transform.position;
        for (int r = 0; r < Count; r++)
            for (int side = 1; side >= -1; side -= 2)
                for (int k = 0; k < 2 * Count; k++)
                {
                    int at = r + (k % 2 == 0 ? k / 2 : -(k + 1) / 2); // its own column, else the nearest that works
                    if (at < 0 || at > Count) continue;
                    float column = side * (FirstColumn + at * ColumnStep);
                    if (!InPicture(cam, view, r, column, size, out var rect, out var spot) || Overlaps(rect)) continue;
                    spot.y += 0.3f; // over bumps in the ground
                    if (Rays.Blocked(eye, spot, out float d) && d < Vector3.Distance(eye, spot) - 0.5f) continue;
                    Spots.Add((r, column));
                    Taken.Add(rect);
                    break;
                }
    }

    private static bool Overlaps(Rect a)
    {
        foreach (var b in Taken)
            if (a.x < b.x + b.width && b.x < a.x + a.width && a.y < b.y + b.height && b.y < a.y + a.height) return true;
        return false;
    }

    /// <summary>Where this ring crosses that column of the picture, and the rectangle for its number just above. False = not in the picture.</summary>
    private static bool InPicture(Camera cam, in View view, int ring, float column, int size, out Rect rect, out Vector3 spot)
    {
        rect = default;
        spot = default;
        var pts = Local[ring];
        if (pts == null) return false;
        float radius = (ring + 1) * Step;
        var dir = (view.Ahead + view.Right * (column * view.Wide)).normalized;
        float b = Vector3.Dot(view.From, dir), c = view.From.sqrMagnitude - radius * radius;
        if (c >= 0f) return false; // the camera is outside this ring
        var p = view.From + dir * (Mathf.Sqrt(b * b - c) - b);
        float i = Mod(Mathf.Atan2(p.z, p.x), 2f * Mathf.PI) / (2f * Mathf.PI) * Points;
        int n = (int)i;
        spot = view.Origin + Vector3.Lerp(pts[n % Points], pts[(n + 1) % Points], i - n);
        var sp = cam.WorldToScreenPoint(spot);
        float w = size * 4f, h = size * 1.4f;
        rect = new Rect(sp.x - w * 0.5f, Screen.height - sp.y - h, w, h);
        return sp.z > 0.3f && rect.x > 0f && rect.x + w < Screen.width && rect.y > 0f && rect.y + h < Screen.height;
    }

    private static float Mod(float a, float m) => a - m * Mathf.Floor(a / m);

    internal static PlayerMovement Player()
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
