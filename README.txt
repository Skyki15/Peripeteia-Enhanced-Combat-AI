Enhanced Combat AI 1.35.0 (Peripeteia)
======================================

In the base game, armed enemies mostly walk at you and shoot. With this mod
they fight like a trained squad: they take cover, cover each other, keep the
distance their weapon suits, flank you, flush you out with grenades and aim
like soldiers. It also makes stealth harder and more realistic: shadows
help you, but they don't make you invisible (this part can be switched
off).


FEATURES
--------
Cover
- Enemies look for cover (walls, crates, corners; not thin posts or pipes)
  and fight from it.
  Behind low cover (up to about 1.5 m) they crouch and rise to shoot over
  it; behind full cover they stay on their feet and step out to shoot,
  then back. They only crouch there if their head would show. In the open
  they don't crouch at all.
- At the corner of a wall they lean out to shoot: head, shoulders and the
  (canted) gun round the corner, the rest of them behind it. They hold the
  gun on the right, so they prefer corners they can lean right round.
  To their right they lean standing, 30 degrees. To their left they crouch
  and lean 40 degrees, and their feet stay behind the corner. They come out
  no further than they need to see and shoot.
- When you get too close or can see them where they are, they move to
  better cover. Within 10 m of you they stop crouching and stand to fight,
  except to lean left round a corner.
- They always get up before they run, and they sprint between positions
  with their real run and sprint animations.

Squad tactics
- Covering fire: while one of them reloads, moves or flanks, squadmates
  lay down suppressive fire on you.
- Reloading in cover: an enemy that runs low gets behind cover first.
- Bounding: only part of a squad moves at a time, the rest keep you covered.
- Flanking: stay in one place behind cover and one of them works its way
  round to your side while the others pin you down. Shotgun and SMG users
  go first; riflemen and pistol users only now and then; snipers and
  machine gunners never.
- Grenades: hide around one spot for a few seconds, or fight from the same
  spot for a while, and one of them lobs a grenade over your cover (it goes
  off about a second after landing) while the rest wait for you to break
  cover. In close quarters they also throw one round the corner you just
  disappeared behind. (Normal enemies in the base game have no grenades.)
- After losing you they hold their positions and one moves up to check
  where you were last seen. Then the squad searches: one leads the way
  there, stopping short of each corner to look round it first, the others
  follow a few metres behind watching the sides, and machine gunners and
  snipers keep watch from cover. After that spot they check a few hiding
  places nearby, the way you were running first. Seeing you ends the
  search; if they find nothing, the game's own search takes over.
- Fire discipline: when they fight another faction they never shoot
  through their own side. Against you they won't fire through a squadmate
  standing in front of the gun (they step aside or find another spot), but
  hide right behind one of them and the others shoot at you anyway, through
  it: use them as a human shield. Misses that fly past you can hit their
  own people behind you. They don't throw a grenade where it would catch
  one of their own, and run clear of their own side's grenades.

Loadout
- Every armed enemy carries a primary and a pistol (a Makarov). Enemies
  that spawn with one gun get the other when they spawn; it hangs on their
  holster and can be stolen or looted. Enemies that spawn with only a
  pistol get a low-tier primary: by default the Fal... SKS?, TOZ-34,
  Mosin Nagant or PP2000.
- Only enemies with a gun in their hands get the extra gun. Anyone with
  nothing or something else in their hands (a cigarette...) is left as the
  game made them, even with guns in their pockets. So are scripted
  characters whose gun the game keeps out of sight until a scene calls for
  it (like Jakub in the memorial tower, who only smokes until a talk goes
  wrong), and traders and barmen: the guns they have are for sale.
- Holstered guns show on the body: the pistol on the left thigh, a long
  gun on the back when they switch to the pistol. The dead drop them.
- Their holstered guns can be stolen the game's way: in shadow or with
  thermoptic camo you take it unseen; caught in plain sight, the enemy
  turns hostile and attacks. Guns on a dead or knocked-out enemy are a
  plain pick-up.
- In the base game a dead or knocked-out Warden's gun goes on firing by
  itself until it's empty. Now it just drops, with some rounds left in it
  like any other enemy's.
- They reload the primary when it runs dry, and draw the pistol only if
  you push them (come within 7 m) while they reload. Once you back off
  they go back to the primary.
- Shotgunners never fire the shotgun beyond its range (15 m by default).
  Farther out they move up from cover to cover; with no cover closer in
  they stay in their cover and use the pistol, and the shotgun comes out
  at once when you come within range.

Distances
- Each enemy keeps the distance its weapon suits: shotguns and SMGs close
  in, pistols keep a short but safe distance, rifles medium, machine guns
  medium to long, snipers far. Every weapon class has a min and a max
  range: closer than min they back off, farther than max they move up.
