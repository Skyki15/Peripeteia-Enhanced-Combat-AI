using System;
using System.Collections.Generic;
using UnityEngine;

namespace EnhancedCombatAI;

internal enum Role { Rifleman, Support, Flanker, Marksman }

/// <summary>
/// A squad in a fight: the game's squad number within a faction (or, for enemies without one, those of a faction
/// fighting the same target within 25 m). It shares what its members see, measures how much room there is around the
/// fight (close quarters or open), hands out roles, decides who may move (bounding overwatch), who covers a reloading
/// or moving squadmate with suppressive fire, when to send a flanker, and how long to hold after losing the target.
/// </summary>
internal sealed class TacSquad
{
    public static readonly List<TacSquad> All = new();

    public readonly int Faction, Id;
    public readonly bool AdHoc;
    /// <summary>Of one who keeps what he knows to himself (Npc.Tracks): nobody else joins it.</summary>
    private bool _alone;
    public readonly List<TacSoldier> Members = new();

    public TargetInfo Target;
    public Vector3 Lkp;
    public bool HasLkp;
    public float LastContact = -999f, ContactSince = -999f;
    public Vector3 ThreatFeet, ThreatCenter, ThreatEye, Centroid;
    private int _threatFrame = -1;

    public float Space = 20f;
    public bool Cqb, Roofed;
    private float _nextSpace, _nextTick, _nextRoles;
    private bool _rolesDirty = true;

    private float _flankCooldownUntil;
    private TacSoldier _flanker;
    private float _flankUntil;
    private TacSoldier _pointMan;

    private readonly List<(TacSoldier who, float until)> _coverRequests = new();
    public float LastBark = -999f;

    private TacSquad(int faction, int id, bool adHoc)
    {
        Faction = faction;
        Id = id;
        AdHoc = adHoc;
        Search = new SquadSearch(this);
    }

    /// <summary>The squad's search after losing the target (see SquadSearch).</summary>
    public readonly SquadSearch Search;
    /// <summary>How the target was moving when last seen (where it was heading).</summary>
    public Vector3 LastSeenVelocity;

    public bool Holding => Plugin.Enabled.Value && (Time.time - LastContact < Plugin.HoldTime.Value || Search.Active);
    public float LostFor => Time.time - LastContact;
    public bool InContact => Time.time - LastContact < 1.5f;

    // ------------------------------------------------------------------ membership

    public static void Join(TacSoldier s)
    {
        var ec = s.Ec;
        int faction = ec.FactionNo, id = ec.squad;
        TacSquad sq = null;
        if (s.Self.Tracks) sq = new TacSquad(faction, -1, true) { _alone = true };
        else if (id > 0)
        {
            foreach (var x in All)
                if (!x.AdHoc && x.Faction == faction && x.Id == id) { sq = x; break; }
            sq ??= new TacSquad(faction, id, false);
        }
        else
        {
            var tgt = ec.currentTarget;
            foreach (var x in All)
            {
                if (!x.AdHoc || x._alone || x.Faction != faction || x.Members.Count == 0) continue;
                if (Util.FlatDist(x.Centroid, s.Tr.position) > 25f) continue;
                if (x.Target != null && Util.Alive(tgt) && x.Target.Key != tgt.Pointer) continue;
                sq = x;
                break;
            }
            sq ??= new TacSquad(faction, -1, true);
        }
        if (!All.Contains(sq)) All.Add(sq);
        sq.Add(s);
    }

    private void Add(TacSoldier s)
    {
        s.Squad = this;
        Members.Add(s);
        // Roles right away: a machine gunner joining used to count as a rifleman until the next squad update, long
        // enough to "push in" at close quarters if it rolled aggressive.
        AssignRoles(Time.time);
        if (Target == null && Util.Alive(s.Ec.currentTarget) && !Allies.OwnSide(s.Ec, s.Ec.currentTarget))
            Target = TargetInfo.Of(s.Ec.currentTarget);
        // It just started fighting: the game's AI knows where the target is (the newest knowledge in the squad).
        if (!s.Ec.emptyLKP && (!HasLkp || !InContact))
        {
            var lkp = s.Ec.LKP;
            if (UnityEngine.AI.NavMesh.SamplePosition(lkp, out UnityEngine.AI.NavMeshHit hit, 2.5f, s.Agent.areaMask)) lkp = hit.position;
            Lkp = lkp;
            HasLkp = true;
        }
        ReportContact();
        Centroid = s.Feet;
        Refresh(true);
    }

