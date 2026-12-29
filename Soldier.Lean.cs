using System;
using UnityEngine;

namespace EnhancedCombatAI;

/// <summary>
/// Leaning round the corner of full cover, and standing no further out for it than its gun and its head need.
/// <list type="bullet">
/// <item>The spine and chest tilt out, and the gun tilts along with them. The game hangs the gun on the hips, right of the
/// middle: tilting only the body left it behind, and half of the enemy (leaning to its left nearly all of it) had to come
/// out of cover to get the gun round the corner.</item>
/// <item>To its right (the gun side) it leans standing.</item>
/// <item>To its left it leans crouched, with the gun a little closer to its middle, and the hips go out over the feet, which
/// stay planted behind the corner.</item>
/// </list>
/// </summary>
internal sealed partial class TacSoldier
{
    // ------------------------------------------------------------------ the gun and its own cover

    private float _nextGunCheck, _nextNudge, _nextTuck, _shuffleLeft, _peekNudged, _peekTucked;
    private bool _gunBlocked;
    private Vector3 _shuffleDir;

    /// <summary>
    /// At its peek spot: would a shot from the gun's muzzle hit its own cover? Then it holds fire. Behind a low wall that's
    /// until it's up far enough. Peeking round a corner it shuffles out 12 cm at a time (kept for this cover spot), and
    /// after 0.6 m it gives the spot up. Checked with a ray along the real gun, so it works whatever the side, the gun or
    /// the cover. (Leaning out, FitCorner does all that.)
    /// </summary>
    private bool GunHitsCover(float now)
    {
        if (Cover == null || Cover.Transit || !Util.Alive(Gun)) return false;
        if (_leanOut) return _gunBlocked;
        if (!Arrived(Cover.PeekPos, Cover.Kind == CoverKind.Low ? 0.6f : 0.3f)) return false;
        if (Cover.Kind == CoverKind.Low)
        {
            if (now < _nextGunCheck) return _gunBlocked;
            _nextGunCheck = now + 0.1f;
            if (GunLine(out var side, out var past) && Rays.Spend(2))
                _gunBlocked = Rays.Blocked(side, past, out _) || (Util.Alive(Gun.muzzle) && Rays.Blocked(Gun.muzzle.position, past, out _));
            return _gunBlocked;
        }
        if (now >= _nextGunCheck)
        {
            _nextGunCheck = now + 0.15f;
            _gunBlocked = false;
            var mz = Gun.muzzle;
            if (Util.Alive(mz) && Rays.Spend(1))
            {
                var from = mz.position;
                var d = _look - from;
                float len = d.magnitude;
                // Only something right in front of the muzzle counts: its own cover, not cover the target is behind.
                if (len > 1f) _gunBlocked = Rays.Blocked(from, from + d / len * Mathf.Min(2.5f, len - 0.5f), out _);
            }
        }
        if (_gunBlocked && _shuffleLeft <= 0f && now >= _nextNudge) StepOutForGun(now);
        return _gunBlocked;
    }

    private float _nextShut, _shutAt = -9f, _shutSince;
    private bool _shut;

    /// <summary>
    /// The same away from its cover: it sees you, but holds its gun lower than its eyes and to one side, and there's something
    /// right in front of that: the wall it looks over, the edge of a corner. Then it holds its fire, and up close it moves (Close).
    /// </summary>
    private bool GunShut(float now)
    {
        if (now >= _nextShut)
        {
            if (!GunLine(out var from, out var to)) _shut = _shut && now - _nextShut < 0.5f; // still turning there
            else if (Rays.Spend(2))
            {
                _nextShut = now + 0.12f;
                // (The way of the bullet itself too: that's a few cm above this line halfway, and there may be a beam or a lintel.)
                _shut = Rays.Stops(from, to) || (Util.Alive(Gun.muzzle) && Rays.Stops(Gun.muzzle.position, to));
            }
        }
        if (!_shut) return false;
        if (now - _shutAt > 0.5f)
        {
            _shutSince = now;
            Stats.Shut++;
        }
        _shutAt = now;
        return true;
    }