- How they fight: shotgun and SMG users are aggressive (they push in and
  cross open ground at you). Riflemen and pistol users are careful and
  keep their distance, but about one in five of them is aggressive too.
  Snipers never push, and neither do machine gunners: they keep your head
  down so the others can. While a squad's machine gunner is firing at you,
  its riflemen and pistol users push in too (fire and move up), closing to
  about half their usual distance.
- Close quarters: the mod measures the room around the fight (and whether
  there's a roof). In rooms and corridors careful enemies fight from where
  they are instead of backing off out of the room; pushers still close in.
- With no cover near, they keep moving sideways while they shoot.
- Too close for comfort: an enemy shoots back at short range whatever it's
  doing.
- Up close (within 10 m, having just seen you) they stop peeking from cover
  and fight by their style: shotgun and SMG users (and the aggressive few)
  walk in shooting and close fast while you reload or are out of sight;
  riflemen and pistol users take a few steps back after spotting you or
  when you're too close, then stand and shoot; machine gunners and snipers
  hold and shoot. Their aim settles faster up close.
- They watch you back: one peeking out keeps shooting while you look
  elsewhere and ducks sooner when you look at it; one caught in the open
  stops to shoot for a few seconds while you look away. Watch your flanks.

Aim
- First shots after peeking out are off, then the aim settles. Moving,
  being shot at or shooting at a fast target makes it worse.
- They lead moving targets: from your speed and direction (and your fall,
  in a jump) they predict where you'll be and shoot there. Running in a
  straight line won't save you; a sudden change of direction does, for as
  long as their eyes lag behind (0.15 s).
- The game gives enemy guns a huge built-in spread (5 to 23 degrees). The
  mod reins it in per weapon class, so bursts no longer spray metres wide.
- Shotgunners fire a tight pattern: deadly up close.
- Snipers, including the game's own snipers with the laser, put the shot
  where they aim.
- When you're out of sight they aim at the corner you'd come round (the
  furthest point they can see on the way to where you were last seen),
  not at the wall in front of you. Their covering fire goes there too.
  Come round the very corner one of them is holding and it's already on
  target.
- Shoot at one that can't see you and it turns toward where the shots came
  from; its squad then knows roughly where you are. With a suppressed gun
  it only gets the rough direction and its squad learns nothing.

Suppression
- Your bullets pin them down. Every shot that passes close to an enemy's
  head, or smacks into the cover right in front of it, counts; bigger
  guns count more. A little: their aim gets worse. Medium: shorter peeks,
  longer in cover, nobody moves up or flanks. Heavy: they stay down behind
  their cover, give no covering fire and throw no grenades, and one caught
  in the open runs for cover; they still shoot back if you come close. It
  wears off a few seconds after you stop, so keep them pinned while you
  move.

Stealth
- Darkness hides you from a distance, not from someone in front of you. In
  complete darkness a calm enemy looking your way notices you from about
  4 m if you stand still, 15 m walking and 30 m running. In good light
  it's about 30 m, 35 m and 45 m.
- Make yourself small. Crouching makes those distances a third shorter
  (not in a fast slide), and if only a part of you shows behind something
  they get shorter still: crouched behind a crate with your head out,
  about 10 m in good light.
- Noticing takes time. The darker it is, the further away you are and the
  less of you shows, the longer they need to be sure. Watch their eyes:
  the colour shows how suspicious they are.
- You stand out against light. In the dark in front of a lit wall, or in a
  dark strip between lit ones, they see your outline.
- Enemies looking for you see half as far again in the dark or when little
  of you shows, but in good light no farther than calm ones. Fighting ones
  see up to 100 m in good light, and still do for a while after they lose
  you. Your muzzle flash gives you away from 45 m; a suppressor hides it
  as long as it's cool.
- A head over a wall can be seen, and so can someone on a roof or a
  balcony, as long as it isn't straight above them.
- In a fight, darkness and thermoptic camo help you get away again: stop
  shooting and keep your distance, and they lose you and search where they
  saw you last. Within 7 m a clear line is enough for them.
- Enemies hear you run. On concrete your steps are heard about 8 m away at
  normal speed and 20 m sprinting, further on metal and wood, less far on
  grass and carpet. Sneaking is nearly silent, and other noise covers your
  steps. Hearing you only makes them suspicious: they come and look, but
  they don't attack before they've seen you. A roll on the ground (with
  the mod Dodge) is as loud as sprinting; a side step is silent.
- Enemies hear you fall. A drop that hurts (from about 9 m) ends with a
  thud and a cry from Marie. A light one is heard about 20 m away, a bad
  one up to 40 m. They come and look; the farthest only turn to it.
  Jumping is silent. With the mod Dodge (1.1.0 or newer) you can roll out
  of the landing. That's quieter: about 10 m if she isn't hurt. The roll
  after any other dolphin dive is heard about 10 m away too.
- Walls stop noise. Behind a wall, a closed door or a floor enemies hear
  nothing you do: no steps, no landing, nothing you drop or break. Only
  gunshots and explosions get through. Low cover, fences and open doors
  don't stop noise.
- Suppressors work on enemies too. A gun with a built-in one (Stetchkin,
  Welrod, KEK Silenced Revolver Rifle) can't be heard, like the AS Val and
  the VSS. One you put on is silent while it's cool. Quick shots heat it up
  and let the noise out: after about 6 in a row a shot is heard 25 m away,
  after 15 about 60 m, after 30 as far as without it. Fire slowly or let it
  cool for a few seconds. A shot that's still mostly suppressed only makes
  them come and look, and walls stop it.
- An alarm is a shout. In the base game a guard who spots you tells the
  whole squad where you are, however far away and through every wall. Now
  squadmates hear the shout up to 30 m away, or 10 m through walls and
  floors. The same goes for a guard you hit or one who finds a body.
- The rest of the squad hears gunfire. When a guard shoots at you with a
  loud gun, squadmates up to 60 m away go there to look, and join in once
  they see you or are close enough to hear the shout. Those further off
  stay where they are.
- Enemies never see less than in the base game, except that one standing
  right behind a wall no longer notices you through it. With thermoptic
  camo on, a calm enemy sees you as in the base game.

Sight
- In a fight, enemies can spot you up to 100 m away (most have 30 m in the
  game), if there is enough light on you.

Arena
- Enemies in the arena patrol. They walk from place to place all over it
  and stop now and then to look round, so sooner or later some come your
  way. They don't know where you are.


REQUIREMENTS
------------
- Peripeteia (Steam, PC).
- BepInEx 6 bleeding edge, build 793, Unity IL2CPP x64 (the version the
  mod was tested with). The file is
      BepInEx-Unity.IL2CPP-win-x64-6.0.0-be.793+dbc82f0.zip
  from https://builds.bepinex.dev/projects/bepinex_be
  BepInEx 5 and the "Unity.Mono" versions do NOT work: the game is IL2CPP.


INSTALLATION
------------
1. Open the game folder: in Steam, right-click Peripeteia > Manage >
   Browse local files (the folder with Peripeteia.exe in it).
2. Extract the BepInEx zip into that folder. Next to Peripeteia.exe there
   is now a BepInEx folder, a dotnet folder, winhttp.dll and
   doorstop_config.ini.
3. Start the game once, wait for the main menu, then quit. The first start
   takes a few minutes and needs an internet connection: BepInEx downloads
   Unity's engine libraries once and builds the files mods need from them.
   After that it works offline. A black console window with BepInEx's log
   opens together with the game; that is normal.
4. Extract this mod's zip into the game folder too, so the mod ends up at
       Peripeteia\BepInEx\plugins\EnhancedCombatAI\EnhancedCombatAI.dll
5. Start the game. The console (and BepInEx\LogOutput.log) now shows
       Enhanced Combat AI 1.35.0 loaded.

Steam Deck / Linux (Proton): BepInEx only loads with this in the game's
launch options (Steam > right-click Peripeteia > Properties > General >
Launch options):
    WINEDLLOVERRIDES="winhttp=n,b" %command%

To hide the console window: in BepInEx\config\BepInEx.cfg, under
[Logging.Console], set Enabled = false.

The mod adds no items and doesn't change save files, so you can install or
remove it in the middle of a playthrough.


SETTINGS
--------
The file BepInEx\config\community.peripeteia.enhancedcombatai.cfg is
created on the first start (edit it while the game is closed). With the
Peripeteia Mod Configurator installed, all of these are in its menu (F9)
and can be changed in-game.

[General]
- Enabled               On/off. Off = the game's own combat. Default on.
- DebugOverlay          Show each fighting enemy's weapon class, role,
                        tactic and distance above its head. Default off.
- DebugOverlayKey       Key that shows and hides the overlay. Default Home.
- LogDecisions          Write every tactical decision to
                        BepInEx\LogOutput.log, plus loadout details
                        (holster points, saved state). Default off.

[Cover]
- UseCover              Enemies look for cover. Default on.
- ShootOnlyFromCover    Only open fire from cover (they still shoot back up
                        close, and when there's no cover near). Default on.
- SelfDefenseDistance   Closer than this (m), they shoot at you even while
                        moving to cover. Default 10.
- CoverSearchRadius     How far (m) they look for cover. Default 20.
- CrouchInCover         Crouch behind low cover (behind full cover only
                        where standing would show the head) and to lean
                        left round a corner. Off = never crouch: they lean
                        left standing. Default on.
- StandUpWithin         Closer than this (m), they stop crouching, except
                        to lean left round a corner. 0 = they crouch at any
                        distance. Default 10.
- LeanAroundCorners     At the corner of a wall, lean out to shoot instead
                        of stepping all the way out. Default on.
- LeanAngle             How far they lean standing, to their right
                        (degrees, 10-30). Default 30.
- LeanAngleCrouched     How far they lean crouched, to their left, to get
                        the gun round (degrees, 10-40). Default 40.
- PeekTime              Seconds out of cover when peeking. Default 1.8.
- HideTime              Seconds down between peeks. Default 0.9.
- ShootWhileYouLookAway Peeks last longer while you look elsewhere (up to
                        4 s) and end sooner when you look at them; in the
                        open they stop to shoot while you look away.
                        Default on.

[CloseRange]
- Enabled               Up close they fight by their style instead of
                        peeking from cover (see Distances). Default on.
- Distance              How close (m) counts as close quarters. They leave
                        it 5 m further out, or 4 s after losing sight of
                        you. Default 10.

[Squad]
Covering fire, reloading in cover, flanking, bounding, callouts, fire
discipline and pushing in while the machine gunner fires are always on.
- TacticalReloadBelow   In cover, reload early below this share of the
                        magazine (0.3 = 30%, 0 = only when empty).
                        Default 0.3.
- FlankAfter            Seconds you must stay put before they flank.
                        Default 8.
- MaxMovingShare        The share of a squad that may move at once while
                        the rest cover it. Default 0.34.
- HoldAfterLosingTarget Seconds they hold and close in carefully after
                        losing you, before they search for you. Default 14.
- HumanShieldTime       When you hide right behind one of them (within 4 m),
                        how long (seconds) the others keep shooting at you
                        through it. Their bullets can kill it. 0 = they stop
                        at once, so it shields you. Default 1.5.
- AggressiveShare       Share of riflemen and pistol users that push in like
                        shotgunners (0 = none, 1 = all). Shotgun and SMG
                        users always push; snipers and machine gunners
                        never. Default 0.2.

[Ranges]
- ShotgunMin/Max, SMGMin/Max, PistolMin/Max, RifleMin/Max,
  MachineGunMin/Max, SniperMin/Max, LauncherMin/Max
                        Metres, per weapon class. Closer than Min: they
                        back off to keep their distance. Farther than Max:
                        they move up closer. They fight from between the
                        two, preferably halfway. Shotgunners never fire
                        the shotgun beyond ShotgunMax: they move up from
                        cover to cover to get within it; with no cover
                        closer in they stay in their cover and use their
                        pistol, and swap back to the shotgun at once when
                        you come within it. Defaults
                        (min-max): shotgun 2-15, SMG 3-25, pistol 10-30,
                        rifle 10-60, machine gun 20-70, sniper 30-100,
                        launcher 20-50.
- CQBSpace              Below this much open room (m) around the fight,
                        every distance shrinks to fit. 5 to 20.
                        Default 15.
- WeaponClasses         Corrections to how weapons are sorted, as
                        Name=Class pairs separated by ';', e.g.
                        "Saiga=Shotgun; SVD=Sniper". Every weapon's class is
                        written to the log the first time it's used.

[Loadout]
- Enabled               Every armed enemy carries a primary and a pistol
                        (see Loadout above). Default on.
- SidearmWhenPushed     Draw the pistol only when you come close while
                        they reload the primary. Off = the game's own rule
                        (any loaded gun is drawn when one runs dry).
                        Default on.
- PushedDistance        How close (m) counts as pushing them. Default 7.
- SecondaryPistol       The pistol they get. A prefab name in [brackets]
                        is exactly that gun (the name in brackets in the
                        Peripeteia Cheat Menu); a plain name is matched
                        against item names. Default [Makarov].
- PrimaryWeapons        The primaries an enemy that spawns with only a
                        pistol can get, one picked at random, separated by
                        ';'. [Brackets] and plain names as above; a plain
                        name also takes its variants (TOZ-34 takes the
                        TOZ-34 Obrez); "9x18 SMG" stands for every
                        automatic gun firing the Makarov's rounds. Default
                        Fal... SKS?; TOZ-34; [Mosin Nagant]; PP2000.
- Exclude               Guns enemies never use, comma separated: part of
                        the name, or a prefab name in [brackets] for
                        exactly that gun. They're never handed out, and an
                        enemy that spawns with one gets a random gun from
                        ExcludeReplacements instead (a pistol is swapped
                        for the SecondaryPistol). Enemy=gun excludes it
                        only for enemies with that in their name.
                        Default [APS], [ASM],
                        Impaler Topielec=[Mosin Nagant].
- ExcludeReplacements   The guns an enemy gets in place of an excluded
                        one, picked at random, separated by ';' (written
                        like PrimaryWeapons). Default: the game's assault
                        rifles, [AK]; [AK74]; [Type81]; [Tantal]; [Galil];
                        [M16A2]; [AUG]; [Polon Karibinek]; [Lantan];
                        [Groza]; [AAI ACR]. Empty = PrimaryWeapons.

[Aim]
- Skill                 1 = trained soldiers, 2 = experts, 0.5 = conscripts.
                        Default 1.
- SettleTime            Seconds to settle the aim after peeking out or
                        finding you. Default 0.7.
- MovingTargetPenalty   How much harder you are to hit while running,
                        sliding or rolling. 0 = no difference. Default 1.
- GunSpread             How much of the game's own random spread their
                        bullets keep (1 = all of it). Default 0.3.
- SpreadLimit           Widest a burst may spread, per weapon class
                        (1 = rifle 1.4 deg, SMG and machine gun 2.2,
                        pistol 1.6, sniper 0.12; 2 = twice as wide).
                        Default 1.
- ShotgunPattern        Width of a shotgun's pellet pattern (degrees).
                        Default 2.5.
- AccurateGameSnipers   The game's own laser snipers shoot where the laser
                        is. Default on.
- LeadMovingTargets     Predict where you'll be and shoot there. Off = they
                        shoot where they last saw you. Default on.
- TrackingDelay         How far behind events their eyes and hands are
                        (seconds); a change of direction beats their
                        prediction for about this long. 0 = perfect
                        tracking. Default 0.15.
- AimAtCorners          When you're out of sight, aim (and give covering
                        fire) at the corner you'd come round. Off = at
                        where you were last seen. Default on.
- TurnTowardFire        Your near misses on an enemy that can't see you
                        make it look where the shots came from (only
                        roughly with a suppressed gun). Default on.

[Suppression]
- Enabled               Your near misses pin enemies down. Default on.
- Strength              How much each near miss counts (2 = pinned twice
                        as fast). Default 1.
- Recovery              How fast it wears off, in points per second
                        (medium is 6, heavy 15, extreme 25; a rifle's near
                        miss is about 2). Default 1.5.

[Movement]
- SprintSpeed           How fast they run (m/s; above about 3 m/s they use
                        their run animation; up to 12). Default 9.
- CombatMoveSpeed       Short repositioning and peeking moves (m/s).
                        Default 6.
- Acceleration          How quickly they get up to speed and stop. Most of
                        their moves are short, so this decides how quick
                        they look. Default 30.
- AllEnemiesUseSprintSpeed
                        SprintSpeed also for enemies the game itself makes
                        run (chasing, fleeing). Default on.

[Search]
- Enabled               After HoldAfterLosingTarget the squad searches for
                        you itself before the game's search. Default on.
- Duration              Seconds they search before giving up. Default 45.
- HidingSpots           Hiding places near where you were last seen that
                        they check after that spot. Default 3.

[Grenades]
- Enabled               Default on.
- FlushAfter            Seconds you must stay around one spot out of sight
                        before they throw (fighting from one spot: half
                        again as long). Default 4.
- GrenadesPerEnemy      Default 1 (up to 3).
- SquadCooldown         Shortest time between two grenades from one squad
                        (seconds). Default 15.
- FuseAfterLanding      Seconds a grenade lies before it goes off: your
                        time to get away. Default 1.1.

[Perception]
- SightRange            Metres: how far enemies can spot you at most (most
                        have 30 m in the game). Within 12 m they notice you
                        at full speed, at this distance at half speed;
                        light, view cone and walls count as before. Enemies
                        with a longer range keep theirs. 30 to 100;
                        30 = the game's own. Default 100.

[Stealth]
- Enabled               Realistic stealth (see Stealth above). Off = the
                        game's own. Default on.
- Difficulty            How sharp their eyes are: scales the
                        distances and how fast they're sure of you. 0.5 to
                        2, lower = easier. Default 1.
- StandOutAgainstLight  They see your outline against something bright.
                        Default on.
- StepNoise             How far your steps carry when you're not crouched.
                        A roll on the ground (Dodge mod) counts as
                        sprinting. 2 = twice as far, 0 = not at all.
                        Default 1.
- FallNoise             How far they hear you come down hard enough to get
                        hurt, and roll out of a dolphin dive (Dodge mod).
                        2 = twice as far, 0 = not at all, as in the base
                        game. Default 1.
- WallsMuffleNoise      Enemies hear nothing of yours through a wall, a
                        closed door or a floor except gunshots and
                        explosions. Default on.
- Suppressors           Suppressors keep your shots from enemies' ears and
                        hide the muzzle flash, built-in ones included.
                        Default on.
- AlarmRange            How far (metres) a guard's shout reaches its squad
                        when it spots you, gets hit or finds a body. A
                        third of that through walls and floors. Its
                        gunfire brings squadmates from up to twice as far
                        away. 5 to 200. Default 30.

[Arena]
- Patrol                Enemies in the arena walk around while they haven't
                        noticed you. Off = they stay where they come in.
                        Default on.

[Performance]
- RaysPerFrame          Line-of-sight checks the mod may make per frame.
                        Lower = less CPU, slower cover searches with many
                        enemies. Default 120.

[Debug]
- ShowRangeRings        Rings on the ground around you every 10 m out to
                        100 m, with their distance, for working out the
                        [Ranges] that suit each gun. Default off.
- Profile               Writes how much frame time each part of the mod
                        takes to the log every 5 seconds. Default off.
- LogSightRange         Writes each enemy's sight range to the log once.
                        Default off.
- ShowStealth           A line at the top of the screen: the light on you
                        and around you, your speed, and how far away the
                        nearest enemy notices you from. Who notices you
                        and why goes to the log. Default off.


NOTES
-----
- Enemies the mod leaves to the game: unarmed and melee enemies, tanks and
  other vehicles, and snipers placed on overwatch (those only get the
  accuracy fix).
- Enemies throw the game's own frag grenade. If a level has none loaded,
  they don't throw; the log says which grenades a level has.


UNINSTALL
---------
Delete the folder BepInEx\plugins\EnhancedCombatAI (and, if you like, the
file BepInEx\config\community.peripeteia.enhancedcombatai.cfg).


CHANGELOG
---------
1.35.0 Enemies in the arena patrol until they notice you, instead of standing
       where they came in. New setting Patrol under [Arena].
1.34.2 Enemies no longer take someone of their own faction (or themselves)
       for an enemy. In the arena whole squads did, and shot each other.
1.34.1 Now and then an enemy still got up slowly, and stayed up when it
       should have crouched. Now it gets up or crouches at the second try.
       - Enemies no longer give covering fire from behind a wall they
         can't shoot over from there.
1.34.0 Enemies get up from a crouch in about half a second. The game takes
       nearly four, so behind low walls they shot into the wall or ducked
       again before they were over it. Now they shoot over walls up to
       about 1.5 m, and crouch behind taller ones that would show their
       head.
       - Wardens pick cover for their own size.
       - Women (the club guards, for example) have no crouch in this game.
         They no longer stand behind low walls as if they were hidden, but
         look for taller cover.
1.33.0 Enemies leaning out to their right show less of themselves too: the
       gun tilts along with them, and they come out no further than they
       need to see and shoot.
1.32.0 Enemies leaning out to their left show much less of themselves: the
       gun tilts along with them, so they no longer come nearly all the way
       out from behind the corner to use it.
1.31.0 Enemies lean round corners standing to their right (30 degrees at
       most) and crouch to lean to their left (40 at most). New setting
       LeanAngleCrouched.
1.30.0 Enemies hear you roll out of a dolphin dive (Dodge mod) from about
       10 m.
1.29.0 Enemies hear the Dodge mod's roll on the ground, as far as
       sprinting.
1.28.0 Works with the Dodge mod's landing roll: rolling out of a hard
       landing in time is quieter for enemies.
1.27.0 Enemies hear you when you fall hard enough to get hurt, and come to
       look (setting FallNoise). They no longer hear you jump.
1.26.3 Fixed: after loading a saved game, enemies' second guns hung in the
       air. The game puts them back where they were when you saved, but not
       on their owners, who walked off or died without them. Now they're
       back on the holsters: enemies can draw them again, and the dead drop
       them.
1.26.2 The dead drop the guns on their holsters.
1.26.1 The guns of dead and knocked-out Wardens no longer go on firing by
       themselves until they're empty. They just drop, with some rounds
       left in them.
1.26.0 Enemies are much harder to alarm:
       - Fixed: Wardens attacked you without having seen you. The game
         makes every Warden a little more suspicious every 24 seconds, out
         of nothing. On top of a squadmate's gunfire that was enough for
         an attack, even from 100 m away. They still get nervous and look
         around, but no longer when they're suspicious already.
       - A guard's gunfire only brings squadmates from up to 60 m away
         (twice AlarmRange).
       - In good light calm enemies notice you from about 30 m standing,
         35 m walking and 45 m running (before 30, 40 and 55 m). Nervous
         and searching ones no longer see half as far again there.
1.25.2 Enemies find dead bodies only from as far away as in the base game
       again (30 m for most). SightRange had stretched that to 100 m too.
1.25.1 Bug fixes:
       - Enemy bullets that miss you no longer turn round behind a fence.
       - When you shoot through a fence, enemies look at you, not at the
         fence.
       - A squad fighting someone else no longer takes you for its enemy
         when you shoot past it.
       - An enemy hit while giving covering fire stays down.
       - Enemies throw no more grenades than GrenadesPerEnemy in all, and
         still throw them with RaysPerFrame below 120.
       - Guards that can't move no longer block cover for the others.
       - A squad no longer gives up its search after one place it can't
         get to.
       - Enemies never get a gun that Exclude forbids for their kind, and
         none miss their second gun after you load another level.
       - Switching the mod off in the middle of a level also puts the
         game's own sight range back.
1.25.0 A guard who spots you no longer tells the whole squad at once where
       you are: only squadmates within 30 m hear the alarm (10 m through
       walls and floors). The others come to look when they hear shooting.
       New setting AlarmRange.
1.24.0 Walls, closed doors and floors now stop every noise you make except
       gunshots and explosions. Suppressors count for enemies: guns with a
       built-in one (Stetchkin, Welrod, KEK Silenced Revolver Rifle) are no
       longer heard across the level, and one you put on gets louder bit by
       bit as it heats up. New setting Suppressors.
1.23.0 Calm enemies no longer spot you from up to 100 m in good light.
       Crouching and staying behind something now help in the light too.
1.22.0 Stealth is much less touchy. Your steps no longer carry across the
       whole level, a wall muffles them far more, two walls or a floor
       stop them, and noise alone no longer makes enemies attack. Away
       from bright light they take longer to be sure of you.
1.21.1 A wall between you and an enemy halves the distance they hear your
       steps from.
1.21.0 Enemies hear your steps from further away the faster you move
       (setting StepNoise). The distances in the dark now go by Marie's
       real speeds.
1.20.1 Crouching makes you harder to notice in the dark.
1.20.0 Realistic stealth, new [Stealth] section: shadows shorten the
       distance enemies notice you from instead of making you invisible,
       moving gives you away, you stand out against light, and in a fight
       you can get away into the dark. Quiet noises carry less far
       through several walls. New debug line ShowStealth.
1.19.3 Works with the Metanoia game update of December 2026: the overlay
       with the range rings works again.
1.19.2 Impaler Topielecs get an assault rifle in place of their Mosin
       (other enemies keep theirs). Exclude takes Enemy=gun entries.
1.19.1 Excluded guns are also swapped when they show up later: a
       Topielec whose gun the game hid at first, or a gun a loaded save
       put back.
1.19.0 Enemies no longer use the APS and ASM (the Topielecs, Wardens and
       bodyguards): one that spawns with either gets a random assault
       rifle instead. [Loadout] Exclude now does this for any gun and
       takes [prefab] names; the new ExcludeReplacements lists the guns
       given in their place.
1.18.8 Fixed: since 1.18.5 most enemies got no extra gun. A shop or a
       scripted character anywhere in the level counted for every enemy
       there; now only the enemy's own body is looked at.
1.18.7 Traders and barmen no longer get guns (the chasm level's barman got
       a rifle; a trader's guns are its stock, not its weapons).
1.18.6 Only NPCs with a gun in their hands get the extra gun. NPCs with
       nothing or a cigarette in their hands (station dwellers, guards on
       a break) are left as the game made them, even if they carry guns.
1.18.5 Fixed: Jakub (memorial tower) held two guns at once after turning
       hostile. Scripted characters whose gun the game brings out itself
       no longer get an extra gun.
1.18.4 The PP2000 replaces the Kiparis among the primaries pistol users get.
1.18.3 The pistol now hangs on the left thigh holster (it was on the back),
       and a long gun put away for the pistol hangs on the back. Guns on a
       dead or knocked-out enemy are a plain pick-up again (they still
       asked to be stolen, and the "theft" could fail).
1.18.2 Fixes: the pistol the mod gives an enemy could fall off its holster
       to the floor and was a free pick-up there; it now stays on the
       holster (or out of sight in its inventory when there's no free
       holster) and taking it is a theft ("Press F steal"). A squad whose
       last enemy lies knocked out no longer keeps sending someone to check
       on the body.
1.18.1 Enemies stand down once the last enemy they were fighting lies
       knocked out or dead: no more circling round the body, turning on
       the spot or aiming at it. They calm down the game's own way; one
       that wakes up starts the fight again. Finding a body still raises
       the alarm.
1.18.0 Stealing: the pistol the mod adds now goes through the game's own
       steal check instead of being a free pick-up, and an armed enemy
       that catches you taking one of its guns turns hostile and attacks
       (unseen, in shadow or with thermoptic camo, it still works).
       A gun you take no longer stays in the enemy's loot list, where it
       could be taken a second time.
1.17.7 Fixes: a gun picked up from a dead enemy sometimes refused to fire
       when you aimed at that enemy's squadmates (the mod still took it for
       the dead enemy's gun and held the shot back for friendly fire).
       Enemies no longer draw a pistol you took from them.
1.17.6 The on/off switches in [Squad] (Suppression, ReloadInCover,
       Flanking, BoundingMoves, Callouts, PushWhileGunnerSuppresses,
       AvoidFriendlyFire) are gone: those behaviours are always on.
1.17.5 The big update since 1.9.0:
       - Loadout: every armed enemy carries a primary and a Makarov.
         Enemies that spawn with only a pistol get a low-tier primary
         (Fal... SKS?, TOZ-34, Mosin Nagant or Kiparis). The extra gun
         hangs on their holster and can be stolen or looted.
       - Sidearm: they reload the primary, and draw the pistol only when
         you push them while they reload.
       - Shotgunners never fire the shotgun beyond its range: they move up
         from cover to cover, or use the pistol from cover until you come
         within range.
       - Ranges: every weapon class has a min and a max range instead of
         one distance; new defaults tuned in game.
       - Close quarters counts bigger rooms (CQBSpace 15, 5 to 20), and
         there careful enemies hold instead of backing out of the room.
       - Sight: enemies can spot you up to 100 m away (SightRange, 30 to
         100; the game's own is 30 m).
       - Weapon classes: bolt-action rifles (Mosin Nagant, Type 38) and the
         SKS count as snipers, the RPG-7, RWGL-1 and Pallad M as launchers.
       - New defaults: SelfDefenseDistance 10, StandUpWithin 10,
         LeanAngle 30.
       - New settings: [Loadout], [Perception] SightRange, Min/Max per
         weapon class in [Ranges], [Debug] ShowRangeRings (distance rings
         on the ground around you), Profile and LogSightRange.
1.9.0  The big update since 1.4.4:
       - Squad search: after losing you they hold, then search for you. One
         leads the way to where you were last seen, looking round corners
         before going round them; the others follow watching the sides;
         machine gunners and snipers keep watch from cover. Then they check
         a few hiding places nearby, the way you were running first.
       - Close quarters: within 10 m they stop peeking and fight by their
         style. Shotgun and SMG users push in; riflemen and pistol users
         keep their distance (about one in five push anyway); machine
         gunners and snipers hold and shoot.
       - Fire and move up: while a squad's machine gunner fires at you, its
         riflemen and pistol users push in too.
       - Flanking now really happens when you stay around one spot.
       - Suppression: your near misses pin them down.
       - Corner aim: when you're out of sight they aim at the corner you'd
         come round, not at the wall in front of you.
       - They turn toward fire they can't see, keep shooting while you look
         away, and duck sooner when you look at them.
       - Friendly fire: fighting another faction they never shoot through
         their own side. Against you they won't fire through a squadmate in
         front of the gun, but hide right behind one and the others shoot
         through it (HumanShieldTime). Grenades are kept away from their
         own side, and they run from their own grenades.
       - Fixes: no more shooting at bodies on the floor; guards that can't
         move fight from where they stand; enemies hit or seen in cover
         get to the nearest cover instead of running at you; their
         measured height no longer goes wrong on stairs; a safety guard
         writes a warning to the log instead of crashing if one of the
         mod's hooks ever loops.
       - New settings: [CloseRange], [Suppression], [Search], AimAtCorners,
         TurnTowardFire, ShootWhileYouLookAway, AvoidFriendlyFire,
         HumanShieldTime, AggressiveShare, PushWhileGunnerSuppresses.
1.4.4  Enemies lean round corners: at the edge of a wall they lean out to
       shoot (head, shoulders and gun round the corner) instead of stepping
       all the way out. They hold the gun on the right, so they prefer
       corners they can lean right round, step out only as far as the gun
       needs, and lean further to the left. Before they shoot round a
       corner they check that the gun clears it, and shuffle out a little
       if it doesn't. Thin posts and pipes no longer count as cover. New
       settings LeanAroundCorners and LeanAngle.
1.3.2  Enemies crouch much less: never in the open, and behind full cover
       (walls, corners) only where standing would show their head. While
       waiting for you to show up they take a look more often.
1.3.1  First public release.
