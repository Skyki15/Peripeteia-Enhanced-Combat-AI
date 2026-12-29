using System;
using System.Collections.Generic;
using UnityEngine;

namespace EnhancedCombatAI;

/// <summary>What someone does with the gun they've raised.</summary>
internal enum GunHold
{
    /// <summary>Nothing to aim at: on the move, searching, down in cover, reloading.</summary>
    Rest,
    /// <summary>Aims over the sights.</summary>
    Aim,
    /// <summary>Shoots without aiming, the gun at the hip.</summary>
    Hip,
    /// <summary>Aims with the gun down where the game has it: up at the eye there's something in front of it.</summary>
    Low,
}

/// <summary>
/// How someone holds the gun they've raised. The game has one pose for everybody and everything: the gun in front of the chest, the
/// right elbow halfway out to the side, the left arm stretched as far as it goes (with most rifles that's a hand's width short of them).
/// Here there are three ways, by how well they've been trained, and with each the sights come up to the right eye to aim:
/// <list type="bullet">
/// <item>Untrained (bandits, partisans, cultists): the right elbow up at the shoulder, the left shoulder toward the target, the head
/// tilted onto the stock. Most of them shows. Otherwise they carry the gun at the hip, and up close they shoot from there.</item>
/// <item>Soldiers: elbows halfway out, the chest nearly square. At rest the gun is right under the eyes.</item>
/// <item>The elite (only NATO and the CIA): elbows straight down, the chest square. The least of them shows.</item>
/// </list>
/// The hands stay on the gun and the gun on its target: how well they shoot doesn't change. The gun is moved after the game's update,
/// the body goes into the game's own IK pass, after its aiming and after the lean (living enemies have an optimized skeleton, see
/// TacSoldier.LeanInIK): the chest is turned, the head laid onto the stock, the elbows are steered, and the left hand sits as far back
/// on the gun as the arm needs to stay bent. The game itself never steers elbows.
/// </summary>
internal sealed class Posture
{
    /// <summary>One pose. Lengths in metres for someone of size 1, angles in degrees. Worked out on the game's own model.</summary>
    private struct Arms
    {
        /// <summary>The chest: how far it turns (the left shoulder goes toward the target) and leans over onto the stock.</summary>
        public float Turn, Lay;
        /// <summary>Where the elbows point: 0 = straight down, 90 = straight out to the side.</summary>
        public float Right, Left;
        /// <summary>
        /// The share of a lean's tilt the right elbow doesn't go along with. One that's up at the shoulder would be over his head
        /// when he leans to his left.
        /// </summary>
        public float Level;
        /// <summary>The head bows and tilts onto the stock. Head: 1 = it does that, 0 = it looks at the target as the game has it.</summary>
        public float Bow, Tilt, Head;
        /// <summary>
        /// 1 = the sights are right in front of his right eye, or Below metres under it. 0 = the gun is X metres to the right of
        /// where the game has it, and Y above.
        /// </summary>
        public float Eye, Below, X, Y;
        /// <summary>How far ahead of his shoulders the right hand is.</summary>
        public float Grip;

        public static Arms Mix(in Arms a, in Arms b, float t) => new()
        {
            Turn = Mathf.Lerp(a.Turn, b.Turn, t), Lay = Mathf.Lerp(a.Lay, b.Lay, t),
            Right = Mathf.Lerp(a.Right, b.Right, t), Left = Mathf.Lerp(a.Left, b.Left, t), Level = Mathf.Lerp(a.Level, b.Level, t),
            Bow = Mathf.Lerp(a.Bow, b.Bow, t), Tilt = Mathf.Lerp(a.Tilt, b.Tilt, t), Head = Mathf.Lerp(a.Head, b.Head, t),
            Eye = Mathf.Lerp(a.Eye, b.Eye, t), Below = Mathf.Lerp(a.Below, b.Below, t),
            X = Mathf.Lerp(a.X, b.X, t), Y = Mathf.Lerp(a.Y, b.Y, t), Grip = Mathf.Lerp(a.Grip, b.Grip, t),
        };

        /// <summary>The same arms with the gun as high as the game has it, and the head up.</summary>
        public Arms AtChest()
        {
            var a = this;
            a.Eye = a.X = a.Y = a.Lay = a.Bow = a.Tilt = a.Head = 0f;
            return a;
        }
    }

