using System;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using Il2CppInterop.Runtime.Injection;
using UnityEngine;
using Object = UnityEngine.Object;

namespace EnhancedCombatAI;

/// <summary>
/// Enhanced Combat AI: armed enemies fight as squads. They shoot from cover, reload in cover while squadmates suppress,
/// flank a target that stays put, keep the distance that suits their weapon (tighter in close quarters), and aim like
/// trained shooters. Until an enemy is fighting the game's own AI runs it; [Stealth] changes what it sees and hears and who
/// an alarm reaches, [Arena] sends it on patrol there.
/// </summary>
[BepInPlugin(Guid, Name, Version)]
public class Plugin : BasePlugin
{
    public const string Guid = "community.peripeteia.enhancedcombatai";
    public const string Name = "Enhanced Combat AI";
    public const string Version = "1.35.0";

    internal static ManualLogSource L;

    internal static ConfigEntry<bool> Enabled, ShowOverlay, LogDecisions, Profile, LogSightRange, ShowRangeRings;
    internal static ConfigEntry<KeyCode> OverlayKey;

    internal static ConfigEntry<bool> UseCover, CoverOnlyFire, CrouchInCover;
    internal static ConfigEntry<float> SelfDefense, CoverRadius, PeekTime, HideTime, StandUpWithin, LeanAngle, LeanAngleCrouched;
    internal static ConfigEntry<bool> Lean;

    /// <summary>Squad behaviours that are always on (no setting since 1.17.6).</summary>
    internal static readonly Always Suppression = new(), ReloadInCover = new(), Flanking = new(), Bounding = new(), Callouts = new(),
        AvoidFriendlyFire = new(), PushUnderGunner = new();
    internal static ConfigEntry<float> TacticalReload, FlankAfter, MovingShare, HoldTime, ShieldTime, AggressiveShare;

    internal static ConfigEntry<float> SightRange;
    internal static ConfigEntry<float> MinShotgun, MaxShotgun, MinSmg, MaxSmg, MinPistol, MaxPistol, MinRifle, MaxRifle,
        MinMg, MaxMg, MinSniper, MaxSniper, MinLauncher, MaxLauncher, CqbSpace;
    internal static ConfigEntry<string> WeaponClasses, SecondaryPistol, PrimaryWeapons, LoadoutExclude, ExcludeReplacements;
    internal static ConfigEntry<bool> LoadoutOn, SidearmWhenPushed;
    /// <summary>The farthest a shotgunner fires its shotgun: its max range ([Ranges] ShotgunMax).</summary>
    internal static float ShotgunFireRange => Math.Max(MaxShotgun.Value, MinShotgun.Value + 2f);
    internal static ConfigEntry<float> PushedDistance;

    internal static ConfigEntry<float> AimSkill, SettleTime, MovingTarget, GunSpread, TrackingDelay, SpreadLimit;
    internal static ConfigEntry<bool> LeadTargets, GameSnipers, CornerAim;

    internal static ConfigEntry<bool> SuppressionOn;
    internal static ConfigEntry<float> SuppressionStrength, SuppressionRecovery;

    internal static ConfigEntry<bool> CloseQuarters, TurnToFire, LookAway, SearchOn;
    internal static ConfigEntry<float> SearchTime;
    internal static ConfigEntry<int> SearchSpots;
    internal static ConfigEntry<float> CloseRange;
    internal static ConfigEntry<float> ShotgunPattern;

    internal static ConfigEntry<bool> StealthOn, StealthBacklight, StealthWalls, StealthSuppressors, ShowStealth;
    internal static ConfigEntry<float> StealthDifficulty, StealthSteps, StealthFalls, AlarmRange;
    internal static ConfigEntry<bool> ArenaPatrol;

    internal static ConfigEntry<int> RaysPerFrame;

    internal static ConfigEntry<float> SprintSpeed, CombatMoveSpeed, Acceleration;
    internal static ConfigEntry<bool> AllEnemiesRun;