    public void Remove(TacSoldier s)
    {
        Members.Remove(s);
        _rolesDirty = true;
        if (_flanker == s) _flanker = null;
        if (_pointMan == s) _pointMan = null;
        _coverRequests.RemoveAll(r => r.who == s);
        if (Members.Count == 0) All.Remove(this);
    }

    // ------------------------------------------------------------------ shared picture of the target

    /// <summary>Where the threat is as far as this squad knows: live while someone sees it, else the last known position.</summary>
    public void Refresh(bool force = false)
    {
        if (!force && _threatFrame == Time.frameCount) return;
        _threatFrame = Time.frameCount;
        if (Target != null && Target.Alive)
        {
            Target.Refresh();
            if (Time.time - LastContact < 0.35f)
            {
                Lkp = Target.Feet;
                HasLkp = true;
                LastSeenVelocity = Target.Velocity;
                ThreatFeet = Target.Feet;
                ThreatCenter = Target.Center;
                ThreatEye = Target.Head;
                return;
            }
        }
        if (!HasLkp && Target != null && Target.Alive)
        {
            Lkp = Target.Feet;
            HasLkp = true;
        }
        ThreatFeet = Lkp;
        ThreatCenter = Lkp + Vector3.up * 1.1f;
        ThreatEye = Lkp + Vector3.up * 1.55f;
    }

    public void ReportContact()
    {
        float now = Time.time;
        if (now - LastContact > 3f) ContactSince = now;
        LastContact = now;
    }

    /// <summary>The squad's machine gunner is laying down fire (or did in the last 4 s): its riflemen and pistol users push.</summary>
    public bool GunnerCovering;
    private float _gunnerCoverUntil;

    /// <summary>
    /// Fire and move up: while a support gunner (machine gunner, or the rifleman a bigger squad made one) keeps
    /// shooting at the target, the squad's careful members (riflemen, pistol users) push in like shotgunners. It
    /// lasts 4 s past its last shot, so a burst pause doesn't stop them.
    /// </summary>
    private void UpdateGunnerCover(float now)
    {
        TacSoldier gunner = null;
        if (Plugin.PushUnderGunner.Value)
            foreach (var m in Members)
                if (m.Role == Role.Support && m.Usable && now - m.LastShotAt < 1.5f && m.State != Tac.Reload)
                {
                    gunner = m;
                    break;
                }
        if (gunner != null) _gunnerCoverUntil = now + 4f;
        bool was = GunnerCovering;
        GunnerCovering = now < _gunnerCoverUntil;
        if (GunnerCovering == was) return;
        int careful = 0;
        foreach (var m in Members)
            if (m.W != null && m.W.Push == PushStyle.Careful && m.Role is Role.Rifleman or Role.Flanker && !m.RolledAggressive) careful++;
        if (careful == 0) return; // nobody it changes anything for
        if (GunnerCovering)
        {
            Stats.GunnerPushes++;
            Plugin.Decision($"[squad {Faction}/{Id}] {gunner.Label} is laying down fire: {careful} rifleman/pistol user(s) push in");
        }
        else Plugin.Decision($"[squad {Faction}/{Id}] the machine gunner stopped firing: riflemen and pistol users keep their distance again");
    }

    private float _nextShotsLog;

    /// <summary>
    /// A member is under fire from someone none of them can see: if they had lost the target, they now know roughly
    /// where it is (where the shots come from, on the floor below), which is where they look, hold and close in.
    /// </summary>
    public void ShotsFrom(Vector3 from, float now)
    {
        if (InContact || Members.Count == 0 || !Util.Alive(Members[0].Agent)) return;
        if (!UnityEngine.AI.NavMesh.SamplePosition(from, out UnityEngine.AI.NavMeshHit hit, 3f, Members[0].Agent.areaMask)) return;
        var p = hit.position;
        if (HasLkp && Vector3.Distance(p, Lkp) < 4f) return;
        Lkp = p;
        HasLkp = true;
        if (now >= _nextShotsLog)
        {
            _nextShotsLog = now + 8f;
            Plugin.Decision($"[squad {Faction}/{Id}] taking fire from where it can't see you: your position is now taken to be " +
                            $"where the shots come from");
        }
    }

    // ------------------------------------------------------------------ orders

    /// <summary>A member is about to be busy (reloading, moving): someone else keeps the target's head down meanwhile.</summary>
    /// <summary>The target is still up and fighting (not dead or lying knocked out).</summary>
    public bool TargetUp => Target != null && Target.Alive;

