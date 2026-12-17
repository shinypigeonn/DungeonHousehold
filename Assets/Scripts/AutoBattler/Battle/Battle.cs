using System;
using System.Collections.Generic;
using UnityEngine;

namespace AutoBattler
{
    public enum ActionType
    {
        None,
        PhysicalAttack,
        MagicalAttack,
        HealthPotion,
        ManaPotion
    }

    [Serializable]
    public struct TurnAction
    {
        public bool IsPlayer;
        public ActionType Type;
        public bool HasSpell;
        public SpellName SpellUsed;
        public double Amount;
        public double ActorHealthAfter;
        public double ActorMaxHealth;
        public double ActorManaAfter;
        public double ActorMaxMana;
        public double TargetHealthAfter;
        public double TargetMaxHealth;
        public bool KilledTarget;
    }

    /*
     * Battle: Plain C# class that resolves ONE deterministic encounter between a PlayerBattler and an Enemy,
     * recording every round into BattleRound structs for timed visual playback and fast-forwarding.
     */
    public class Battle
    {
        [Serializable]
        public struct BattleRound
        {
            public int StageNumber;
            public string EnemyName;
            public Sprite EnemyIcon;
            public double EnemyMaxHealth;
            public double EnemyMaxMana;
            public int TurnNumber;
            public TurnAction PlayerPotionAction;
            public TurnAction PlayerAction;
            public TurnAction EnemyAction;
            public bool EndBattle;
            public bool PlayerWon;
        }

        [Serializable]
        public struct BattleResult
        {
            public int StageNumber;
            public string EnemyName;
            public bool PlayerWon;
            public int TurnsTaken;
            public double DamageTakenByPlayer;
            public int PotionsUsed;
            public double XPEarned;
            public int GoldEarned;
            public List<BattleRound> Rounds;
        }

        private readonly PlayerBattler BattlePlayer;
        private readonly Enemy BattleEnemy;
        private readonly int StageNumber;

        public int TurnNumber { get; private set; }
        public bool IsBattleOver { get; private set; }
        public bool PlayerWon { get; private set; }

        private double totalDamageTakenByPlayer;
        private int totalPotionsUsed;
        private readonly List<BattleRound> recordedRounds = new List<BattleRound>();

        public Battle(PlayerBattler player, Enemy enemy, int stageNumber)
        {
            BattlePlayer = player;
            BattleEnemy = enemy;
            StageNumber = stageNumber;
            TurnNumber = 0;
            IsBattleOver = false;
            PlayerWon = false;
        }

