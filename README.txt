Enhanced Combat AI 1.65.1 (Peripeteia)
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
- How they hold their guns shows how well they've been trained:
  Untrained ones (the Basic ones, partisans, survivors, cultists,
  civilians) show the most of themselves. They turn a shoulder to you,
  lift the elbow of their shooting arm and tilt their head onto the
  stock. They carry the gun at the hip, and up close (within about 6 m)
  they shoot from there.
  Soldiers (Polish and Soviet ones, bodyguards, Wardens and most of the
  others) have their elbows halfway out and face you with their chest.
  The best ones (only the CIA and NATO) keep both elbows down and show
  the least.
  All of them bring the gun up to their eye to aim. With nothing to aim
  at, soldiers and the best ones hold it ready just under their eyes.
- When you get too close or can see them where they are, they move to
  better cover. Within 10 m of you they stop crouching and stand to fight,
  except to lean left round a corner.
- They always get up before they run, and they sprint between positions
  with their real run and sprint animations.

Topielecs
- They're drowned bodies with machines in them and no head, so they can't
  see at all. Light, shadow and distance don't matter, only noise does.
- But they hear very well: running from about 16 metres, sprinting from
  about 35 (other enemies: 8 and 20). Sneaking they hear from 5 metres,
  like everyone. Through walls they only hear gunshots and explosions.
- They hear you jump, from about 20 metres: the push-off, not the landing
  (unless it hurts). Nobody else hears jumps. Close by one jump brings
  them, from further away it takes a few.
- Silenced shots, which nobody else hears, they hear too, but badly: only
  from up to 15 metres, not through walls, and they look for you a few
  steps away from where you are. From 5 metres one or two shots bring
  them, from 10 metres it takes a few more.
- They hear you reload, from up to 12 metres and not through walls. So
  reload behind a wall, or away from them. Nobody else hears that.
- They run straight to a noise. No cover, no squad, and nothing scares
  them off.
- They attack the noise, not you: they shoot at the place where they last
  heard you. So stop running, step aside and keep still. While they run
  or shoot themselves they hear careful steps and reloading from half as
  far.
- Every few seconds you hear them click. The echo tells them who stands
  within 4 metres in front of them, however quiet you are. From behind you
  can still sneak up on them.
- When they lose you they stay at the last noise, listen and click for a
  while, wander about slowly and then go back.
- They hear everyone, not only you, so you can lead them into other
  enemies. Their own kind they spare: they hold their fire while one of
  them is in front of the gun.
- Outrunning them doesn't work: they're faster than you.
- They all carry an FK COWS, an automatic shotgun. They charge first and
  open fire within 10 metres. Only when they can't get any closer do they
  shoot from up to 15 (setting ShotgunMax). Close up one shot can kill you.
- Hit one from far away and it charges at where the bullet came from, up
  to 40 metres. It doesn't shoot before it's there or hears you. So move
  away after your shot. A bullet that strikes within 6 metres of one gives
  you away too.
- When something falls or breaks, or a bullet strikes further off, they
  run there and click, but they don't shoot. That's a way to lure them.

Enemies with a sword
- Iskander fights like a swordsman, not like a rifleman: he doesn't keep
  his distance, lean round corners or hide to "reload" his sword.
- With Melee Overhaul 1.5.9 or newer his sword stops your bullets, so he
  needs no cover: he runs at you across the open ground, from side to side
  while you aim a gun at him. He only goes into cover to reload his shotgun.
- Without it he works his way up to you from cover to cover: he sprints to
  the next wall or crate nearer to you, waits there for a moment and goes
  on. The last 7 metres he runs straight at you, and from up to 12 metres
  when you reload or look away.
- He goes in, strikes, and gets back out of your reach or stays close and
  circles toward your back. Reload, turn your back or run, and he goes
  straight in again.
- From 26 to 40 metres away Iskander leaps at you, as soon as he sees you
  and you aren't shooting at him (with Melee Overhaul 1.5.11 or newer).
- Nearer than that he only leaps while you aren't looking at him, from 10
  metres on. Turn your back on him and run, and he slows down and lets
  you get that far.
- Look at him instead, from 10 to 25 metres away, and he throws a grenade when
  your gun is empty or you reload, no matter whether you're in cover, in the
  open or on the run. While you could shoot him he doesn't throw: he
  can't block meanwhile. With a blade in your hands he only throws when
  you're in cover, or when you back away while you look at him. If you stab
  him, roll away and run on, he throws one at once, from 8 metres on.
- Iskander carries 20 grenades. He throws them low and hard, to where
  you're going, and they go off where they hit. He throws one at a time,
  and in the open at least 8 seconds pass until the next one.
- Turn round and run from his grenade, and he leaps right after it. If you
  stay in cover he waits for a moment and then comes for you.
- He throws them at other NPCs in cover too, but he runs at them instead
  of leaping.
- With Melee Overhaul 1.5.9 or newer Iskander doesn't strike while you
  shoot at him. He circles you behind his raised sword and goes in when you
  have to reload.
