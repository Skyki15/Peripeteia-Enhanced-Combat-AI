using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace EnhancedCombatAI;

/// <summary>
/// Every enemy bullet (Shoot.shotData, a hitscan ray from the muzzle toward the gun's aim point plus the game's random
/// spread). For fighting soldiers the spread is scaled by [Aim] GunSpread (the ray is turned back toward the aim
/// point), and how far each bullet passes from the target's chest (or head, if that's all the soldier sees) is measured three ways:
/// <list type="bullet">
/// <item>aim: where the mod told it to aim (its aim error);</item>
/// <item>gun: where the gun actually pointed (plus the game's turning lag);</item>
/// <item>shot: where the bullet went (plus the gun's spread).</item>
/// </list>
/// A summary goes to the log every 30 shots. For a target running sideways it also says how far ahead of it (along its
/// path) or behind it the bullets went, and how many came close, by gun and distance: the heavier the gun and the further
/// away the target, the further behind it they're meant to go (<see cref="Handling"/>).
/// </summary>
internal static class Shots
{
    private static readonly List<float> Aim = new(), Gun = new(), Shot = new(), Range = new();
    private static readonly List<float> Lead = new(), AimLead = new(), Speed = new();
    private static readonly List<float> GameSpread = new(), OurSpread = new();
    private static int _total, _near;
    /// <summary>Shots at someone running across the line of fire, and those within 0.3 m: by the gun's rank and by distance (Reach).</summary>
    private static readonly int[,] RunShots = new int[Handling.All.Length, 4], RunHits = new int[Handling.All.Length, 4];
    private static int _frame = -1;
    private static IntPtr _frameGun;

    /// <summary>A bullet is dealing its damage right now (inside Shoot.shotData).</summary>
    public static bool Firing => _flying.Gun != IntPtr.Zero && _flying.Frame == Time.frameCount;

    /// <summary>... and it's one of yours.</summary>
    public static bool Yours => Firing && _flying.Player;

    /// <summary>A bullet on its way: the gun, whether it's the player's, the frame, and where it was fired from.</summary>
    public struct Bullet
    {
        public IntPtr Gun;
        public bool Player;
        public int Frame;
        public Vector3 From;
    }

    private static Bullet _flying;

    /// <summary>Where the bullet on its way was fired from (not the fence the game sends it on from).</summary>
    public static Vector3 FiredFrom => _flying.From;

    /// <summary>
    /// A shotData call begins: true for a new bullet. Behind a see-through surface (a fence, leaves) and behind something
    /// the bullet breaks, the game calls shotData again from inside the first call, with a new ray: that's still the same
    /// bullet (false). <paramref name="outer"/> goes back to End when the call is over.
    /// </summary>
    public static bool Begin(Shoot gun, bool player, Vector3 from, out Bullet outer)
    {
        outer = _flying;
        var b = new Bullet { Gun = gun.Pointer, Player = player, Frame = Time.frameCount, From = from };
        if (outer.Gun == b.Gun && outer.Player == player && outer.Frame == b.Frame) return false;
        _flying = b;
        return true;
    }

    public static void End(Bullet outer) => _flying = outer;

    /// <summary>
    /// [Aim] Skill counts for the spread as much as for the soldier's own aim (AimModel): most of a miss is spread, so by itself the
    /// better aim made next to no difference. With half the skill it's twice as wide.
    /// </summary>
    private static float Skill => Mathf.Max(0.2f, Plugin.AimSkill.Value);

