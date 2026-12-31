using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace EnhancedCombatAI;

/// <summary>An enemy the game updates (noted from EnemyController.Update every frame), with its faction.</summary>
internal sealed class Npc
{
    public EnemyController Ec;
    public Transform Tr;
    public NavMeshAgent Agent;
    public HealthScript Hp;
    public IntPtr Key;
    public string Faction = "";
    public int FactionNo, Squad;
    public string Name = "?";
    /// <summary>He never sprints faster than this (m/s): Iskander. 0: no limit of his own.</summary>
    public float TopSpeed;
    /// <summary>So many grenades he carries, whatever the setting says (Iskander). 0: as many as everybody.</summary>
    public int Grenades;
    /// <summary>Once he goes for you he knows where you are all the time (Iskander, Soldier.Track.cs).</summary>
    public bool Tracks;
    public float Seen, NextInfo, BaseOffset = 0.9f;
    /// <summary>Its position (about 0.9 m above the floor) as of this frame's update.</summary>
    public Vector3 Pos;
    public readonly FireLine Line = new();

    // The last hit it took from its own side (for the kill line in the log).
    public float FriendlyHitAt = -999f, OtherHitAt = -999f;
    public string FriendlyHitBy;
    public bool DeathLogged;

    // Its last loud shot (when, how far it's heard, how alarming) and its last alarm call (Alarm).
    public float BangAt = -99f, BangRange, BangThreat, AlarmAt = -99f;

    /// <summary>Until then the game would have it flinch from the last bullet that hit it (Flinch).</summary>
    public float HurtsUntil = -99f;

    /// <summary>When it last knew of you or was hit by you, and what your last shot found (BulletDamage).</summary>
    public float FoughtYouAt = -99f;
    public int ShotFrame = -1;
    public bool CaughtOut;

    /// <summary>It's blind and goes by its ears (Topielec); null for everybody else.</summary>
    public Topielec Ears;

    /// <summary>Its round in the arena (Patrol).</summary>
    public Walker Walk;

    public Vector3 Feet => Pos - Vector3.up * BaseOffset;
    public bool Dead => !Util.Alive(Ec) || !Util.Alive(Tr) || (Util.Alive(Hp) && Hp.dead);
    public string Label => Director.Find(Ec)?.Label ?? Name;
}

/// <summary>
/// Everyone on a side, so that nobody shoots or bombs their own. "Their own" is anyone of the same faction
/// (EnemyController.Faction), the game's own test for friendly. The game doesn't stop friendly bullets or blasts
/// (Shoot.shotData and Explosion damage every hitbox they reach); it only keeps a hit enemy from turning on a shooter
/// of its own faction (EnemyController.tookDamage returns early for them).
/// </summary>
internal static class Allies
{
    private static readonly Dictionary<IntPtr, Npc> Map = new();
    public static readonly List<Npc> List = new();
    private static readonly List<Npc> Hit = new();
    private static float _nextPrune, _nextCheck, _nextSummary;

    // The body as the line test sees it: floor to head, a little wider than the shoulders.
    private const float BodyLow = 0.1f, BodyHigh = 1.5f, BodyRadius = 0.4f;
    /// <summary>Bullets spread and miss: the line counts as this much wider per metre (about 1.7 degrees).</summary>
    private const float ConeSlope = 0.03f;
    /// <summary>How far past the aim point a missed bullet is still worth worrying about.</summary>
    private const float PastTarget = 25f;

    // Counters for the log summary.
    public static int FriendlyHits, FriendlyKills, OtherHits, OtherKills, HeldStarts, ShieldStarts;
    public static float HeldSeconds;
    private static int _otherLogged;