    private sealed class Style
    {
        public string Name;
        /// <summary>With nothing to aim at, on his feet and crouched, and aiming.</summary>
        public Arms Rest, Crouched, Aim;
        /// <summary>He shoots from the hip up close: Rest is that pose too.</summary>
        public bool HipFire;
    }

    private const int Untrained = 0, Soldier = 1, Elite = 2; // who
    private const int LongGun = 0, Pistol = 1, Heavy = 2;    // with what
    private static readonly Style[,] Styles = Make();

    private static Style[,] Make()
    {
        var rifles = new[]
        {
            new Style
            {
                Name = "untrained", HipFire = true,
                Rest = new Arms { Turn = 30f, Right = 30f, Left = 20f, X = 0.08f, Y = -0.15f, Grip = 0.27f },
                Crouched = new Arms { Turn = 25f, Right = 60f, Left = 20f, Level = 0.5f, Eye = 1f, Below = 0.2f, Grip = 0.29f },
                Aim = new Arms { Turn = 30f, Lay = 7f, Right = 88f, Left = 15f, Level = 0.5f, Bow = 10f, Tilt = 16f, Head = 1f, Eye = 1f, Grip = 0.29f },
            },
            new Style
            {
                Name = "soldier",
                Rest = new Arms { Turn = 15f, Lay = 3f, Right = 50f, Left = 30f, Eye = 1f, Below = 0.12f, Grip = 0.29f },
                Aim = new Arms { Turn = 15f, Lay = 7f, Right = 50f, Left = 30f, Bow = 12f, Tilt = 9f, Head = 1f, Eye = 1f, Grip = 0.29f },
            },
            new Style
            {
                Name = "elite",
                Rest = new Arms { Turn = 5f, Lay = 3f, Right = 12f, Left = 12f, Eye = 1f, Below = 0.1f, Grip = 0.29f },
                Aim = new Arms { Turn = 5f, Lay = 7f, Right = 6f, Left = 10f, Bow = 12f, Tilt = 6f, Head = 1f, Eye = 1f, Grip = 0.29f },
            },
        };
        var all = new Style[3, 3];
        for (int who = 0; who < 3; who++)
        {
            var s = all[who, LongGun] = rifles[who];
            if (who != Untrained) s.Crouched = s.Rest;
            // A pistol is held further out, in front of the chest: an elbow at the shoulder would twist the wrist.
            Arms rest = s.Rest, aim = s.Aim;
            if (who == Untrained)
            {
                rest = new Arms { Turn = 25f, Right = 45f, Left = 25f, Eye = 1f, Below = 0.18f };
                aim.Right = 62f;
            }
            rest.Grip = 0.36f;
            aim.Grip = 0.42f;
            all[who, Pistol] = new Style { Name = s.Name, Rest = rest, Crouched = rest, Aim = aim };
            // What nobody gets up to the eye.
            var low = s.Aim.AtChest();
            all[who, Heavy] = new Style { Name = s.Name, Rest = low, Crouched = low, Aim = low };
        }
        return all;
    }

    /// <summary>
    /// The left hand sits no further away than this share of the arm's length, so that the arm is bent. The right one neither: an arm
    /// that's stretched out has no elbow to point anywhere.
    /// </summary>
    private const float Reach = 0.94f, RightReach = 0.92f;
    /// <summary>From the shoulder to the elbow and on to the wrist, for size 1. The men and the women have the same arms.</summary>
    private const float ArmLength = 0.628f;
    /// <summary>The furthest the left hand slides back along the gun.</summary>
    private const float MostSlide = 0.35f;
    /// <summary>Seconds from the game's pose into the posture and back, from rest to aiming, and from there back to rest.</summary>
    private const float EaseTime = 0.35f, AimTime = 0.25f, RestTime = 0.4f;
    /// <summary>The gun follows his head and shoulders with this delay (seconds), so that it doesn't shake along with every step.</summary>
    private const float Follow = 0.06f;
    /// <summary>The game raises a gun over 0.7 s (EnemyController.raiseTimer, 0 to 1): from here on it's up.</summary>
    private const float Raised = 0.5f;
    /// <summary>His right eye, seen from the head's joint: to the right, up, ahead.</summary>
    private static readonly Vector3 RightEye = new(0.035f, 0.142f, 0.14f);
    /// <summary>The neck is a fixed bone between the upper chest and the head, turned like this. And the head on it when he stands and looks ahead.</summary>
    private static readonly Quaternion Neck = new(0.14166f, 0f, 0f, 0.98992f), HeadAhead = new(-0.26669f, 0.02793f, -0.01441f, 0.96327f);
    /// <summary>The head turns no further away from there than this.</summary>
    private const float MostNod = 65f;

