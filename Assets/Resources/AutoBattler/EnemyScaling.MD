# AutoBattler Enemy Scaling (Stages 1–50)

Each enemy unlocks at its `MinStage` (~every 3 stages across 1–50).
- **Stage 1** only has **Blue Slime** eligible so a fresh Level 1 player is practically guaranteed to win their first fight.
- **Debut stages** (`stage == MinStage`) always showcase the newly unlocked enemy at its exact SO base stats (`1.0x`).
- **Intermediate stages** randomly roll from the newest unlocked tiers (using a seeded RNG per expedition so `SimulateAdventure()` stays accurate for the Utility AI) and scale earlier enemies up along `BattleManager`'s `DifficultyCurve`.
- **Physical** enemies favor HP/Attack/Defense with a high `SpellTurnInterval` (`0`, `4`, or `5`); **Magical** enemies favor Mana/MagAttack/MagDefense with a low `SpellTurnInterval` (`1` or `2`).

| Tier | Asset | Enemy Name | Type | MinStage | BaseHP | BaseMP | BaseAtk | BaseMagAtk | BaseDef | BaseMagDef | SpellInterval | XP | Gold |
|---:|---|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| 1 | `Slime` | Blue Slime | Physical | 1 | 7 | 4 | 2 | 1 | 1 | 1 | 0 | 10 | 5 |
| 2 | `Bat` | Bat | Physical | 2 | 14 | 6 | 3 | 1.5 | 1.5 | 1 | 5 | 18 | 9 |
| 3 | `Rat` | Rat | Magical | 5 | 26 | 20 | 3 | 6 | 2 | 4 | 2 | 55 | 20 |
| 4 | `Boar` | Wild Boar | Physical | 8 | 52 | 16 | 11 | 4 | 6 | 3 | 0 | 110 | 35 |
| 5 | `Skeleton` | Skeleton | Physical | 11 | 72 | 24 | 15 | 6 | 8 | 5 | 5 | 180 | 55 |
| 6 | `Goblin` | Goblin | Physical | 14 | 92 | 30 | 19 | 8 | 10 | 6 | 4 | 260 | 75 |
| 7 | `Ghost` | Ghost | Magical | 17 | 96 | 68 | 10 | 22 | 7 | 13 | 2 | 350 | 100 |
| 8 | `GiantMantis` | Giant Mantis | Physical | 20 | 136 | 40 | 28 | 11 | 14 | 9 | 5 | 460 | 130 |
| 9 | `Orc` | Orc | Physical | 24 | 170 | 48 | 34 | 14 | 18 | 11 | 4 | 620 | 170 |
| 10 | `ShadowMage` | Shadow Mage | Magical | 27 | 160 | 115 | 16 | 37 | 12 | 22 | 1 | 760 | 210 |
| 11 | `DevilHound` | Devil Hound | Magical | 30 | 185 | 128 | 22 | 42 | 15 | 24 | 2 | 920 | 255 |
| 12 | `Yeti` | Yeti | Physical | 34 | 255 | 68 | 49 | 20 | 26 | 16 | 5 | 1150 | 315 |
| 13 | `Vampire` | Vampire | Magical | 37 | 235 | 160 | 26 | 53 | 19 | 31 | 1 | 1350 | 370 |
| 14 | `DemonKnight` | Demon Knight | Physical | 41 | 315 | 90 | 60 | 28 | 33 | 22 | 4 | 1650 | 450 |
| 15 | `Dragon` | Dragon | Magical | 45 | 330 | 200 | 40 | 66 | 28 | 38 | 2 | 2000 | 550 |
| 16 | `ReaperOverloard` | Reaper Overlord | Magical | 48 | 360 | 230 | 42 | 72 | 30 | 42 | 1 | 2400 | 650 |