    public void RequestCover(TacSoldier who, float seconds)
    {
        if (!Plugin.Suppression.Value || Members.Count < 2 || !TargetUp) return;
        _coverRequests.RemoveAll(r => r.who == who);
        _coverRequests.Add((who, Time.time + seconds));
        AssignSuppressors();
    }

    /// <summary>May this member start a non-urgent move now? (Bounding overwatch: only a share of the squad moves at once.)</summary>
    public bool MayMove(TacSoldier who)
    {
        if (!Plugin.Bounding.Value) return true;
        int moving = 0;
        foreach (var m in Members)
            if (m != who && m.IsRelocating) moving++;
        int allowed = Mathf.Max(1, Mathf.RoundToInt(Members.Count * Plugin.MovingShare.Value));
        return moving < allowed;
    }

    /// <summary>May this CIA agent go for the target now? (At most two out of five of them at a time.)</summary>
    public bool MayPush(TacSoldier who)
    {
        int going = 0;
        foreach (var m in Members)
            if (m != who && m.Pushing) going++;
        return going < Mathf.Max(1, Mathf.RoundToInt(Members.Count * 0.4f));
    }

    /// <summary>One of its CIA agents has got to where the target was last seen, and it isn't there: they look for it right away.</summary>
    public void Gone(TacSoldier who)
    {
        if (Plugin.SearchOn.Value && !Search.Active && !Search.Done && !InContact && HasLkp && TargetUp) Search.Start(Time.time, who);
    }

    public void Bark(TacSoldier who, string kind)
    {
        if (!Plugin.Callouts.Value || Time.time - LastBark < 2.5f) return;
        if (Voice.Play(who, kind)) LastBark = Time.time;
    }

    // ------------------------------------------------------------------ tick (5 per second)

    public void Tick(float now)
    {
        if (now < _nextTick) return;
        _nextTick = now + 0.2f;

        Members.RemoveAll(m => !m.Usable);
        if (Members.Count == 0) return;

        // Target: the one most members' game AI is after.
        TransformVote();
        Refresh(true);

        var c = Vector3.zero;
        foreach (var m in Members) c += m.Feet;
        Centroid = c / Members.Count;

        if (now >= _nextSpace) ProbeSpace(now);
        if (_rolesDirty || now >= _nextRoles) AssignRoles(now);

        // Covering fire for whoever asked.
        _coverRequests.RemoveAll(r => now > r.until || !r.who.Usable);
        AssignSuppressors();
        UpdateGunnerCover(now);

        // Is the target staying in one place (for grenades and flanks)? Moving about behind the same cover still counts.
        if (Vector3.Distance(_nadeAnchor, ThreatFeet) > 5f)
        {
            _nadeAnchor = ThreatFeet;
            _nadeStillSince = now;
        }

        ConsiderFlank(now);
        ConsiderGrenade(now);
        ConsiderLostContact(now);
        Search.Tick(now);
    }

    private float _nadeCooldownUntil, _nadeStillSince, _nadeWhyNotAt = -999f;
    private Vector3 _nadeAnchor;
    private readonly List<TacSoldier> _throwers = new();