    public static Npc Note(EnemyController ec)
    {
        var key = ec.Pointer;
        float now = Time.time;
        if (!Map.TryGetValue(key, out var n))
        {
            n = new Npc { Ec = ec, Key = key, Tr = ec.transform, Agent = ec.agent };
            string name = ec.CharacterName;
            string body = ec.gameObject.name;
            n.Name = string.IsNullOrEmpty(name) ? body : name;
            // (There's a friendly one too, 'friendly iskander Variant'.)
            if (n.Name.Contains("Iskander", StringComparison.OrdinalIgnoreCase) || body.Contains("Iskander", StringComparison.OrdinalIgnoreCase))
            {
                n.TopSpeed = 8f;
                n.Grenades = 20;
                n.Tracks = true;
                Util.InfoOnce("iskander-pace", $"'{n.Name}' sprints at {Mathf.Min(n.TopSpeed, Plugin.SprintSpeed.Value > 0f ? Plugin.SprintSpeed.Value : n.TopSpeed):0.#} m/s, the others at {Plugin.SprintSpeed.Value:0.#}.");
            }
            if (Topielec.Fits(body, name ?? "")) n.Ears = new Topielec(n);
            Map[key] = n;
            List.Add(n);
        }
        if (now >= n.NextInfo)
        {
            n.NextInfo = now + 2f;
            n.Faction = ec.Faction ?? "";
            n.FactionNo = ec.FactionNo;
            n.Squad = ec.squad;
            n.Hp = ec.health;
            n.Agent = ec.agent;
            if (Util.Alive(n.Agent)) n.BaseOffset = n.Agent.baseOffset;
        }
        n.Seen = now;
        n.Pos = n.Tr.position;
        return n;
    }

    public static Npc Of(EnemyController ec)
    {
        if (ec is null) return null;
        return Map.TryGetValue(ec.Pointer, out var n) ? n : Note(ec);
    }

    public static bool SameSide(Npc a, Npc b) =>
        a.Faction.Length > 0 || b.Faction.Length > 0 ? a.Faction == b.Faction : a.FactionNo == b.FactionNo;

    /// <summary>
    /// Is this target the enemy itself or one of its own side? In the arena the game can hand them each other (the log of
    /// 2026-12-22: Bandits after a Bandit, one of them 0 m away), and the whole squad went after it. Someone possessed
    /// (by the player) counts as nobody's friend, as in the game.
    /// </summary>
    public static bool OwnSide(EnemyController ec, Transform t)
    {
        if (!Util.Alive(ec) || !Util.Alive(t)) return false;
        var other = TargetInfo.Of(t)?.Npc;
        if (!Util.Alive(other)) return false;
        if (other.Pointer == ec.Pointer) return true;
        if (other.status == EnemyController.AIStatus.possessed || ec.status == EnemyController.AIStatus.possessed) return false;
        return SameSide(Of(ec), Of(other));
    }

    private static int _ownSideTold;

    /// <summary>Senses.seeTarget: false = the game must not make this one its target (its own side).</summary>
    public static bool MayTarget(EnemyController ec, Transform t)
    {
        if (!OwnSide(ec, t)) return true;
        if (_ownSideTold < 10)
        {
            _ownSideTold++;
            var other = TargetInfo.Of(t).Npc;
            string who = other.Pointer == ec.Pointer
                ? "itself"
                : $"'{Of(other).Label}' of its own side, {(t.position - ec.transform.position).magnitude:0.0} m away";
            Plugin.L.LogInfo($"[own side] '{Of(ec).Label}' (faction '{Of(ec).Faction}', {ec.status}, suspicion {ec.suspicionLevel:0.00}) " +
                             $"was about to take {who} for an enemy: stopped" + (_ownSideTold == 10 ? " (no more of these lines)." : "."));
        }
        return false;
    }

    /// <summary>How close in front of the player one of them has to be to count as the player's human shield.</summary>
    public const float ShieldRange = 4f;

    private static readonly Dictionary<int, bool> PlayerTargets = new(); // by instance id, see Loadout.Done

    /// <summary>Is this target transform (part of) the player?</summary>
    /// <summary>A knocked-out or dead NPC (never the player): nothing left to fight.</summary>
    public static bool Downed(Transform t)
    {
        if (!Util.Alive(t)) return false;
        var ti = TargetInfo.Of(t);
        return ti != null && ti.Player is null && !ti.Alive;
    }

    public static bool IsPlayer(Transform t)
    {
        if (!Util.Alive(t)) return false;
        int id = t.GetInstanceID();
        if (PlayerTargets.TryGetValue(id, out bool p)) return p;
        var ti = TargetInfo.Of(t);
        p = ti != null && ti.Player is not null;
        if (PlayerTargets.Count > 500) PlayerTargets.Clear();
        PlayerTargets[id] = p;
        return p;
    }

    /// <summary>Is this NPC, or the squad it fights in, after someone who isn't the player (and still on their feet)?</summary>
    public static bool FightsOthers(EnemyController ec)
    {
        var own = ec.currentTarget;
        var t = Director.Find(ec)?.Squad?.Target?.Raw ?? own;
        return Util.Alive(t) && !IsPlayer(t) && !IsPlayer(own) && !Downed(t);
    }