    internal static ConfigEntry<bool> UseGrenades;
    internal static ConfigEntry<float> FlushAfter, GrenadeCooldown, FuseAfterLanding;
    internal static ConfigEntry<int> GrenadesPerEnemy;

    internal static GameObject Root;
    internal static OverlayView Overlay;

    public override void Load()
    {
        L = Log;

        Enabled = Config.Bind("General", "Enabled", true,
            "Armed enemies fight with squad tactics. Off = the game's own combat (they walk at you and shoot).");
        ShowOverlay = Config.Bind("General", "DebugOverlay", false,
            "Show each fighting enemy's weapon class, role, current tactic and distance above its head.");
        OverlayKey = Config.Bind("General", "DebugOverlayKey", KeyCode.Home, "Key that shows and hides the debug overlay. None = no key.");
        Profile = Config.Bind("Debug", "Profile", false,
            "Write to the log every 5 seconds how much frame time each part of the mod takes (for tracking down frame drops).");
        ShowRangeRings = Config.Bind("Debug", "ShowRangeRings", false,
            "Rings on the ground around you every 10 m out to 100 m, with their distance, for working out the [Ranges] that suit each gun.");
        LogSightRange = Config.Bind("Debug", "LogSightRange", false,
            "Write each enemy's sight range and view cone to the log once, a few seconds after it spawns, and how far away it can spot you at most.");
        LogDecisions = Config.Bind("General", "LogDecisions", false,
            "Write every tactical decision (cover found, flank ordered, reload, suppression...) to BepInEx\\LogOutput.log.");

        UseCover = Config.Bind("Cover", "UseCover", true, "Enemies look for cover (walls, crates, corners) and fight from it.");
        CoverOnlyFire = Config.Bind("Cover", "ShootOnlyFromCover", true,
            "Enemies only open fire from cover. They still shoot back when you're closer than SelfDefenseDistance, " +
            "and when there's no cover anywhere near them.");
        SelfDefense = Config.Bind("Cover", "SelfDefenseDistance", 10f, new ConfigDescription(
            "Closer than this (metres), an enemy shoots at you even while it's moving to cover.", new AcceptableValueRange<float>(0f, 15f)));
        CoverRadius = Config.Bind("Cover", "CoverSearchRadius", 20f, new ConfigDescription(
            "How far (metres) an enemy looks for cover.", new AcceptableValueRange<float>(8f, 40f)));
        CrouchInCover = Config.Bind("Cover", "CrouchInCover", true,
            "Enemies crouch behind low cover and stand up to shoot over it. Behind full cover (walls, corners) they stay on " +
            "their feet and step out to shoot, and only crouch where standing would show their head, or to lean out to their " +
            "left round a corner. Off = never crouch (they lean left standing).");
        StandUpWithin = Config.Bind("Cover", "StandUpWithin", 10f, new ConfigDescription(
            "When you're closer than this (metres), enemies stop crouching and stand to fight or move, except to lean out to " +
            "their left round a corner. " +
            "0 = they crouch behind cover at any distance.", new AcceptableValueRange<float>(0f, 20f)));
        Lean = Config.Bind("Cover", "LeanAroundCorners", true,
            "At the corner of a wall, enemies lean out to shoot (head, shoulders and gun round the corner, the rest behind " +
            "it) instead of stepping all the way out. To their right they lean standing, to their left crouched.");
        LeanAngle = Config.Bind("Cover", "LeanAngle", 30f, new ConfigDescription(
            "How far they lean standing (degrees), to their right: they hold the gun on the right, so it comes round the corner " +
            "with them. More = they reach further round a corner and step out less.",
            new AcceptableValueRange<float>(10f, 30f)));
        LeanAngleCrouched = Config.Bind("Cover", "LeanAngleCrouched", 40f, new ConfigDescription(
            "How far they lean crouched (degrees), to their left: they hold the gun on the right, so they lean further to get it " +
            "round the corner, and their feet stay behind it. With CrouchInCover off they lean left standing, as far as LeanAngle.",
            new AcceptableValueRange<float>(10f, 40f)));
        PeekTime = Config.Bind("Cover", "PeekTime", 1.8f, new ConfigDescription(
            "How long (seconds) an enemy stays out of cover when it peeks to shoot.", new AcceptableValueRange<float>(0.6f, 5f)));
        HideTime = Config.Bind("Cover", "HideTime", 0.9f, new ConfigDescription(
            "How long (seconds) an enemy stays down between peeks (longer while you're shooting at it).", new AcceptableValueRange<float>(0.2f, 4f)));

        TacticalReload = Config.Bind("Squad", "TacticalReloadBelow", 0.3f, new ConfigDescription(
            "In cover, enemies reload early when their magazine is below this share (0.3 = 30%). 0 = only when empty.",
            new AcceptableValueRange<float>(0f, 0.9f)));
        FlankAfter = Config.Bind("Squad", "FlankAfter", 8f, new ConfigDescription(
            "How long (seconds) you have to stay in one place before a squad sends someone round your flank.", new AcceptableValueRange<float>(3f, 40f)));
        MovingShare = Config.Bind("Squad", "MaxMovingShare", 0.34f, new ConfigDescription(
            "Bounding: the share of a squad that may move at once while the rest cover it (0.34 = a third).", new AcceptableValueRange<float>(0.2f, 1f)));
        HoldTime = Config.Bind("Squad", "HoldAfterLosingTarget", 14f, new ConfigDescription(
            "When a squad loses sight of you, it holds its positions and closes in carefully for this long (seconds) before " +
            "it starts searching for you (see [Search]; with the search off, the game's own search takes over).",
            new AcceptableValueRange<float>(3f, 60f)));
        AggressiveShare = Config.Bind("Squad", "AggressiveShare", 0.2f, new ConfigDescription(
            "Shotgun and SMG users always push in (close in, cross open ground at you, go round your flank first). " +
            "Riflemen and pistol users keep their distance and only go round your flank now and then, but this share of " +
            "them are aggressive and push like shotgunners. Snipers never push, and neither do machine gunners: they keep " +
            "your head down so the others can. 0 = no aggressive riflemen or pistol users, 1 = all of them.",
            new AcceptableValueRange<float>(0f, 1f)));
        ShieldTime = Config.Bind("Squad", "HumanShieldTime", 1.5f, new ConfigDescription(
            "When you hide right behind one of them (within 4 m), how long (seconds) the others keep shooting at you " +
            "anyway, through it. Their bullets hurt and can kill it. 0 = they stop at once, so it shields you.",
            new AcceptableValueRange<float>(0f, 10f)));

        (MinShotgun, MaxShotgun) = Ranges("Shotgun", "shotgun", 2f, 15f, 2f, 30f,
            " Shotgunners also never fire the shotgun beyond it: they move up from cover to cover, or use their pistol from cover.");
        (MinSmg, MaxSmg) = Ranges("SMG", "SMG", 3f, 25f, 3f, 40f);
        (MinPistol, MaxPistol) = Ranges("Pistol", "pistol", 10f, 30f, 3f, 40f);
        (MinRifle, MaxRifle) = Ranges("Rifle", "rifle", 10f, 60f, 5f, 80f);
        (MinMg, MaxMg) = Ranges("MachineGun", "machine gun", 20f, 70f, 5f, 90f);
        (MinSniper, MaxSniper) = Ranges("Sniper", "sniper rifle", 30f, 100f, 10f, 100f); // no farther than they can spot you (SightRange max)
        (MinLauncher, MaxLauncher) = Ranges("Launcher", "launcher", 20f, 50f, 8f, 90f);
        CqbSpace = Config.Bind("Ranges", "CQBSpace", 15f, new ConfigDescription(
            "Close quarters: when the open space around a fight is narrower than this (metres; measured with rays around the squad " +
            "and around you; under a roof it counts as 1.4 times this), enemies stop keeping their Min distance: careful ones fight " +
            "from where they are, pushers still close in.",
            new AcceptableValueRange<float>(5f, 20f)));
        SightRange = Config.Bind("Perception", "SightRange", 100f, new ConfigDescription(
            "Metres: how far enemies can spot you at most (most have 30 m in the game). Within 12 m they notice you at full speed, " +
            "at this distance at half speed; light, view cone and walls count as before. Enemies with a longer range keep theirs. " +
            "30 = the game's own. With [Stealth] on this is for enemies in a fight; calm ones don't spot you from that far. " +
            "Applies to enemies that spawn after a change.", new AcceptableValueRange<float>(30f, 100f)));
        StealthOn = Config.Bind("Stealth", "Enabled", true,
            "Realistic stealth. In the base game you're invisible in shadow, whatever you do. With this, darkness only shortens the " +
            "distance enemies notice you from and slows them down: in complete darkness about 4 m standing still, 15 m walking, " +
            "30 m running; in good light about 30 m, 35 m and 45 m. Crouching makes it a third shorter, showing only a part of you as well. " +
            "Enemies looking for you see half as far again in the dark, fighting ones see further everywhere. They never see less than in " +
            "the base game. Off = the game's own stealth.");
        StealthDifficulty = Config.Bind("Stealth", "Difficulty", 1f, new ConfigDescription(
            "How sharp enemies' eyes are: scales the distances above and how fast they're sure of you. Lower = easier.",
            new AcceptableValueRange<float>(0.5f, 2f)));
        StealthBacklight = Config.Bind("Stealth", "StandOutAgainstLight", true,
            "In the dark in front of something bright, or in a dark strip between lit ones, enemies see your outline.");
        StealthSteps = Config.Bind("Stealth", "StepNoise", 1f, new ConfigDescription(
            "How far enemies hear your steps when you're not crouched: at 1 about 8 m moving normally and 20 m sprinting on concrete, " +
            "further on metal and wood, less far on grass and carpet. A roll on the ground (Dodge mod) is as loud as sprinting. " +
            "2 = twice as far, 0 = not at all.",
            new AcceptableValueRange<float>(0f, 2f)));
        StealthFalls = Config.Bind("Stealth", "FallNoise", 1f, new ConfigDescription(
            "How far enemies hear you come down hard enough to get hurt (the thud and Marie's cry): at 1 about 20 m for a light fall " +
            "and 40 m for a bad one. They come and look. Rolling out of it in time (Dodge mod) makes it quieter, 10 m if you aren't hurt, " +
            "and the roll after any other dolphin dive is heard from 10 m too. " +
            "2 = twice as far, 0 = not at all, as in the base game. They never hear you jump.",
            new AcceptableValueRange<float>(0f, 2f)));
        StealthWalls = Config.Bind("Stealth", "WallsMuffleNoise", true,
            "Enemies hear nothing of yours through a wall, a closed door or a floor: no steps, no landing, nothing you drop or break. " +
            "Only gunshots and explosions get through. Low cover and fences don't stop noise. Off = as in the base game, where anything " +
            "in the way makes a noise a fifth as loud.");
        StealthSuppressors = Config.Bind("Stealth", "Suppressors", true,
            "Suppressors work on enemies: a gun with a built-in one (Stetchkin, Welrod, silenced revolver rifle) can't be heard, one " +
            "you put on is silent while it's cool and lets more noise out as quick shots heat it up (about 25 m after 6, 60 m after 15). " +
            "Suppressed shots aren't heard through walls and show no muzzle flash. Off = as in the base game, where enemies hear a " +
            "built-in one like any other gun and one you put on at full volume after about 4 quick shots.");
        AlarmRange = Config.Bind("Stealth", "AlarmRange", 30f, new ConfigDescription(
            "How far (metres) the shout of a guard who spots you, gets hit or finds a body reaches its squad; through walls and floors a " +
            "third of that. Squadmates up to twice as far away hear it shoot at you and come to look. In the base game the whole squad " +
            "knows at once where you are, however far away.", new AcceptableValueRange<float>(5f, 200f)));
        ArenaPatrol = Config.Bind("Arena", "Patrol", true,
            "Enemies in the arena patrol: they walk from place to place all over it and stop now and then to look round, so sooner or " +
            "later some come your way. They don't know where you are. Off = they stay where they come in until they notice you.");

        ShowStealth = Config.Bind("Debug", "ShowStealth", false,
            "A line at the top of the screen with the light on you, the light around you, your speed and how far away the nearest enemy " +
            "notices you from. Who notices you and why goes to the log.");

        LoadoutOn = Config.Bind("Loadout", "Enabled", true,
            "Every armed NPC carries a primary and a secondary pistol: one missing is added when it spawns (unarmed NPCs stay unarmed). " +
            "The extra gun hangs on the NPC's holster point and can be stolen or looted.");
        SidearmWhenPushed = Config.Bind("Loadout", "SidearmWhenPushed", true,
            "NPCs reload their primary when it runs dry, and draw their pistol only when their target comes close while they reload; " +
            "once it backs off again (or the pistol is empty) they go back to the primary. Off: the game's own rule (any loaded gun is drawn when one runs dry).");
        PushedDistance = Config.Bind("Loadout", "PushedDistance", 7f, new ConfigDescription(
            "Metres: a target this close to a reloading NPC makes it draw its pistol.", new AcceptableValueRange<float>(2f, 20f)));
        SecondaryPistol = Config.Bind("Loadout", "SecondaryPistol", "[Makarov]",
            "The pistol every NPC without one gets as its secondary: a prefab name in brackets ([Makarov]) for exactly that one, " +
            "or part of the item name (a prefab named exactly that wins, then the shortest name).");
        PrimaryWeapons = Config.Bind("Loadout", "PrimaryWeapons", "Fal... SKS?; TOZ-34; [Mosin Nagant]; PP2000",
            "The primaries an NPC that spawns with only a pistol can get, one picked at random, separated by ';'. " +
            "A name in [brackets] is exactly that prefab (the name in [brackets] in the cheat menu: several items share a name, e.g. " +
            "\"AK clone\" is the AK74, AK, cutscene AK, OKO cannon and stoner, and \"Mosin Nagant m91/30\" is also the Type 38). " +
            "A plain name takes the item or prefab name and its variants (TOZ-34 takes TOZ-34 Obrez). \"9x18 SMG\" stands for every " +
            "automatic gun firing the same 9x18 rounds as the Makarov. The guns found are listed in the log.");
        LoadoutExclude = Config.Bind("Loadout", "Exclude", "[APS], [ASM], Impaler Topielec=[Mosin Nagant]",
            "Guns enemies never use, comma separated: part of the item name, or a prefab name in [brackets] for exactly that gun. " +
            "Enemy=gun excludes it only for enemies with that in their name (Impaler Topielec=[Mosin Nagant]). " +
            "They're never handed out, and an enemy that spawns with one gets a random gun from ExcludeReplacements instead " +
            "(a pistol is swapped for the SecondaryPistol). The guns in use are listed in the log.");
        ExcludeReplacements = Config.Bind("Loadout", "ExcludeReplacements",
            "[AK]; [AK74]; [Type81]; [Tantal]; [Galil]; [M16A2]; [AUG]; [Polon Karibinek]; [Lantan]; [Groza]; [AAI ACR]",
            "The guns, one picked at random, an enemy gets in place of an excluded gun it spawned with (the game's assault rifles), " +
            "separated by ';', written like PrimaryWeapons. Empty = PrimaryWeapons.");
        WeaponClasses = Config.Bind("Ranges", "WeaponClasses", "",
            "Corrections to how weapons are sorted, as Name=Class pairs separated by ';' (part of the item name is enough), " +
            "e.g. \"Saiga=Shotgun; SVD=Sniper\". Classes: Pistol, SMG, Shotgun, Rifle, MachineGun, Sniper, Launcher. " +
            "Every weapon's class is written to the log the first time an enemy fights with it.");

        AimSkill = Config.Bind("Aim", "Skill", 1f, new ConfigDescription(
            "How well enemies aim. 1 = trained soldiers, 2 = experts, 0.5 = conscripts.", new AcceptableValueRange<float>(0.2f, 3f)));
        SettleTime = Config.Bind("Aim", "SettleTime", 0.7f, new ConfigDescription(
            "How long (seconds) an enemy needs to settle its aim after peeking out or finding you (first shots are the worst).",
            new AcceptableValueRange<float>(0.1f, 3f)));
        MovingTarget = Config.Bind("Aim", "MovingTargetPenalty", 1f, new ConfigDescription(
            "How much harder you are to hit while running, sliding or rolling. 0 = no difference.", new AcceptableValueRange<float>(0f, 3f)));
        GunSpread = Config.Bind("Aim", "GunSpread", 0.3f, new ConfigDescription(
            "How much of the game's own random spread fighting enemies' bullets get (on top of their aim). 1 = the game's, " +
            "0.5 = half, 0 = every bullet goes exactly where the gun points. (A shotgun's pellet pattern is set by ShotgunPattern.)",
            new AcceptableValueRange<float>(0f, 1.5f)));
        SpreadLimit = Config.Bind("Aim", "SpreadLimit", 1f, new ConfigDescription(
            "The game's spread grows with every shot of a burst; this caps how wide it may get for each weapon class " +
            "(1 = rifle 1.4 degrees, SMG and machine gun 2.2, pistol 1.6, sniper 0.12, shotgun 0.8 for the pattern's centre). " +
            "2 = twice as wide, 0.5 = half.", new AcceptableValueRange<float>(0.25f, 4f)));
        ShotgunPattern = Config.Bind("Aim", "ShotgunPattern", 2.5f, new ConfigDescription(
            "How wide an enemy shotgun's pellets spread around where it aims (degrees to the edge of the pattern). " +
            "2.5 = about 0.45 m at 10 m, so most pellets hit up close and some still hit at 20 m. The game's own patterns " +
            "are much wider (their width is written to the log).", new AcceptableValueRange<float>(0.5f, 15f)));
        GameSnipers = Config.Bind("Aim", "AccurateGameSnipers", true,
            "The game's own snipers (the ones that watch an area and put a laser on you before they fire) shoot exactly " +
            "where their laser is, with a scoped rifle's tiny spread instead of the game's. Moving still beats the laser.");
        LeadTargets =Config.Bind("Aim", "LeadMovingTargets", true,
            "Enemies predict where you'll be from your speed and direction (and your fall, in a jump) and shoot there, so " +
            "running in a straight line doesn't save you, changing direction does. Off = they shoot where they last saw you " +
            "and trail behind you when you run.");
        TrackingDelay = Config.Bind("Aim", "TrackingDelay", 0.15f, new ConfigDescription(
            "How far behind events an enemy's eyes and hands are (seconds). It aims from where it saw you this long ago and " +
            "predicts forward from there, so a sudden change of direction beats its prediction for about this long. " +
            "0 = they follow you perfectly.", new AcceptableValueRange<float>(0f, 0.4f)));
        CornerAim = Config.Bind("Aim", "AimAtCorners", true,
            "When you're out of sight, each enemy aims at the corner you'd come round: the furthest point it can still see " +
            "on the way to where you were last seen. Its covering fire goes there too (when that's near where you were), and " +
            "when you show up right there it's already on target. Off = they aim at where you were last seen, often a wall.");
        TurnToFire = Config.Bind("Aim", "TurnTowardFire", true,
            "A bullet of yours passing close to an enemy that can't see you makes it look where the shot came from (and " +
            "notice you there); a squad that had lost you then knows roughly where you are. From a suppressed gun they only get the " +
            "rough direction.");

        LookAway = Config.Bind("Cover", "ShootWhileYouLookAway", true,
            "An enemy peeking out keeps shooting while you look elsewhere (up to 4 s longer) and ducks sooner when you look " +
            "at it. Caught in the open, it stops to shoot for a few seconds while you look away. Watch your flanks.");

        CloseQuarters = Config.Bind("CloseRange", "Enabled", true,
            "Up close (within Distance) enemies stop peeking from cover and fight by their style: shotgun and SMG users " +
            "(and the aggressive few) push in, closing fast while you reload or are out of sight; riflemen and pistol " +
            "users back off a few steps after spotting you or when you're too close, then stand and shoot; machine gunners " +
            "and snipers hold and shoot. Their aim settles faster up close.");
        CloseRange = Config.Bind("CloseRange", "Distance", 10f, new ConfigDescription(
            "How close (metres) counts as close quarters. They leave close quarters 5 m further out, or 4 s after losing " +
            "sight of you.", new AcceptableValueRange<float>(4f, 20f)));

        SuppressionOn = Config.Bind("Suppression", "Enabled", true,
            "Your bullets pin enemies down. Every shot that passes close to an enemy's head (or hits the cover right in front " +
            "of it) adds to how suppressed it is: a little = worse aim; medium = shorter peeks, longer in cover, no moving up " +
            "or flanking; heavy = it stays down behind cover, gives no covering fire and throws no grenade (but still shoots " +
            "back up close). It wears off when you stop. Off = your near misses do nothing.");
        SuppressionStrength = Config.Bind("Suppression", "Strength", 1f, new ConfigDescription(
            "How much each near miss counts. 2 = they're pinned down twice as fast, 0.5 = half.",
            new AcceptableValueRange<float>(0.25f, 3f)));
        SuppressionRecovery = Config.Bind("Suppression", "Recovery", 1.5f, new ConfigDescription(
            "How fast it wears off (points per second; medium is 6, heavy 15, extreme 25, a rifle's near miss about 2).",
            new AcceptableValueRange<float>(0.5f, 6f)));

        SprintSpeed = Config.Bind("Movement", "SprintSpeed", 9f, new ConfigDescription(
            "How fast (metres per second) enemies run when they run: to cover, across open ground, after you, away from you. " +
            "Above about 3 m/s the game switches them from their walk to their run animation, which plays faster up to " +
            "about 10 m/s (beyond that their feet slide). You run at about 10.5. 0 = the game's own speed.",
            new AcceptableValueRange<float>(0f, 12f)));
        CombatMoveSpeed = Config.Bind("Movement", "CombatMoveSpeed", 6f, new ConfigDescription(
            "How fast (metres per second) fighting enemies move for short repositioning and stepping out to peek. " +
            "The game's own is up to 3. 0 = the game's own.", new AcceptableValueRange<float>(0f, 9f)));
        Acceleration = Config.Bind("Movement", "Acceleration", 30f, new ConfigDescription(
            "How quickly fighting enemies get up to speed and stop (metres per second per second; the game's is usually 8). " +
            "Most of their moves are short (a step out to peek, a few metres to the next cover), so this decides how fast " +
            "they look more than the top speeds do. 0 = the game's own.", new AcceptableValueRange<float>(0f, 60f)));
        AllEnemiesRun = Config.Bind("Movement", "AllEnemiesUseSprintSpeed", true,
            "SprintSpeed also applies to enemies the game itself makes run (chasing, fleeing, panicking), not only to fighting " +
            "ones under this mod.");

        SearchOn = Config.Bind("Search", "Enabled", true,
            "When a squad has lost you for HoldAfterLosingTarget, it searches for you itself before the game's own search " +
            "takes over: one leads to where you were last seen (looking round corners before going round them), the others " +
            "follow a few metres behind watching the sides, machine gunners and snipers keep watch from cover. Then they " +
            "check a few hiding places near there, the way you were heading first. Seeing you ends it.");
        SearchTime = Config.Bind("Search", "Duration", 45f, new ConfigDescription(
            "How long (seconds) a squad searches before giving up and leaving it to the game's own search.",
            new AcceptableValueRange<float>(10f, 180f)));
        SearchSpots = Config.Bind("Search", "HidingSpots", 3, new ConfigDescription(
            "How many hiding places near where you were last seen they check after that spot itself.",
            new AcceptableValueRange<int>(0, 6)));

        UseGrenades = Config.Bind("Grenades", "Enabled", true,
            "Enemies throw grenades to flush you out when you stay out of sight in one place (behind cover) for a while. " +
            "Needs a frag grenade to be loaded in the level; which ones are is written to the log.");
        FlushAfter = Config.Bind("Grenades", "FlushAfter", 4f, new ConfigDescription(
            "How long (seconds) you have to stay around one spot (within about 5 m) out of their sight before a squad throws " +
            "a grenade at it; fighting from one spot, half again as long. In close quarters they also throw one round the " +
            "corner 2 s after you disappear behind it.", new AcceptableValueRange<float>(2f, 30f)));
        GrenadesPerEnemy = Config.Bind("Grenades", "GrenadesPerEnemy", 1, new ConfigDescription(
            "How many grenades each enemy carries.", new AcceptableValueRange<int>(0, 3)));
        GrenadeCooldown = Config.Bind("Grenades", "SquadCooldown", 15f, new ConfigDescription(
            "Shortest time (seconds) between two grenades from the same squad.", new AcceptableValueRange<float>(5f, 60f)));
        FuseAfterLanding = Config.Bind("Grenades", "FuseAfterLanding", 1.1f, new ConfigDescription(
            "How long (seconds) a grenade lies before it goes off, after it lands: your time to get away.",
            new AcceptableValueRange<float>(0.3f, 3f)));

        RaysPerFrame = Config.Bind("Performance", "RaysPerFrame", 120, new ConfigDescription(
            "How many line-of-sight checks the mod may make per frame (cover searches spread over more frames when this is low).",
            new AcceptableValueRange<int>(30, 400)));

        Patches.Apply();

        ClassInjector.RegisterTypeInIl2Cpp<Director>();
        ClassInjector.RegisterTypeInIl2Cpp<OverlayView>();
        Root = new GameObject("EnhancedCombatAI");
        Object.DontDestroyOnLoad(Root);
        Root.hideFlags = HideFlags.HideAndDontSave;
        Root.AddComponent<Director>();
        Overlay = Root.AddComponent<OverlayView>();
        Overlay.enabled = OverlayWanted;
        ShowOverlay.SettingChanged += (_, _) => { if (Util.Alive(Overlay)) Overlay.enabled = OverlayWanted; };
        ShowRangeRings.SettingChanged += (_, _) => { if (Util.Alive(Overlay)) Overlay.enabled = OverlayWanted; };
        ShowStealth.SettingChanged += (_, _) => { if (Util.Alive(Overlay)) Overlay.enabled = OverlayWanted; };
        WeaponClasses.SettingChanged += (_, _) => Weapons.ClearCache();

        Log.LogInfo($"{Name} {Version} loaded.");
    }