    /// <summary>
    /// Flush the target out with a grenade when:
    /// <list type="bullet">
    /// <item>hiding: it's been out of sight around one spot (behind cover) for FlushAfter seconds, recently enough that
    /// it's probably still there;</item>
    /// <item>pinned: it fights from around the same spot, seen, for half again as long;</item>
    /// <item>close quarters: it went out of sight round a corner or into the next room 2-8 s ago (clear it first).</item>
    /// </list>
    /// The members best placed to lob one there (5-30 m away, a clear arc, nobody of the squad near the spot) try in
    /// turn. When it wants to but can't, the reason goes to the log (at most every 10 s).
    /// </summary>
    private void ConsiderGrenade(float now)
    {
        if (!Plugin.UseGrenades.Value || Plugin.GrenadesPerEnemy.Value <= 0 || !HasLkp || !TargetUp || now < _nadeCooldownUntil) return;
        float still = now - _nadeStillSince, wait = Plugin.FlushAfter.Value;
        string why = null;
        if (!InContact && LostFor > 1f && LostFor < 12f && still >= wait) why = $"hiding in one place for {still:0} s";
        else if (InContact && now - ContactSince > wait * 1.5f && still >= wait * 1.5f) why = $"fighting from one place for {still:0} s";
        else if (Cqb && !InContact && LostFor > 2f && LostFor < 8f) why = "out of sight round a corner in close quarters";
        if (why == null) return;

        // Nobody of their side (this squad or any other) near the spot or on the way there.
        string near = null;
        if (Plugin.AvoidFriendlyFire.Value && Members.Count > 0)
            Allies.BlastWouldHit(Members[0].Self, Lkp, Grenades.SafeDistance, out near);
        else
            foreach (var m in Members)
                if (Util.FlatDist(m.Feet, Lkp) < 6f) { near = $"{m.Label} is within 6 m of you"; break; }
        if (near != null)
        {
            WhyNot(now, why, near);
            _nadeCooldownUntil = now + 1.5f;
            return;
        }

        int busy = 0, range = 0, empty = 0, arcs = 0;
        _throwers.Clear();
        foreach (var m in Members)
        {
            if (m.GrenadesLeft == 0) { empty++; continue; }
            if (!m.CanThrow) { busy++; continue; }
            float d = Util.FlatDist(m.Feet, Lkp);
            if (d < Grenades.MinRange || d > Grenades.MaxRange) { range++; continue; }
            if (now - m.NadeFailedAt < 4f) { arcs++; continue; } // no clear throw from there a moment ago
            _throwers.Add(m);
        }
        if (_throwers.Count > 0)
        {
            // One try per squad update, the best placed first: about 14 m away, riflemen first. It costs up to 120 rays; when
            // the frame has fewer left (RaysPerFrame), it goes on at the next squad update.
            _throwers.Sort((a, b) => Score(b).CompareTo(Score(a)));
            var m = _throwers[0];
            m.NadeWhyNot = null;
            var arc = m.OrderGrenade(Lkp);
            if (arc == Arc.Later) return;
            if (arc == Arc.Clear)
            {
                _nadeCooldownUntil = now + Plugin.GrenadeCooldown.Value * Util.Rand(0.8f, 1.2f);
                Plugin.Decision($"[{m.Label}] ordered to throw a grenade (target {why})");
                return;
            }
            if (m.NadeWhyNot != null) WhyNot(now, why, $"{m.NadeWhyNot} (from {m.Label}'s throw)");
            m.NadeFailedAt = now;
            _nadeCooldownUntil = now + 0.25f; // the next one tries in a moment
            return;
        }
        WhyNot(now, why, $"of {Members.Count}: {arcs} had no clear throw, {range} out of range (5-30 m), {busy} busy " +
                         $"(moving, reloading, searching), {empty} out of grenades");
        _nadeCooldownUntil = now + 1.5f; // look again in a moment

        float Score(TacSoldier m) => -Mathf.Abs(Util.FlatDist(m.Feet, Lkp) - 14f) * 0.2f +
                                     (m.Role == Role.Rifleman ? 1f : m.Role == Role.Flanker ? 0.5f : 0f);
    }

    private void WhyNot(float now, string why, string reason)
    {
        if (now - _nadeWhyNotAt < 10f) return;
        _nadeWhyNotAt = now;
        Plugin.Decision($"[squad {Faction}/{Id}] wanted to throw a grenade (target {why}) but couldn't: {reason}");
    }

    private void TransformVote()
    {
        Transform best = null;
        int bestVotes = 0;
        foreach (var m in Members)
        {
            var t = m.Ec.currentTarget;
            if (!Util.Alive(t)) continue;
            // Not a body on the floor (the game's AI can keep a dead or knocked-out enemy as its target).
            var ti = TargetInfo.Of(t);
            if (ti == null || !ti.Alive || Allies.OwnSide(m.Ec, t)) continue;
            int votes = 0;
            foreach (var o in Members)
                if (Util.Alive(o.Ec.currentTarget) && o.Ec.currentTarget.Pointer == t.Pointer) votes++;
            if (votes > bestVotes) { best = t; bestVotes = votes; }
        }
        if (best != null && (Target == null || Target.Key != best.Pointer || !Target.Alive))
        {
            bool had = Target != null;
            Target = TargetInfo.Of(best);
            if (had) HasLkp = false; // a new target: its position comes from it, not from the old one's last known spot
            string npc = "";
            try
            {
                var tec = best.GetComponentInParent<EnemyController>();
                if (Util.Alive(tec)) npc = $" (an enemy of faction '{tec.Faction}'; this squad is '{Members[0].Ec.Faction}')";
            }
            catch { }
            Plugin.Decision($"[squad {Faction}/{Id}] target is now '{best.name}'{npc}");
        }
    }

