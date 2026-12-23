# Unit Roster Sheet

**Status: draft for Rob to mark up.** Open decisions change nothing in the game until they are settled. Stats live in `game/data/units/units.json`.

## Jobs

Each unit should have one job, something it beats and something that beats it.

| Unit | Job | Should beat | Should lose to | Today |
| --- | --- | --- | --- | --- |
| Grunt | Builds and repairs | Nothing | Everything | Works |
| Cadet | Cheap, fast filler | Lone or exposed units, by numbers | Riflemen, tanks | Works at 50. Close to even with Riflemen for the money. |
| Rifleman | Standard infantry | Cadets, other infantry | Tanks, Gun Towers | Works |
| Guardian | Kills armor | Tanks | Massed Riflemen | Works. Loses a duel with either tank, wins for the same money. Cadets and Riflemen beat him for the money. |
| Rover | Scouts, runs over infantry | Exposed infantry | Guardians, massed fire | Cannot answer when shot (decision 4) |
| Medium Tank | Breaks infantry lines | Infantry | Guardians | Works |
| Heavy Tank | Siege | Almost everything | Guardians, Rocket Towers | Works. Only Guardians beat it for the same money. |
| Commander | Must survive | Nothing | Everything | Works |

## Value for money

| Unit | Cost | Train | Speed | Range | Health per 100 | Damage/s per 100 vs infantry | vs Heavy Tank |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Cadet | 50 | 3 s | 1.12 | 5 m | 70 | 22.2 | 4.4 |
| Rifleman | 100 | 4 s | 1.10 | 6 m | 45 | 17.5 | 3.5 |
| Guardian | 140 | 9 s | 0.90 | 5 m | 89 | 8.7 | 15.3 |
| Medium Tank | 300 | 32 s | 0.85 | 7 m | 100 | 3.0 | 2.3 |
| Heavy Tank | 450 | 45 s | 0.75 | 8 m | 100 | 3.4 | 2.6 |

## Equal-money fights

These run in the real simulation, so range, movement, splash and running people over all count. Each row spends about 2100 materials against the column. The number is the health the winner has left. "Leans" means the side the player controls can win either way. The enemy never retreats here, and five Heavy Tanks cost slightly more than the budget.

| | Cadet x42 | Rifleman x21 | Guardian x15 | Medium Tank x7 | Heavy Tank x5 |
| --- | --- | --- | --- | --- | --- |
| Cadet | - | even | **wins** 47% | loses 53% | loses 91% |
| Rifleman | even | - | **wins** 16% | loses 62% | loses 92% |
| Guardian | loses 47% | loses 16% | - | **wins** 40% | **wins** 22% |
| Medium Tank | **wins** 53% | **wins** 62% | loses 40% | - | loses 48% |
| Heavy Tank | **wins** 91% | **wins** 92% | loses 22% | **wins** 48% | - |

These fights are in the open, with both sides kneeling and without cover. Kneeling moved three of them. If nobody kneels, Cadets beat Riflemen by 18%, Riflemen lean to a 10% loss against Guardians, and Cadets beat Guardians by 42%. Fights with tanks are the same either way, because their shells ignore it and they never kneel.

The enemy kneels by itself and the player's men only on order, so forgetting it costs something. These are the player's fights, plus for a win and minus for a loss:

| Player against enemy | Kneeling | Standing |
| --- | ---: | ---: |
| Cadet against Cadet | +16% | +6% |
| Cadet against Rifleman | +13% | +10% |
| Cadet against Guardian | +50% | +49% |
| Rifleman against Cadet | +8% | -12% |
| Rifleman against Rifleman | -10% | -15% |
| Rifleman against Guardian | +24% | +5% |

Rerun after any stat change:

```powershell
dotnet run --project tests/SimulationSmoke/SimulationSmoke.csproj -- --roster
```

## Rules of thumb

Starting points to argue with.

- A counter should win an equal-money fight with roughly 30 to 60% of its health left. Less feels random. More feels hopeless.
- Units that are not counters to each other should land near even.
- Every trainable unit needs at least one fight or one task where it is the best buy.
- Change one number at a time, rerun the fights, then play it. Playing decides.

## Decisions

1. **Names: settled.** The Cadet is the low-cost, low-damage soldier. The Grunt stays the builder.
2. **Cadet price: set to 50.** He is even with Riflemen and beats Guardians for the same money. He still takes 3 seconds to train, so a Barracks turns out Riflemen faster per material spent.
3. **Guardian against Heavy Tanks: set.** Rob's target is that a Heavy Tank beats one Guardian, and Guardians are still very effective against it. Its energy resistance is now -0.75. Only Guardians deal energy damage, so nothing else changed. One Guardian loses with the tank at 62% health, two nearly kill it, and three win with about 45% left. Three Guardians cost 420 and the tank costs 450. A simulation test holds the one and three Guardian results.
4. **Rover under fire.** It has no gun, so it sits still when shot. It could drive away, or run the shooter over if they are infantry.
5. **Tank blast size.** Everyone whose center is inside the radius takes full damage. Friendly troops are hit too. The Heavy Tank's radius is 2 m and the Medium Tank's is 1 m, but soldiers in formation stand 2.17 m apart, so either shell hits one soldier in a tidy squad. A Heavy Tank shell hits nine soldiers bunched 1.25 m apart. At 2.5 m it hits five in formation, but three Guardians then barely win and equal money loses again. Suggested: keep it for now. If tanks need more punch, try 3 m with damage fading toward the edge, then retune decision 3. Not tested. Tank shells now draw an explosion whose ring marks the edge of the damage. Rocket Tower and Artillery Battery shells do not have one yet.
6. **Guardian against Riflemen.** The Guardian does not kneel, so kneeling Riflemen now beat him for the same money (16%) where it used to be close. That fits his job, and explosions or a few Riflemen of his own cover the gap. If he feels too weak in play, a `kneel_miss_chance` of 0.10 to 0.15 brings that fight back to even.