    /// <summary>A weapon class's min and max range sliders ([Ranges] ShotgunMin, ShotgunMax...).</summary>
    private (ConfigEntry<float>, ConfigEntry<float>) Ranges(string key, string gun, float defMin, float defMax, float lo, float hi,
        string maxExtra = "")
    {
        var min = Config.Bind("Ranges", key + "Min", defMin, new ConfigDescription(
            $"Metres: when you come closer than this to an enemy with a {gun}, it backs off to keep its distance.",
            new AcceptableValueRange<float>(lo, hi)));
        var max = Config.Bind("Ranges", key + "Max", defMax, new ConfigDescription(
            $"Metres: when you're farther than this from an enemy with a {gun}, it moves up closer. It fights from between Min and " +
            "Max, preferably halfway." + maxExtra, new AcceptableValueRange<float>(lo, hi)));
        return (min, max);
    }

    private static bool OverlayWanted => ShowOverlay.Value || ShowRangeRings.Value || ShowStealth.Value;

    internal static void Decision(string msg)
    {
        if (LogDecisions.Value) L.LogInfo(msg);
    }
}

/// <summary>A former on/off setting that is now always on: reads like a ConfigEntry&lt;bool&gt; (.Value).</summary>
internal sealed class Always
{
    public bool Value => true;
}