    // ------------------------------------------------------------------ who holds a gun how

    // Parts of their names, the one of the prefab (or what the level calls them) and the one shown in the game. The first list that
    // has one counts; everybody else is a soldier too.
    private static readonly string[]
        Elites = { "Rifleman CIA", "CIA girl", "westoid", "NATO" },
        Soldiers = { "soviet", "Poledier", "Polish Guard", "Hardcore", "Augmented", "Elite", "Bodyguard", "Body Guard", "Warden" },
        Amateurs = { "Basic ", "Survivor", "Commie", "Communist Insurgent", "partizan", "cultist", "Subculturalist", "sewerbro",
            "bandit", "Civilian", "Homeless", "Hobo", "Vagrant" };

    /// <summary>Guns that stay in front of the chest, by prefab name and the name shown in the game.</summary>
    private static readonly HashSet<string> HeavyGuns = new(StringComparer.OrdinalIgnoreCase)
    {
        "PTRS", "PTRS 41 (Shortened)", "PTRS Final", "PTRS 41", "Lahti", "Norsupyssy", "Kord", "NPC MINIGUN", "SPIDERWEAPON",
        "Flamer", "LPO-50", "Meshachs Flamer", "Meshach's LPO-50",
    };

    /// <summary>Null = the game's own pose (no gun, or something held like one that isn't).</summary>
    private Style Choose(Shoot gun)
    {
        _with = "";
        if (!Util.Alive(gun) || !Weapons.IsRealGun(gun)) return null;
        var w = Weapons.Get(gun);
        _with = w.Name;
        string who = _ec.gameObject.name + "|" + _ec.CharacterName;
        int trained = Has(who, Elites) ? Elite : !Has(who, Soldiers) && Has(who, Amateurs) ? Untrained : Soldier;
        bool heavy = HeavyGuns.Contains(Handling.Prefab(gun.gameObject.name)) || HeavyGuns.Contains(w.Name);
        return Styles[trained, heavy ? Heavy : w.Handling.Rank == 1 ? Pistol : LongGun];
    }

    private static bool Has(string who, string[] parts)
    {
        foreach (string p in parts)
            if (who.IndexOf(p, StringComparison.OrdinalIgnoreCase) >= 0) return true;
        return false;
    }

    // ------------------------------------------------------------------ everyone who has raised a gun so far

    private static readonly Dictionary<IntPtr, Posture> All = new(), ByIk = new();

    private readonly EnemyController _ec;
    private readonly IKControl _ik;
    private readonly float _size;
    /// <summary>
    /// What the game points at the target (EnemyWeaponChestPivot; the lean and the CIA agent's moves move and tilt it), and in it what
    /// it lowers the gun with (EnemyWeaponPivot). The game only ever turns that one, so it can be moved without getting in anyone's way.
    /// It points the gun from wherever that is.
    /// </summary>
    private readonly Transform _mount, _pivot;
    private readonly Vector3 _home;
    /// <summary>What a metre for someone of size 1 is in there.</summary>
    private readonly float _metre;
    /// <summary>The skeleton's stand-ins: where these joints were after the last animation.</summary>
    private readonly Transform _shoulderR, _elbowR, _shoulderL, _elbowL, _handL, _head, _chest;
    /// <summary>He has all of that (a tank or a walking machine doesn't), and a head to aim with.</summary>
    private readonly bool _fits, _aims;