    private void StepOutForGun(float now)
    {
        _nextNudge = now + 0.4f;
        if (Cover.Nudged >= 0.6f)
        {
            Relocate("its gun can't clear this corner", CoverMode.Hold, false);
            return;
        }
        _shuffleDir = Cover.LeanSide != Vector3.zero ? Cover.LeanSide : Util.FlatDir(Cover.Pos, Cover.PeekPos);
        _shuffleLeft = 0.12f;
        Cover.Nudged += 0.12f;
        _peekNudged += 0.12f;
    }

    private const float FitStep = 0.05f, FitMost = 0.3f;

    /// <summary>
    /// Leaned out: does the corner still cover its gun or its head, or does it stand further out than it has to? A line
    /// along the gun and on toward where it aims, and one from its head, tried 5 cm further along the wall each time, tell
    /// how far to shuffle: out until both are just clear, or back in (never past its cover spot) until they only just are.
    /// So no more of it shows than seeing and shooting take. It holds fire until both are clear.
    /// </summary>
    private void FitCorner(float now)
    {
        if (Cover == null) return;
        if (LeanAmount < 0.99f)
        {
            // On its way down and out the gun is still behind the corner. (Standing, it may shoot while it walks up to it.)
            _gunBlocked = _leanLow || _leanWanted;
            return;
        }
        if (_shuffleLeft > 0f || now < _nextGunCheck) return;
        if (_leanFull < 0.3f && Util.Alive(Agent) && Agent.velocity.sqrMagnitude > 0.04f) return; // still coming to a stop there
        _nextGunCheck = now + 0.15f;
        if (!GunLine(out var from, out var to)) return;
        bool sees = Util.Alive(_head);
        var eye = sees ? _head.position : from;
        var view = _look - eye;
        var seen = eye + view.normalized * Mathf.Min(2.5f, view.magnitude - 0.5f);
        bool Clear(float outward)
        {
            var o = _leanSide * outward;
            Rays.Spend(1);
            if (Rays.Blocked(from + o, to + o, out _)) return false;
            if (!sees) return true;
            Rays.Spend(1);
            return !Rays.Blocked(eye + o, seen + o, out _);
        }

        _gunBlocked = !Clear(0f);
        if (_gunBlocked)
        {
            if (_peekNudged >= 0.5f)
            {
                _nextGunCheck = now + 0.4f;
                Relocate("its gun can't clear this corner", CoverMode.Hold, false);
                return;
            }
            float more = FitStep;
            while (more < FitMost && !Clear(more)) more += FitStep;
            Shuffle(more + 0.02f);
            return;
        }
        if (now < _nextTuck) return;
        _nextTuck = now + 0.6f;
        float room = Mathf.Min(FitMost, Vector3.Dot(Feet - Cover.Pos, _leanSide)), back = 0f;
        while (back + FitStep <= room && Clear(-back - FitStep)) back += FitStep;
        // Once it has moved it takes more room than that, so a wobbling aim doesn't have it rocking to and fro.
        if (back >= (ShuffledHere ? 3f : 2f) * FitStep - 0.001f) Shuffle(0.04f - back);
    }

    /// <summary>
    /// The line its shot takes past its own cover: along the gun, from beside its body (a muzzle inside the wall would see
    /// straight through it), and on toward where it aims, but not as far as cover the target is behind. False = no line to
    /// go by: it's still turning there, or it's right on top of the target (then nothing is in the way).
    /// </summary>
    private bool GunLine(out Vector3 from, out Vector3 to)
    {
        from = to = default;
        var mz = Util.Alive(Gun) ? Gun.muzzle : null;
        var tip = Util.Alive(mz) ? mz.position : _look;
        var shot = _look - tip;
        float len = shot.magnitude;
        if (len < 1f)
        {
            _gunBlocked = false;
            return false;
        }
        shot /= len;
        var barrel = Ec.lookrot * Vector3.forward;
        if (Vector3.Angle(barrel, shot) > 12f) return false;
        from = tip - barrel * Mathf.Clamp(Vector3.Dot(tip - Tr.position, barrel), 0.3f, 1.5f);
        to = tip + shot * Mathf.Min(2.5f, len - 0.5f);
        return true;
    }

    /// <summary>It has already moved along the wall in this peek (FitCorner).</summary>
    private bool ShuffledHere => _peekNudged > 0f || _peekTucked > 0f;

