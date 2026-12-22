using System;
using HarmonyLib;
using UnityEngine;

namespace EnhancedCombatAI;

/// <summary>
/// Hooks into the game's enemy code:
/// <list type="bullet">
/// <item>EnemyController.gunBehaviour: the last thing the game's attack state does each frame, before its own update
/// paths to goToPosition, sets the speed and animation from speedMode, and turns the body and gun to lookAtTarger.
/// The prefix lets the soldier decide (and blocks the trigger when it shouldn't fire), the postfix writes its
/// destination, speed, look/aim point and crouch.</item>
/// <item>EnemyController.statusChange: while a squad holds after losing the target, attacking doesn't turn into the
/// game's "following" (run to the last known position) until the hold time is up.</item>
/// <item>EnemyController.Update: keeps the attack state alive while holding (suspicion stays up).</item>
/// <item>EnemyController.tookDamage: a hit soldier ducks or moves.</item>
/// </list>
/// </summary>
/// <summary>
/// Guards a hook against running inside itself too deeply: a chain of calls that would end in a stack overflow (the
/// game closes with "a new guard page for the stack cannot be created"). Past 6 levels the hook leaves the game alone
/// there and says once which hook it was.
/// </summary>
internal readonly struct Reentry : IDisposable
{
    [ThreadStatic] private static int[] _depth;
    private static readonly System.Collections.Generic.HashSet<string> Told = new();
    private readonly int _i;
    private readonly long _t;
    public readonly bool Ok;

    public Reentry(int i, string name, int max = 6)
    {
        _depth ??= new int[16];
        _i = i;
        Ok = ++_depth[i] <= max;
        _t = _depth[i] == 1 ? Prof.Start() : 0L; // [Debug] Profile: the outermost call only
        if (!Ok && Told.Add(name))
            Plugin.L.LogWarning($"Hook {name} ran inside itself {_depth[i]} deep: skipping it there (this is the kind of loop " +
                                "that ends in a stack overflow crash). Please send this log.");
    }

    public void Dispose()
    {
        Prof.Stop(_i, _t);
        _depth[_i]--;
    }
}

internal static class Patches
{
    private static Harmony _h;