    private IntPtr _gun;
    private string _with = "";
    /// <summary>The place on the gun his eye goes to, and its muzzle for one that has none.</summary>
    private Transform _sight, _muzzle;
    private Style _want, _style;
    private GunHold _hold;
    private bool _crouched;
    /// <summary>The pose he's in, the one he comes from, and how far he is (0 to 1).</summary>
    private Arms _arms, _from;
    private float _turned = 1f;
    /// <summary>How far into the posture he is, and how much of it his left arm has (0 while he reloads: it follows the magazine).</summary>
    private float _up, _leftUp = 1f, _ease;
    /// <summary>Where the gun is now, from where the game has it (metres for size 1, seen along the gun: right, up, ahead).</summary>
    private Vector3 _shift;
    /// <summary>
    /// With the gun where the game has it: his head's joint seen from the sights, the right hand from its shoulder, and how far ahead of
    /// both shoulders that hand is.
    /// </summary>
    private Vector3 _headAt, _handAt;
    private float _gripAt;
    private bool _fresh, _steered;

    private Posture(EnemyController ec)
    {
        _ec = ec;
        _ik = ec.Ik;
        _size = Mathf.Clamp(ec.transform.lossyScale.y, 0.5f, 3f);
        var anim = ec.anim;
        _mount = ec.EnemyWeaponChestPivot;
        _pivot = ec.EnemyWeaponPivot;
        if (!Util.Alive(_ik) || !Util.Alive(anim) || !anim.isHuman || !Util.Alive(_mount) || !Util.Alive(_pivot) || _pivot.Pointer == _mount.Pointer) return;
        _home = _pivot.localPosition;
        _metre = _size / Mathf.Max(0.1f, _mount.lossyScale.z);
        _shoulderR = anim.GetBoneTransform(HumanBodyBones.RightUpperArm);
        _elbowR = anim.GetBoneTransform(HumanBodyBones.RightLowerArm);
        _shoulderL = anim.GetBoneTransform(HumanBodyBones.LeftUpperArm);
        _elbowL = anim.GetBoneTransform(HumanBodyBones.LeftLowerArm);
        _handL = anim.GetBoneTransform(HumanBodyBones.LeftHand);
        _head = anim.GetBoneTransform(HumanBodyBones.Head);
        _chest = anim.GetBoneTransform(HumanBodyBones.Chest);
        _fits = Util.Alive(_shoulderR) && Util.Alive(_elbowR) && Util.Alive(_shoulderL) && Util.Alive(_elbowL) && Util.Alive(_handL);
        _aims = Util.Alive(_head) && Util.Alive(_chest);
        if (!_fits) Util.InfoOnce("posture-joints", $"'{ec.gameObject.name}' keeps the game's own aiming pose: its arms have no joints to go by.");
        else if (!_aims) Util.InfoOnce("posture-head", $"'{ec.gameObject.name}' keeps its gun in front of its chest: its head has no joint to go by.");
    }

    /// <summary>
    /// The last thing after the game's update of an enemy, which raises, lowers and points its gun: a bit further into the posture, or
    /// out of it. A soldier says itself what it does with its gun.
    /// </summary>
    public static void After(EnemyController ec, TacSoldier s)
    {
        if (!All.TryGetValue(ec.Pointer, out var p))
        {
            if (ec.raiseTimer < Raised) return; // hasn't raised its gun yet
            Tidy();
            All[ec.Pointer] = p = new Posture(ec);
            if (p._fits) ByIk[p._ik.Pointer] = p;
        }
        if (p._fits) p.Tick(s, Time.deltaTime);
    }

    /// <summary>Forgets the ones of a level that's gone.</summary>
    private static void Tidy()
    {
        foreach (var map in new[] { All, ByIk })
        {
            var gone = new List<IntPtr>();
            foreach (var kv in map)
                if (!Util.Alive(kv.Value._ec)) gone.Add(kv.Key);
            foreach (var key in gone) map.Remove(key);
        }
    }