        /// <summary>
        /// Runs ONE deterministic round and records it into recordedRounds.
        /// Returns true while the battle is still ongoing, false once finished.
        /// </summary>
        public bool StepTurn()
        {
            if (IsBattleOver) return false;

            TurnNumber++;

            BattleRound round = new BattleRound
            {
                StageNumber = StageNumber,
                EnemyName = BattleEnemy.EnemyName,
                EnemyIcon = BattleEnemy.Icon,
                EnemyMaxHealth = BattleEnemy.CurrentMaxHealth,
                EnemyMaxMana = BattleEnemy.CurrentMaxMana,
                TurnNumber = TurnNumber,
                PlayerPotionAction = new TurnAction { Type = ActionType.None },
                PlayerAction = new TurnAction { Type = ActionType.None },
                EnemyAction = new TurnAction { Type = ActionType.None },
                EndBattle = false,
                PlayerWon = false
            };

            // Player auto-uses a potion if below threshold
            if (BattlePlayer.TryAutoUseHealthPotion(out double healed))
            {
                totalPotionsUsed++;
                round.PlayerPotionAction = new TurnAction
                {
                    IsPlayer = true,
                    Type = ActionType.HealthPotion,
                    Amount = healed,
                    ActorHealthAfter = BattlePlayer.CurrentHealth,
                    ActorMaxHealth = BattlePlayer.CurrentMaxHealth,
                    ActorManaAfter = BattlePlayer.CurrentMana,
                    ActorMaxMana = BattlePlayer.CurrentMaxMana,
                    TargetHealthAfter = BattleEnemy.CurrentHealth,
                    TargetMaxHealth = BattleEnemy.CurrentMaxHealth
                };
            }
            else if (BattlePlayer.TryAutoUseManaPotion(out double restored))
            {
                totalPotionsUsed++;
                round.PlayerPotionAction = new TurnAction
                {
                    IsPlayer = true,
                    Type = ActionType.ManaPotion,
                    Amount = restored,
                    ActorHealthAfter = BattlePlayer.CurrentHealth,
                    ActorMaxHealth = BattlePlayer.CurrentMaxHealth,
                    ActorManaAfter = BattlePlayer.CurrentMana,
                    ActorMaxMana = BattlePlayer.CurrentMaxMana,
                    TargetHealthAfter = BattleEnemy.CurrentHealth,
                    TargetMaxHealth = BattleEnemy.CurrentMaxHealth
                };
            }

            // Player attacks Enemy
            var (playerDmg, playerDmgType, playerSpell) = BattlePlayer.PerformAttack(BattleEnemy, TurnNumber);
            bool enemyDied = !BattleEnemy.CheckAlive;

            round.PlayerAction = new TurnAction
            {
                IsPlayer = true,
                Type = playerDmgType == DamageType.MAGICAL ? ActionType.MagicalAttack : ActionType.PhysicalAttack,
                HasSpell = playerSpell.HasValue,
                SpellUsed = playerSpell.GetValueOrDefault(),
                Amount = Math.Abs(playerDmg),
                ActorHealthAfter = BattlePlayer.CurrentHealth,
                ActorMaxHealth = BattlePlayer.CurrentMaxHealth,
                ActorManaAfter = BattlePlayer.CurrentMana,
                ActorMaxMana = BattlePlayer.CurrentMaxMana,
                TargetHealthAfter = BattleEnemy.CurrentHealth,
                TargetMaxHealth = BattleEnemy.CurrentMaxHealth,
                KilledTarget = enemyDied
            };

            if (enemyDied)
            {
                PlayerWon = true;
                IsBattleOver = true;
                round.EndBattle = true;
                round.PlayerWon = true;
                recordedRounds.Add(round);
                return false;
            }

            // Enemy attacks Player
            var (enemyDmg, enemyDmgType, enemySpell) = BattleEnemy.PerformAttack(BattlePlayer, TurnNumber);
            double enemyDmgMagnitude = Math.Abs(enemyDmg);
            totalDamageTakenByPlayer += enemyDmgMagnitude;
            bool playerDied = !BattlePlayer.CheckAlive;

            round.EnemyAction = new TurnAction
            {
                IsPlayer = false,
                Type = enemyDmgType == DamageType.MAGICAL ? ActionType.MagicalAttack : ActionType.PhysicalAttack,
                HasSpell = enemySpell.HasValue,
                SpellUsed = enemySpell.GetValueOrDefault(),
                Amount = enemyDmgMagnitude,
                ActorHealthAfter = BattleEnemy.CurrentHealth,
                ActorMaxHealth = BattleEnemy.CurrentMaxHealth,
                ActorManaAfter = BattleEnemy.CurrentMana,
                ActorMaxMana = BattleEnemy.CurrentMaxMana,
                TargetHealthAfter = BattlePlayer.CurrentHealth,
                TargetMaxHealth = BattlePlayer.CurrentMaxHealth,
                KilledTarget = playerDied
            };

            if (playerDied)
            {
                PlayerWon = false;
                IsBattleOver = true;
                round.EndBattle = true;
                round.PlayerWon = false;
                recordedRounds.Add(round);
                return false;
            }

            recordedRounds.Add(round);
            return true;
        }

        /// <summary>
        /// Runs the entire battle immediately up to maxTurns (prevents infinite stalemate loops)
        /// and returns the full BattleResult + recorded BattleRounds for playback.
        /// </summary>
        public BattleResult RunToCompletion(int maxTurns = 100)
        {
            while (!IsBattleOver && TurnNumber < maxTurns)
            {
                StepTurn();
            }

            if (!IsBattleOver)
            {
                IsBattleOver = true;
                PlayerWon = false;
                if (recordedRounds.Count > 0)
                {
                    BattleRound last = recordedRounds[recordedRounds.Count - 1];
                    last.EndBattle = true;
                    last.PlayerWon = false;
                    recordedRounds[recordedRounds.Count - 1] = last;
                }
            }

            return new BattleResult
            {
                StageNumber = StageNumber,
                EnemyName = BattleEnemy.EnemyName,
                PlayerWon = PlayerWon,
                TurnsTaken = TurnNumber,
                DamageTakenByPlayer = totalDamageTakenByPlayer,
                PotionsUsed = totalPotionsUsed,
                XPEarned = PlayerWon ? BattleEnemy.XPReward : 0.0,
                GoldEarned = PlayerWon ? BattleEnemy.GoldReward : 0,
                Rounds = new List<BattleRound>(recordedRounds)
            };
        }
    }
}