    public static void Apply()
    {
        _h = new Harmony(Plugin.Guid);
        int ok = 0;
        ok += Try("gunBehaviour", () => _h.Patch(AccessTools.Method(typeof(EnemyController), nameof(EnemyController.gunBehaviour)),
            new HarmonyMethod(typeof(Patches), nameof(GunPre)) { priority = Priority.First },
            new HarmonyMethod(typeof(Patches), nameof(GunPost)) { priority = Priority.Last }));
        ok += Try("statusChange", () => _h.Patch(AccessTools.Method(typeof(EnemyController), nameof(EnemyController.statusChange)),
            new HarmonyMethod(typeof(Patches), nameof(StatusPre))));
        ok += Try("Update", () => _h.Patch(AccessTools.Method(typeof(EnemyController), nameof(EnemyController.Update)),
            new HarmonyMethod(typeof(Patches), nameof(UpdatePre)), new HarmonyMethod(typeof(Patches), nameof(UpdatePost))));
        ok += Try("tookDamage", () => _h.Patch(AccessTools.Method(typeof(EnemyController), nameof(EnemyController.tookDamage)),
            null, new HarmonyMethod(typeof(Patches), nameof(DamagePost))));
        ok += Try("Shoot.shotData", () => _h.Patch(AccessTools.Method(typeof(Shoot), nameof(Shoot.shotData)),
            new HarmonyMethod(typeof(Patches), nameof(ShotPre)), new HarmonyMethod(typeof(Patches), nameof(ShotPost))));
        ok += Try("IKControl.OnAnimatorIK", () => _h.Patch(AccessTools.Method(typeof(IKControl), nameof(IKControl.OnAnimatorIK)),
            null, new HarmonyMethod(typeof(Patches), nameof(IKPost))));
        ok += Try("Explosion.OnTriggerEnter", () => _h.Patch(AccessTools.Method(typeof(Explosion), nameof(Explosion.OnTriggerEnter)),
            new HarmonyMethod(typeof(Patches), nameof(BlastPre)), new HarmonyMethod(typeof(Patches), nameof(BlastPost))));
        ok += Try("Shoot.Fire", () => _h.Patch(AccessTools.Method(typeof(Shoot), nameof(Shoot.Fire),
                new[] { typeof(Vector3), typeof(LayerMask), typeof(int), typeof(bool) }),
            new HarmonyMethod(typeof(Patches), nameof(FirePre))));
        Plugin.L.LogInfo($"Hooks: {ok}/8");
        int armed = 0;
        foreach (var name in new[] { nameof(EnemyController.onStart), nameof(EnemyController.onLoad) })
            armed += Try(name, () => _h.Patch(AccessTools.Method(typeof(EnemyController), name),
                null, new HarmonyMethod(typeof(Patches), nameof(StartedPost))));
        Plugin.L.LogInfo($"Loadout hooks: {armed}/2");
        int down = Try("AIController.calculateThreat", () => _h.Patch(AccessTools.Method(typeof(AIController), nameof(AIController.calculateThreat)),
            new HarmonyMethod(typeof(Patches), nameof(ThreatPre)), new HarmonyMethod(typeof(Patches), nameof(ThreatPost))));
        Plugin.L.LogInfo($"Stand-down and stealth sight hook: {down}/1");
        int hear = Try("heardSound", () => _h.Patch(AccessTools.Method(typeof(EnemyController), nameof(EnemyController.heardSound)),
            new HarmonyMethod(typeof(Patches), nameof(HeardPre)), new HarmonyMethod(typeof(Patches), nameof(HeardPost))));
        hear += Try("activateSound", () => _h.Patch(AccessTools.Method(typeof(AISoundSource), nameof(AISoundSource.activateSound)),
            new HarmonyMethod(typeof(Patches), nameof(SoundPre))));
        Plugin.L.LogInfo($"Stealth hearing hooks: {hear}/2");
        int alarm = Try("squadAIController.informSquadMembers", () => _h.Patch(AccessTools.Method(typeof(squadAIController), nameof(squadAIController.informSquadMembers)),
            new HarmonyMethod(typeof(Patches), nameof(InformPre)), new HarmonyMethod(typeof(Patches), nameof(InformPost))));
        alarm += Try("Senses.seeTarget", () => _h.Patch(AccessTools.Method(typeof(Senses), nameof(Senses.seeTarget)),
            new HarmonyMethod(typeof(Patches), nameof(SeePre))));
        alarm += Try("informOfDamage", () => _h.Patch(AccessTools.Method(typeof(EnemyController), nameof(EnemyController.informOfDamage)),
            new HarmonyMethod(typeof(Patches), nameof(DamageCallPre)), new HarmonyMethod(typeof(Patches), nameof(DamageCallPost))));
        alarm += Try("sawBody", () => _h.Patch(AccessTools.Method(typeof(EnemyController), nameof(EnemyController.sawBody)),
            new HarmonyMethod(typeof(Patches), nameof(BodyPre)), new HarmonyMethod(typeof(Patches), nameof(BodyPost))));
        Plugin.L.LogInfo($"Squad alarm hooks: {alarm}/4");
        int sight = Try("AIController.AddNPC", () => _h.Patch(AccessTools.Method(typeof(AIController), nameof(AIController.AddNPC)),
            new HarmonyMethod(typeof(Patches), nameof(AddNpcPre))));
        Plugin.L.LogInfo($"Sight hook: {sight}/1");
        int side = Try("findBestWeapon", () => _h.Patch(AccessTools.Method(typeof(EnemyController), nameof(EnemyController.findBestWeapon)),
            new HarmonyMethod(typeof(Patches), nameof(BestWeaponPre))));
        Plugin.L.LogInfo($"Sidearm hook: {side}/1");
        int fall = Try("HealthScript.FallDown", () => _h.Patch(AccessTools.Method(typeof(HealthScript), nameof(HealthScript.FallDown)),
            null, new HarmonyMethod(typeof(Patches), nameof(FallPost))));
        Plugin.L.LogInfo($"Dead Wardens' guns hook: {fall}/1");
        // Last, so it sees what the other mods make of it (no fall damage while riding or cheating: no thud either; less of
        // both after Dodge's landing roll).
        int land = Try("CanTakeFallDamage", () => _h.Patch(AccessTools.Method(typeof(PlayerMovement), nameof(PlayerMovement.CanTakeFallDamage)),
            null, new HarmonyMethod(typeof(Patches), nameof(LandPost)) { priority = Priority.Last }));
        Plugin.L.LogInfo($"Hard landing hook: {land}/1");
    }

