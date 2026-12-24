# Wells at the Ridge Playtest Notes

Date: 2026-05-11

The original route checks below are from May. The December comparison measures the first campaign balance pass. Hands-on balance feedback is still open.

## Campaign pressure comparison

On 2026-12-24 the [pressure report](engineering-standards.md#campaign-pressure) replayed five openings on First Landing and nine on the Ridge across five seeds per map. The same report ran on `993690a` and the tuned simulation, 70 runs each. These are scripted defenses. They measure how long the player has to act and which positions are exposed. They cannot measure win rates or how the timing feels to a person.

The Ridge keeps its two-soldier attacks and closer attention to Extractors. The first regular attack can leave at 155 seconds, down from 180. The production cooldown fell from 32 to 26 seconds. A normal army now favors two Riflemen, one Cadet and one Guardian after the paid retrofit. This gives a Guardian an escort more often. Regroup time rose from 18 to 36 seconds so that a one-soldier probe or a quick loss still leaves time to respond. It starts when the last attacker dies or stands down. Travel, training and other orders can add time.

| Scripted defense | Before, authored seed | Tuned, authored seed | Tuned, five seeds |
| --- | --- | --- | --- |
| First Landing, two extra Riflemen | Commander lost at 9:41 | 12:06 | 12:06 in all five |
| First Landing, three extra Riflemen | 13:22 | Still active at 15:00 | Active in all five |
| Ridge, two extra Riflemen | 9:42 | 8:36 | 8:12 to 8:36 |
| Ridge, three extra Riflemen | 11:00 | 8:59 | 8:59 to 10:02 |
| Ridge, three at home and three at the well | 10:08 | Still active at 15:00 | Three losses at 14:06, two active |
| Ridge, only a Rocket Tower added to the defenses | Still active at 15:00 | 13:26 | Two losses at 13:26, three active |

The six-unit defense held every building until at least 13:45. A player who rushed the island and left the Extractor exposed took the first hit at 1:27 in all five runs. Even when the Commander survived that opening, the player lost all six buildings. In a hands-on pass, check whether the player sees the need to protect the power line early enough and has time to repair or reinforce between attacks.

## Rebuild Direction

- The ridge version is being treated as a disposable systems testbed rather than a demo-quality map.
- Mission 2 is rebuilt around a central island well, with player and enemy approaches controlled by destructible bridges.
- Current smoke coverage proves bridge state truth at the simulation layer: intact bridges allow crossing, collapsed bridges block crossing, Grunts can repair/rebuild the route, and enemy dispatch does not blindly route through a broken crossing.
- Neutral Repair Platform, Med Hall, and Logistics / Repair Pad remain cut from this bridge pass.

## Current Route Evidence

- Mission start pattern is `player_places_colony_hub`; smoke coverage loads the Level 2 mission and proves the player-placed Hub route can create a legal base start.
- Safe base deployment is covered by the Level 2 route smoke: Colony Hub, Power Plant, first Extractor, and Barracks can all be placed and powered from the starting clearing.
- First Extractor/Barracks route is covered by deterministic simulation checks using the current 1350 starting materials.
- Pylon chain to the island well is covered by the Level 2 route smoke; the enemy does not instantly own the central island well, and the player can establish a powered corridor to contest it.
- Bridgehead rebuild proof covers the enemy restoring useful defensive power and a Defense Tower during a breach while skipping forward expansion Pylon churn.
- Assault route pressure is represented by enemy wall/power markers and smoke checks for power-dependent route state; true hands-on wall assault feel still needs a manual pass.
- Patrols start at 45 seconds with a 38-second interval. The first regular attack can now leave at 155 seconds. No hidden-plan warning appears on the HUD.
- The first base-building pressure trigger watches Barracks and first Extractor, waits at least 75 seconds, coalesces for 30 seconds, cools down for 120 seconds, and fires once with a 1-unit group.

## Guardian Retrofit Evidence

- Guardian production remains gated by `barracks_upgrade_guardian_retrofit`.
- Current retrofit tuning is cost 350, duration 25 seconds, 2 required Grunts, and required Grunt range 10.
- Smoke coverage proves the player route can train the second Grunt, start the retrofit, complete it while powered, then queue and produce a Guardian.
- Smoke coverage also proves enemy Guardian production must complete the same retrofit gate before producing Guardians.
- No cost/duration/resource tuning was changed in this pass because the deterministic route is currently viable; feel tuning should wait for a hands-on Level 2 playtest.

## Readability Added

- Level 2 now declares retry, tactical-note, and sparse map-callout localization keys.
- Callouts are limited to player-useful map anchors: start well and central island well.
- These presentation fields intentionally do not announce hidden enemy plans.

## Manual Check Status

- A true human manual Level 2 run was not performed from this terminal session.
- Current confidence comes from deterministic smoke route coverage, content validation, C# build validation, and headless scene loading.
- The next hands-on pass should specifically watch whether the island well reads as a meaningful contest, whether bridge collapse/repair pacing creates tension without soft-locking the mission, and whether the player has enough time to choose between expanding, walling, attacking, repairing, or retrofitting before the enemy pressure curve collapses into one obvious answer.

## Remaining Risks

- Guardian Retrofit may still feel mandatory once enemy armor and wall pressure are played in real time.
- North/south scouting value is data-authored but not yet feel-proven by human play.
- Wall-route assault readability still depends on visual clarity and player discovery, not just route legality.
- Bridge art/readability will be greybox at first, so the first hands-on run must judge whether the crossing state is understandable before final terrain art exists.
- Restart/quit/readability UI is intentionally minimal and should be rechecked once Level 2 is played in-editor.
- Cadets are currently cheaper emergency bodies, not a proven cost-efficiency choice against Riflemen; the next hands-on pass should watch whether they feel useful or merely like filler.
- Hub-released Medium Tanks fire immediately with friendly-fire AOE. If playtests show the released tank routinely wrecks surviving friendly troops at the wreck site, lower `unit_medium_tank.area_radius` from 1.0 to 0.5 before adding cooldown or grace-window mechanics.
