using UnityEngine;

namespace EnhancedCombatAI;

/// <summary>
/// Bullets don't make an enemy flinch. The game has everyone flinch who gets hurt, no matter by what (EnemyController.tookDamage:
/// damage / 30 seconds, from 0.2 to 1.5): his gun goes down and he does nothing else, so whoever hit him first with a quick gun
/// hardly ever got a shot back. Now a bullet only hurts him: he cries out as before and fights on.
/// Everything else is as in the game: melee weapons, explosions, fire, gas, a car. Machines don't flinch there either.
/// </summary>
internal static class Flinch
{
    /// <summary>For the log: bullets that didn't make anyone flinch, how long they would have, and the other hits, which did.</summary>
    public static int Spared, Others;
    public static float SparedSeconds;
    private const int Tellable = 10;
    private static int _toldSpared, _toldOthers;

    /// <summary>What he was doing when he was hit.</summary>
    public struct Was
    {
        public bool Hit, Stands, Again;
        public EnemyController.AIStatus Status;
        public float Reaction;
        public bool Reacted;
    }

    /// <summary>EnemyController.tookDamage prefix.</summary>
    public static void Before(EnemyController ec, Transform dealer, out Was was)
    {
        was = default;
        if (!Plugin.Enabled.Value || ec.HurtTimer > 0f) return; // he's flinching from something else: the game leaves that as it is
        was.Hit = true;
        was.Status = ec.status;
        if (!Shots.Firing || Grenades.Blasting) return; // not a bullet
        was.Stands = true;
        was.Reaction = ec.reactionTimer;
        was.Reacted = ec.playedReaction;
        // As long as the game would still have him flinch from the last bullet he doesn't cry out again, just as in the game.
        // It leaves him alone while this timer runs.
        var n = Allies.Of(ec);
        was.Again = n != null && Time.time < n.HurtsUntil && GoesOn(ec, was.Status) && !Allies.OwnSide(ec, dealer);
        if (was.Again) ec.HurtTimer = 0.001f;
    }

    /// <summary>
    /// Does he go on with what he was doing? Anyone else wasn't in a fight yet, or he has just caught fire: then the game takes it
    /// from here as at the end of a flinch, in his next update (he turns on whoever hurt him, or panics).
    /// </summary>
    private static bool GoesOn(EnemyController ec, EnemyController.AIStatus status)
    {
        if (status is EnemyController.AIStatus.shaking or EnemyController.AIStatus.panic) return true;
        if (status is not (EnemyController.AIStatus.attacking or EnemyController.AIStatus.sniping)) return false;
        var hp = ec.health;
        return !Util.Alive(hp) || !hp.onFire;
    }

    /// <summary>EnemyController.tookDamage postfix, before anything else looks at him.</summary>
    public static void After(EnemyController ec, in Was was, int damage)
    {
        if (!was.Hit) return;
        float flinch = ec.HurtTimer;
        if (!was.Stands)
        {
            if (flinch > 0f) Struck(ec, flinch, damage);
            return;
        }
        ec.HurtTimer = 0f;
        if (flinch <= 0f) return; // a machine, or his own side's doing
        Spared++;
        bool on = was.Again || GoesOn(ec, was.Status);
        if (!was.Again)
        {
            var n = Allies.Of(ec);
            if (n != null) n.HurtsUntil = Time.time + flinch;
            SparedSeconds += flinch;
            if (_toldSpared < Tellable)
            {
                _toldSpared++;
                Plugin.L.LogInfo($"[flinch] {Name(ec)} doesn't flinch from a bullet, {damage} damage ({flinch:0.0} s in the game itself), " +
                                 $"and {(on ? "goes on" : "turns on whoever it was")}, was {was.Status}{Last(_toldSpared)}.");
            }
            if (on && ec.status == EnemyController.AIStatus.flinching)
            {
                // Back to where he was, without what the game changes on the way into a flinch: the pause before his next shot,
                // a sniper's crouch.
                ec.status = was.Status;
                ec.reactionTimer = was.Reaction;
                ec.playedReaction = was.Reacted;
                if (was.Status == EnemyController.AIStatus.sniping && Util.Alive(ec.anim)) ec.anim.SetBool(ec.crouchHash, true);
            }
        }
        // As after a flinch he fights on for 15 s without seeing you.
        if (on && was.Status == EnemyController.AIStatus.attacking) ec.AttackTimer = 15f;
    }

    private static void Struck(EnemyController ec, float flinch, int damage)
    {
        Others++;
        if (_toldOthers >= Tellable) return;
        _toldOthers++;
        Plugin.L.LogInfo($"[flinch] {Name(ec)} flinches for {flinch:0.0} s: {(Grenades.Blasting ? "a blast" : "not a bullet")}, {damage} damage{Last(_toldOthers)}.");
    }

    private static string Name(EnemyController ec) => $"'{Allies.Of(ec)?.Label ?? ec.gameObject.name}'";

    private static string Last(int told) => told == Tellable ? " (no more of these lines)" : "";
}