    /// <summary>
    /// The nearest squadmate of <paramref name="self"/> that a shot from <paramref name="from"/> at
    /// <paramref name="aim"/> could hit: in front of the aim point (and, with <paramref name="pastTarget"/>, up to 25 m
    /// behind it, where misses go), near the line by its body's width plus the bullets' spread at that distance, and
    /// not behind a wall that stops them. The shooter's target is never counted (when it fights one of its own faction).
    /// </summary>
    public static Npc InLine(Npc self, Vector3 from, Vector3 aim, Transform target, bool pastTarget, out float along, out float aimDist)
    {
        along = 0f;
        var d = aim - from;
        aimDist = d.magnitude;
        if (aimDist < 0.3f) return null;
        var dir = d / aimDist;
        float len = aimDist + (pastTarget ? PastTarget : 0.5f);
        var end = from + dir * len;
        float now = Time.time;
        Npc best = null;
        float bestT = float.MaxValue;
        for (int i = 0; i < List.Count; i++)
        {
            var n = List[i];
            if (n == self || now - n.Seen > 0.5f || !SameSide(n, self)) continue;
            var feet = n.Feet;
            // Quick reject: nowhere near the line's length.
            float tc = Vector3.Dot(feet - from, dir);
            if (tc < -1.5f || tc > len + 1.5f) continue;
            float dist2 = SegSeg(from, end, feet + Vector3.up * BodyLow, feet + Vector3.up * BodyHigh, out float s, out _);
            float t = s * len;
            float r = BodyRadius + t * ConeSlope;
            if (dist2 > r * r || t >= bestT) continue;
            if (n.Dead) continue;
            if (target is not null && Util.IsUnder(target, n.Tr)) continue;
            // A wall on the line before it stops the bullets (characters don't count).
            Rays.Spend(1);
            if (t > 0.6f && Rays.Blocked(from, from + dir * (t - 0.4f), out _)) continue;
            best = n;
            bestT = t;
        }
        along = bestT;
        return best;
    }

    /// <summary>
    /// Would a grenade going off at <paramref name="spot"/> catch anyone of <paramref name="side"/>'s faction: someone
    /// within <paramref name="radius"/> of it with nothing in between that stops a blast, or someone on the way there?
    /// <paramref name="thrower"/> is checked where it stands too.
    /// </summary>
    /// <param name="himself">false: not he himself, only the others</param>
    public static bool BlastWouldHit(Npc side, Vector3 spot, float radius, out string who, bool himself = true)
    {
        who = null;
        float now = Time.time;
        var center = spot + Vector3.up * 0.3f;
        for (int i = 0; i < List.Count; i++)
        {
            var n = List[i];
            if (now - n.Seen > 0.5f || !SameSide(n, side) || n.Dead || (!himself && ReferenceEquals(n, side))) continue;
            var feet = n.Feet;
            if (Vector3.Distance(feet, spot) < radius + 0.5f)
            {
                Rays.Spend(1);
                if (!Rays.Blocked(center, feet + Vector3.up * 1.1f, out _))
                {
                    who = $"{n.Label} is {Vector3.Distance(feet, spot):0.0} m from the spot";
                    return true;
                }
            }
            // On the way there (the game's own search and following run to where you were).
            var ag = n.Agent;
            if (Util.Alive(ag) && ag.isActiveAndEnabled && ag.hasPath && Vector3.Distance(ag.destination, spot) < radius &&
                Vector3.Distance(feet, spot) < 35f)
            {
                who = $"{n.Label} is heading there";
                return true;
            }
        }
        return false;
    }

    /// <summary>Closest points of segments p1-q1 and p2-q2 (Ericson). Returns the squared distance; s and t are 0-1 along each.</summary>
    private static float SegSeg(Vector3 p1, Vector3 q1, Vector3 p2, Vector3 q2, out float s, out float t)
    {
        var d1 = q1 - p1;
        var d2 = q2 - p2;
        var r = p1 - p2;
        float a = Vector3.Dot(d1, d1), e = Vector3.Dot(d2, d2), f = Vector3.Dot(d2, r);
        if (a <= 1e-6f && e <= 1e-6f)
        {
            s = t = 0f;
            return r.sqrMagnitude;
        }
        if (a <= 1e-6f)
        {
            s = 0f;
            t = Mathf.Clamp01(f / e);
        }
        else
        {
            float c = Vector3.Dot(d1, r);
            if (e <= 1e-6f)
            {
                t = 0f;
                s = Mathf.Clamp01(-c / a);
            }
            else
            {
                float b = Vector3.Dot(d1, d2);
                float denom = a * e - b * b;
                s = denom > 1e-6f ? Mathf.Clamp01((b * f - c * e) / denom) : 0f;
                t = (b * s + f) / e;
                if (t < 0f)
                {
                    t = 0f;
                    s = Mathf.Clamp01(-c / a);
                }
                else if (t > 1f)
                {
                    t = 1f;
                    s = Mathf.Clamp01((b - c) / a);
                }
            }
        }
        var c1 = p1 + d1 * s;
        var c2 = p2 + d2 * t;
        return (c1 - c2).sqrMagnitude;
    }

