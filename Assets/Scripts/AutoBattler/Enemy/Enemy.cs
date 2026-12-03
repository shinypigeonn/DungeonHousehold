using UnityEngine;

namespace AutoBattler
{
    /*
     * Enemy: A deterministic opponent spawned for a specific Adventure stage.
     * Inherits core stats and damage handling from Battler.
     * Adds stage-based scaling, rewards, and simple deterministic attack patterns.
     */
    public class Enemy : Battler
    {
        // --- Identity & Rewards ---
        // OUTLINE - Properties to add:
        // - EnemyName (string)
        // - PreferredDamageType (DamageType: PHYSICAL or MAGICAL)
        // - XPReward (double)
        // - GoldReward (int)
        // - GearWearInflicted (int): optional durability damage dealt to player gear

        void Start()
        {
            
        }

        void Update()
        {
            
        }

        // --- Deterministic Setup ---
        // OUTLINE:
        // - public void InitializeForStage(int stageNumber, double difficultyMultiplier)
        //       Sets Level = stageNumber, scales MaxHealth, BaseAttack, BaseDefense, etc.
        //       using a deterministic formula (or AnimationCurve) so the Utility AI can predict
        //       how tough stage N will be.
        //       (Note: If you want slight variation while staying deterministic for the AI,
        //        use a seeded System.Random based on stageNumber / expeditionSeed rather than UnityEngine.Random!)

        // --- Combat Behavior ---
        // OUTLINE:
        // - public override DamageType DecideAttackType(int turnNumber)
        //       Simple predictable pattern, e.g., always PreferredDamageType, or cast MAGICAL every 3rd turn.

        // - protected override void OnDeath()
        //       Calls base.OnDeath() and notifies Battle / BattleManager to award XPReward & GoldReward.
    }
}