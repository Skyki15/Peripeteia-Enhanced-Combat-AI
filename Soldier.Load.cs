using UnityEngine;

namespace EnhancedCombatAI;

/// <summary>
/// Iskander and his shotgun (Melee Overhaul 1.5.11; the user's plan, 2026-12-29). With it in his hand he doesn't stand still: at a walk
/// nearer to you, then round you (Stroll).
///
/// After his shots it goes back to his hip, empty or not. When you back off to reload, or heal, he backs off as well, into cover of his
/// own, and reloads it there; never in the open before your eyes. When you've already gone behind something and there's no cover
/// near him, he does it where he stands, if you're far enough away. Melee Overhaul moves his hands, and breaks it off when you come
/// out.
///
/// With two shells in it again he keeps it in his hand first (the user, 2026-12-29). If you're coming for him he stays there, aims at the
/// place where you'll come out, and Melee Overhaul fires as soon as you do. If you aren't, he puts it away and comes for you, or
/// throws a grenade.
/// </summary>
internal sealed partial class TacSoldier
{
    private const float LoadSees = 0.45f;   // seconds out of his sight: you've gone behind something
    private const float LoadAfter = 1f;     // ... until he begins where he stands
    private const float LoadHid = 0.1f;     // ... and behind his cover (0.3 until 1.63.2: if you ran after him you were always there first)
    private const float LoadSteps = 1.2f;   // metres that he may still have to go to his place then
    private const float LoadNear = 3f;      // metres to his cover: so near he runs on, though you could shoot him in the back
    private const float LeapFar = 40f;      // metres: from farther away he doesn't leap (Melee Overhaul: LeapMost)
    private const float LoadRoom = 7f;      // metres along the ground that you must be away from him
    private const float LoadOpen = 9f;      // ... for him to do it where he stands
    public const float LoadRun = 14f;       // metres to his cover, at most
    private const float LoadMost = 4.5f;    // seconds: by then he must have begun
    private const float LoadRest = 3.5f;    // ... after it came to nothing
    private const float LoadOut = 0.35f;    // seconds that you're in his sight again: he lets it be
    private const float LurkLook = 0.8f;    // seconds that he keeps it up in any case once it's loaded: are you coming?
    private const float LurkStill = 1.2f, LurkStillMost = 2.2f; // ... and after you've stopped coming nearer
    private const float LurkMost = 9f;      // ... and at most
    private const float LurkWay = 25f;      // metres along the ground: from farther away that takes you too long
    private const float LurkAim = 14f;      // metres: where you'll come out must be no farther away for the shotgun
    private const float ComesBy = 0.7f;     // m/s along the ground nearer to him: you're coming
    private const float StrollNear = 7f;    // metres: from here on he goes round you

    private int _loads, _loadTry;
    private bool _loadHere, _loadOpen, _loadBegan;
    private float _nextLoad, _nextLoadLook, _loadHidAt;
    private static int _loadLogs;

    private bool _lurks, _outKnown, _cameOut;
    private float _loadedAt, _comesAt, _lurkStill, _nextComes, _wayWas, _wayAt, _lurkFor;
    private Vector3 _outAt;

    /// <summary>His shotgun is empty, and you're out of his sight or have something else to do: that comes before a grenade.</summary>
    private bool LoadsFirst(float now) =>
        _loads == MeleeLink.Empty && now >= _nextLoad && !_striking && Squad.Target?.Player is not null && _way >= LoadRoom && Dist >= LoadRoom - 1f
        && (!Visible || BacksOff(now));

    /// <summary>In his sight you heal, or get away from him with your gun empty. (With your back to him: his leap comes first, if he has one.)</summary>
    private bool BacksOff(float now) =>
        (_sees == MeleeLink.Heals || (_away != Flees.No && GunEmpty(now)))
        && !(_away == Flees.Back && Dist < LeapFar && MeleeLink.Leap(Ec, out _, out float wait) && wait <= StalkWait);