- The same with a blade in your hands: hold your guard up and he goes round
  you instead of striking into it. Swing at him and miss, and he goes in at
  once.
- In the middle of a blow he doesn't run along with you: get out of the
  way and it misses.
- With Melee Overhaul 1.5.11 or newer he has a shotgun with two shells.
  With it in his hand he walks nearer to you and then round you.
- When the shotgun is empty and you back off to reload, or heal, he backs
  off as well: he runs into cover himself, at most 14 metres, and reloads it
  there. That takes him 3 to 4 seconds. Get to him or shoot at him before
  that and he breaks it off. He never reloads it in the open in front of
  you. If you're behind something and there is no cover near him he does it
  where he stands, when you're far enough away.
- Once it's loaded he keeps it in his hand. If you come for him he stays
  behind his cover, aims at the place where you'll come out, and shoots as
  soon as you do. Come round the corner with your guard up or in a roll, or
  let him wait: when you don't come nearer for a second or two he puts it
  away, leaves his cover and comes for you or throws a grenade.
- Heal less than 6 metres away from him, and he goes straight in. From
  farther away he shoots at you, if his shotgun is loaded.
- Once the fight with Iskander has started, he always knows where you are,
  behind walls and in the dark too, and comes for you. He only loses you
  when there's no way to you and he hasn't seen you for 25 seconds. Before
  the fight you can sneak up on him like on anybody else.
- If there are several with a sword, no more than about two of them attack
  at once. The others wait round you for their turn.
- When he loses sight of you he runs to where you went and looks for you
  there. If he can't get to you, because you're up on something, he hides
  until there's a way.
- How he strikes and blocks is still the game's, or Melee Overhaul's if you
  have it.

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
  it: use them as a human shield (Topielecs don't do that, they hold
  their fire). Misses that fly past you can hit their
  own people behind you. They don't throw a grenade where it would catch
  one of their own, and run clear of their own side's grenades.

Loadout
- Every armed enemy carries a primary and a pistol (a Makarov). Enemies
  that spawn with one gun get the other when they spawn; it hangs on their
  holster and can be stolen or looted. Enemies that spawn with only a
  pistol get a low-tier primary: by default the Fal... SKS?, TOZ-34,
  Mosin Nagant or PP2000.
- Topielecs and Impalers only carry their FK COWS, no pistol.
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
- First shots after peeking out are off, then the aim settles. Moving or
  being shot at makes it worse.
- The closer you are, the easier they hit you. Up close they do it even
  while you run round them. From further away, running across their line
  of fire throws their aim off. Standing still gets you hit.
- How well they keep up with you depends on their gun. The lighter it is,
  the closer they stay on you, the sooner they follow when you change
  direction and the faster they swing it onto you. From the easiest to
  handle to the hardest:
      1. pistols            5. sniper rifles
      2. SMGs               6. launchers
      3. assault rifles     7. machine guns
      4. shotguns
  So keep running when a sniper or a machine gunner has you in sight from
  far away, and don't count on it against a pistol in a small room.
- They predict where you'll be from your speed and direction (and your
  fall, in a jump). A sudden change of direction beats that for as long as
  their eyes lag behind: about 0.15 s, less up close or with a light gun.
- If only your head shows over a wall, they shoot at your head and not at
  the wall in front of your chest.
- They don't shoot into a wall right in front of their own gun. Up close
  they step back from it or walk round it.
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
  move. (The CIA agent only aims worse.)

Being hit
- Bullets don't make enemies flinch. In the base game every hit does, so
  whoever shot first hardly ever got shot at. Now they cry out and fight
  on, and one that's looking out of its cover gets back behind it.
