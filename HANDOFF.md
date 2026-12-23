# Stratezone handoff · 2026-12-23

## Stopping point

Branch `codex/track-a3-hub-exit` builds on the Hub exit work in `6fa3618`. Start with [AGENTS.md](AGENTS.md) and the [mission model review](docs/3d-presentation-plan.md#reviewing-mission-models). The active infantry are in [infantry_rts](art/units/infantry_rts/README.md). The separate industrial Rifleman is a comparison study used by the art checker.

- First Landing has a meadow, forest and rock obstacles, and terrain-owned ore pits. The simulation defines passability. In the map editor use **F5**, **P**, then Shift-click two points to inspect clearance and routes. Building outlines, movement radii, Hub departures and occupied spawn locations have regression coverage.
- Both factions use the 3D infantry, vehicles and buildings. The Cadet wears blue-gray digital camouflage. Enemy uniforms lean red throughout. Vehicles animate their wheels or tracks, with turret motion on the tanks and a scanning Rover radar.
- All five infantry runs follow distance traveled. Riflemen shoulder the rifle, Cadets use a two-handed grip, Guardians brace the cannon and Commanders fire a pistol one-handed. Animation follows confirmed shots. The Grunt remains unarmed. He welds during actual repair progress and acknowledges a successful instant placement with one pass when stationary.
- The Commander’s free elbow flipped twice per step cycle. The corrected elbow direction and 3 cm of extra belt clearance brought the largest forearm turn from 119.8° to 13.0° per frame at 60 Hz. His pistol clips are unchanged. There is still slight forearm contact with the armor at idle and for the first two transition frames. Check motion through the transitions, even when individual poses pass.
- All infantry have death animations. Bodies fade after a while and the blood stays. Tank shells burst where they land.
- The Level 1 enemy sends growing attacks, defends its buildings, posts wall guards and starts mining only when a player could have. Its behavior is data in `game/data/ai/enemy_doctrines.json`, see [system contracts](docs/system-contracts.md). Level 2 still uses the older behavior.
- When its base is raided, the Level 1 enemy trains a Cadet every 15 seconds until it can win. The numbers are doctrine data.
- Troops join in when a tank or Cadets come out of a destroyed building. After a fight the player's men stay where they are. Enemies who were lured out wait 15 seconds (`lured_wait_seconds`), then go home, on both levels.
- The Commander reads the briefings and a dispatcher calls out the warnings, see [voice lines](docs/voice-lines.md). Every screen shows the same ground, and the interface grows with it but never past what fits the window.
- Idle troops fight back and nearby friends help. Red building spots say why. Pylon links, Power Plant radius and the First Landing layout were reworked. Unit jobs and matchups are in [unit-roster](docs/unit-roster.md).
- The player's men kneel only when told to, with **K** or the button, and then hold their ground until the next order. The enemy's kneel by themselves after `kneel_delay_seconds`, a doctrine number that a mission can override (2 on both levels). Nobody looks for cover on his own, the enemy included. Cover works on both sides and on every map. Missed shots are dice with a memory. The rules are in [system contracts](docs/system-contracts.md#combat-system), the numbers in `game/data/combat/combat_rules.json`. Every existing `rocks` region gives 40% cover. Try it in the [cover study](game/scenes/studies/CoverStudy.tscn).
- The [crowd test](docs/engineering-standards.md#crowd-test) measures up to 330 fighting units. On an old six-core laptop every frame of the 330-unit fight stays above 60 fps since the speed fixes. `ShortcutSmoke.cs` checks each shortcut in the simulation against the slow way of doing it.

## Next session

1. **Hills for Level 2.** Not started. Rob said to wait on 2026-12-23, so ask before building. He has picked the [picture Level 2 should look like](art/maps/wells_at_the_ridge/reference.jpg) and wants a road up its cliffs. The suggested route is in the [mockup review](docs/3d-presentation-plan.md#mockup-review-wells-at-the-ridge), item 6, and he has not confirmed it. The work is Track D in the [3D plan](docs/3d-presentation-plan.md#track-d-elevation-smooth-hills). Its simulation part comes first: the height field, hill shapes in map data and the F5 editor, slopes too steep to climb, and height changing weapon range and sight. It can be played in 2D with contour lines. Level 2 has no 3D ground yet, because `MissionMeadow` and its shader are written for First Landing.
2. **How maps get made.** Rob wants different sceneries and a repeatable way to lay out maps. He will not draw maps in the editor. He brings references, AI pictures or real places, and leaves the layout to us or a generator. Suggested to him, not confirmed: the layout as shapes in map data, and a scenery theme (snow, desert and so on) that swaps the look. See the [idea pile](docs/idea-pile.md#missions-and-maps). Today only First Landing has 3D ground, its ground colors are written for that one map, and height is not built yet (Track D in the [3D plan](docs/3d-presentation-plan.md#track-d-elevation-smooth-hills)).
3. **Listen for Rob's impressions.** He has played First Landing twice and won both times. Open: is it hard enough, do his men end up too scattered, is picking off defenders by luring them too easy, are the voices loud enough, and do Guardians feel too weak against Riflemen (decision 6 in the [unit roster](docs/unit-roster.md)). He has not played with the kneel order yet: is **K** handy, and is it right that kneeling men do not chase?
4. **Still slow, but rare:** ordering about 165 units at once plans every path in one simulation step, about 7 ms on the desktop. Spread that over a few steps if large armies become normal. Attackers in a wave (`FindEnemyPriorityUnit`) and towers still look at every unit, which only matters with big waves.
5. **Next steps for cover:** buildings blocking shots, and enemies who go to cover by themselves. Rob wants the second one but is not sure how good they should be at it on each level. Neither is started. Prone is not decided. Hold Position is planned with the other commands in [Track B](docs/3d-presentation-plan.md#track-b-controls-and-hotkeys-overhaul).

A "Handle is not initialized" error showed up in an in-game check once. Nobody found the cause and it has not come back.

Keep the simulation authoritative for death, targeting, visibility and path clearance. A real Steam Deck run, freely rotating the camera and terrain height presentation remain open.

## Verification and assets

Windows validation used Blender 5.3.1, Godot .NET 4.7.2 and the pinned 4.7.0 C# SDK. Run from the repository root with the runtime GLBs present and imported.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File plugins/stratezone-mission-steward/scripts/validate_stratezone.ps1
foreach ($check in 'rifleman_action','cadet_guardian_actions','commander_grunt_actions','cover','mission_hud','dispatcher') {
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