    /// <summary>Shuffles this far along the wall: out (+) or back in (-).</summary>
    private void Shuffle(float outward)
    {
        _shuffleDir = outward > 0f ? _leanSide : -_leanSide;
        _shuffleLeft = Mathf.Abs(outward);
        Cover.PeekPos = Feet + _leanSide * outward;
        if (outward > 0f) _peekNudged += outward;
        else _peekTucked -= outward;
    }

    // ------------------------------------------------------------------ leaning (posed in the game's IK pass)

    public float LeanAmount;
    /// <summary>Which way it tilts (unit, flat): out, and square to where its gun points.</summary>
    public Vector3 LeanDir;
    /// <summary>Along the wall, out from its cover (CoverPoint.LeanSide of this lean).</summary>
    private Vector3 _leanSide;
    private bool _leanWanted;
    /// <summary>This peek leans out (either way), and it leans out crouched (to its left).</summary>
    private bool _leanOut, _leanLow;
    /// <summary>Seconds more a crouched lean takes to get out than a standing one (going down first): the peek lasts that much longer.</summary>
    private const float LowLean = 0.5f;
    /// <summary>The share of the tilt the spine takes; the chest takes the rest.</summary>
    private const float SpineShare = 0.55f;
    private float _nextBoneTry, _leanTime, _leanFull, _leanHeadOut, _leanGunOut, _nextLeanMeasure, _peekClosest = float.MaxValue;
    private int _blindPeeks, _ikFrame = -1, _leanWay;
    private bool _posed, _leanTold;
    private float _leanDeg = 25f;
    private string _boneProblem = "not looked up yet";
    // The skeleton's exposed stand-ins (living enemies have an optimized skeleton): they show where each bone is after
    // the animation, which is all the lean needs from them. (The feet have none: see Ankle.)
    private Transform _spine, _chest, _head, _shinL, _shinR;
    /// <summary>What the skeleton hangs on: its origin is on the floor between the feet.</summary>
    private Transform _model;

    private float LeanEase => Mathf.SmoothStep(0f, 1f, LeanAmount);

    /// <summary>
    /// Every frame after the animation: ease the lean in or out. At full lean, measure where the head and the gun's
    /// muzzle really are (sideways from its feet toward the open side, and height): the cover search plans leans
    /// with these, and the peek's log line reports them.
    /// </summary>
    public void LatePose(float dt)
    {
        float target = _leanWanted && Usable && !Released ? 1f : 0f;
        LeanAmount = Mathf.MoveTowards(LeanAmount, target, dt * 4f);
        if (LeanAmount <= 0f)
        {
            _feet = 0;
            _hipsOut = 0f;
            _leanFull = 0f;
            _leanTold = false;
        }
        if (!Util.Alive(_spine))
        {
            // Looked up again every second until it works.
            float t = Time.time;
            if (t < _nextBoneTry) return;
            _nextBoneTry = t + 1f;
            FindBones();
            if (!Util.Alive(_spine)) return;
        }
        if (LeanAmount > 0.5f) _leanTime += dt;
        if (LeanAmount < 0.99f || !Util.Alive(_head) || LeanDir.sqrMagnitude < 0.5f) return;
        _leanFull += dt;
        var feet = Feet;
        float headOut = Vector3.Dot(_head.position - feet, LeanDir);
        if (headOut > _leanHeadOut) _leanHeadOut = headOut;
        if (_leanFull < 0.3f || Time.time < _nextLeanMeasure) return; // the pose is still settling
        _nextLeanMeasure = Time.time + 0.5f;
        var mz = Util.Alive(Gun) ? Gun.muzzle : null;
        if (!Util.Alive(mz)) return;
        var m = mz.position;
        float gunOut = Vector3.Dot(m - feet, LeanDir);
        _leanGunOut = gunOut;
        LeanGeom.Observe(_leanWay, Size, headOut, _head.position.y - feet.y, gunOut, m.y - feet.y);
        if (_leanTold || _leanFull < 0.6f || _shuffleLeft > 0f || !_posed) return;
        _leanTold = true;
        TellLean(headOut, _head.position.y - feet.y, gunOut, m.y - feet.y);
    }