    /// <summary>PlayerMovement.CanTakeFallDamage postfix: does it hurt? Then enemies hear her come down ([Stealth]).</summary>
    private static void LandPost(PlayerMovement __instance, bool __result)
    {
        try { Stealth.Landed(__instance, __result); }
        catch (Exception e) { Util.Warn("landing", e); }
    }

    /// <summary>Every gun's fire call: an enemy's gun holds fire while its own side is in the line (whatever state fired it).</summary>
    private static bool FirePre(Shoot __instance, Vector3 target)
    {
        using var g = new Reentry(0, "Shoot.Fire");
        if (!g.Ok) return true;
        try
        {
            Alarm.Gun = __instance;
            return Allies.GateShot(__instance, target);
        }
        catch (Exception e)
        {
            Util.Warn("fire-gate", e);
            return true;
        }
    }

    // While a bullet or a blast deals its damage (for the friendly fire log: what hit whom).
    private static void ShotPost(Shots.Bullet __state)
    {
        Shots.Firing = false;
        Shots.End(__state);
    }

    private static void BlastPre() => Grenades.Blasting = true;
    private static void BlastPost() => Grenades.Blasting = false;

    /// <summary>
    /// After the game's IK pass for a character: a soldier peeking round a corner leans out. Living enemies have an
    /// optimized skeleton (no bone transforms to move; the game only restores them for the ragdoll), so the lean has
    /// to go into the animation itself, the same way the game bends their spines to aim.
    /// </summary>
    private static void IKPost(IKControl __instance)
    {
        using var g = new Reentry(1, "IKControl.OnAnimatorIK");
        if (!g.Ok) return;
        try
        {
            if (!Plugin.Enabled.Value || !__instance.isNPC || !__instance.hasAnimator) return;
            var s = Director.FindByIk(__instance);
            if (s != null && s.LeanAmount > 0.001f) s.LeanInIK(__instance);
        }
        catch (Exception e)
        {
            Util.Warn("lean-ik", e);
        }
    }

    private static bool BestWeaponPre(EnemyController __instance, ref Shoot __result)
    {
        try
        {
            if (!Sidearm.Choose(__instance, out var gun)) return true;
            __result = gun;
            return false;
        }
        catch (Exception e)
        {
            Util.Warn("sidearm-choose", e);
            return true;
        }
    }

    /// <summary>
    /// HealthScript.FallDown postfix: somebody died or was knocked out. The dead drop the guns on their holsters too
    /// (Loadout.DropHolstered). If it's a Warden, its script
    /// (wardencontrollerREAL) would now refill its gun, throw it about and fire it until it's empty. The script has
    /// nothing else left to do then (the game switches it off afterwards), so it's switched off before that: the gun
    /// just drops, with some rounds left like any other enemy's. The cry comes from that script too, so it's played
    /// here, but not for the bodies in a save that's being loaded.
    /// </summary>
    private static void FallPost(HealthScript __instance)
    {
        try
        {
            if (!Plugin.Enabled.Value) return;
            bool loading = SaveSystem.isLoading || SaveSystem.transitioningScenesFromLoad;
            if (!loading && __instance.dead) Loadout.DropHolstered(__instance.enemyC);
            var script = __instance.GetComponent<wardencontrollerREAL>();
            if (!Util.Alive(script) || !script.enabled) return;
            script.enabled = false;
            Util.InfoOnce("warden-gun", $"'{__instance.gameObject.name}' is down: its gun doesn't go on firing by itself (the game's Warden script is off).");
            var ec = __instance.enemyC;
            if (!Util.Alive(ec)) return;
            if (Util.Alive(ec.attachedGun)) ec.attachedGun.releaseTrigger(); // a flamethrower would go on burning
            if (loading) return;
            if (!Util.Alive(ec.sound) || !Util.Alive(ec.voice)) return;
            ec.sound.clip = ec.voice.GetVoiceClip("Pained");
            ec.sound.Play();
        }
        catch (Exception e)
        {
            Util.Warn("warden-gun", e);
        }
    }