    /// <summary>
    /// How much room is there? Twelve level-only rays at chest height around the squad and around the threat; the median
    /// free distance (and whether there's a roof) tells close quarters from open ground.
    /// </summary>
    private void ProbeSpace(float now)
    {
        if (!Rays.Spend(26)) return;
        _nextSpace = now + 1f;
        float a = Probe(Centroid, out bool roofA);
        float b = a;
        bool roofB = false;
        if (HasLkp) b = Probe(ThreatFeet, out roofB);
        float space = Mathf.Min(a, b);
        Space = Mathf.Lerp(Space, space, 0.5f);
        Roofed = roofA || roofB;
        // With a margin either way, so a fight on the edge doesn't flip between the two every second.
        float limit = Plugin.CqbSpace.Value * (Roofed ? 1.4f : 1f) * (Cqb ? 1.25f : 1f);
        bool cqb = Space < limit;
        if (cqb != Cqb) Plugin.Decision($"[squad {Faction}/{Id}] {(cqb ? "close quarters" : "open ground")}: {Space:0.0} m of room{(Roofed ? ", under a roof" : "")}");
        Cqb = cqb;
    }

    private static readonly float[] Free = new float[12];

    private float Probe(Vector3 feet, out bool roof)
    {
        var o = feet + Vector3.up * 1.3f;
        for (int i = 0; i < 12; i++)
        {
            float ang = i * 30f * Mathf.Deg2Rad;
            var dir = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
            Free[i] = Rays.Blocked(o, o + dir * 30f, out float d) ? d : 30f;
        }
        Array.Sort(Free);
        roof = Rays.Blocked(o, o + Vector3.up * 8f, out _);
        return (Free[5] + Free[6]) * 0.5f;
    }

    private void AssignRoles(float now)
    {
        _rolesDirty = false;
        _nextRoles = now + 5f;
        TacSoldier support = null;
        foreach (var m in Members)
        {
            if (m.W == null) continue;
            m.Role = m.W.Class switch
            {
                WClass.Sniper => Role.Marksman,
                WClass.MachineGun => Role.Support,
                WClass.SMG or WClass.Shotgun or WClass.Melee => Role.Flanker,
                _ => Role.Rifleman,
            };
            // The game's own enemy types say what they're for ("Basic Machine gunner", "...Sniper"), whatever gun they hold.
            var name = m.Label.ToLowerInvariant();
            if (name.Contains("gunner") && m.W.Class is WClass.Rifle or WClass.MachineGun) m.Role = Role.Support;
            else if ((name.Contains("sniper") || name.Contains("marksman")) && m.W.Class is WClass.Rifle or WClass.Sniper) m.Role = Role.Marksman;
            // The aggressive few of the riflemen and pistol users push like shotgunners, so they're flankers too.
            // (Support gunners never: they keep the target's head down so the others can push.)
            if (m.Role == Role.Rifleman && m.RolledAggressive)
            {
                m.Role = Role.Flanker;
                if (!m.SaidAggressive)
                {
                    m.SaidAggressive = true;
                    Plugin.Decision($"[{m.Label}] is one of the aggressive ones: pushes in like a shotgunner ({m.W.Class})");
                }
            }
            if (m.Role == Role.Support) support = m;
        }
        // Bigger squads without a machine gunner make their best-fed rifleman the support gunner.
        if (support == null && Members.Count >= 4)
        {
            TacSoldier best = null;
            foreach (var m in Members)
                if (m.Role == Role.Rifleman && m.W != null && (best == null || m.MagSize > best.MagSize)) best = m;
            if (best != null) best.Role = Role.Support;
        }
    }

    private void AssignSuppressors()
    {
        if (!Plugin.Suppression.Value) return;
        float now = Time.time;
        foreach (var (who, until) in _coverRequests)
        {
            bool covered = false;
            foreach (var m in Members)
                if (m != who && m.SuppressUntil > now) { covered = true; break; }
            if (covered) continue;

            TacSoldier best = null;
            float bestScore = float.MinValue;
            foreach (var m in Members)
            {
                if (m == who || !m.CanSuppress) continue;
                float sc = m.Role switch { Role.Support => 3f, Role.Rifleman => 2f, Role.Flanker => 1f, _ => -1f };
                if (m.W.Class == WClass.Shotgun && Util.FlatDist(m.Tr.position, ThreatFeet) > 12f) sc -= 4f;
                sc += m.AmmoFrac * 2f;
                if (sc > bestScore) { best = m; bestScore = sc; }
            }
            if (best == null) continue;
            best.OrderSuppress(until);
            Plugin.Decision($"[{best.Label}] covering {who.Label} until +{until - now:0.0} s");
            Bark(best, "cover");
        }
    }

