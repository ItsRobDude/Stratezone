# Stratezone handoff · 2026-12-24

## Stopping point

Branch `codex/track-a3-hub-exit` builds on the Hub exit work in `6fa3618`. Start with [AGENTS.md](AGENTS.md) and the [mission model review](docs/3d-presentation-plan.md#reviewing-mission-models). The active infantry are in [infantry_rts](art/units/infantry_rts/README.md). The separate industrial Rifleman is a comparison study used by the art checker.

- First Landing has a meadow, forest and rock obstacles, and terrain-owned ore pits. The simulation defines passability. In the map editor use **F5**, **P**, then Shift-click two points to inspect clearance and routes. Building outlines, movement radii, Hub departures and occupied spawn locations have regression coverage.
- Level 2 has 3D ground built from its map data. Ground steeper than 30° cannot be walked on and steeper than 8° cannot be built on. Units, buildings, fog and clicks follow the hills. First Landing stays flat and looks exactly as before.
- Level 2 has its pine forest: 86 woods around the edges, along the lake and on the clifftop, small pines on the cliffs and rushes at the water. A map's `biome` picks [what grows](art/props/meadow/README.md#what-grows-where). Rob likes the look.
- Level 2 has 67 more rocks: around the island, along the shore, in the woods and five small islands in the lake. They are `rocks` regions in the map data, so they block the way and give 40% cover, also on the island. Smaller touches are lily pads, logs, stumps and stones around the wells. Level 2 follows the [picture Rob chose](art/maps/wells_at_the_ridge/reference.jpg). The [Track D status](docs/3d-presentation-plan.md#track-d-elevation-smooth-hills) lists what is built.
- Level 2 has [real bridges](art/props/bridge/README.md), whole and collapsed. A right-click walks onto one and Ctrl + right-click shoots at it. When it falls, whoever stands on it dies, and it opens again only when a Grunt has repaired it fully. Nothing on screen tells the player about Ctrl yet.
- The island well is within Pylon reach. With the Power Plant beside the Hub it takes three Pylons, straight along the west bridge.
- Both factions use the 3D infantry, vehicles and buildings. The Cadet wears blue-gray digital camouflage. Enemy uniforms lean red throughout. Vehicles animate their wheels or tracks, with turret motion on the tanks and a scanning Rover radar.
- All five infantry runs follow distance traveled. Riflemen shoulder the rifle, Cadets use a two-handed grip, Guardians brace the cannon and Commanders fire a pistol one-handed. Animation follows confirmed shots. The Grunt remains unarmed. He welds during actual repair progress and acknowledges a successful instant placement with one pass when stationary.
- The Commander’s free elbow flipped twice per step cycle. The corrected elbow direction and 3 cm of extra belt clearance brought the largest forearm turn from 119.8° to 13.0° per frame at 60 Hz. His pistol clips are unchanged. There is still slight forearm contact with the armor at idle and for the first two transition frames. Check motion through the transitions, even when individual poses pass.
- All infantry have death animations. Bodies fade after a while and the blood stays. Tank shots have a flash, a flying shell and a blast, and tanks no longer spin on the way to a fight.
- Buildings, tanks and the Rover show [how badly they are hurt](docs/3d-presentation-plan.md#damage-and-destruction): scorch marks below 75% health, smoke below 50%, fire below 25%. Then they blow up and leave rubble or a burnt wreck. The newest 20 of those stay for the rest of the mission. Repair takes the damage back. Moving vehicles raise dust. It is only a picture, the simulation did not change.
- Guns, explosions, engines, footsteps, fire, welding, buttons and the background have [sound](docs/sound-effects.md), all made with ElevenLabs. Rob picked the rifle and both clicks from tests. After his notes on the first film, tank guns, engines, steps and collapses were redone. He liked the second film: “sounds and looks great buddy”. An Astra review then found 13 things in the sound and tank work. All were real, twelve are fixed with a test or a dry run each, and one was a wrong sentence in the docs. Nothing in the black fog can be heard. There is no volume setting.
- Both missions use the standard [enemy doctrine](docs/system-contracts.md#campaign-decisions). First Landing keeps its growing attacks and wall guards. Wells at the Ridge sends pairs, keeps a defender home and can recover its income and both wall anchors. Closing the east bridge still denies island mining but leaves the mainland flanks open. The enemy must discover buildings, including the Hub, and can scout beyond an empty approach. Hidden construction no longer starts the early pressure clock.
- Enemy [construction and power](docs/system-contracts.md#enemy-construction-and-power) can shift a blocked Barracks or Power Plant and build a new Pylon line. Once the home well runs out on Wells at the Ridge, a spare soldier can check the western well. If it is free and profitable the enemy pays its way there one link at a time. First Landing keeps its original contest.
- Enemy [bridge decisions](docs/system-contracts.md#bridge--map-object-system) use reachable banks, known threats and the cost of a real repair. Spare troops can clear a bank. A Grunt can reopen a route to a profitable well or an otherwise cut-off target while attacks take the long way around. The player can still deny the island by holding it or driving off the worker.
- When its base is raided, the Level 1 enemy trains a Cadet every 15 seconds until it can win. The numbers are doctrine data.
- Troops join in when a tank or Cadets come out of a destroyed building. After a fight the player's men stay where they are. Enemies who were lured out wait 15 seconds (`lured_wait_seconds`), then go home, on both levels.
- The Commander reads the briefings and a dispatcher calls out the warnings, see [voice lines](docs/voice-lines.md). Every screen shows the same ground, and the interface grows with it but never past what fits the window.
- Idle troops fight back and nearby friends help. Red building spots say why. Pylon links, Power Plant radius and the First Landing layout were reworked. Unit jobs and matchups are in [unit-roster](docs/unit-roster.md).
- The player's men kneel only when told to, with **K** or the button, and then hold their ground until the next order. The enemy's kneel by themselves after `kneel_delay_seconds`, a doctrine number that a mission can override (2 on both levels). Nobody looks for cover on his own, the enemy included. Cover works on both sides and on every map. Missed shots are dice with a memory. The rules are in [system contracts](docs/system-contracts.md#combat-system), the numbers in `game/data/combat/combat_rules.json`. Every existing `rocks` region gives 40% cover. Try it in the [cover study](game/scenes/studies/CoverStudy.tscn).
- The [crowd test](docs/engineering-standards.md#crowd-test) measures up to 330 fighting units. On an old six-core laptop every frame of the 330-unit fight stays above 60 fps since the speed fixes. `ShortcutSmoke.cs` checks each shortcut in the simulation against the slow way of doing it. One run can be 30% off because the PC itself was busy. Sound and tank shells looked that slow at first, but three runs each side by side with `b3ec51d` showed no difference. Compare that way before looking for a cause.

## Next session

1. **Enemy adaptation to observed losses.** Keep [Rob’s campaign direction](docs/content-roadmap.md#enemy-doctrine-direction) in view. Difficulty tuning follows, then [lighting and water](docs/3d-presentation-plan.md#from-here-rob-2026-12-23). Rob would make the music with Adobe Firefly. Its terms for games still need checking. The second damage pass for broken parts on the Hub, Barracks and Power Plant is still unscheduled.
2. **Let height matter.** High ground does not shoot or see farther yet (steps D4 and D5 in [Track D](docs/3d-presentation-plan.md#track-d-elevation-smooth-hills)). The F5 editor keeps hills and roads when it saves, but cannot show or edit them.
3. **More maps.** Rob brings references, AI pictures or real places, and leaves the layout to us. [Maps from a picture](docs/engineering-standards.md#maps-from-a-picture) is the way to do it, with a tracing tool and [map photos](docs/engineering-standards.md#map-photos). Suggested to him, not confirmed: a scenery theme (snow, desert and so on) that swaps the look. The ground colors are still written for a green meadow. New sceneries wait until Level 2 is finished.
4. **Listen for Rob's impressions.** Nothing waits for a playtest. He has played First Landing twice and won both times. Open: is it hard enough, do his men end up too scattered, is picking off defenders by luring them too easy, are the voices loud enough, and do Guardians feel too weak against Riflemen (decision 6 in the [unit roster](docs/unit-roster.md)). He has not played with the kneel order yet: is **K** handy, and is it right that kneeling men do not chase?
5. **Still slow, but rare:** ordering about 165 units at once plans every path in one simulation step, about 7 ms on the desktop. Spread that over a few steps if large armies become normal. Attackers in a wave (`FindEnemyPriorityUnit`) and towers still look at every unit, which only matters with big waves.
6. **Next steps for cover:** buildings blocking shots, and enemies who go to cover by themselves. Rob wants the second one but is not sure how good they should be at it on each level. Neither is started. Prone is not decided. Hold Position is planned with the other commands in [Track B](docs/3d-presentation-plan.md#track-b-controls-and-hotkeys-overhaul).

A "Handle is not initialized" error showed up in an in-game check once. On 2026-12-23 a First Landing map photo run ended in a C# exception, perhaps the same one, but its text was not kept. About 170 more runs and random mouse and key input did not bring it back. Save the whole log of every failed check.

The headless smoke run also fails now and then, about 1 to 3 times in 100, with a leaked `DummyTexture` when it quits. It does so without the sound code too. Run it again before looking further.

Keep the simulation authoritative for death, targeting, visibility and path clearance. A real Steam Deck run and freely rotating the camera remain open.

## Verification and assets

Windows validation used Blender 5.3.1, Godot .NET 4.7.2 and its C# SDK. Run from the repository root with the runtime GLBs present and imported.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File plugins/stratezone-mission-steward/scripts/validate_stratezone.ps1
foreach ($check in 'rifleman_action','cadet_guardian_actions','commander_grunt_actions','cover','mission_hud','dispatcher','high_ground','bridges','damage','tank_shells','sounds') {
    pwsh -NoProfile -File tools/godot.ps1 -Check -Headless -Script "res://../tools/verify_$check.gd"
}
```

The [infantry README](art/units/infantry_rts/README.md) covers baking and rerunning the captures. On the original workstation the latest comparison is in `artifacts/commander-elbow/` and the pathing review is in `artifacts/first-landing-integration/`. These are local evidence. Keep raw animation packs, screenshots and capture frames local. Follow the [LFS fetch policy](docs/engineering-standards.md#large-files-git-lfs) and fetch only the Blender sources needed for edits.

## Rob’s feedback

- 2026-12-21, on the corrected Commander run — “That looks a lot better, buddy.”
- 2026-12-21, on this push — “But let's also keep in mind the bandwidth usage limits and stuff like that and how restrictive GitHub can be on large files, etc. And try to make it as painless on our account as we can.”
- 2026-12-22, after playing First Landing again — “I played it and I mean it feels pretty good to me, I just think i'm too aware of what will happen to lose or struggle.”
- 2026-12-22, on men after a fight — “dont make them all walk back after every fight, they should just end up where they end up”. On lured enemies — “they should be vulnerable where the player is but not totally stupid”
- 2026-12-22, on kneeling — “the enemy should get the auto-kneel or auto-cover treatment of course but how well it uses it i think should probably depend on players level or progress idk. the player should need to manually do those things.”
- 2026-12-22, on maps — “at least have a formula or repeatable way of laying out the maps.” “I'm also okay if we do hand sculpt all the maps, but I was wanting some different biomes or sceneries”
- 2026-12-22, on who lays out maps — “I will definitely find references for us to work based off of, whether it's having an AI generate them or picking actual real life places.” “If I use the map editor, it has to be really easy and intuitive, because I'm not going to hand sculpt it. So I'll probably leave most of that up to you guys or a generator.”
- 2026-12-23, on the Level 2 pictures — “third one looks good but I'd also like a road that goes up those cliffs too.”
- 2026-12-23, on what comes first in Level 2 — “we can add the trees and bridges and stuff after/later but lets start the lay of the land properly next.”
- 2026-12-23, on the Level 2 forest — “yeah it looks good lets commit and start on the bridges”
- 2026-12-23, on the three bridge rules — “yeah change all three and commit the bridges. maybe control+right click to shoot the bridge”
- 2026-12-23, on damage — “I'm going to want some damage effects, like buildings that look partially destroyed, half destroyed, mostly destroyed, before they actually get wrecked and disappear.” “Maybe for tanks too, but not infantry.”
- 2026-12-23, on wrecks — “should we leave broken tanks on the battlefield when they die? they look neat and sorta add warfare vibes” and then “yeah make the wrecks and rubble stay as per your suggestion”
- 2026-12-23, on what to do after the plan — “yeah commit it and start on the damage effects”
- 2026-12-23, on playtests — “don't make my playtest a hard blocker. The gameplay hasn't changed dramatically, other than the kneeling pose and the cover system.”
- 2026-12-23, on the test sounds — “rifle sound 1 is better. The individual shots sound good. The more rapid fire also sounds good. As far as click noises, I like the click noises from number 2 for something that's more analog. I also like the click noises from number 4 if we need like a digital feedback on a different screen”
- 2026-12-23, on the first battle film — “Okay, that seemed better.” The tanks “sound like one moving vehicle”, some were “just spinning around for a moment before they start shooting”, and “when I do see the tank shooting, they're quiet and they blend in with the gunfire, and it's not a visual spectacle.” On footsteps and collapses: “We should probably use that good old pitch change technique”