    /// <summary>
    /// Called right after the game's IK pass for this enemy (IKControl.OnAnimatorIK). The game sets the spine to
    /// thirdBackRot * quatTwist and the chest and upper chest to thirdBackRot (its aim pitch and turn). Here the spine
    /// and chest get the same plus a roll about the facing direction, so the upper body tilts out toward LeanDir;
    /// the head and its hitboxes follow, the hands stay on the gun, and the head still looks at the target.
    /// Each roll is turned into the bone's own frame with the bone's current orientation (from its stand-in).
    /// </summary>
    public void LeanInIK(IKControl ik)
    {
        bool again = _ikFrame == Time.frameCount; // a second IK pass in this frame: the hips are already out
        _ikFrame = Time.frameCount;
        _posed = false;
        if (ik.shaking || ik.flinching || LeanDir.sqrMagnitude < 0.5f) return; // flinching: the game's own pose
        if (!Util.Alive(_spine)) return;
        var anim = ik.animator;
        if (!Util.Alive(anim)) return;
        Util.InfoOnce("lean-ik", "Leaning is posed in the game's IK pass (IKControl.OnAnimatorIK).");
        float e = LeanEase, a = _leanDeg * e;
        // A positive angle about up x LeanDir tilts "up" toward LeanDir.
        var axis = Vector3.Cross(Vector3.up, LeanDir);
        var third = ik.thirdBackRot;
        var twist = ik.quatTwist;
        anim.SetBoneLocalRotation(HumanBodyBones.Spine, third * twist * Quaternion.AngleAxis(a * SpineShare, Quaternion.Inverse(_spine.rotation) * axis));
        if (Util.Alive(_chest))
            anim.SetBoneLocalRotation(HumanBodyBones.Chest, third * Quaternion.AngleAxis(a * (1f - SpineShare), Quaternion.Inverse(_chest.rotation) * axis));
        _posed = true;
        if (LeanGeom.Crouched(_leanWay) && !again) HipsOverFeet(anim, e);
    }

    /// <summary>Takes the lean off (released, or the mod switched off). The animation drops it by itself.</summary>
    public void Unlean()
    {
        _leanWanted = false;
        LeanAmount = 0f;
        try { GunHome(); }
        catch (Exception e) { Util.Warn("lean-gun", e); }
    }

    // ------------------------------------------------------------------ the gun leans along (lengths for one of size 1)

    /// <summary>Leaning to its left, the gun moves this much closer to its middle (metres).</summary>
    private const float GunIn = 0.06f;
    /// <summary>How far above the base of the spine the chest begins to tilt (metres).</summary>
    private const float ChestUp = 0.097f;

    /// <summary>What the gun hangs on (EnemyController.EnemyWeaponChestPivot, on the hips), and its own place there.</summary>
    private Transform _mount;
    private Vector3 _mountHome;
    private bool _mountMoved;

    /// <summary>
    /// Right after the game's update, which points the gun's mount at the aim point every frame and never moves it. Leaning
    /// out, the gun goes with the upper body as if it was held against the shoulder: moved by the same two tilts as the
    /// spine and the chest, and rolled about its own barrel, so it stays on target. The hands follow it by themselves.
    /// </summary>
    public void LeanGun()
    {
        float e = LeanEase;
        bool posing = Time.frameCount - _ikFrame <= 2;
        if (e <= 0f || !Util.Alive(_spine) || (posing && !_posed))
        {
            GunHome();
            return;
        }
        if (!_mountMoved)
        {
            _mount = Ec.EnemyWeaponChestPivot;
            if (!Util.Alive(_mount)) return;
            _mountHome = _mount.localPosition;
            _mountMoved = true;
        }
        if (!Util.Alive(_mount)) return;
        var look = Ec.lookrot;
        var barrel = look * Vector3.forward;
        SquareTo(barrel);
        var axis = Vector3.Cross(Vector3.up, LeanDir);
        float a = _leanDeg * e;
        var spine = _spine.position;
        var chest = Vector3.up * (ChestUp * Size);
        var at = _mount.parent.TransformPoint(_mountHome);
        if (_leanWay != LeanGeom.Right) at += LeanDir * (GunIn * Size * e);
        at = spine + Quaternion.AngleAxis(a * SpineShare, axis) * chest + Quaternion.AngleAxis(a, axis) * (at - spine - chest);
        // Its animation isn't running every frame (far away): the hips lag behind, the gun is where they will be.
        if (!posing && LeanGeom.Crouched(_leanWay) && _feet >= 0) at += LeanDir * (HipsOut * Size * e - _hipsOut);
        _mount.position = at;
        _mount.rotation = Quaternion.AngleAxis(a, Vector3.Dot(barrel, axis) < 0f ? -barrel : barrel) * look;
    }