    /// <summary>Shoot.shotData prefix, once per bullet: what the game sends on behind a fence keeps the line it got here.</summary>
    public static void Pre(Shoot gun, ref Ray direction, bool shotbyPlayer)
    {
        if (shotbyPlayer || !Plugin.Enabled.Value) return;
        TacSoldier s = null;
        foreach (var x in Director.List)
            if (x.Usable && x.Gun is not null && x.Gun.Pointer == gun.Pointer) { s = x; break; }
        Topielec blind = null;
        var w = s?.W;
        if (s == null)
        {
            blind = Topielec.Holding(gun, out w);
            if (blind == null)
            {
                GameSniper(gun, ref direction);
                return;
            }
        }
        if (w == null) return;

        var o = direction.origin;
        var d = direction.direction;
        if (d.sqrMagnitude < 1e-6f) return;
        d.Normalize();
        var want = gun.shootDirection - o;
        float wantLen = want.magnitude;
        if (wantLen < 0.5f) return;
        want /= wantLen;

        float gameDeg = Vector3.Angle(want, d);
        float wider = blind?.Spread ?? 1f, scale = Plugin.GunSpread.Value / Skill * wider;
        // The game's cone (Shoot.conesize, its radius at the aim point; tan of its angle in degrees times the distance)
        // grows with every shot of a burst and starts at the enemy's own AimSpread (up to 23 degrees); past the weapon
        // class's limit the whole cone is shrunk, so the pattern keeps its shape but can't spray metres wide.
        float capDeg = w.MaxSpreadDeg * Plugin.SpreadLimit.Value / Skill * wider;
        float cone = gun.conesize;
        if (capDeg > 0f && cone > 1e-4f) scale = Mathf.Min(scale, wantLen * Mathf.Tan(capDeg * Mathf.Deg2Rad) / cone);
        if (w.Class == WClass.Shotgun && gun.ShotNumber > 1)
        {
            // A shotgun shot is two spreads: the pattern's centre (Shoot.oldDir) thrown off by the gun's cone like any
            // shot, then each pellet around that centre within Shoot.ConeRarius degrees. The centre is held to the
            // shotgun's limit like other guns; the pattern itself is tightened to [Aim] ShotgunPattern.
            var center = gun.oldDir.direction;
            if (center.sqrMagnitude > 1e-6f)
            {
                center.Normalize();
                var newCenter = Shrink(o, want, wantLen, center, scale);
                float pattern = gun.ConeRarius, capP = Plugin.ShotgunPattern.Value;
                float pf = pattern > capP && pattern < 85f ? Mathf.Tan(capP * Mathf.Deg2Rad) / Mathf.Tan(pattern * Mathf.Deg2Rad) : 1f;
                var pellet = Shrink(o, center, wantLen, d, pf);
                d = (Quaternion.FromToRotation(center, newCenter) * pellet).normalized;
                Turn(gun, ref direction, o, d);
                InfoPattern(w.Name, pattern, capP);
            }
        }
        else if (Mathf.Abs(scale - 1f) > 0.01f)
        {
            d = Shrink(o, want, wantLen, d, scale);
            Turn(gun, ref direction, o, d);
        }

        if (s == null) return;
        // Measure (one pellet per shot is enough for shotguns).
        if (_frame == Time.frameCount && _frameGun == gun.Pointer) return;
        _frame = Time.frameCount;
        _frameGun = gun.Pointer;
        var tgt = s.Squad?.Target;
        if (tgt == null || !tgt.Alive || !s.Visible) return;
        var c = s.HeadOnly ? tgt.Head : tgt.Center;
        if (s.HeadOnly) Stats.HeadShots++;
        float range = Vector3.Distance(o, c);
        var look = s.LastLook - o;
        float aimMiss = look.sqrMagnitude > 0.01f ? Miss(c, o, look.normalized) : 0f;
        float gunMiss = Miss(c, o, want);
        float shotMiss = Miss(c, o, d);
        s.RecordShot(shotMiss);
        Aim.Add(aimMiss);
        Gun.Add(gunMiss);
        Shot.Add(shotMiss);
        Range.Add(range);
        GameSpread.Add(gameDeg);
        OurSpread.Add(Vector3.Angle(want, d));
        _total++;
        if (shotMiss < 0.3f) _near++;

        // Sideways movement (across the line of fire) is what a shooter has to lead; along the line it doesn't matter.
        var lat = Util.Flat(tgt.Velocity);
        var fd = Util.Flat(d);
        if (fd.sqrMagnitude > 1e-4f)
        {
            fd.Normalize();
            lat -= Vector3.Dot(lat, fd) * fd;
        }
        float latSpeed = lat.magnitude;
        if (latSpeed > 2.5f)
        {
            var run = lat / latSpeed;
            Lead.Add(Along(c, o, d, run));
            AimLead.Add(look.sqrMagnitude > 0.01f ? Along(c, o, look.normalized, run) : 0f);
            Speed.Add(latSpeed);
            if (latSpeed > 5f)
            {
                int gunRank = s.W.Handling.Rank - 1, reach = range <= 7f ? 0 : range <= 15f ? 1 : range <= 30f ? 2 : 3;
                RunShots[gunRank, reach]++;
                if (shotMiss < 0.3f) RunHits[gunRank, reach]++;
            }
        }
        if (Shot.Count >= 30) Summary();
    }

