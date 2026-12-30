using UnityEngine;

namespace EnhancedCombatAI;

/// <summary>
/// The legs of an enemy that walks faster than the game's own walk (1 m/s). The walking animation keeps up with about 2 m/s, but
/// EnemyController.Update mixes the legs of a run into it from 1.01 m/s on (0.5 + 0.5 x speed / agentSpeed in the blend, where 0.5
/// is a walk, 1 a run and 1.5 a sprint): at a patrol's 1.45 m/s that's 1.2, a run in slow motion.
/// </summary>
internal static class Legs
{
    private const float Walking = 0.5f, Slows = 10f; // where the walk is in the blend; per second: how fast they get there out of a run

    /// <summary>
    /// Right after the game's own update of it (its postfix), before the animation: no more than a walk.
    /// <paramref name="most"/>: what is left of a run; kept by the caller, anything big to begin with.
    /// </summary>
    public static void Walk(EnemyController ec, ref float most)
    {
        var legs = ec.setspeedVec;
        float now = legs.magnitude;
        most = Mathf.Lerp(Mathf.Min(most, Mathf.Max(now, Walking)), Walking, 1f - Mathf.Exp(-Slows * Time.deltaTime));
        if (now <= most) return;
        var anim = ec.anim;
        if (!Util.Alive(anim)) return;
        legs = legs.normalized * most;
        ec.setspeedVec = ec.prevsetspeed = legs;
        anim.SetFloat(ec.vertHash, legs.x);
        anim.SetFloat(ec.horHash, legs.y);
    }
}