    /// <summary>
    /// It tilts square to where its gun points, whichever way the wall runs. (Looking almost along the wall, it stays as
    /// it is.)
    /// </summary>
    private void SquareTo(Vector3 barrel)
    {
        var f = Util.Flat(barrel);
        if (f.sqrMagnitude < 0.05f) return;
        var right = Vector3.Cross(Vector3.up, f.normalized);
        float side = Vector3.Dot(right, _leanSide);
        if (Mathf.Abs(side) > 0.5f) LeanDir = side > 0f ? right : -right;
    }

    /// <summary>The gun back in its own place on the hips.</summary>
    private void GunHome()
    {
        if (!_mountMoved) return;
        _mountMoved = false;
        if (Util.Alive(_mount)) _mount.localPosition = _mountHome;
    }

    // ------------------------------------------------------------------ the crouched lean: hips and feet

    /// <summary>Crouched, the hips go out this far over the feet (metres).</summary>
    private const float HipsOut = 0.15f;
    /// <summary>The ankle, seen from the knee's stand-in: the same in all the enemies' skeletons.</summary>
    private static readonly Vector3 AnkleFromKnee = new(0f, 0.406f, 0f);

    private int _feet;             // this lean: 0 not looked at yet, 1 planted, -1 left alone (the hips stay in then)
    private Vector3 _footL, _footR; // where the ankles stay, in its own frame
    private Vector3 _hipsHome;      // where the hips were before (for the log)
    private float _hipsOut;         // how far out they were posed last