    /// <summary>Every frame of his fight: is it time to reload it? Then he looks for a place.</summary>
    private bool WantsLoad(float now)
    {
        if (!LoadsFirst(now) || now < _nextLoadLook) return false;
        if (Duel is not (Duel.Charge or Duel.Approach or Duel.Follow or Duel.Hide or Duel.Stalk or Duel.Circle)) return false;
        bool seen = Visible;
        if (!seen)
        {
            if (Unseen < LoadSees) return false;
            _nextLoadLook = now + 0.15f;
            Rays.Spend(1);
            if (!Rays.Blocked(Squad.ThreatEye, Eye() - Vector3.up * 0.35f, out _)) return false; // (he only isn't looking)
        }
        bool hides = Duel is Duel.Approach or Duel.Hide && Cover is { Kind: CoverKind.Full, HeadShows: false } && _hidAt >= 0f && _hidden; // (behind one already)
        Turn(Duel.Load, now, "his shotgun is empty, and " + (!seen ? $"you've been out of his sight for {Unseen:0.0} s" : _sees == MeleeLink.Heals ? "you heal" : "you back off with your gun empty"));
        if (seen) Stats.LoadsSeen++;
        _loadTry = 0;
        _loadBegan = _lurks = _outKnown = _cameOut = false;
        _comesAt = _wayAt = -99f;
        _nextComes = 0f;
        _loadHidAt = now;
        if (!hides) LooksForPlace();
        return true;
    }

    private void LooksForPlace()
    {
        FreeCover();
        _hidAt = -1f;
        _loadTry++;
        _loadOpen = !Plugin.UseCover.Value;
        if (!_loadOpen) Search(CoverMode.Reload, true);
    }

    /// <summary>Every frame of it: into his cover, and there he reloads. (While he does, BladeFight keeps him there.)</summary>
    private void LoadUp(float now, Vector3 me)
    {
        // (In your sight he runs on to his cover, unless you could shoot him in the back and he isn't nearly there.)
        bool under = _hidAt < 0f && (Cover != null || _query != null);
        if (!Visible || (under && (_arms != Arms.Ready || _sees == MeleeLink.Heals || (Cover != null && Util.FlatDist(me, Cover.Pos) < LoadNear)))) _loadHidAt = now;
        string over = _lurks ? $"loaded, he waited {_lurkFor:0.0} s with it, {(_cameOut ? _loads == 0 ? "and you came out" : "and has fired both shells" : "but you didn't come")}" : _loads == 0 ? "loaded" : _loadBegan ? "had to break it off" : now - _loadHidAt > LoadOut ? "you're looking at him" : _way < LoadRoom - 2f || Dist < LoadRoom - 2f ? "you're too near"
            : now - _duelSince > LoadMost ? "it takes too long" : null;
        if (over == null && Cover != null)
        {
            // Does it still hide him from you?
            if (now >= _nextHidden)
            {
                _nextHidden = now + 0.2f;
                Rays.Spend(1);
                _hidden = Rays.Blocked(Cover.Pos + Vector3.up * (BodyHeights.Top * Size), Squad.ThreatEye, out _);
            }
            if (!_hidden)
            {
                if (_loadTry < 2) LooksForPlace();
                else over = "it doesn't hide him";
            }
            else if (_hidAt < 0f)
            {
                MoveTo(Cover.Pos, 3);
                _look = Ahead();
                if (Stuck(now)) over = "stuck";
                else if (Arrived(Cover.Pos, 0.45f)) _hidAt = now;
                else
                {
                    _loadHere = Unseen >= LoadHid && Util.FlatDist(me, Cover.Pos) < LoadSteps; // (the last steps, behind it already)
                    return;
                }
            }
        }
        if (over != null)
        {
            LoadOver(now, over);
            return;
        }
        Stay(Cover != null ? Cover.Pos : me, false);
        _loadHere = Cover != null ? Unseen >= LoadHid : _loadOpen && Unseen >= LoadAfter;
    }

    private void LoadOver(float now, string why)
    {
        bool done = _loads == 0 || _lurks;
        if (done) Stats.Loaded++;
        _nextLoad = now + (_loads == 0 ? 0f : LoadRest);
        if (_loadLogs++ < 40)
            Plugin.Decision($"[{Label}] his shotgun: {why}, {now - _duelSince:0.0} s after he set about it{(Cover != null ? _hidAt >= 0f ? ", in cover" : ", on his way to cover" : _loadOpen ? ", where he stood" : "")}");
        Turn(_noWay ? Duel.Hide : Duel.Charge, now, done ? "his shotgun is loaded" : "doesn't get to reload");
        if (_noWay) (_shownUntil, _hidAt) = (now + 1f, -1f);
    }