    private void Tick(TacSoldier s, float dt)
    {
        bool raised = _ec.raiseTimer >= Raised;
        if (!raised && _up <= 0f) return;
        var gun = _ec.attachedGun;
        var key = gun is null ? IntPtr.Zero : gun.Pointer;
        if (key != _gun)
        {
            _gun = key;
            _want = Choose(gun);
            _sight = _want == null ? null : gun.AimPosition;
            _muzzle = _want == null ? null : gun.muzzle;
            _told = 0;
        }
        if (_up <= 0f)
        {
            _style = _want;
            _fresh = true;
        }
        if (_style == null) return;
        // (Rolling, the CIA agent has a pose of his own.)
        bool on = raised && _style == _want && !AgentBody.Rolling(_ec);
        bool loading = Util.Alive(gun) && gun.reloading;
        _up = Mathf.MoveTowards(_up, on ? 1f : 0f, dt / EaseTime);
        _leftUp = Mathf.MoveTowards(_leftUp, loading ? 0f : 1f, dt / 0.2f);
        _ease = Mathf.SmoothStep(0f, 1f, _up);

        // Who isn't a soldier is a sniper at his post, or just looks for somebody.
        var hold = s != null ? s.Holds
            : !loading && _ec.status is EnemyController.AIStatus.attacking or EnemyController.AIStatus.sniping ? GunHold.Aim : GunHold.Rest;
        bool crouched = s is { Crouched: true };
        if (hold != _hold || crouched != _crouched)
        {
            _hold = hold;
            _crouched = crouched;
            _from = _arms;
            _turned = 0f;
            _still = 0f;
        }
        if (_up < 0.1f) _turned = 1f;
        _turned = Mathf.MoveTowards(_turned, 1f, dt / (hold == GunHold.Rest ? RestTime : AimTime));
        var to = For(hold);
        _arms = _turned >= 1f ? to : Arms.Mix(_from, to, Mathf.SmoothStep(0f, 1f, _turned));

        Measure(dt);
        CheckHead(dt);
        _shift = Place(_arms) * _ease;
        _pivot.localPosition = _home + _shift * _metre;
        if (_up >= 1f && _leftUp >= 1f && _turned >= 1f) Tell(dt);
    }

    private Arms For(GunHold hold)
    {
        var a = hold switch
        {
            GunHold.Aim => _style.Aim,
            GunHold.Hip => _style.HipFire ? _style.Rest : _style.Aim,
            GunHold.Low => _style.Aim.AtChest(),
            _ => _crouched ? _style.Crouched : _style.Rest,
        };
        return _aims ? a : a.AtChest();
    }

    /// <summary>
    /// Where his head and shoulders are from the gun, if that was where the game has it. They come from the animation, so the gun goes
    /// along when he crouches, leans, bends to look up or down, or takes a step.
    /// </summary>
    private void Measure(float dt)
    {
        var back = Quaternion.Inverse(_mount.rotation);
        var at = _mount.position;
        float one = 1f / _size;
        Vector3 Seen(Transform t) => back * (t.position - at) * one;

        float k = _fresh ? 1f : 1f - Mathf.Exp(-dt / Follow);
        _fresh = false;
        if (_aims)
        {
            var sights = Util.Alive(_sight) ? Seen(_sight) : Util.Alive(_muzzle) ? Seen(_muzzle) + new Vector3(0f, 0.04f, 0f) : Vector3.zero;
            _headAt = Vector3.Lerp(_headAt, Seen(_head) - (sights - _shift), k);
        }
        var grip = _ik.rightHandObj;
        if (!Util.Alive(grip)) return;
        Vector3 hand = Seen(grip) - _shift, shoulder = Seen(_shoulderR);
        _handAt = hand - shoulder; // (as it is now: what's too far away is too far away)
        _gripAt = Mathf.Lerp(_gripAt, hand.z - (shoulder.z + Seen(_shoulderL).z) * 0.5f, k);
    }

    /// <summary>Where the gun goes with that pose, from where the game has it.</summary>
    private Vector3 Place(in Arms a)
    {
        var at = new Vector3(a.X, a.Y, 0f);
        if (a.Eye > 0f)
        {
            var look = _mount.rotation;
            var eye = _headAt + Quaternion.Inverse(look) * (HeadTurn(look, a.Bow, a.Tilt) * RightEye);
            eye = new Vector3(Mathf.Clamp(eye.x, -0.25f, 0.1f), Mathf.Clamp(eye.y - a.Below, -0.05f, 0.42f), 0f);
            at = Vector3.Lerp(at, eye, a.Eye);
        }
        // Not so close that the sights are behind his eye. At the hip there's room for that, but the left hand has further to go.
        float near = Mathf.Lerp(-0.2f, -0.13f, a.Eye);
        at.z = Mathf.Clamp(a.Grip - _gripAt, near, Mathf.Lerp(0f, 0.12f, a.Eye));
        // When he runs, the shoulder swings back with every step. A pistol comes along then, or his arm would be stretched out.
        at.z = Mathf.Max(near, at.z - Slide(_handAt + at, Vector3.forward, RightReach * ArmLength));
        return at;
    }

