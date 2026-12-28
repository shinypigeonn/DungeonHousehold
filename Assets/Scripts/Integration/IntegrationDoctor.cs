using System.Text;
using UnityEngine;
using DungeonHousehold.Advisor.Data;
using DungeonHousehold.Loop;
using DungeonHousehold.Loop.Services;
using DungeonHousehold.Stats;
using DungeonHousehold.UI;

namespace DungeonHousehold.Integration
{
    /// <summary>
    /// "Is everything wired and does the loop make sense?" in one click.
    /// Add it to any GameObject, press Play (it runs on Start) or use the context menu on the component.
    /// Reports which component provides every interface, how the stats system, the gold, the shops, the HUD and the home timer are
    /// connected, the hero, the combat settings the advisor mirrors, the dungeon tiers, and a forecast of the next expedition.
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

        private System.Collections.IEnumerator Start()
        {
            if (!runOnStart) yield break;
            yield return null;
            Diagnose();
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

            sb.AppendLine(coordinator.ResolvedProviders);
            if (coordinator.ResolvedProviders.Contains("Mock"))
                sb.AppendLine("<color=red>PROBLEM: a Mock component still provides at least one interface (see the lines above). " +
                              "Put the Adapters object FIRST in the coordinator's Provider Sources, or remove the mock components.</color>");
            if (!coordinator.HasExpeditionRunner)
                sb.AppendLine("<color=orange>NOTE: no expedition runner - expeditions are resolved instantly (no battle playback).</color>");

            AppendTeamSystems(sb);

            AutoBattler.PlayerBattler[] heroes = FindObjectsByType<AutoBattler.PlayerBattler>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            int visibleHeroes = 0;
            foreach (AutoBattler.PlayerBattler h in heroes)
            {
                if (h.hideFlags != HideFlags.None) continue;
                visibleHeroes++;
                sb.AppendLine($"Hero '{h.name}': Level {h.CurrentLevel}, HP {h.CurrentHealth:F1}/{h.CurrentMaxHealth:F1}, ATK {h.CalculateAttack():F1}, " +
                              $"armor {h.CurrentArmorIntegrity}%, XP {h.CurrentXP:F1}/{h.XPToNextLevel:F0}, potions H{h.CurrentHealthPotions}/M{h.CurrentManaPotions}");
            }
            if (visibleHeroes == 0) sb.AppendLine("<color=red>PROBLEM: no PlayerBattler in the scene.</color>");
            if (visibleHeroes > 1) sb.AppendLine("<color=orange>WARNING: more than one PlayerBattler - every adapter must point at the SAME one.</color>");

            var bm = FindAnyObjectByType<AutoBattler.BattleManager>(FindObjectsInactive.Include);
            if (bm == null)
                sb.AppendLine("<color=red>PROBLEM: no BattleManager in the scene - nothing can run an expedition with playback.</color>");
            else
                sb.AppendLine(bm.CurrentPlayer == null
                    ? "<color=orange>BattleManager.Player is empty (the runner assigns the hero automatically; set it in the Inspector too).</color>"
                    : $"BattleManager: {bm.MaxStages} stages per adventure, hero '{bm.CurrentPlayer.name}', seed {bm.ExpeditionSeed}.");

            var runnerComponent = FindAnyObjectByType<BattleManagerExpeditionRunner>();
            if (runnerComponent != null && !string.IsNullOrEmpty(runnerComponent.LastDriftMessage))
                sb.AppendLine("Last forecast check: " + runnerComponent.LastDriftMessage);

            var combat = FindAnyObjectByType<AutoBattlerCombatService>();
            var adventurer = DungeonHousehold.Loop.SceneServices.Find<IHeroFighter>();

            if (combat == null) sb.AppendLine("<color=red>PROBLEM: no AutoBattlerCombatService - the advisor cannot forecast expeditions.</color>");
            if (adventurer == null) sb.AppendLine("<color=red>PROBLEM: no AutoBattlerAdventurerAdapter - expedition results are not applied to the real hero.</color>");
            if (combat != null && adventurer != null && combat.Player != adventurer.Player)
                sb.AppendLine("<color=red>PROBLEM: the combat service and the adventurer adapter reference DIFFERENT heroes.</color>");

            if (combat != null && adventurer != null && coordinator.Tiers != null)
            {
                sb.AppendLine($"Combat mirror: {combat.EnemyDataCount} enemy type(s), {combat.StagesPerAdventure} stage(s)" +
                              (string.IsNullOrEmpty(combat.MirrorWarning) ? "." : " - <color=orange>" + combat.MirrorWarning + "</color>"));

                foreach (DungeonTierInfo tier in coordinator.Tiers)
                    sb.AppendLine($"  {tier.tierName}: stages {tier.firstStage}-{tier.lastStage} | {(tier.IsUnlocked ? "unlocked" : "locked")}");

                AdventurerSnapshot hero = coordinator.CurrentAdventurer;
                sb.AppendLine($"--- Forecast with the hero as it is now (HP {hero.healthNormalized * 100:F0}%, armor {hero.gearDurabilityNormalized * 100:F0}%, power {hero.TotalPower:F1}) ---");
                for (int prep = 0; prep <= 1; prep++)
                {
                    AdventureForecast f = combat.Forecast(hero, prep);
                    sb.AppendLine($"{(prep == 1 ? "with a full set of potions" : "no potions                ")}: clears {f.stagesCleared}/{f.maxStages} stages, +{f.gold}g, +{f.xp:F0} XP, " +
                                  $"ends at {f.endHealthFraction * 100:F0}% HP, {f.potionsUsed} potion(s) used");
                }

                foreach (DungeonTierInfo tier in coordinator.Tiers)
                {
                    float noPotions = combat.EstimateWinProbability(hero, tier, 0);
                    float withPotions = combat.EstimateWinProbability(hero, tier, 1);
                    sb.AppendLine($"  confidence to clear {tier.tierName}: {noPotions:F2} (with potions {withPotions:F2})");
                }
            }

            if (FindAnyObjectByType<HomePhaseTimer>() == null)
                sb.AppendLine("<color=orange>NOTE: no HomePhaseTimer - days only pass when the player skips to the morning.</color>");

            sb.AppendLine("Reminder: the BattleManager must have 'Auto Start On Play' OFF - the loop starts the adventures itself.");
            Debug.Log(sb.ToString());
        }

