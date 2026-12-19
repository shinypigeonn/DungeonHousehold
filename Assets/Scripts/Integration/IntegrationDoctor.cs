using System.Text;
using UnityEngine;
using DungeonHousehold.Advisor.Data;
using DungeonHousehold.Loop;
using DungeonHousehold.Loop.Data;

namespace DungeonHousehold.Integration
{
    /// <summary>
    /// "Why isn't my hero winning / levelling?" in one click.
    /// Add it to any GameObject, press Play (it runs on Start) or use the context menu on the component.
    /// It reports: which component provides every interface (mock vs real), how many heroes exist, the hero's stats,
    /// and a DRY RUN of every dungeon tier (with and without rations) using the real combat code.
    /// Nothing is applied to the real hero, gold or time.
    /// </summary>
    public class IntegrationDoctor : MonoBehaviour
    {
        [SerializeField] private GameLoopCoordinator coordinator;
        [SerializeField] private bool runOnStart = true;

        private void Awake()
        {
            if (coordinator == null) coordinator = FindAnyObjectByType<GameLoopCoordinator>();
        }

        private void Start()
        {
            if (runOnStart) Diagnose();
        }

        [ContextMenu("Run Integration Diagnosis")]
        public void Diagnose()
        {
            var sb = new StringBuilder();
            sb.AppendLine("<color=cyan>====== INTEGRATION DOCTOR ======</color>");

            if (coordinator == null)
            {
                Debug.LogError("[IntegrationDoctor] No GameLoopCoordinator found in the scene.");
                return;
            }

            // 1. Who provides what?
            sb.AppendLine(coordinator.ResolvedProviders);
            bool mockInUse = coordinator.ResolvedProviders.Contains("Mock");
            if (mockInUse)
                sb.AppendLine("<color=red>PROBLEM: a Mock component is still providing at least one interface (see lines above containing 'Mock'). " +
                              "Put the Adapters object FIRST in the coordinator's Provider Sources, or remove/disable the mock components.</color>");

            // 2. Heroes
            AutoBattler.PlayerBattler[] heroes = FindObjectsByType<AutoBattler.PlayerBattler>(FindObjectsSortMode.None);
            int visibleHeroes = 0;
            foreach (AutoBattler.PlayerBattler h in heroes)
            {
                if (h.hideFlags != HideFlags.None) continue; // the combat service's hidden simulation copy
                visibleHeroes++;
                sb.AppendLine($"Hero found: '{h.name}'  Level {h.CurrentLevel}, HP {h.CurrentHealth:F1}/{h.CurrentMaxHealth:F1}, " +
                              $"ATK {h.CalculateAttack():F1}, XP {h.CurrentXP:F1}/{h.XPToNextLevel:F0}, potions H{h.CurrentHealthPotions}/M{h.CurrentManaPotions}");
            }
            if (visibleHeroes == 0) sb.AppendLine("<color=red>PROBLEM: no PlayerBattler in the scene.</color>");
            if (visibleHeroes > 1)
                sb.AppendLine("<color=orange>WARNING: more than one PlayerBattler in the scene. Make sure the adventurer adapter, combat service and gear shop all point at the SAME one.</color>");

            // 3. Adapters
            var combat = FindAnyObjectByType<AutoBattlerCombatService>();
            var adventurer = FindAnyObjectByType<AutoBattlerAdventurerAdapter>();

            if (combat == null) sb.AppendLine("<color=red>PROBLEM: no AutoBattlerCombatService in the scene - dungeon runs are NOT using the real combat.</color>");
            if (adventurer == null) sb.AppendLine("<color=red>PROBLEM: no AutoBattlerAdventurerAdapter in the scene - run results (XP, HP) are NOT applied to the real hero.</color>");
            if (combat != null && adventurer != null && combat.Player != adventurer.Player)
                sb.AppendLine("<color=red>PROBLEM: the combat service and the adventurer adapter reference DIFFERENT heroes.</color>");
            if (combat != null)
                sb.AppendLine($"Combat service: {combat.EnemyDataCount} EnemyData asset(s) assigned" + (combat.EnemyDataCount == 0 ? " (using built-in default enemies)." : "."));

            // 4. Dry run of every tier
            if (combat != null && adventurer != null && coordinator.Tiers != null)
            {
                AdventurerSnapshot hero = coordinator.CurrentAdventurer;
                sb.AppendLine($"--- Dry run with the hero as it is right now (HP {hero.healthNormalized * 100:F0}%, power {hero.TotalPower:F1}) ---");

                foreach (DungeonTierInfo tier in coordinator.Tiers)
                {
                    for (int prep = 0; prep <= 1; prep++)
                    {
                        float confidence = combat.EstimateWinProbability(hero, tier, prep);
                        ExpeditionResult r = combat.ExecuteExpedition(new ExpeditionRequest
                        {
                            tierIndex = tier.tierIndex,
                            tier = tier,
                            adventurerSnapshot = hero,
                            prepQualityNormalized = prep
                        });

                        sb.AppendLine($"Tier {tier.tierIndex} {(prep == 1 ? "WITH rations" : "no rations  ")}: confidence {confidence:F2} | " +
                                      $"rooms {r.roomsCleared}/{GameLoopCoordinator.RoomsPerDungeon} | {(r.survived ? "CLEARED" : "failed")} | " +
                                      $"+{r.goldEarned}g +{r.xpEarned:F0}xp | HP lost {r.healthLost * 100:F0}%");
                    }
                }

                sb.AppendLine("Expected for a fresh level-1 hero: tier 1 fails after room 1 (+10 XP each try, level 2 after ~2 tries). " +
                              "If XP is 0 everywhere, the combat service is not producing results from the real combat code.");
            }

            sb.AppendLine("Reminder: a BattleManager in the scene must have 'Auto Start On Play' OFF - the loop runs the adventures itself.");
            Debug.Log(sb.ToString());
        }
    }
}