    private static void StartedPost(EnemyController __instance)
    {
        try { Loadout.Started(__instance); }
        catch (Exception e) { Util.Warn("loadout-start", e); }
        try { SightLog.Started(__instance); }
        catch (Exception e) { Util.Warn("sight-log-start", e); }
        try { Sight.AfterStart(__instance); }
        catch (Exception e) { Util.Warn("sight-start", e); }
    }

    private static void AddNpcPre(EnemyController __0)
    {
        try { Sight.Raise(__0); }
        catch (Exception e) { Util.Warn("sight-raise", e); }
    }

    private static int Try(string what, Action a)
    {
        try
        {
            a();
            return 1;
        }
        catch (Exception e)
        {
            Plugin.L.LogWarning($"Could not hook EnemyController.{what}: {e.Message}");
            return 0;
        }
    }

    /// <summary>
    /// AIController.calculateThreat prefix: a knocked-out or dead NPC is no threat. The game's perception counted one
    /// lying on the floor like a standing enemy, so a squad that had knocked out its last opponent stayed in its attack
    /// state for good, milling round the body (the mod's moves made it worse: backing off from it, walking back to check
    /// on it, turning to it). Finding bodies (checkBodies) is a separate check and still raises the alarm.
    /// </summary>
    private static bool ThreatPre(Transform __2, bool __7, ref float __result)
    {
        if (__7 || !Plugin.Enabled.Value) return true;
        try
        {
            if (!Allies.Downed(__2)) return true;
            __result = 0f;
            return false;
        }
        catch (Exception e)
        {
            Util.Warn("threat", e);
            return true;
        }
    }

    /// <summary>
    /// AIController.calculateThreat postfix: how well this enemy sees the player ([Stealth]). With the mod off, nobody sees
    /// farther than in the game (Sight).
    /// </summary>
    private static void ThreatPost(AIController __instance, EnemyController __0, Transform __1, Transform __2, float __4, float __5,
        bool __7, ref float __result)
    {
        try
        {
            if (!Sight.On && Sight.TooFar(__0, __5)) __result = 0f;
            else if (__7) __result = Stealth.Notice(__instance, __0, __1, __2, __4, __5, __result);
        }
        catch (Exception e)
        {
            Util.Warn("stealth-sight", e);
        }
    }

    /// <summary>EnemyController.heardSound prefix: walls between the noise and the enemy ([Stealth]).</summary>
    private static bool HeardPre(EnemyController __instance, Transform __0, ref float __1, out (float before, float limit, bool shot, bool mine) __state)
    {
        __state = default;
        try
        {
            float limit = -1f, before = __instance.suspicionLevel;
            bool shot = false;
            bool heard = Stealth.Hears(__instance, __0, ref __1, ref limit, ref shot);
            if (!heard) return false;
            __state = (before, limit, shot, shot || limit >= 0f);
            Patrol.Hears(__instance);
            return true;
        }
        catch (Exception e)
        {
            Util.Warn("stealth-hearing", e);
            return true;
        }
    }