        private void AppendTeamSystems(StringBuilder sb)
        {
            sb.AppendLine("--- Team systems ---");

            var link = DungeonHousehold.Loop.SceneServices.Find<IHeroStatsLink>();
            var statsComponent = FindAnyObjectByType<StatsComponent>();
            var inventory = FindAnyObjectByType<PlayerInventoryComponent>();
            if (statsComponent == null) sb.AppendLine("<color=red>PROBLEM: no StatsComponent in the scene (put it on the Hero, next to HeroSim).</color>");
            if (inventory == null) sb.AppendLine("<color=red>PROBLEM: no PlayerInventoryComponent in the scene (put it on the Hero).</color>");
            if (link == null) sb.AppendLine("<color=red>PROBLEM: no HeroStatsLink - the stats and the fighter are not connected.</color>");
            else if (!link.IsLinked) sb.AppendLine("<color=red>PROBLEM: HeroStatsLink cannot reach the StatsComponent or the PlayerBattler.</color>");
            else
            {
                CharacterStats c = statsComponent.Stats;
                sb.AppendLine($"Stats: {c.ClassName} level {c.Level}, HP {c.Health.Current:F0}/{c.Health.Max.Value:F0}, ATK {c.Get(StatType.ATTACK):F1}, DEF {c.Get(StatType.DEFENSE):F1}, " +
                              $"XP {c.Experience:F0}/{c.ExperienceToNextLevel:F0}  (the combat fighter is a synced copy)");
            }

            var resources = FindAnyObjectByType<ResourceManager>();
            var bridge = FindAnyObjectByType<GoldWalletBridge>();
            if (bridge == null) sb.AppendLine("<color=red>PROBLEM: no GoldWalletBridge - the shop UI's wallet and the loop's gold are two separate wallets.</color>");
            else if (resources != null && inventory != null && inventory.Wallet != null)
            {
                bool same = inventory.Wallet.Gold == resources.CurrentGold;
                sb.AppendLine(same
                    ? $"Gold: {resources.CurrentGold}g (the shop UI's wallet matches the loop)."
                    : $"<color=red>PROBLEM: the wallet shows {inventory.Wallet.Gold}g but the loop has {resources.CurrentGold}g.</color>");
            }

            var gearShop = FindAnyObjectByType<ItemGearShop>();
            if (gearShop == null) sb.AppendLine("<color=red>PROBLEM: no ItemGearShop - the advisor has no gear to buy.</color>");
            else sb.AppendLine($"Gear shop: {gearShop.Stock.Count} item(s) in stock (same list as the merchant tab).");

            var furniture = FindAnyObjectByType<FurnitureHomeShop>();
            if (furniture == null) sb.AppendLine("<color=orange>NOTE: no FurnitureHomeShop - furniture cannot be bought.</color>");
            else sb.AppendLine($"Furniture shop: {furniture.ForSale.Count} object(s) for sale.");

            if (FindAnyObjectByType<LoopOverlayUI>() == null) sb.AppendLine("<color=orange>NOTE: no LoopOverlayUI - no advisor card on screen.</color>");
            if (FindAnyObjectByType<HomeActionsUI>() == null) sb.AppendLine("<color=orange>NOTE: no HomeActionsUI - SEND OUT has no panel, and there is no result / game-over screen.</color>");
            var menuController = FindAnyObjectByType<MenuController>(FindObjectsInactive.Include);
            if (menuController == null) sb.AppendLine("<color=red>PROBLEM: no MenuController in the scene - the EQUIP / STATS / SHOP buttons do nothing. Add the MenuController to the scene.</color>");
            else sb.AppendLine("Menu: MenuController found (C / E / I / S and the HUD buttons open it).");
            if (FindAnyObjectByType<HomeHudBinder>() == null) sb.AppendLine("<color=orange>NOTE: no HomeHudBinder - the HUD's day, gold and SEND OUT are not connected.</color>");
            if (FindAnyObjectByType<PlacementTestHotkey>() != null)
                sb.AppendLine("<color=orange>NOTE: the home teammate's PlacementTestHotkey is still in the scene (R places a TV for free). Delete that component before the final build.</color>");
        }
    }
}