    private float _flankWhyNotAt = -999f;

    /// <summary>
    /// Send one round the side when the target stays around one spot (within 5 m, the same test as grenades) for
    /// FlankAfter seconds, whether it fights from there or hides there (lost less than 10 s ago). It used to need the
    /// target seen the whole time and within 3 m, which never happened: players move, and hiding is when a flank pays.
    /// </summary>
    private void ConsiderFlank(float now)
    {
        if (_flanker != null && (now > _flankUntil || !_flanker.Usable)) _flanker = null;
        if (!Plugin.Flanking.Value || _flanker != null || Members.Count < 3 || now < _flankCooldownUntil || !HasLkp || !TargetUp) return;
        float still = now - _nadeStillSince;
        if (still < Plugin.FlankAfter.Value || LostFor > 10f) return;

        TacSoldier best = null;
        float bestScore = float.MinValue;
        int busy = 0, low = 0, never = 0;
        foreach (var m in Members)
        {
            if (m.NeverPushes) { never++; continue; } // snipers and gunners hold their ground
            if (!m.CanTakeOrders) { busy++; continue; }
            if (m.AmmoFrac < 0.4f) { low++; continue; }
            float sc = (m.Aggressive ? 3f : 1.5f) - Util.FlatDist(m.Tr.position, ThreatFeet) * 0.03f;
            if (sc > bestScore) { best = m; bestScore = sc; }
        }
        // Only careful ones (riflemen, pistol users) free: now and then one of them goes anyway.
        bool declined = best != null && !best.Aggressive && Util.Rand(0f, 1f) > 0.3f;
        if (best == null || declined)
        {
            if (now - _flankWhyNotAt > 10f)
            {
                _flankWhyNotAt = now;
                Plugin.Decision($"[squad {Faction}/{Id}] wanted to flank (target around one spot for {still:0} s) but " +
                                (declined
                                    ? $"only careful ones were free and {best.Label} stayed put this time"
                                    : $"couldn't: of {Members.Count}, {busy} busy (moving, pinned down, on another order), " +
                                      $"{low} low on ammo, {never} snipers or gunners (never flank)"));
            }
            if (declined) _flankCooldownUntil = now + 10f;
            return;
        }
        _flanker = best;
        _flankUntil = now + 25f;
        _flankCooldownUntil = now + 25f;
        best.OrderFlank();
        RequestCover(best, 7f);
        Bark(best, "flank");
        Plugin.Decision($"[{best.Label}] ordered to flank (target {(InContact ? "fighting" : "hiding")} around one spot for {still:0} s)");
    }

    private void ConsiderLostContact(float now)
    {
        if (InContact)
        {
            _pointMan = null;
            if (!Search.Active) Search.Done = false; // the next time they lose it, they search again
            return;
        }
        // Lost it for nearly the hold time: the squad searches (started a moment early, so the game doesn't take over first).
        if (Plugin.SearchOn.Value && !Search.Active && !Search.Done && HasLkp && TargetUp && LostFor > Plugin.HoldTime.Value - 0.6f)
        {
            Search.Start(now, _pointMan != null && _pointMan.Usable ? _pointMan : null);
            return;
        }
        // Lost the target for a while: one member closes in on the last known position, cover to cover, the others hold.
        if (_pointMan == null && LostFor > Plugin.HoldTime.Value * 0.45f && HasLkp)
        {
            TacSoldier best = null;
            float bestScore = float.MinValue;
            foreach (var m in Members)
            {
                if (!m.CanTakeOrders || m.AmmoFrac < 0.3f || m.NeverPushes) continue; // snipers and gunners stay put
                float sc = (m.Aggressive ? 2f : 1f) - Util.FlatDist(m.Tr.position, Lkp) * 0.05f;
                if (sc > bestScore) { best = m; bestScore = sc; }
            }
            if (best != null)
            {
                _pointMan = best;
                best.OrderCheckLkp();
                Plugin.Decision($"[{best.Label}] moving up to check the last known position");
            }
        }
    }
}