    /// <summary>
    /// Gives the bullet its new line. The game sends a bullet on behind a fence, leaves or something it breaks along
    /// Shoot.generalDirection (set for every bullet, read only there), so that gets the same line.
    /// </summary>
    private static void Turn(Shoot gun, ref Ray direction, Vector3 o, Vector3 d)
    {
        direction = new Ray(o, d);
        gun.generalDirection = direction;
    }

    /// <summary>
    /// The ray from o along unit dir, its offset from the unit axis (measured where it crosses the axis's point at
    /// dist) scaled by f: 1 = unchanged, 0 = straight along the axis.
    /// </summary>
    private static Vector3 Shrink(Vector3 o, Vector3 axis, float dist, Vector3 dir, float f)
    {
        float along = Vector3.Dot(dir, axis);
        if (along <= 0.05f) return Vector3.SlerpUnclamped(axis, dir, f).normalized;
        var p = o + axis * dist;
        var cross = o + dir * (dist / along);
        return (p + (cross - p) * f - o).normalized;
    }

    private static readonly HashSet<string> Told = new();

    private static void InfoPattern(string weapon, float pattern, float cap)
    {
        if (!Told.Add("pattern:" + weapon)) return;
        Plugin.L.LogInfo($"Shotgun '{weapon}': the game spreads its pellets {pattern:0.#} deg around the pattern's centre; " +
                         (pattern > cap ? $"tightened to {cap:0.#} deg (ShotgunPattern)." : "already within ShotgunPattern, left as it is."));
    }

    // The game's own snipers (an overwatch zone, a laser that settles on the target, then one shot) aren't run by this
    // mod, but their shots go through here too: the shooter of each gun is looked up once.
    private static readonly Dictionary<int, EnemyController> Owners = new(); // by instance id, see Loadout.Done

    private static void GameSniper(Shoot gun, ref Ray direction)
    {
        int id = gun.GetInstanceID();
        if (!Owners.TryGetValue(id, out var ec))
        {
            ec = null;
            try { ec = gun.GetComponentInParent<EnemyController>(); } catch { }
            if (Owners.Count > 300) Owners.Clear();
            Owners[id] = ec;
        }
        if (!Util.Alive(ec) || !(Util.Alive(ec.SniperOverwatchZone) || ec.status == EnemyController.AIStatus.sniping)) return;
        var o = direction.origin;
        var d = direction.direction;
        if (d.sqrMagnitude < 1e-6f) return;
        d.Normalize();
        // Shoot.AimPoint is the point this shot was fired at (Fire_2 stores it before adding the cone).
        var want = gun.AimPoint - o;
        float len = want.magnitude;
        if (len < 0.5f) return;
        want /= len;
        float gameDeg = Vector3.Angle(want, d);
        float cap = Weapons.SniperSpreadDeg * Plugin.SpreadLimit.Value / Skill;
        float cone = gun.conesize;
        float f = cone > 1e-4f ? Mathf.Min(1f, len * Mathf.Tan(cap * Mathf.Deg2Rad) / cone) : 1f;
        if (f < 0.999f)
        {
            d = Shrink(o, want, len, d, f);
            Turn(gun, ref direction, o, d);
        }
        string who = ec.gameObject.name;
        if (Told.Add("sniper:" + who))
            Plugin.L.LogInfo($"The game's sniper '{who}' fired at {len:0} m: the game's spread put it {gameDeg:0.00} deg off where it aimed, " +
                             $"now {Vector3.Angle(want, d):0.00} deg (cone limited to {cap:0.##} deg, like the mod's snipers).");
    }