    /// <summary>
    /// Every frame while he has it in his hand there: he reloads it, or has done that. Are you coming, and where will you come out? As long
    /// as he waits for you, Melee Overhaul keeps it aimed there.
    /// </summary>
    private void Ambush(float now, Vector3 me)
    {
        if (_loads == MeleeLink.Loading)
        {
            _loadBegan = true;
            _loadedAt = now;
        }
        Stay(Cover != null ? Cover.Pos : me, false);
        if (_lurks && Visible && !_cameOut)
        {
            _cameOut = true;
            Stats.Ambushed++;
        }
        if (now >= _nextComes) LooksWhereFrom(now);
        if (!_outKnown || now - _loadedAt > LurkMost || (now - _loadedAt > LurkLook && now - _comesAt > _lurkStill)) return;
        // (A grenade of his own next to him: away from here.)
        if (Grenades.AnyLive && Grenades.Danger(Self, me, out _, out _, NadeSpace)) return;
        if (!MeleeLink.Waits(Ec, _outAt) || _loads == MeleeLink.Loading) return;
        _lurkFor = now - _loadedAt;
        if (_lurks) return;
        _lurks = true;
        Stats.Ambushes++;
        if (_loadLogs++ < 40)
            Plugin.Decision($"[{Label}] his shotgun: loaded, he keeps it up behind his cover; you're {(now - _comesAt < _lurkStill ? "coming" : "not coming so far")}, {_wayWas:0.0} m to go, and he aims {Util.FlatDist(me, _outAt):0.0} m away");
    }

    /// <summary>A few times a second: the way you'd come to him, and whether you do.</summary>
    private void LooksWhereFrom(float now)
    {
        if (Rays.Budget < 24) return; // next frame
        _nextComes = now + 0.25f;
        var her = Squad.ThreatFeet;
        if (!Corner.ComesOut(this, her, out var at, out float way) || way > LurkWay || Util.FlatDist(Feet, at) > LurkAim)
        {
            if (now - _wayAt > 0.7f) _outKnown = false; // (one look that comes to nothing isn't enough: you may just be in a jump)
            return;
        }
        (_outKnown, _outAt) = (true, at);
        float pace = Squad.Target != null ? Util.Flat(Squad.Target.Velocity).magnitude : 0f, nearer = now - _wayAt < 1f ? (_wayWas - way) / (now - _wayAt) : 0f;
        (_wayWas, _wayAt) = (way, now);
        // (All at once much nearer: only another way.)
        if (!Visible && (nearer < ComesBy || nearer > pace * 1.5f + 1f)) return;
        _comesAt = now;
        _lurkStill = Util.Rand(LurkStill, LurkStillMost);
    }

    /// <summary>The place for it that he asked for (null = there's none).</summary>
    private void LoadCover(CoverPoint c, float now)
    {
        if (c == null || c.PathLength > LoadRun)
        {
            _loadOpen = !Visible && _way >= LoadOpen;
            if (!_loadOpen) LoadOver(now, "there's no cover near");
            return;
        }
        TakeCover(c);
        _hidAt = _stuckSince = -1f;
        _hidden = true;
        _nextHidden = now + 0.2f;
    }

    /// <summary>He has it in his hand: at a walk nearer to you, and then round you. Melee Overhaul turns him and shoots.</summary>
    private void Stroll(float now, Vector3 me)
    {
        if (now >= _nextSide || Util.FlatDist(_sideGoal, me) < 0.3f)
        {
            _nextSide = now + Util.Rand(0.9f, 1.5f);
            var to = Util.FlatDir(me, Squad.ThreatFeet);
            var side = Vector3.Cross(Vector3.up, to);
            var on = Dist > StrollNear ? to * 2.2f : Vector3.zero;
            float wide = Dist > StrollNear ? 1.3f : 2.4f;
            if (!Straight(me, me + on + side * (_weave * wide), out _sideGoal))
            {
                _weave = -_weave;
                if (!Straight(me, me + on + side * (_weave * wide), out _sideGoal)) _sideGoal = me;
            }
        }
        // (Speed 1 is the game's walk. Melee Overhaul sets his pace, 2 m/s, and keeps the legs of a walk: NpcWalk.)
        if (Util.FlatDist(_sideGoal, me) > 0.25f) MoveTo(_sideGoal, 1);
        else Stay(me, false);
    }
}