- Everything else makes them flinch as in the base game, melee weapons and
  explosions for example: they lower their gun and do nothing else for up
  to 1.5 seconds, the longer the harder you hit. (With Melee Overhaul
  1.5.13 or newer only its special attacks stun, normal melee hits don't.)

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
  Only Topielecs hear you jump. With the mod Dodge (1.1.0 or newer) you
  can roll out of the landing. That's quieter: about 10 m if she isn't
  hurt. The roll after any other dolphin dive is heard about 10 m away
  too.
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

Bullet damage
- In the base game any bullet to the head kills an enemy at once, however
  much health he has, and so does shooting off an arm or a leg. Not any
  more: an enemy dies when his health is used up (most have 100, some 300
  or more). Your gun's damage counts
      body, arms and legs                              1 time
      body, arms and legs, he hasn't detected you      2 times
      head                                             2 times
      head, he hasn't detected you                     3 times
- An enemy who only heard something, is looking around or fights someone
  else hasn't detected you. The first shot that hits him tells him about
  you, so only that one gets the bonus (with a shotgun: the whole shell).
  Once he has lost you completely it takes 5 more seconds.
- This is for all enemies and for bullets only. Blades, explosions and
  fire do what they do in the base game. (Melee Overhaul 1.5.13 has its own
  rule for blades.) When enemies shoot each other a hit to the head counts
  2 times as well.

Weapon balance
- In the base game the damage belongs to the gun, not to its ammo: the PKM
  and the Mosin fire the same round, but one does 30 and the other 50. Now
  every kind of ammo has one damage, whichever gun fires it. The stronger
  the real round, the more it does (most enemies have 100 health):
      .22 Long Rifle                           10
      9x18, 8mm Nagant                         15
      9x19, 5.7x28, 7.62 caseless              18
      .45 ACP, .44 Russian, 7.62x25            20
      .30 telescoping, 5.56 flechette          20
      5.45x39, 4.73 caseless, 9x39             25
      5.56x45                                  28
      7.62x39, 7x41                            30
      .44 Magnum, 6.5 mm, .280 British         40
      7.62x51, 7.62x54, 8 mm Mauser            50
      12.7x55                                  60
      .50 BMG                                  100
      14.5x114, 20x138                         500
      12 gauge                                 9 pellets x 10 = 90
      23x75                                    20 pellets x 10 = 200
      Kiln shell                               100 pellets x 5 = 500
- The numbers are the same whoever fires the gun, you or an enemy, and go
  for guns from other mods too. Most rifles and machine guns hit harder
  than before, and so do the enemies who carry them. Revolvers do less.
- Grenades, flamethrowers, the APS and the few guns that take several kinds
  of ammo keep their damage. Shotguns kick as before.
- How enemies fight with a gun hasn't changed.
- Nothing of it is saved. Without the mod the guns have their old damage.

Arena
- Enemies in the arena patrol. They walk from place to place all over it
  and stop now and then to look round, so sooner or later some come your
  way. They don't know where you are.

CIA agent
- The CIA agent dodges when you look his way with a gun in your hands, the
  sooner the closer you aim at him, and when you shoot at him, also when
  you hit him before he noticed you.
- If you catch him out of his cover he gets behind the nearest thing that
  hides him from you: right beside him with a side step, up to 6.5 m away
  often with a dive. If it's further away (up to about 12 m) he side steps
  toward it and runs the rest. Then he fights on from behind it. If you
  come round it before he's there, he runs on to the next one.
- Only with nothing near to hide behind he side steps in the open. He
  never rolls into the open.
- He also rolls the last metres into his cover, and dives behind something
  when there's a grenade or his magazine is empty.
- When you come within 5 m of him he always jumps aside, as high as Marie,
  and again after every pause for as long as you stay that close. He's in
  the air for about a second, and you have to swing your aim up after him.
  From further away he never jumps: there he'd be easy to hit.
- He needs room for that. In a narrow corridor or under a low ceiling he
  stays on the ground.
- He shoots at you on his way to cover, while he side steps and all the way
  through the air, less accurately than when he stands.
- While he rolls nothing hurts him, but he can't shoot. Side steps and
  jumps don't protect him.
- That close he also jumps over low walls and gaps and down from ledges
  when that saves him a detour. Behind cover that's too high to shoot over
  he sometimes jumps up and shoots over it.
- When you shoot him at his cover he gets back behind it. If it wasn't a
  bullet he flinches first, like the others.
- Your fire doesn't keep him down like the others. He aims worse under it,
  but he soon looks out again and shoots back. If he can't shoot at you
  from his cover he leaves it.
- When you're out of sight for 2 to 3.5 seconds he comes for you, and also
  when you reload within 15 m of him. In a group two out of five do that at
  a time, the others keep shooting.
- He fights from closer than the others: from more than about 24 m away he
  moves up from cover to cover, also with a machine gun.
- He needs a moment to react and a pause between two dodges (a shorter one
  under fire): that's when you hit him.
- He's in none of the game's levels. Spawn him with the mod Cheat Menu
  (NPCs, "Basic Rifleman CIA").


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
       Enhanced Combat AI 1.65.1 loaded.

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
Peripeteia Mod Configurator installed, all of these are in its menu (the
"Mod Configurator" button on the main menu and in the Esc menu) and can be
changed in-game.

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
                        close, and when there's no cover near). The CIA
                        agent also shoots on his way to it. Default on.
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
                        Topielecs always stop at once.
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
- Skill                 How well they shoot: how exactly they aim, and how
                        wide their bullets spread. 1 = trained soldiers,
                        2 = experts (half the spread), 0.5 = conscripts
                        (twice the spread). Default 1.
- SettleTime            Seconds to settle the aim after peeking out or
                        finding you. Default 0.7.
- MovingTargetPenalty   How far their aim falls behind you when you move
                        across their line of fire: little with a pistol or
                        an SMG, more the heavier the gun and the further
                        away you are. 0 = not at all, 2 = twice as far.
                        Default 1.
- GunSpread             How much of the game's own random spread their
                        bullets keep (1 = all of it). Default 0.3.
- SpreadLimit           Widest a burst may spread, per weapon class
                        (1 = rifle 1.4 deg, SMG and machine gun 2.2,
                        pistol 1.6, sniper 0.12; 2 = twice as wide). That's
                        at Skill 1. Default 1.
- ShotgunPattern        Width of a shotgun's pellet pattern (degrees).
                        Default 2.5.
- TrackingDelay         How far behind events their eyes and hands are
                        (seconds); a change of direction beats their
                        prediction for about this long. That's with an
                        assault rifle at 20 m: less with a lighter gun or
                        up close, more with a heavier one or further away.
                        0 = no delay. Default 0.15.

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
                        Iskander never runs faster than 8.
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
- GrenadesPerEnemy      Default 1 (up to 3). Iskander always has 20.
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
- Enemies the mod leaves to the game: unarmed enemies, tanks and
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
1.3.1 - First public release.
1.3.2 - Enemies crouch much less: never in the open, and behind full cover
(walls, corners) only where standing would show their head. While waiting for
you to show up they take a look more often.
1.4.4 - Enemies lean round corners: at the edge of a wall they lean out to
shoot (head, shoulders and gun round the corner) instead of stepping all the
way out. They hold the gun on the right, so they prefer corners they can lean
right round, step out only as far as the gun needs, and lean further to the
left. Before they shoot round a corner they check that the gun clears it, and
shuffle out a little if it doesn't. Thin posts and pipes no longer count as
cover. New settings LeanAroundCorners and LeanAngle.
1.9.0 - The big update since 1.4.4:
- Squad search: after losing you they hold, then search for you. One leads the
  way to where you were last seen, looking round corners before going round
  them; the others follow watching the sides; machine gunners and snipers keep
  watch from cover. Then they check a few hiding places nearby, the way you
  were running first.
- Close quarters: within 10 m they stop peeking and fight by their style.
  Shotgun and SMG users push in; riflemen and pistol users keep their distance
  (about one in five push anyway); machine gunners and snipers hold and shoot.
- Fire and move up: while a squad's machine gunner fires at you, its riflemen
  and pistol users push in too.
- Flanking now really happens when you stay around one spot.
- Suppression: your near misses pin them down.
- Corner aim: when you're out of sight they aim at the corner you'd come
  round, not at the wall in front of you.
- They turn toward fire they can't see, keep shooting while you look away, and
  duck sooner when you look at them.
- Friendly fire: fighting another faction they never shoot through their own
  side. Against you they won't fire through a squadmate in front of the gun,
  but hide right behind one and the others shoot through it (HumanShieldTime).
  Grenades are kept away from their own side, and they run from their own
  grenades.
- Fixes: no more shooting at bodies on the floor; guards that can't move fight
  from where they stand; enemies hit or seen in cover get to the nearest cover
  instead of running at you; their measured height no longer goes wrong on
  stairs; a safety guard writes a warning to the log instead of crashing if
  one of the mod's hooks ever loops.
- New settings: [CloseRange], [Suppression], [Search], AimAtCorners,
  TurnTowardFire, ShootWhileYouLookAway, AvoidFriendlyFire, HumanShieldTime,
  AggressiveShare, PushWhileGunnerSuppresses.
1.17.5 - The big update since 1.9.0:
- Loadout: every armed enemy carries a primary and a Makarov. Enemies that
  spawn with only a pistol get a low-tier primary (Fal... SKS?, TOZ-34, Mosin
  Nagant or Kiparis). The extra gun hangs on their holster and can be stolen
  or looted.
- Sidearm: they reload the primary, and draw the pistol only when you push
  them while they reload.
- Shotgunners never fire the shotgun beyond its range: they move up from cover
  to cover, or use the pistol from cover until you come within range.
- Ranges: every weapon class has a min and a max range instead of one
  distance; new defaults tuned in game.
- Close quarters counts bigger rooms (CQBSpace 15, 5 to 20), and there careful
  enemies hold instead of backing out of the room.
- Sight: enemies can spot you up to 100 m away (SightRange, 30 to 100; the
  game's own is 30 m).
- Weapon classes: bolt-action rifles (Mosin Nagant, Type 38) and the SKS count
  as snipers, the RPG-7, RWGL-1 and Pallad M as launchers.
- New defaults: SelfDefenseDistance 10, StandUpWithin 10, LeanAngle 30.
- New settings: [Loadout], [Perception] SightRange, Min/Max per weapon class
  in [Ranges], [Debug] ShowRangeRings (distance rings on the ground around
  you), Profile and LogSightRange.
1.17.6 - The on/off switches in [Squad] (Suppression, ReloadInCover, Flanking,
BoundingMoves, Callouts, PushWhileGunnerSuppresses, AvoidFriendlyFire) are
gone: those behaviours are always on.
1.17.7 - Fixes: a gun picked up from a dead enemy sometimes refused to fire
when you aimed at that enemy's squadmates (the mod still took it for the dead
enemy's gun and held the shot back for friendly fire). Enemies no longer draw
a pistol you took from them.
1.18.0 - Stealing: the pistol the mod adds now goes through the game's own
steal check instead of being a free pick-up, and an armed enemy that catches
you taking one of its guns turns hostile and attacks (unseen, in shadow or
with thermoptic camo, it still works). A gun you take no longer stays in the
enemy's loot list, where it could be taken a second time.
1.18.1 - Enemies stand down once the last enemy they were fighting lies
knocked out or dead: no more circling round the body, turning on the spot or
aiming at it. They calm down the game's own way; one that wakes up starts the
fight again. Finding a body still raises the alarm.
1.18.2 - Fixes: the pistol the mod gives an enemy could fall off its holster
to the floor and was a free pick-up there; it now stays on the holster (or out
of sight in its inventory when there's no free holster) and taking it is a
theft ("Press F steal"). A squad whose last enemy lies knocked out no longer
keeps sending someone to check on the body.
1.18.3 - The pistol now hangs on the left thigh holster (it was on the back),
and a long gun put away for the pistol hangs on the back. Guns on a dead or
knocked-out enemy are a plain pick-up again (they still asked to be stolen,
and the "theft" could fail).
1.18.4 - The PP2000 replaces the Kiparis among the primaries pistol users get.
1.18.5 - Fixed: Jakub (memorial tower) held two guns at once after turning
hostile. Scripted characters whose gun the game brings out itself no longer
get an extra gun.
1.18.6 - Only NPCs with a gun in their hands get the extra gun. NPCs with
nothing or a cigarette in their hands (station dwellers, guards on a break)
are left as the game made them, even if they carry guns.
1.18.7 - Traders and barmen no longer get guns (the chasm level's barman got a
rifle; a trader's guns are its stock, not its weapons).
1.18.8 - Fixed: since 1.18.5 most enemies got no extra gun. A shop or a
scripted character anywhere in the level counted for every enemy there; now
only the enemy's own body is looked at.
1.19.0 - Enemies no longer use the APS and ASM (the Topielecs, Wardens and
bodyguards): one that spawns with either gets a random assault rifle instead.
[Loadout] Exclude now does this for any gun and takes [prefab] names; the new
ExcludeReplacements lists the guns given in their place.
1.19.1 - Excluded guns are also swapped when they show up later: a Topielec
whose gun the game hid at first, or a gun a loaded save put back.
1.19.2 - Impaler Topielecs get an assault rifle in place of their Mosin (other
enemies keep theirs). Exclude takes Enemy=gun entries.
1.19.3 - Works with the Metanoia game update of December 2026: the overlay
with the range rings works again.
1.20.0 - Realistic stealth, new [Stealth] section: shadows shorten the
distance enemies notice you from instead of making you invisible, moving gives
you away, you stand out against light, and in a fight you can get away into
the dark. Quiet noises carry less far through several walls. New debug line
ShowStealth.
1.20.1 - Crouching makes you harder to notice in the dark.
1.21.0 - Enemies hear your steps from further away the faster you move
(setting StepNoise). The distances in the dark now go by Marie's real speeds.
1.21.1 - A wall between you and an enemy halves the distance they hear your
steps from.
1.22.0 - Stealth is much less touchy. Your steps no longer carry across the
whole level, a wall muffles them far more, two walls or a floor stop them, and
noise alone no longer makes enemies attack. Away from bright light they take
longer to be sure of you.
1.23.0 - Calm enemies no longer spot you from up to 100 m in good light.
Crouching and staying behind something now help in the light too.
1.24.0 - Walls, closed doors and floors now stop every noise you make except
gunshots and explosions. Suppressors count for enemies: guns with a built-in
one (Stetchkin, Welrod, KEK Silenced Revolver Rifle) are no longer heard
across the level, and one you put on gets louder bit by bit as it heats up.
New setting Suppressors.
1.25.0 - A guard who spots you no longer tells the whole squad at once where
you are: only squadmates within 30 m hear the alarm (10 m through walls and
floors). The others come to look when they hear shooting. New setting
AlarmRange.
1.25.1 - Bug fixes:
- Enemy bullets that miss you no longer turn round behind a fence.
- When you shoot through a fence, enemies look at you, not at the fence.
- A squad fighting someone else no longer takes you for its enemy when you
  shoot past it.
- An enemy hit while giving covering fire stays down.
- Enemies throw no more grenades than GrenadesPerEnemy in all, and still throw
  them with RaysPerFrame below 120.
- Guards that can't move no longer block cover for the others.
- A squad no longer gives up its search after one place it can't get to.
- Enemies never get a gun that Exclude forbids for their kind, and none miss
  their second gun after you load another level.
- Switching the mod off in the middle of a level also puts the game's own
  sight range back.
1.25.2 - Enemies find dead bodies only from as far away as in the base game
again (30 m for most). SightRange had stretched that to 100 m too.
1.26.0 - Enemies are much harder to alarm:
- Fixed: Wardens attacked you without having seen you. The game makes every
  Warden a little more suspicious every 24 seconds, out of nothing. On top of
  a squadmate's gunfire that was enough for an attack, even from 100 m away.
  They still get nervous and look around, but no longer when they're
  suspicious already.
- A guard's gunfire only brings squadmates from up to 60 m away (twice
  AlarmRange).
- In good light calm enemies notice you from about 30 m standing, 35 m walking
  and 45 m running (before 30, 40 and 55 m). Nervous and searching ones no
  longer see half as far again there.
1.26.1 - The guns of dead and knocked-out Wardens no longer go on firing by
themselves until they're empty. They just drop, with some rounds left in them.
1.26.2 - The dead drop the guns on their holsters.
1.26.3 - Fixed: after loading a saved game, enemies' second guns hung in the
air. The game puts them back where they were when you saved, but not on their
owners, who walked off or died without them. Now they're back on the holsters:
enemies can draw them again, and the dead drop them.
1.27.0 - Enemies hear you when you fall hard enough to get hurt, and come to
look (setting FallNoise). They no longer hear you jump.
1.28.0 - Works with the Dodge mod's landing roll: rolling out of a hard
landing in time is quieter for enemies.
1.29.0 - Enemies hear the Dodge mod's roll on the ground, as far as sprinting.
1.30.0 - Enemies hear you roll out of a dolphin dive (Dodge mod) from about 10
m.
1.31.0 - Enemies lean round corners standing to their right (30 degrees at
most) and crouch to lean to their left (40 at most). New setting
LeanAngleCrouched.
1.32.0 - Enemies leaning out to their left show much less of themselves: the
gun tilts along with them, so they no longer come nearly all the way out from
behind the corner to use it.
1.33.0 - Enemies leaning out to their right show less of themselves too: the
gun tilts along with them, and they come out no further than they need to see
and shoot.
1.34.0 - Enemies get up from a crouch in about half a second. The game takes
nearly four, so behind low walls they shot into the wall or ducked again
before they were over it. Now they shoot over walls up to about 1.5 m, and
crouch behind taller ones that would show their head.
- Wardens pick cover for their own size.
- Women (the club guards, for example) have no crouch in this game. They no
  longer stand behind low walls as if they were hidden, but look for taller
  cover.
1.34.1 - Now and then an enemy still got up slowly, and stayed up when it
should have crouched. Now it gets up or crouches at the second try.
- Enemies no longer give covering fire from behind a wall they can't shoot
  over from there.
1.34.2 - Enemies no longer take someone of their own faction (or themselves)
for an enemy. In the arena whole squads did, and shot each other.
1.35.0 - Enemies in the arena patrol until they notice you, instead of
standing where they came in. New setting Patrol under [Arena].
1.36.0 - The CIA agent side steps, dives into rolls and jumps in combat.
Nothing hurts him while he rolls. New settings under [CIA Agent].
1.36.1 - The CIA agent gets out of the way when he's hit, also before he
noticed you, minds you looking his way and not only aiming right at him, and
rolls on the run.
1.36.2 - The CIA agent really dodges now. Until now he never did: the mod
misread an answer from the game's engine and took him for someone who is just
getting from one floor to another, all the time.
- When you hit him at his cover he gets back behind it at once.
- Women don't take cover behind low walls any more. That was meant to come
  with 1.34.0, but failed in the same way.
1.37.0 - The CIA agent shoots at you while he side steps. He also jumps aside
to dodge and shoots in the air. While he rolls he can't shoot.
1.38.0 - The CIA agent jumps as high as Marie when he dodges or shoots over
his cover (about 2.7 m, until now 0.5 to 1.2 m), and shoots at you all the way
through the air.
- Being hit no longer makes him flinch while he side steps or jumps. That
  often kept him from shooting in the air.
1.39.0 - The CIA agent only rolls into cover now, to where you can't see him
any more. When he rolled in the open he came up right in front of you.
- Where he dives to is his cover from then on: he takes a breath there and
  fights from it, also when you're close.
- With nothing near to hide behind he side steps, jumps or runs.
1.39.1 - The range rings ([Debug] ShowRangeRings) show their distance where
you look. Until now the numbers were too far left and right to see.
1.40.0 - The CIA agent only jumps when you're within 10 m of him, where you
have to swing your aim up after him. From further away he was easy to hit in
the air. There he side steps or dives into cover now, and goes round low walls
instead of jumping over them.
1.41.0 - When you catch the CIA agent beside his cover he side steps back
behind it, or behind anything else right beside him, and fights on from there.
Until now he often stepped away from it into the open.
1.42.0 - When you catch the CIA agent out in the open, also several metres
from his cover, he doesn't step away from it any more. He side steps toward
the nearest place that hides him from you and runs on behind it. If you come
round it first, he runs on to the next one.
- He only jumps when you're within 5 m of him (until now 10 m), but then
  always, unless there's no room for it (a narrow corridor, a low ceiling).
1.43.0 - The CIA agent fights more. Until now he sat behind his cover most of
the time, because your fire kept him down there like the others.
- Your fire only makes him aim worse now. He looks out again sooner, also
  after a side step or a roll into cover, and uses the time in which you
  reload.
- He comes for you when you hide or reload near him, two out of five of them
  at a time.
- He leaves cover he can't shoot at you from, and fights from closer, also
  with a machine gun.
1.43.1 - The CIA agent shoots more.
- He also shoots at you on his way to cover. His covering fire goes on when he
  can't see you: until now the game often held it back.
- A short look round his corner is enough for a burst, and up close he turns
  his gun after you quicker.
- When he sees you from his cover but can't get a shot off there, he looks for
  another place.
- A squadmate's stray bullet doesn't make him jump aside any more while you're
  far away.
1.43.2 - All enemies give more covering fire. Until now the game held much of
it back while they couldn't see you.
- An enemy with nothing but a wall in front of its gun lets another one do it.
1.43.3 - Enemies shoot sooner when you come back into view. If you had ducked
in the middle of a burst, they took the break after that burst only once they
saw you again.
1.44.0 - Enemies aim better.
- One that stands still turns with you. Until now its gun trailed a metre or
  two behind when you walked or ran round it, and it missed. Changing
  direction still helps you.
- If only your head shows over a wall, they see it and shoot at it. Until now
  they shot at the wall in front of your chest, and if just the part above
  your neck showed they didn't see you at all. Calm enemies can notice it too
  when they're close.
- They hold their fire while a wall is right in front of their own gun. Up
  close they step back from it or walk round it.
- [Aim] Skill hardly changed anything. Now it also sets how wide their bullets
  spread: at 2 half as wide, at 0.5 twice as wide. At 1 (the default) the
  spread is the same as before.
1.44.1 - The CIA agent has no settings any more. He always has his moves, and
he waits about 2 seconds between two dodges (the default was 3).
- Enemies in the arena always patrol, that setting is gone too.
- Four settings under [Aim] are gone and always on now: the game's snipers hit
  where their laser is, enemies aim ahead of you when you run, aim at the
  corner you'd come round, and look where your near misses come from.
1.45.0 - The closer you are, the easier enemies hit you. And how well they
keep up with you when you move depends on their gun: pistols are the easiest
to handle, then SMGs, assault rifles, shotguns, sniper rifles, launchers and
machine guns.
- Right next to them they now hit you even while you run round them. Until now
  they couldn't turn their guns fast enough and didn't fire at all (within
  about 3 m, 5 m when you sprint).
- From further away, running across their line of fire throws their aim off,
  the more the heavier the gun. Snipers used to hit a runner at 50 m nearly as
  well as someone standing there.
- Standing still, you're hit as often as before.
1.46.0 - Enemies aim in two different postures, which you can tell apart from
a distance:
- Elbow out: untrained ones (the Basic ones, partisans, survivors, cultists,
  civilians) raise the elbow of their shooting arm to the side. When they lean
  out to their right, it comes round the corner first.
- Elbows in: trained ones (the CIA agent, Hardcore and Elite ones, bodyguards,
  Wardens, NATO and Soviet soldiers) keep both elbows down at the body.
- Everybody else goes by the gun: elbow out with a straight stock (SKS,
  Mosin-Nagant, old shotguns), elbows in with a pistol grip.
- How well they shoot hasn't changed.
1.47.0 - Three postures instead of two, and guns come up to the eye.
- Untrained enemies show the most of themselves: a shoulder turned to you, the
  elbow of the shooting arm up, the head tilted onto the stock. They carry the
  gun at the hip, and within about 6 m they shoot from there without aiming.
- Soldiers (Polish, Soviet and most others) have their elbows halfway out and
  face you with their chest.
- The best ones (the CIA agent, NATO, Hardcore, Elite and Augmented ones,
  bodyguards, Wardens) keep both elbows down and show the least.
- To aim, they all bring the sights up to the eye. Until now they held their
  guns in front of the chest. If something is in the way up there, like a
  beam, they aim from the chest as before. The heaviest guns always stay
  there.
- With nothing to aim at, soldiers and the best ones hold the gun ready just
  under their eyes.
- Their gun no longer decides how they hold it, only who they are.
- They shoot as well as before. Only when just your head shows over a high
  wall, they hit the top of the wall less often.
1.47.1 - Only the CIA and NATO have the best posture now. Hardcore, Elite and
Augmented enemies, bodyguards and Wardens hold their guns like the other
soldiers.
1.48.0 - Bullets no longer make enemies flinch, and neither do explosions,
fire and gas. They still cry out, but they keep fighting, so shooting first
doesn't stop them from shooting back any more. Only a blow with a melee weapon
makes them flinch. The CIA agent too, even in the middle of a side step or a
jump.
- An enemy who runs with a pistol keeps the shooting arm bent: it was
  stretched out straight at every step.
1.48.1 - Only bullets don't make enemies flinch now. Explosions, fire and gas
do again, as in the base game.
1.49.0 - Enemies with a sword or a bayonet (Iskander, the Impalers) have their
own way of fighting now. They were led like riflemen: they took cover, leaned
round corners, kept their distance and went off to "reload" their swords. Now
they charge, strike, step back, circle you and take turns.
1.50.0 - Enemies with a sword or a bayonet no longer run straight at you from
far away: they come up to you from cover to cover.
1.50.1 - Iskander leaps at you again (Melee Overhaul 1.5.9). He always ran so
close behind you that you never got far enough away for it. When you run from
him and his leap is ready, he slows down now and lets you get away, then he
leaps.
1.50.2 - Iskander sprints a little slower: 8 metres a second, was 9.
1.52.0 - Iskander throws a grenade when you or an NPC he fights is in cover,
and leaps at you when you come out (the leap needs Melee Overhaul 1.5.9). He
has 20 of them and throws one at a time.
- The friendly Iskander sprints at the same speed as the other one.
1.53.0 - Iskander circles you behind his guard while you shoot at him, and
strikes when you have to reload (needs Melee Overhaul 1.5.9).
1.54.0 - Back away from Iskander while you look at him and he throws a grenade
to where you're going. Turn your back on him and run, and he leaps at you
(needs Melee Overhaul 1.5.9). He still throws one at you in cover, too.
1.55.0 - Iskander's grenades go off where they hit, and he throws them lower
and harder. (Other enemies' grenades are as before.)
1.55.1 - Iskander's grenades land where he aims. Some caught on an edge near
him and went off there, and most fell a little short.
1.56.0 - Iskander goes round you while you hold your guard up, and goes in at
once when you swing at him and miss (needs Melee Overhaul 1.5.9).
1.57.0 - Iskander leaps when you're more than 20 metres away (before: 10), and
from nearer he throws a grenade, but only while your gun is empty or being
reloaded (needs Melee Overhaul 1.5.9).
1.57.1 - Iskander leaps from 10 metres again while you aren't looking at him
(needs Melee Overhaul 1.5.9).
1.58.0 - Topielecs and Impalers are blind now and hunt by sound: they run
straight to a noise and attack the place it came from. Every few seconds they
click and find whoever stands close in front of them. When they lose you they
listen, wander about and go back. They no longer use cover or fight as a
squad.
1.58.1 - Topielecs carry an FK COWS instead of a random assault rifle, and no
pistol. They only fire from up close.
1.58.2 - Fixed: enemies never heard you walk, run or sprint, Topielecs
included. Since 1.27.0 the mod took your steps for jumps, which are silent. In
the open they hear you run from about 8 m and sprint from about 20 m again,
Topielecs from 16 and 35 m.
1.58.3 - Topielecs hear silenced shots too, but badly: only from up to 15
metres, not through walls, and not exactly where they came from.
1.58.4 - The Impaler Topielecs carry an FK COWS too, instead of their Mosin
with the bayonet.
1.58.5 - Topielecs hear you jump, from about 20 m. Nobody else does.
1.58.6 - Topielecs hear you reload, from up to 12 m. Nobody else does.
1.58.7 - Topielecs no longer shoot through each other when you're close behind
one of them.
1.58.8 - Topielecs charge at you when you hit them from far away. Until now
they opened fire from there. They run up to 10 m before they shoot, and
bullets that miss them no longer lead them astray.
- They also hold their fire for their own kind behind the noise.
1.58.9 - Topielecs no longer shoot at bullet holes, falling bodies and dropped
things: they only go there and click. A bullet that strikes right next to one
makes it charge at you. They face a noise before they fire at it.
1.59.0 - Iskander no longer loses track of you: once the fight has started he
knows where you are, behind walls and in the dark too. Sneaking up on him
before that works as always.
1.60.0 - Iskander stands still while he shoots his new shotgun (Melee Overhaul
1.5.11).
1.61.0 - Iskander walks slowly while he aims his shotgun, and reloads it in
cover while you're out of his sight (needs Melee Overhaul 1.5.11).
- Heal in front of him and he goes straight in.
1.61.1 - Iskander no longer goes from cover to cover: his sword stops your
bullets anyway (needs Melee Overhaul).
1.61.2 - Iskander throws his grenades from 17 to 25 metres away (before: 8 to
20) and leaps from 26 to 30 (needs Melee Overhaul 1.5.11).
1.61.3 - He throws them from 10 to 25 metres away.
1.62.0 - When you back off to reload, or heal, Iskander backs off into cover
and reloads his shotgun there (needs Melee Overhaul 1.5.11).
1.63.0 - After that he keeps it in his hand: if you come for him he waits
behind his cover and shoots as soon as you show yourself, else he puts it
away and comes out (needs Melee Overhaul 1.5.11).
1.63.1 - Iskander leaps from 26 to 40 metres away (before: 26 to 30).
1.63.2 - Fixed: patrolling enemies in the arena moved their legs as if they
were running, at a walking pace. Now they walk.
1.63.3 - Iskander reloads his shotgun as soon as he's behind his cover, and
picks cover that takes you longer to get to (needs Melee Overhaul 1.5.11).
1.64.0 - Bullets no longer kill enemies at once with a hit to the head or by
shooting off an arm or a leg. A hit to the head does 2 times the damage.
- An enemy who hasn't detected you takes 2 times the damage, or 3 times to the
head.
1.65.0 - Weapon balance: every kind of ammo has one damage, whichever gun
fires it. The stronger the real round, the more it does.
- 12 gauge shells have 9 pellets with 10 damage each, 23x75 shells (KS-23M,
KS-23) 20 pellets with 10 damage each.
- Most rifles and machine guns hit harder, for you and for enemies.
- Revolvers, anti-tank rifles and the Kiln Gun do less.
1.65.1 - Stab Iskander, roll away and run on, and he throws a grenade at once
(needs Melee Overhaul 1.5.14).