    /// <summary>EnemyController.heardSound postfix: a noise alone doesn't start a fight, unless it's a shot ([Stealth]).</summary>
    private static void HeardPost(EnemyController __instance, Transform __0, (float before, float limit, bool shot, bool mine) __state)
    {
        if (!__state.mine) return;
        try
        {
            Stealth.Heard(__instance, __0, __state.before, __state.limit, __state.shot);
        }
        catch (Exception e)
        {
            Util.Warn("stealth-hearing", e);
        }
    }

    /// <summary>AISoundSource.activateSound prefix: how far the player's steps and suppressed shots carry ([Stealth]).</summary>
    private static void SoundPre(AISoundSource __instance, int __0)
    {
        try
        {
            Stealth.Sound(__instance, __0);
        }
        catch (Exception e)
        {
            Util.Warn("stealth-sounds", e);
        }
    }

    // ------------------------------------------------------------------ the squad's alarm (Alarm.cs)

    private static void InformPre(Transform __0, float __2)
    {
        try { Alarm.Call(__0, __2); }
        catch (Exception e) { Util.Warn("alarm-call", e); }
    }

    private static void InformPost()
    {
        try { Alarm.Called(); }
        catch (Exception e) { Util.Warn("alarm-called", e); }
    }

    private static bool SeePre(Senses __instance, float __0, Transform __1)
    {
        try
        {
            if (Plugin.Enabled.Value && !Allies.MayTarget(Alarm.Owner(__instance), __1)) return false;
            return Alarm.Told(__instance, __0, __1);
        }
        catch (Exception e) { Util.Warn("alarm-told", e); }
        return true;
    }

    private static void DamageCallPre(EnemyController __instance) => Alarm.Current = __instance;
    private static void DamageCallPost() => Alarm.Current = null;

    private static bool BodyPre(EnemyController __instance, bool __1)
    {
        try { return !(__1 && Sight.BodyTooFar(__instance)) && Alarm.Body(__instance, __1); }
        catch (Exception e) { Util.Warn("alarm-body", e); }
        return true;
    }

    private static void BodyPost(bool __1)
    {
        try { Alarm.BodyDone(__1); }
        catch (Exception e) { Util.Warn("alarm-body", e); }
    }

    private static bool GunPre(EnemyController __instance)
    {
        using var g = new Reentry(2, "EnemyController.gunBehaviour");
        if (!g.Ok) return true;
        try
        {
            if (!Plugin.Enabled.Value || __instance.status != EnemyController.AIStatus.attacking) return true;
            // Its target is lying knocked out (or dead): it stands down. No shots at the body, and the mod lets go of it;
            // with the body no longer counting as a threat (ThreatPre) the game's own calm-down follows.
            var cur = __instance.currentTarget;
            bool down = Allies.Downed(cur);
            // No target of its own any more (the game dropped the body) while its squad's target is the one lying there:
            // without this the squad kept holding and sent someone to check on the body, again and again.
            if (!down && !Util.Alive(cur) && Director.Soldiers.TryGetValue(__instance.Pointer, out var mine)
                && mine.Squad?.Target is { } st && st.Player is null && !st.Alive)
                down = true;
            if (down)
            {
                var held = __instance.attachedGun;
                if (Util.Alive(held)) held.releaseTrigger();
                if (Director.Soldiers.TryGetValue(__instance.Pointer, out var was)) Director.Release(was);
                return false;
            }
            Sidearm.Tick(__instance);
            var s = Director.Take(__instance);
            if (s == null) return Allies.LetGameFire(__instance); // the game's own attack: still not through its own side
            s.FrameTick();
            return s.AllowGameFire();
        }
        catch (Exception e)
        {
            Util.Warn("gun-pre", e);
            return true;
        }
    }

    private static void GunPost(EnemyController __instance)
    {
        using var g = new Reentry(3, "EnemyController.gunBehaviour (after)");
        if (!g.Ok) return;
        try
        {
            if (!Plugin.Enabled.Value || __instance.status != EnemyController.AIStatus.attacking) return;
            Director.Find(__instance)?.Apply();
        }
        catch (Exception e)
        {
            Util.Warn("gun-post", e);
        }
    }

