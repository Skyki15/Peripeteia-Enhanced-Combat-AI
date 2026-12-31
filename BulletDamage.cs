using System;
using UnityEngine;

namespace EnhancedCombatAI;

/// <summary>
/// What a bullet does to an enemy (the user's rules, 2026-12-30; for every enemy, whoever fired it):
/// <list type="table">
/// <item>body, arm, leg: 1 x the gun's damage; 2 x if he hasn't detected you;</item>
/// <item>head: 2 x; 3 x if he hasn't detected you.</item>
/// </list>
/// The game (HitBox.dodmg, HealthScript.TakeDMG) kills whoever is hit in the head at once, however much health he has, and so it does
/// when an arm or a leg has taken more than it can and comes off. Both are gone: he dies when his health is used up. That last hit is
/// the game's own again, so his head or his arm may still come off with it.
///
/// Only bullets: blades, blasts, fire and falls do what they do in the game. Melee Overhaul has the same for blades and Iskander; it
/// comes after this one and leaves alone what's been dealt with here.
/// </summary>
internal static class BulletDamage
{
    public const int Head = 2, Unseen = 2, UnseenHead = 3;
    /// <summary>The game counts so much more against the limb itself with guns made for that (Shoot.ExtraLimbDmg).</summary>
    private const int LimbTimes = 5;
    /// <summary>So many seconds after he last knew of you, or was hit by you, he still counts as having detected you.</summary>
    public const float Remembers = 5f;

    /// <summary>All that hits one enemy in one frame (a shell has up to 15 pellets), for the log.</summary>
    private struct Tally
    {
        public HealthScript Who;
        public string Name;
        public int Frame, Before, Heads, Others, Damage;
        public bool Yours, Unseen;
    }

    private const int TellYours = 100, TellOthers = 10;
    private static Tally _shot;
    private static int _yours, _others;

    /// <summary>HitBox.dodmg prefix, before any other mod's: a bullet is about to hurt this part of someone.</summary>
    /// <param name="extra">the gun does more damage to limbs</param>
    /// <param name="stuns">it only knocks out</param>
    /// <param name="noHead">the game is to treat it like a hit to the body</param>
    public static void Hit(HitBox part, ref int damage, bool extra, bool stuns, ref bool noHead)
    {
        if (!Plugin.Enabled.Value || damage <= 0 || !Shots.Firing || Grenades.Blasting || !Util.Alive(part)) return;
        var hs = part.HPScript;
        if (!Util.Alive(hs) || hs.isPlayer || hs.dead || hs.invulnerable) return;
        var ec = hs.enemyC;
        if (!Util.Alive(ec) || AgentBody.Rolling(hs)) return;

        bool yours = Shots.Yours, head = part.head && !noHead;
        bool unseen = yours && CaughtOut(ec);
        damage *= head ? unseen ? UnseenHead : Head : unseen ? Unseen : 1;
        int left = stuns ? hs.Conciousness : hs.HP;
        Count(hs, ec, yours, unseen, head, damage, left);
        if (left <= damage) return; // that's the end of him anyway

        if (head) noHead = true;
        int limb = extra ? damage * LimbTimes : damage;
        if (part.HP <= limb) part.HP = limb + 1;
    }

    /// <summary>
    /// He hasn't detected you: he isn't sure of you nor fighting you, and hasn't been for a few seconds. He may be suspicious, looking for
    /// whatever made a noise, or fighting someone else. The first hit tells him, but the other pellets of that shell still count as the first.
    /// People who aren't after you have nothing to detect.
    /// </summary>
    private static bool CaughtOut(EnemyController ec)
    {
        int frame = Time.frameCount;
        float now = Time.time;
        var n = Allies.Of(ec);
        if (n != null && n.ShotFrame == frame) return n.CaughtOut;
        bool unseen = Stealth.Hostile(ec) && !Knows(ec) && (n == null || now - n.FoughtYouAt > Remembers);
        if (n == null) return unseen;
        n.ShotFrame = frame;
        n.CaughtOut = unseen;
        n.FoughtYouAt = now;
        return unseen;
    }

    /// <summary>He's fighting you, or about to: from a suspicion of 0.6 on he's sure of you (Stealth).</summary>
    private static bool Knows(EnemyController ec) =>
        (ec.suspicionLevel >= 0.6f || ec.status is EnemyController.AIStatus.attacking or EnemyController.AIStatus.sniping) && !Allies.FightsOthers(ec);

    /// <summary>EnemyController.Update postfix: does he know of you right now?</summary>
    public static void After(Npc n)
    {
        if (Knows(n.Ec)) n.FoughtYouAt = Time.time;
    }

    // ------------------------------------------------------------------ the log

    private static void Count(HealthScript hs, EnemyController ec, bool yours, bool unseen, bool head, int damage, int left)
    {
        int frame = Time.frameCount;
        if (_shot.Who is null || _shot.Frame != frame || _shot.Yours != yours || _shot.Who.Pointer != hs.Pointer)
        {
            Tell();
            if ((yours ? _yours : _others) >= (yours ? TellYours : TellOthers)) return;
            _shot = new Tally { Who = hs, Name = Allies.Of(ec)?.Label ?? ec.gameObject.name, Frame = frame, Before = left, Yours = yours, Unseen = unseen };
        }
        if (head) _shot.Heads++;
        else _shot.Others++;
        _shot.Damage += damage;
    }

    /// <summary>Every frame: last frame's shot goes to the log.</summary>
    public static void Tick()
    {
        if (_shot.Who is not null && _shot.Frame != Time.frameCount) Tell();
    }

    private static void Tell()
    {
        var s = _shot;
        _shot = default;
        if (s.Who is null) return;
        int told = s.Yours ? ++_yours : ++_others;
        int h = s.Unseen ? UnseenHead : Head, b = s.Unseen ? Unseen : 1;
        string where = s.Heads == 0 ? $"{s.Others} to the body (x{b})" : s.Others == 0 ? $"{s.Heads} to the head (x{h})" : $"{s.Heads} to the head (x{h}), {s.Others} to the body (x{b})";
        string after = !Util.Alive(s.Who) ? "gone" : s.Who.dead ? "dead" : s.Who.HP.ToString();
        Plugin.L.LogInfo($"[damage] '{s.Name}' hit by {(s.Yours ? "you" : "someone else")}{(s.Unseen ? ", he hadn't detected you" : "")}: {where}, " +
                         $"{s.Damage} damage, health {s.Before} -> {after}{(told == (s.Yours ? TellYours : TellOthers) ? " (no more of these lines)" : "")}.");
    }
}