    // ------------------------------------------------------------------ the game's own shooters

    /// <summary>
    /// An enemy the mod doesn't steer (not fighting under it, or out of ammo and left to the game for a moment) is about
    /// to run the game's attack code: hold its trigger while a squadmate is in its line of fire, like the mod's own.
    /// True = let the game's code run.
    /// </summary>
    public static bool LetGameFire(EnemyController ec)
    {
        if (!Plugin.AvoidFriendlyFire.Value) return true;
        var gun = ec.attachedGun;
        if (!Util.Alive(gun) || gun.reloading || gun.CurrentAmmoCount <= 0 || ec.raiseTimer < 1f) return true;
        var self = Of(ec);
        if (self == null) return true;
        var mz = gun.muzzle;
        var from = Util.Alive(mz) ? mz.position : self.Pos + Vector3.up * 0.5f;
        if (!self.Line.Hold(self, gun, from, gun.shootDirection, ec.currentTarget, true)) return true;
        gun.releaseTrigger();
        return false;
    }

    private static readonly Dictionary<IntPtr, Npc> ByGun = new();
    private static readonly Dictionary<IntPtr, float> NotAnEnemyGun = new();
    public static int GateHolds;

    /// <summary>
    /// The gun's own fire call (Shoot.Fire with a target), which every enemy shot goes through: besides the attack
    /// state the mod steers, the game fires from other states (and directly while an enemy panics on fire). An enemy
    /// gun holds fire there too while its own side is in the line. The player's guns and possessed enemies are left
    /// alone. True = let it fire.
    /// </summary>
    public static bool GateShot(Shoot gun, Vector3 target)
    {
        if (!Plugin.AvoidFriendlyFire.Value || !Plugin.Enabled.Value || gun is null) return true;
        var n = ShooterOf(gun);
        if (n == null || !Util.Alive(n.Ec) || n.Ec.status == EnemyController.AIStatus.possessed) return true;
        var mz = gun.muzzle;
        var from = Util.Alive(mz) ? mz.position : n.Pos + Vector3.up * 0.5f;
        var s = Director.Find(n.Ec);
        if (s is { Blade: true }) return true; // nothing flies out of a sword
        bool sees = s == null || s.Visible;
        var tgt = s?.Squad?.Target?.Raw ?? n.Ec.currentTarget;
        bool hold = n.Line.Hold(n, gun, from, target, tgt, sees);
        if (!hold) return true;
        GateHolds++;
        return false;
    }

    /// <summary>The NPC with this gun in its hands (null: the player's, or lying around).</summary>
    public static Npc ShooterOf(Shoot gun)
    {
        var key = gun.Pointer;
        if (ByGun.TryGetValue(key, out var n) && Holds(n.Ec, gun)) return n;
        ByGun.Remove(key);
        float now = Time.time;
        if (NotAnEnemyGun.TryGetValue(key, out float until) && now < until) return null;
        for (int i = 0; i < List.Count; i++)
        {
            var c = List[i];
            if (!Holds(c.Ec, gun)) continue;
            ByGun[key] = c;
            return c;
        }
        // The player's gun, or an enemy not seen yet: look again in a few seconds.
        if (NotAnEnemyGun.Count > 200) NotAnEnemyGun.Clear();
        NotAnEnemyGun[key] = now + 3f;
        return null;
    }

    /// <summary>
    /// This living NPC really has this gun in its hands. A dead or knocked-out NPC keeps pointing at the gun it dropped
    /// (attachedGun isn't cleared), so a gun the player picked up from a body was taken for that NPC's and its shots were
    /// held back whenever one of the NPC's squadmates was in the line - that is, whenever the player aimed at them.
    /// </summary>
    private static bool Holds(EnemyController ec, Shoot gun)
    {
        if (!Util.Alive(ec) || ec.attachedGun is not { } g || g.Pointer != gun.Pointer) return false;
        var hp = ec.health;
        if (Util.Alive(hp) && (hp.dead || hp.unconcious)) return false;
        return gun.transform.IsChildOf(ec.transform); // still on this NPC, not in someone else's hands
    }

