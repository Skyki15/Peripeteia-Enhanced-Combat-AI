using UnityEngine;

namespace EnhancedCombatAI;

/// <summary>
/// Whom Iskander fights he doesn't lose any more (Npc.Tracks; the user's wish, 2026-12-29): from the moment he goes for you he knows where
/// you are, behind walls and in the dark too, and comes to you instead of looking for you. What he can only see he still has to see:
/// that you reload, look away or run. Before the fight nothing is different: you can sneak up on him as on anybody.
/// He has a squad of his own (TacSquad.Join), so the others don't know it from him.
/// </summary>
internal sealed partial class TacSoldier
{
    private const float GivesUp = 25f;   // seconds without a way to you and without seeing you: then he looks for you like the others
    private const float FlinchFor = 4f;  // seconds that a hit may keep him out of his fight without him forgetting you

    /// <summary>He knows where you are right now.</summary>
    public bool Knows { get; private set; }

    private bool _forgot;
    private float _tookUp = -1f;

    /// <summary>Seconds since he last saw you himself (for the others: since anybody of the squad did).</summary>
    private float Unseen => Knows ? Time.time - LastSaw : Squad.LostFor;

    /// <summary>Every frame of his fight, before the squad's picture of you is brought up to date.</summary>
    private void Track(float now)
    {
        if (!Self.Tracks) return;
        if (_tookUp < 0f) _tookUp = now;
        // (Forgotten: only until the game's own senses find you again.)
        if (_forgot && Ec.suspicionIncrease > 0f && Allies.IsPlayer(Ec.currentTarget)) _forgot = false;
        Knows = !_forgot && Squad.Target is { Alive: true } tgt && tgt.Player is not null;
        if (!Knows) return;
        if (_noWay && now - Mathf.Max(LastSaw, _tookUp) > GivesUp)
        {
            Forget("there's no way to you, and he hasn't seen you for a while");
            return;
        }
        Squad.ReportContact();
    }

    /// <summary>
    /// Before the game's update. His time to attack doesn't run out, but if somebody has set it and his suspicion to nothing, he's
    /// meant to forget you: the Cheat Menu's NoClip, or a script of the story.
    /// </summary>
    private void KeepsOn()
    {
        if (!Knows || Ec.status != EnemyController.AIStatus.attacking) return;
        if (Ec.suspicionLevel <= 0f && Ec.AttackTimer <= 0f) Forget("he's been made to");
        else if (Ec.AttackTimer < 5f) Ec.AttackTimer = 5f;
    }

    private void Forget(string why)
    {
        Knows = false;
        _forgot = true;
        Plugin.Decision($"[{Label}] no longer knows where you are: {why}");
    }

    /// <summary>
    /// He doesn't see you, but he knows where you are: to you by the shortest way. Where there's none he comes as near as he gets and
    /// waits for you there, never quite still.
    /// </summary>
    private void ComesFor(float now, Vector3 me)
    {
        if (Duel != Duel.Follow) Turn(Duel.Follow, now, "out of his sight, but he knows where you are");
        if (now >= _nextGoal)
        {
            _nextGoal = now + 0.2f;
            GoalIs(_noWay ? _wayEnds : Along(Squad.ThreatFeet, Vector3.zero));
        }
        if (Util.FlatDist(_goal, me) < 1f && Mathf.Abs(_goal.y - me.y) < Flat)
        {
            Sidle(now, me, 3f);
            return;
        }
        MoveTo(_goal, 3);
        _look = Ahead();
        if (!Stuck(now)) return;
        // Something is in his way: a few steps aside, and on.
        _nextWay = 0f;
        _nextGoal = now + 0.7f;
        if (Straight(me, me + Quaternion.AngleAxis(Util.Rand(-110f, 110f), Vector3.up) * Util.FlatDir(me, _goal) * 3f, out var aside)) _goal = aside;
    }
}