    /// <summary>
    /// How his head is turned to look over the sights, bowed and tilted (toward his right) onto the stock. When he leans, it goes along
    /// with half of the gun's tilt.
    /// </summary>
    private static Quaternion HeadTurn(Quaternion look, float bow, float tilt) =>
        Quaternion.Slerp(Quaternion.LookRotation(look * Vector3.forward), look, 0.5f) *
        Quaternion.AngleAxis(bow, Vector3.right) * Quaternion.AngleAxis(-tilt, Vector3.forward);

    /// <summary>He shoots from the hip up close, and has a gun for it.</summary>
    public static bool HipFires(EnemyController ec) => All.TryGetValue(ec.Pointer, out var p) && p._style is { HipFire: true };

    /// <summary>Where his gun is now, from where the game has it: along the gun, for someone of size 1.</summary>
    public static Vector3 Shift(EnemyController ec) => All.TryGetValue(ec.Pointer, out var p) ? p._shift : Vector3.zero;

    /// <summary>How far his gun has to go until he holds it like that.</summary>
    public static Vector3 Moved(EnemyController ec, GunHold to)
    {
        if (!All.TryGetValue(ec.Pointer, out var p) || p._style == null || p._up <= 0f || !Util.Alive(p._mount)) return Vector3.zero;
        return p._mount.rotation * ((p.Place(p.For(to)) - p._shift) * p._size);
    }

    /// <summary>The mod has been switched off: everybody back to the game's pose.</summary>
    public static void StopAll()
    {
        foreach (var p in All.Values) p.Stop();
    }

    /// <summary>
    /// Right before the game saves. Of the dead and the knocked out it stores where every part of the body is, and what their gun hung
    /// on is one of them: that goes back to its place, so that the save is as it would be without the mod.
    /// </summary>
    public static void BeforeSave()
    {
        foreach (var p in All.Values)
        {
            if (p._up <= 0f || !Util.Alive(p._ec)) continue;
            var hp = p._ec.health;
            if (Util.Alive(hp) && (hp.dead || hp.unconcious)) p.Stop();
        }
    }

    private void Stop()
    {
        if (_up <= 0f) return;
        _up = _ease = 0f;
        _shift = Vector3.zero;
        if (Util.Alive(_pivot)) _pivot.localPosition = _home;
    }

    // ------------------------------------------------------------------ the pose

    /// <summary>Right after the game's IK pass (IKControl.OnAnimatorIK), the lean and the CIA agent's moves.</summary>
    public static void InIK(IKControl ik)
    {
        if (ByIk.Count > 0 && ByIk.TryGetValue(ik.Pointer, out var p)) p.Pose(ik);
    }