    // ------------------------------------------------------------------ what happened (the log)

    /// <summary>EnemyController.tookDamage: an enemy was hurt by another enemy (a dealer with an EnemyController).</summary>
    public static void OnHit(EnemyController victim, Transform dealer, int dmg)
    {
        EnemyController sec = null;
        if (Util.Alive(dealer))
        {
            sec = dealer.GetComponent<EnemyController>();
            if (!Util.Alive(sec)) sec = dealer.GetComponentInParent<EnemyController>();
        }
        if (!Util.Alive(sec) || sec.Pointer == victim.Pointer)
        {
            // Hurt by someone else (you, a fall, fire...): a death after this isn't its own side's doing.
            if (Map.TryGetValue(victim.Pointer, out var hurt))
            {
                hurt.FriendlyHitAt = -999f;
                hurt.OtherHitAt = -999f;
            }
            return;
        }
        var v = Of(victim);
        var sh = Of(sec);
        if (v == null || sh == null) return;
        string cause = Shots.Firing ? "a bullet" : Grenades.Blasting ? "a grenade blast" : "something else (melee, fire...)";
        float now = Time.time;
        if (SameSide(v, sh))
        {
            FriendlyHits++;
            v.FriendlyHitAt = now;
            v.FriendlyHitBy = $"{sh.Label} ({cause})";
            v.DeathLogged = false;
            if (!Hit.Contains(v)) Hit.Add(v);
            Plugin.L.LogInfo($"[friendly fire] {v.Label} (faction '{v.Faction}') was hit by its own side: {sh.Label}, " +
                             $"{cause}, {dmg} damage. Shooter: {Shooter(sh)}");
        }
        else
        {
            OtherHits++;
            if (_otherLogged < 12)
            {
                _otherLogged++;
                Plugin.L.LogInfo($"[faction fight] {v.Label} (faction '{v.Faction}') was hit by {sh.Label} of faction " +
                                 $"'{sh.Faction}', {cause}, {dmg} damage. Shooter: {Shooter(sh)}" +
                                 (_otherLogged == 12 ? " (no more of these lines; they're counted in the summary)" : ""));
            }
            v.FriendlyHitAt = -999f;
            if (!Hit.Contains(v)) Hit.Add(v);
            v.FriendlyHitBy = null;
            v.DeathLogged = false;
            v.OtherHitAt = now;
        }
    }

    private static string Shooter(Npc sh)
    {
        var s = Director.Find(sh.Ec);
        var line = sh.Line;
        string lineText = !Plugin.AvoidFriendlyFire.Value ? "the squadmate check is off"
            : Time.time - line.LastShield < 0.15f ? "it shot through a squadmate you were hiding behind (human shield)"
            : line.Blocked ? "its check saw a squadmate in the line (so it shouldn't have fired)"
            : "its check saw the line clear (a miss going past you, or the squadmate stepped in)";
        lineText += $"; game status {sh.Ec.status}";
        if (s == null || s.Released)
            return $"not under the mod (the game's own AI, status {sh.Ec.status}); {lineText}";
        return $"under the mod, {s.State}, {(s.Visible ? "seeing its target" : "not seeing its target")}; {lineText}";
    }