    /// <summary>How far ahead of point p, along direction run, the ray from o along unit dir passes (negative = behind).</summary>
    private static float Along(Vector3 p, Vector3 o, Vector3 dir, Vector3 run)
    {
        float t = Mathf.Max(0f, Vector3.Dot(p - o, dir));
        return Vector3.Dot(o + dir * t - p, run);
    }

    private static string AheadOrBehind(float m) => m >= 0f ? $"{m:0.00} m ahead" : $"{-m:0.00} m behind";

    /// <summary>How far the ray from o along unit dir passes from point p (in front of the muzzle).</summary>
    private static float Miss(Vector3 p, Vector3 o, Vector3 dir)
    {
        var op = p - o;
        float t = Vector3.Dot(op, dir);
        if (t < 0f) return op.magnitude;
        return (op - dir * t).magnitude;
    }

    private static void Summary()
    {
        Plugin.L.LogInfo($"Enemy shots at the target (last {Shot.Count}, at {Median(Range):0} m typical): bullets passed " +
                         $"{Median(Shot):0.00} m from the chest, or the head if that was all they saw (median; {_near} of {_total} so far within 0.3 m). " +
                         $"Of that, the mod's aim point was {Median(Aim):0.00} m off, the gun pointed {Median(Gun):0.00} m off, " +
                         $"the rest is the gun's spread (GunSpread {Plugin.GunSpread.Value:0.00}, SpreadLimit {Plugin.SpreadLimit.Value:0.00}, Skill {Skill:0.00}: " +
                         $"the game's own spread was {Median(GameSpread):0.00} deg, {Median(OurSpread):0.00} deg after the mod).");
        GameSpread.Clear();
        OurSpread.Clear();
        if (Lead.Count >= 5)
        {
            Plugin.L.LogInfo($"  At the target running sideways ({Lead.Count} shots, {Median(Speed):0.0} m/s typical): bullets passed " +
                             $"{AheadOrBehind(Median(Lead))} of it along its path, the mod's aim point {AheadOrBehind(Median(AimLead))} " +
                             "(behind it is meant: the heavier the gun and the further away the target, the more).");
            string runs = Runs();
            if (runs.Length > 0)
                Plugin.L.LogInfo("  At the target running at full speed so far, within 0.3 m (up to 7 m away / up to 15 m / up to 30 m / further), " +
                                 $"the easiest guns to handle first: {runs}.");
            Lead.Clear();
            AimLead.Clear();
            Speed.Clear();
        }
        Aim.Clear();
        Gun.Clear();
        Shot.Clear();
        Range.Clear();
    }

    /// <summary>"pistol 5 of 6 / 3 of 8 / - / -; assault rifle ..."</summary>
    private static string Runs()
    {
        var sb = new StringBuilder();
        foreach (var h in Handling.All)
        {
            int g = h.Rank - 1;
            if (RunShots[g, 0] + RunShots[g, 1] + RunShots[g, 2] + RunShots[g, 3] == 0) continue;
            if (sb.Length > 0) sb.Append("; ");
            sb.Append(h.Name);
            for (int i = 0; i < 4; i++)
                sb.Append(i > 0 ? " / " : " ").Append(RunShots[g, i] > 0 ? $"{RunHits[g, i]} of {RunShots[g, i]}" : "-");
        }
        return sb.ToString();
    }

    private static float Median(List<float> l)
    {
        if (l.Count == 0) return 0f;
        var a = l.ToArray();
        Array.Sort(a);
        return a[a.Length / 2];
    }
}