    private void Pose(IKControl ik)
    {
        var anim = ik.animator;
        if (!Util.Alive(anim)) return;
        var grip = ik.rightHandObj; // the places on the gun that the game puts his hands on
        // Flinching or shaking: the game's own pose. The elbows stay steered until they're let go.
        if (_ease <= 0f || !ik.ikActive || ik.shaking || ik.flinching || !Util.Alive(_mount) || !Util.Alive(grip))
        {
            if (!_steered) return;
            _steered = false;
            anim.SetIKHintPositionWeight(AvatarIKHint.RightElbow, 0f);
            anim.SetIKHintPositionWeight(AvatarIKHint.LeftElbow, 0f);
            return;
        }
        _steered = true;
        Util.InfoOnce("posture-ik", "Aiming postures (untrained, soldier, elite) are posed in the game's IK pass.");
        // Everything is seen along the gun, tilted with it when he leans.
        var look = _mount.rotation;
        Vector3 right = look * Vector3.right, up = look * Vector3.up, ahead = look * Vector3.forward;
        float tilt = Mathf.Asin(Mathf.Clamp(-right.y, -1f, 1f)) * Mathf.Rad2Deg; // toward his right
        var front = ik.leftHandObj;
        bool both = !ik.oneHanded && Util.Alive(front);
        // What the upper chest gets from the game. (Going into a roll, from that pose.)
        float roll = AgentBody.RollPose(_ec, ik, out var chest, out var rollHead);
        if (roll <= 0f) chest = ik.thirdBackRot;
        if (both)
        {
            // Looking far to his right, his back is twisted that way already. And in a lean he's over to the side as it is.
            float turn = _arms.Turn * Mathf.Clamp01((75f - ik.BackTwist) / 45f), lay = _arms.Lay * (1f - Mathf.Clamp01(Mathf.Abs(tilt) / 20f));
            chest = chest * Quaternion.AngleAxis(-lay * _ease, Vector3.forward) * Quaternion.AngleAxis(turn * _ease, Vector3.up);
            anim.SetBoneLocalRotation(HumanBodyBones.UpperChest, chest);
        }
        Nod(anim, look, chest, roll, rollHead);

        Steer(anim, AvatarIKHint.RightElbow, _shoulderR.position, grip.position, right, up, _arms.Right + _arms.Level * tilt, _ease);

        float left = both ? _ease * _leftUp : 0f;
        if (left <= 0f)
        {
            anim.SetIKHintPositionWeight(AvatarIKHint.LeftElbow, 0f);
            return;
        }
        Vector3 shoulder = _shoulderL.position, hand = front.position;
        float back = Slide(hand - shoulder, ahead, Reach * ArmLength * _size);
        if (back > 0f)
        {
            hand -= ahead * (Mathf.Min(back, MostSlide * _size) * left);
            anim.SetIKPosition(AvatarIKGoal.LeftHand, hand);
        }
        Steer(anim, AvatarIKHint.LeftElbow, shoulder, hand, -right, up, _arms.Left, left);
    }

    private int _nodded = -9;
    private Quaternion _headTo;
    private float _headOff;
    private bool _noNod;

    /// <summary>
    /// The head onto the stock, instead of the game's look at the target. Its turn goes in as seen from the neck, and that one's from
    /// the chest: where it was in the frame before, that's near enough.
    /// </summary>
    private void Nod(Animator anim, Quaternion look, Quaternion upperChest, float roll, Quaternion rollHead)
    {
        float on = _arms.Head * _ease;
        if (on <= 0f || _noNod || !_aims) return;
        var neck = _chest.rotation * upperChest * Neck;
        var turn = Quaternion.Inverse(neck) * HeadTurn(look, _arms.Bow * _ease, _arms.Tilt * _ease);
        float far = Quaternion.Angle(HeadAhead, turn);
        if (far > MostNod) turn = Quaternion.Slerp(HeadAhead, turn, MostNod / far);
        if (roll > 0f) turn = Quaternion.Slerp(rollHead, turn, on);
        anim.SetBoneLocalRotation(HumanBodyBones.Head, turn);
        anim.SetLookAtWeight((1f - on) * (1f - roll));
        if (on < 1f) return;
        _headTo = neck * turn;
        _nodded = Time.frameCount;
    }

    /// <summary>
    /// Is his head really where it was told to be? If it's somewhere else for half a second, he has another skeleton: then the game
    /// turns his head again.
    /// </summary>
    private void CheckHead(float dt)
    {
        if (_noNod || Time.frameCount - _nodded > 1) return;
        _headOff = Quaternion.Angle(_head.rotation, _headTo) > 25f ? _headOff + dt : 0f;
        if (_headOff < 0.5f) return;
        _noNod = true;
        Util.InfoOnce("posture-nod", $"'{_ec.gameObject.name}' keeps the game's own look while aiming: its head was " +
                                     $"{Quaternion.Angle(_head.rotation, _headTo):0} degrees off where it was told to be.");
    }

    /// <summary>How far back along the gun the hand has to go to be within reach of the shoulder.</summary>
    private static float Slide(Vector3 arm, Vector3 ahead, float reach)
    {
        float over = arm.sqrMagnitude - reach * reach;
        if (over <= 0f) return 0f;
        float along = Vector3.Dot(arm, ahead), root = along * along - over;
        return Mathf.Max(0f, root > 0f ? along - Mathf.Sqrt(root) : along);
    }