    /// <summary>From the director every frame: deaths after friendly hits, a summary now and then, dropping the gone.</summary>
    public static void Tick(float now)
    {
        if (now >= _nextCheck)
        {
            _nextCheck = now + 0.25f;
            for (int i = Hit.Count - 1; i >= 0; i--)
            {
                var v = Hit[i];
                bool friendly = now - v.FriendlyHitAt < 5f;
                bool other = now - v.OtherHitAt < 5f;
                if (!friendly && !other)
                {
                    Hit.RemoveAt(i);
                    continue;
                }
                if (v.DeathLogged || !(Util.Alive(v.Hp) && v.Hp.dead)) continue;
                v.DeathLogged = true;
                Hit.RemoveAt(i);
                if (friendly)
                {
                    // A bullet or blast that kills does it on the spot; later, something else finished it.
                    float after = now - v.FriendlyHitAt;
                    if (after < 0.6f)
                    {
                        FriendlyKills++;
                        Plugin.L.LogInfo($"[friendly fire] {v.Label} was killed by its own side: {v.FriendlyHitBy}");
                    }
                    else
                        Plugin.L.LogInfo($"[friendly fire] {v.Label} died {after:0.0} s after its own side hit it ({v.FriendlyHitBy}); " +
                                         "something else finished it");
                }
                else OtherKills++;
            }
        }
        if (now >= _nextSummary)
        {
            _nextSummary = now + 60f;
            if (FriendlyHits + OtherHits + HeldStarts > 0)
                Plugin.L.LogInfo($"Friendly fire so far: {FriendlyHits} hits on their own side ({FriendlyKills} died of them); " +
                                 $"held fire {HeldStarts} times ({HeldSeconds:0} s in all) for a squadmate in the line " +
                                 $"({GateHolds} shots stopped at the gun itself, outside the mod's attack code), " +
                                 $"{ShieldStarts} times shot through a squadmate you hid behind. Fights between factions: {OtherHits} hits, " +
                                 $"{OtherKills} deaths.");
        }
        if (now < _nextPrune) return;
        _nextPrune = now + 2f;
        for (int i = List.Count - 1; i >= 0; i--)
        {
            var n = List[i];
            if (now - n.Seen < 3f && Util.Alive(n.Ec)) continue;
            Map.Remove(n.Key);
            List.RemoveAt(i);
            Hit.Remove(n);
        }
    }
}

/// <summary>
/// One shooter's line of fire: is one of its own side in it? Checked every 0.1 s while it shoots.
/// <list type="bullet">
/// <item>Fighting another faction: never through its own side, nor past the target where misses go.</item>
/// <item>Fighting the player: a squadmate right in front of the gun, or covering fire at a spot where the player
/// can't be seen, holds it. But when the player hides right behind one of them (within 4 m), the others keep
/// shooting through it for [Squad] HumanShieldTime, and its body takes the bullets (not the Topielecs). Squadmates behind the player
/// aren't checked: misses can hit them.</item>
/// </list>
/// Once the line is blocked it has to stay clear for 0.3 s before they fire again.
/// </summary>
internal sealed class FireLine
{
    public bool Blocked;
    /// <summary>The one in the line is the player's human shield (right in front of the player, who it's fighting).</summary>
    public bool Shield;
    public Npc Who;
    public float BlockedSince = -1f, LastShield = -999f, Along;
    private float _nextCheck, _clearSince = -1f, _lastHold = -999f;
    // Asked once per frame at most (the mod's trigger check and the gun's own fire call both ask).
    private int _frame = -1;
    private bool _frameHold;

    /// <summary>True = hold fire now.</summary>
    public bool Hold(Npc self, Shoot gun, Vector3 from, Vector3 aim, Transform target, bool seesTarget)
    {
        int frame = Time.frameCount;
        if (frame == _frame) return _frameHold;
        _frame = frame;
        _frameHold = Decide(self, gun, from, aim, target, seesTarget);
        return _frameHold;
    }

    private bool Decide(Npc self, Shoot gun, Vector3 from, Vector3 aim, Transform target, bool seesTarget)
    {
        float now = Time.time;
        if (now >= _nextCheck)
        {
            _nextCheck = now + 0.1f;
            bool vsPlayer = Allies.IsPlayer(target);
            // (A Topielec shoots at a noise. Unless its click has just found someone there, the bullets fly on.)
            var who = Allies.InLine(self, from, aim, target, !vsPlayer || self.Ears is { Touches: false }, out float along, out float aimDist);
            if (who != null)
            {
                if (!Blocked) BlockedSince = now;
                Blocked = true;
                Who = who;
                Along = along;
                // (A Topielec only shoots at a noise, not at someone it sees behind another one: it never shoots through its own.)
                Shield = vsPlayer && self.Ears is null && aimDist - along < Allies.ShieldRange;
                _clearSince = -1f;
            }
            else if (Blocked)
            {
                if (_clearSince < 0f) _clearSince = now;
                else if (now - _clearSince >= 0.3f)
                {
                    Blocked = false;
                    Shield = false;
                    Who = null;
                }
            }
        }
        if (!Blocked) return false;
        // The player hiding right behind one of them: the others shoot through it for a while.
        if (Shield && seesTarget && now - BlockedSince < Plugin.ShieldTime.Value)
        {
            if (now - LastShield > 0.5f) Allies.ShieldStarts++;
            LastShield = now;
            return false;
        }
        if (now - _lastHold > 0.5f) Allies.HeldStarts++;
        _lastHold = now;
        Allies.HeldSeconds += Time.deltaTime;
        return true;
    }
}