    /// <summary>
    /// The hips go out over the feet, and the feet stay where they were when the lean began: behind the corner. In this
    /// pass a foot's target is where its ankle goes, and Unity drops all targets again after it. The enemies' animation
    /// brings no foot marks to hold the feet by (Animator.GetIKPosition), so their place comes from the knees (PlantFeet).
    /// </summary>
    private void HipsOverFeet(Animator anim, float e)
    {
        if (_feet == 0) PlantFeet();
        if (_feet < 0) return;
        float hold = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(LeanAmount * 1.6f));
        anim.SetIKPositionWeight(AvatarIKGoal.LeftFoot, hold);
        anim.SetIKPosition(AvatarIKGoal.LeftFoot, Tr.TransformPoint(_footL));
        anim.SetIKPositionWeight(AvatarIKGoal.RightFoot, hold);
        anim.SetIKPosition(AvatarIKGoal.RightFoot, Tr.TransformPoint(_footR));
        _hipsOut = HipsOut * Size * e;
        anim.bodyPosition = anim.bodyPosition + LeanDir * _hipsOut;
    }

    private static Vector3 Ankle(Transform knee) => knee.TransformPoint(AnkleFromKnee);

    private void PlantFeet()
    {
        _feet = -1;
        if (!Util.Alive(_shinL) || !Util.Alive(_shinR) || !Util.Alive(_model)) return;
        Vector3 l = Ankle(_shinL), r = Ankle(_shinR);
        Vector3 ml = _model.InverseTransformPoint(l), mr = _model.InverseTransformPoint(r);
        if (OddAnkle(ml) || OddAnkle(mr))
        {
            Util.InfoOnce("lean-feet", $"[{Label}] leans out with its hips where they are: its ankles seem to be at {ml} and {mr}.");
            return;
        }
        _footL = Tr.InverseTransformPoint(l);
        _footR = Tr.InverseTransformPoint(r);
        var mount = Ec.EnemyWeaponChestPivot;
        _hipsHome = Util.Alive(mount) ? Tr.InverseTransformPoint(mount.parent.position) : Vector3.zero;
        _feet = 1;
    }

    /// <summary>Not where a crouching enemy's ankle is (from between its feet: within 20 cm, 7 to 13 cm up).</summary>
    private static bool OddAnkle(Vector3 d) => Util.Flat(d).magnitude > 0.5f || d.y < -0.05f || d.y > 0.3f;

    // ------------------------------------------------------------------ what a lean looked like, for the log

    private static readonly int[] Told = new int[3];
    private static readonly HumanBodyBones[] BodyPoints =
    {
        HumanBodyBones.Head, HumanBodyBones.Chest, HumanBodyBones.Hips,
        HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand,
        HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand,
        HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg,
    };

    /// <summary>
    /// The first ten leans of a session each way: where the head and the gun got to, and how many of its joints the target
    /// could see, to tell from a log whether it stands out too far.
    /// </summary>
    private void TellLean(float headOut, float headUp, float gunOut, float gunUp)
    {
        bool low = LeanGeom.Crouched(_leanWay);
        if (Told[_leanWay] >= 10 || Squad == null) return;
        Told[_leanWay]++;
        var anim = Ec.anim;
        var eye = Squad.ThreatEye;
        int seen = 0, of = 0;
        void See(Vector3 p)
        {
            of++;
            if (!Rays.Blocked(eye, p, out _)) seen++;
        }
        foreach (var bone in BodyPoints)
        {
            var t = anim.GetBoneTransform(bone);
            if (Util.Alive(t)) See(t.position);
        }
        string hips = !low ? "" : ", hips not moved";
        if (Util.Alive(_shinL) && Util.Alive(_shinR))
        {
            Vector3 l = Ankle(_shinL), r = Ankle(_shinR);
            See(l);
            See(r);
            if (low && _feet > 0 && Util.Alive(_mount))
                hips = $", hips {Vector3.Dot(_mount.parent.position - Tr.TransformPoint(_hipsHome), LeanDir):0.00} m out, feet moved " +
                       $"{Vector3.Distance(l, Tr.TransformPoint(_footL)):0.00} and {Vector3.Distance(r, Tr.TransformPoint(_footR)):0.00} m";
        }
        Plugin.L.LogInfo($"[{Label}] leaning {LeanGeom.Name(_leanWay)} ({W?.Class.ToString() ?? "?"}): head {headOut:0.00} m out at {headUp:0.00} m, " +
                         $"gun {gunOut:0.00} m out at {gunUp:0.00} m{hips}" +
                         (_peekNudged > 0f ? $", shuffled out {_peekNudged:0.00} m" : "") + (_peekTucked > 0f ? $", back in {_peekTucked:0.00} m" : "") +
                         $"; the target sees {seen} of {of} points of its body.");
    }

    // ------------------------------------------------------------------ bones

    private void FindBones()
    {
        try
        {
            var anim = Ec.anim;
            if (!Util.Alive(anim))
            {
                _boneProblem = "no animator";
                return;
            }
            if (!anim.isHuman)
            {
                _boneProblem = $"animator not humanoid (enabled {anim.enabled})";
                return;
            }
            var spine = anim.GetBoneTransform(HumanBodyBones.Spine);
            if (!Util.Alive(spine))
            {
                _boneProblem = $"the animator gave no spine bone (enabled {anim.enabled})";
                return;
            }
            _spine = spine;
            _chest = anim.GetBoneTransform(HumanBodyBones.Chest);
            _head = anim.GetBoneTransform(HumanBodyBones.Head);
            _shinL = anim.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
            _shinR = anim.GetBoneTransform(HumanBodyBones.RightLowerLeg);
            if (!Util.Alive(_chest)) _chest = null;
            if (!Util.Alive(_head)) _head = null;
            if (!Util.Alive(_shinL) || !Util.Alive(_shinR)) _shinL = _shinR = null;
            _model = anim.transform;
            _boneProblem = "";
            Util.InfoOnce("lean-bones:" + Util.Alive(_chest) + Util.Alive(_head) + Util.Alive(_shinL),
                $"Lean bones on '{Label}': spine '{_spine.name}', chest '{(_chest != null ? _chest.name : "none")}', " +
                $"head '{(_head != null ? _head.name : "none")}', knees '{(_shinL != null ? $"{_shinL.name}, {_shinR.name}" : "none")}' " +
                $"(animator enabled {anim.enabled}, size {Size:0.00}).");
        }
        catch (Exception e)
        {
            _boneProblem = e.GetType().Name;
            Util.Warn("lean-bones", e);
        }
    }
}