    /// <summary>
    /// Turns an elbow about the line from the shoulder to the hand, until it's this many degrees from straight down toward
    /// <paramref name="side"/>. The hand stays where it is.
    /// </summary>
    private void Steer(Animator anim, AvatarIKHint hint, Vector3 shoulder, Vector3 hand, Vector3 side, Vector3 up, float degrees, float weight)
    {
        if (!Around(shoulder, hand, side, up, out var down, out var outward)) return;
        float a = degrees * Mathf.Deg2Rad;
        var to = down * Mathf.Cos(a) + outward * Mathf.Sin(a);
        anim.SetIKHintPosition(hint, (shoulder + hand) * 0.5f + to * (0.4f * _size));
        anim.SetIKHintPositionWeight(hint, weight);
    }

    /// <summary>Straight down and straight out to the side, as seen along an arm.</summary>
    private static bool Around(Vector3 shoulder, Vector3 hand, Vector3 side, Vector3 up, out Vector3 down, out Vector3 outward)
    {
        outward = side;
        var arm = (hand - shoulder).normalized;
        down = arm * Vector3.Dot(up, arm) - up;
        if (arm.sqrMagnitude < 0.5f || down.sqrMagnitude < 0.01f) return false; // it points straight up or down
        down = down.normalized;
        outward = Vector3.Cross(arm, down);
        if (Vector3.Dot(outward, side) < 0f) outward = -outward;
        return true;
    }

    // ------------------------------------------------------------------ the log

    private const int Tellable = 40;
    private static int _lines;
    private int _told; // one bit for each GunHold, for this gun
    private float _still;

    /// <summary>
    /// The first ones of a session: where the elbows, the sights and the head really are, to tell from a log whether the poses come out
    /// as they should.
    /// </summary>
    private void Tell(float dt)
    {
        _still += dt;
        int bit = 1 << (int)_hold;
        if ((_told & bit) != 0 || _still < 0.6f || _lines >= Tellable) return;
        _told |= bit;
        _lines++;
        var look = _mount.rotation;
        Vector3 right = look * Vector3.right, up = look * Vector3.up;
        Vector3 sr = _shoulderR.position, sl = _shoulderL.position;
        string arm = "", head = "";
        if (Util.Alive(_ik.rightHandObj) && Around(sr, _ik.rightHandObj.position, right, up, out var down, out var outward))
        {
            var e = _elbowR.position - sr;
            arm = $"right elbow {Mathf.Atan2(Vector3.Dot(e, outward), Vector3.Dot(e, down)) * Mathf.Rad2Deg:0} degrees from straight down " +
                  $"(told {_arms.Right:0}), that arm stretched to {Vector3.Distance(sr, _ik.rightHandObj.position) / (ArmLength * _size) * 100f:0} %, ";
        }
        if (_aims && Util.Alive(_sight) && Util.Alive(_muzzle))
        {
            var off = (_sight.position - (_head.position + _head.rotation * (RightEye * _size))) / _size;
            head = $"; sights {Vector3.Dot(off, up) * 100f:0} cm above and {Vector3.Dot(off, right) * 100f:0} cm right of his eye, muzzle " +
                   $"{(_muzzle.position.y - _head.position.y) / _size:0.00} m above his head's joint" +
                   (Time.frameCount - _nodded <= 1 ? $", head {Quaternion.Angle(_head.rotation, _headTo):0} degrees off" : "");
        }
        string does = _hold switch
        {
            GunHold.Aim => "aims", GunHold.Hip => "shoots from the hip", GunHold.Low => "aims with the gun lower", _ => "is ready",
        };
        Plugin.L.LogInfo($"[{Allies.Of(_ec).Label}] {_style.Name} with {_with}, {does}{(_crouched ? " (crouched)" : "")}: {arm}left arm stretched to " +
                         $"{Vector3.Distance(sl, _handL.position) / (ArmLength * _size) * 100f:0} %{head}" +
                         (_lines == Tellable ? " (no more of these lines)." : "."));
    }
}
