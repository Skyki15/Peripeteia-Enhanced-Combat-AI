using UnityEngine;

namespace EnhancedCombatAI;

// What a soldier does with its gun: Posture shows it. That's only looks, but the shots leave from where the gun really is, so
// nothing may be in front of it there.
internal sealed partial class TacSoldier
{
    public GunHold Holds = GunHold.Rest;
    /// <summary>It's down, or on its way there.</summary>
    public bool Crouched => _crouchState;

    /// <summary>The untrained shoot from the hip at somebody this close, until they're that far away again.</summary>
    private const float HipFrom = 6f, HipTo = 8f;
    /// <summary>How long it goes on aiming at the place where it lost sight of its target (seconds).</summary>
    private const float KeepAiming = 1.5f;
    private float _nextHold, _noHipUntil;
    private bool _hipFree;

    private void HoldGun(float now)
    {
        bool aims = Visible || _wantFire || _leanWanted || LeanAmount > 0f || State is Tac.Peek or Tac.Suppress || now - LastSaw < KeepAiming;
        if (!aims || State is Tac.Reload or Tac.Throw || !Util.Alive(Gun) || Gun.reloading)
        {
            Holds = GunHold.Rest;
            _hipFree = false;
            return;
        }
        bool look = now >= _nextHold;

        // From the hip: up close, on its feet in the open, and with nothing between the gun down there and its target's body. (At a
        // head over a wall it aims.)
        bool hip = Visible && Dist < (Holds == GunHold.Hip ? HipTo : HipFrom) && now >= _noHipUntil && (Cover == null || State == Tac.MoveToCover) &&
                   !_crouch && !_crouchState && !_leanWanted && LeanAmount <= 0f && W.Class != WClass.Launcher && Posture.HipFires(Ec);
        if (!hip) _hipFree = false;
        else if (look && Rays.Spend(1))
        {
            _nextHold = now + 0.25f;
            _hipFree = Reaches(Posture.Moved(Ec, GunHold.Hip), Squad.Target.Center, float.MaxValue);
            if (!_hipFree) _noHipUntil = now + 2f;
        }
        if (_hipFree)
        {
            if (Holds != GunHold.Hip) Stats.FromHip++;
            Holds = GunHold.Hip;
            return;
        }

        // Lower, where the game has the gun, only if that gets the shot past something that's in its way from up at the eye: a beam,
        // the top of a window. Leaning round a corner that makes no difference.
        bool low = Holds == GunHold.Low;
        if (!Visible || (Cover != null && Cover.Kind != CoverKind.Low && State != Tac.MoveToCover)) low = false;
        else if (look && Rays.Spend(2))
        {
            _nextHold = now + 0.3f;
            bool was = low;
            low = !Reaches(Posture.Moved(Ec, GunHold.Aim), _look, float.MaxValue) && Reaches(Posture.Moved(Ec, GunHold.Low), _look, float.MaxValue);
            if (low && !was)
            {
                _nextHold = now + 1f;
                Stats.Lowered++;
            }
        }
        Holds = low ? GunHold.Low : GunHold.Aim;
    }

    /// <summary>With the gun moved like that: would a shot get there, or this far toward it?</summary>
    private bool Reaches(Vector3 moved, Vector3 at, float far)
    {
        var mz = Gun.muzzle;
        if (!Util.Alive(mz)) return false;
        var tip = mz.position + moved;
        var shot = at - tip;
        float len = shot.magnitude;
        if (len < 1f) return true; // right on top of its target
        shot /= len;
        // From beside its body: a muzzle inside a wall would see straight through that.
        var from = tip - shot * Mathf.Clamp(Vector3.Dot(tip - Tr.position, shot), 0.3f, 1.5f);
        return !Rays.Stops(from, tip + shot * Mathf.Min(far, len - 0.5f));
    }
}