    private static bool StatusPre(EnemyController __instance, EnemyController.AIStatus setStatus)
    {
        using var g = new Reentry(4, "EnemyController.statusChange");
        if (!g.Ok) return true;
        try
        {
            if (!Plugin.Enabled.Value) return true;
            var was = __instance.status;
            if (was == EnemyController.AIStatus.lookingaround && setStatus == EnemyController.AIStatus.searching)
                return !Patrol.LookedRound(__instance);
            if (was != EnemyController.AIStatus.attacking) return true;
            if (setStatus != EnemyController.AIStatus.following)
            {
                // While its squad searches, only the game's real reactions take it out of its attack state: attacking 8,
                // flinching 12, shaking 13, fleeing 14, possessed 15, sniping 16, panic 17. Not the calm-down ones
                // (searching, looking around, wandering, standing...), or the search would end for it.
                int st = (int)setStatus;
                if (st is 8 or 12 or 13 or 14 or 15 or 16 or 17) return true;
                var ss = Director.Find(__instance);
                return ss?.Squad == null || !ss.Squad.Search.Active;
            }
            // "Following" runs to where the target was last seen: not while their own grenade is about to go off there.
            if (Plugin.AvoidFriendlyFire.Value && Grenades.AnyLive && Grenades.Near(Allies.Of(__instance), __instance.LKP)) return false;
            var s = Director.Find(__instance);
            return s?.Squad == null || !s.Squad.Holding;
        }
        catch (Exception e)
        {
            Util.Warn("status", e);
            return true;
        }
    }

    private static void UpdatePre(EnemyController __instance)
    {
        Alarm.Current = __instance;
        using var g = new Reentry(5, "EnemyController.Update");
        if (!g.Ok) return;
        try
        {
            if (!Plugin.Enabled.Value) return;
            Director.Find(__instance)?.BeforeGameUpdate();
            Stealth.Before(__instance);
        }
        catch (Exception e)
        {
            Util.Warn("update", e);
        }
    }

    private static void ShotPre(Shoot __instance, ref Ray direction, LayerMask layers, bool shotbyPlayer, float rangeLeft, out Shots.Bullet __state)
    {
        Shots.Firing = true;
        bool fresh = Shots.Begin(__instance, shotbyPlayer, direction.origin, out __state);
        using var g = new Reentry(6, "Shoot.shotData", 16); // a bullet through several walls calls it again for each
        if (!g.Ok) return;
        try
        {
            if (shotbyPlayer)
            {
                Stealth.PlayerFired(__instance);
                Suppression.OnPlayerShot(__instance, direction, layers.value, rangeLeft, Shots.FiredFrom);
            }
            else if (fresh) Shots.Pre(__instance, ref direction, shotbyPlayer);
        }
        catch (Exception e)
        {
            Util.Warn("shot", e);
        }
    }

    private static void UpdatePost(EnemyController __instance)
    {
        Alarm.Current = null;
        using var g = new Reentry(7, "EnemyController.Update (after)");
        if (!g.Ok) return;
        try
        {
            if (!Plugin.Enabled.Value) return;
            var n = Allies.Note(__instance);
            var s = Director.Find(__instance);
            Moves.AfterUpdate(__instance, s);
            Stealth.After(__instance);
            Patrol.After(__instance, n, s);
            s?.LeanGun();
        }
        catch (Exception e)
        {
            Util.Warn("update-post", e);
        }
    }

    private static void DamagePost(EnemyController __instance, Transform dealer, int DMGamount)
    {
        using var g = new Reentry(8, "EnemyController.tookDamage");
        if (!g.Ok) return;
        try
        {
            if (!Plugin.Enabled.Value) return;
            Director.Find(__instance)?.OnDamaged();
            Allies.OnHit(__instance, dealer, DMGamount);
            if (Allies.IsPlayer(dealer)) Stealth.Hurt(__instance);
        }
        catch (Exception e)
        {
            Util.Warn("damage", e);
        }
    }
}
