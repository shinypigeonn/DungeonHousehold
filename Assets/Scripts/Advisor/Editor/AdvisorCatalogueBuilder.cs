#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using DungeonHousehold.Advisor.Considerations;
using DungeonHousehold.Advisor.Data;
using DungeonHousehold.Advisor.Framework;

namespace DungeonHousehold.Advisor.Editor
{
    /// <summary>
    /// Generates the default advisor assets.
    ///  - "Keep my tweaks": creates missing assets only and never touches assets that already exist,
    ///    so values you tuned in the Inspector survive.
    ///  - "OVERWRITE": resets every generated asset back to the defaults in this file.
    /// </summary>
    public static class AdvisorCatalogueBuilder
    {
        private const string RootPath = "Assets/_Project/AdvisorAssets";
        private static bool overwrite;

        [MenuItem("Tools/Dungeon Household/Generate Default Advisor Assets (keep my tweaks)")]
        public static void GenerateKeepingTweaks() => Generate(false);

        [MenuItem("Tools/Dungeon Household/Regenerate Default Advisor Assets (OVERWRITE values)")]
        public static void RegenerateOverwriting()
        {
            if (!EditorUtility.DisplayDialog("Overwrite advisor assets?",
                    "This resets every generated Action, Consideration and the Catalogue to the defaults in AdvisorCatalogueBuilder.cs. Inspector tweaks on those assets will be lost.",
                    "Overwrite", "Cancel"))
                return;
            Generate(true);
        }

        private static void Generate(bool overwriteExisting)
        {
            overwrite = overwriteExisting;
            EnsureDirectoryExists($"{RootPath}/Considerations");
            EnsureDirectoryExists($"{RootPath}/Actions");

            // 1. CONSIDERATIONS 

            // Embark is only sensible when healthy: curve is 0 below 60% health (veto), ramps up to 100%
            var cHealth = CreateConsideration("C_Health_Prudent", EvaluatorMetric.HealthNormalized,
                new AnimationCurve(new Keyframe(0f, 0f), new Keyframe(0.60f, 0.0f), new Keyframe(0.75f, 0.60f), new Keyframe(1f, 1f)));

            var cEnergy = CreateConsideration("C_Energy_Prudent", EvaluatorMetric.EnergyNormalized,
                AnimationCurve.EaseInOut(0.35f, 0f, 1f, 1f));

            // REST URGENCY: worst of health / energy / gear durability deficit. ~0 when everything is above 85%.
            var cRecovery = CreateConsideration("C_RecoveryNeed", EvaluatorMetric.RecoveryNeed,
                new AnimationCurve(new Keyframe(0f, 0f), new Keyframe(0.15f, 0.05f), new Keyframe(0.35f, 0.50f), new Keyframe(0.60f, 0.90f), new Keyframe(1f, 1f)));

            var cGearDurability = CreateConsideration("C_GearDurability", EvaluatorMetric.GearDurability,
                AnimationCurve.EaseInOut(0.30f, 0f, 1f, 1f));

            // TIER ACCESSIBILITY (hard veto while locked)
            var cUnlockT1 = CreateConsideration("C_Unlock_Tier1", EvaluatorMetric.TierAccessibility, AnimationCurve.Linear(0, 0, 1, 1), 1);
            var cUnlockT2 = CreateConsideration("C_Unlock_Tier2", EvaluatorMetric.TierAccessibility, AnimationCurve.Linear(0, 0, 1, 1), 2);
            var cUnlockT3 = CreateConsideration("C_Unlock_Tier3", EvaluatorMetric.TierAccessibility, AnimationCurve.Linear(0, 0, 1, 1), 3);

            // WIN PROBABILITY (asked from the combat system): smooth curve, no artificial cliff
            var winCurve = new AnimationCurve(
                new Keyframe(0f, 0f),
                new Keyframe(0.40f, 0.10f),
                new Keyframe(0.65f, 0.50f),
                new Keyframe(0.80f, 0.85f),
                new Keyframe(1.0f, 1.0f));
            var cWinOddsT1 = CreateConsideration("C_WinOdds_Tier1", EvaluatorMetric.CompoundWinProbability, winCurve, 1, 1.1f);
            var cWinOddsT2 = CreateConsideration("C_WinOdds_Tier2", EvaluatorMetric.CompoundWinProbability, winCurve, 2, 1.1f);
            var cWinOddsT3 = CreateConsideration("C_WinOdds_Tier3", EvaluatorMetric.CompoundWinProbability, winCurve, 3, 1.1f);

            // TIME / GOLD PRESSURE: when the bank is low, earning gold (embarking) gets a boost
            var cGoldPressure = CreateConsideration("C_GoldPressure", EvaluatorMetric.GoldPressure, AnimationCurve.Linear(0f, 0.75f, 1f, 1f));

            // SHOP & UPGRADE CONSIDERATIONS (all respect the safety reserve; hard-veto when nothing is buyable)
            var cAffordGear = CreateConsideration("C_Afford_Gear", EvaluatorMetric.CategoryAffordability, AnimationCurve.EaseInOut(0, 0.2f, 1, 1), 0, 1.0f, ShopItemCategory.GearEquipment);
            var cAffordHome = CreateConsideration("C_Afford_Home", EvaluatorMetric.CategoryAffordability, AnimationCurve.EaseInOut(0, 0.2f, 1, 1), 0, 1.0f, ShopItemCategory.HomeObject);
            var cAffordSupplies = CreateConsideration("C_Afford_Supplies", EvaluatorMetric.SupplyAffordability, AnimationCurve.EaseInOut(0, 0.3f, 1, 1));

            var cGearUrgency = CreateConsideration("C_GearUpgradeUrgency", EvaluatorMetric.GearUpgradeUrgency, AnimationCurve.Linear(0f, 0f, 1f, 1f));
            var cHomeNeed = CreateConsideration("C_HomeComfortNeed", EvaluatorMetric.HomeComfortDeficit, AnimationCurve.EaseInOut(0.1f, 0f, 1f, 1f));
            var cSmartSupplies = CreateConsideration("C_SmartSuppliesNeed", EvaluatorMetric.SmartSuppliesNeed, AnimationCurve.Linear(0, 0, 1, 1));

            // 2. ACTIONS 

            // Rest: marked as the fallback (always executable: "pass a day"). Costs a day of upkeep.
            var rest = CreateAction("Action_RestAtHome", "Rest and Recover",
                "Sleep until morning: recover health, energy and gear condition. Costs a day of upkeep.",
                1.25f, AdvisorActionType.Rest, 0, 1, true, cRecovery);

            var buyGear = CreateAction("Action_Buy_Equipment", "Purchase Better Gear",
                "Buy upgraded equipment to permanently boost attack/defense stats.",
                1.15f, AdvisorActionType.BuyGear, 0, 0, false, cAffordGear, cGearUrgency);

            var buyHome = CreateAction("Action_Buy_HomeObject", "Invest in Home Comfort",
                "Buy new furniture to permanently improve overnight recovery.",
                0.80f, AdvisorActionType.BuyHomeObject, 0, 0, false, cAffordHome, cHomeNeed);

            var embark1 = CreateAction("Action_Embark_Tier1", "Embark: Rat Cellar (Tier 1)",
                "Enter dungeon tier 1 for quick gold and low risk.",
                0.85f, AdvisorActionType.Embark, 1, 1, false, cHealth, cEnergy, cGearDurability, cUnlockT1, cWinOddsT1, cGoldPressure);

            var embark2 = CreateAction("Action_Embark_Tier2", "Embark: Goblin Caves (Tier 2)",
                "Enter dungeon tier 2 for moderate risk and solid loot.",
                1.10f, AdvisorActionType.Embark, 2, 1, false, cHealth, cEnergy, cGearDurability, cUnlockT2, cWinOddsT2, cGoldPressure);

            var embark3 = CreateAction("Action_Embark_Tier3", "Embark: Crypt of Lich (Tier 3)",
                "Final dungeon run! High danger, ultimate glory.",
                1.30f, AdvisorActionType.Embark, 3, 1, false, cHealth, cEnergy, cGearDurability, cUnlockT3, cWinOddsT3, cGoldPressure);

            var supplies = CreateAction("Action_Buy_Supplies", "Stock Trail Rations",
                "Purchase provisions: +25% combat power and far less energy drain on the next run.",
                1.05f, AdvisorActionType.BuySupplies, 0, 0, false, cAffordSupplies, cSmartSupplies);

            // 3. CATALOGUE
            var catalogue = CreateCatalogue(rest, buyGear, buyHome, embark1, embark2, embark3, supplies);
            AssignCatalogueToBrains(catalogue);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"<color=green>[AdvisorCatalogueBuilder] Advisor assets generated ({(overwriteExisting ? "OVERWRITE" : "keep tweaks")} mode).</color>");
        }

        private static void EnsureDirectoryExists(string path)
        {
            if (!Directory.Exists(path)) Directory.CreateDirectory(path);
        }

        private static UnifiedMetricConsideration CreateConsideration(
            string name, EvaluatorMetric metric, AnimationCurve curve, int tier = 1, float weight = 1.0f,
            ShopItemCategory cat = ShopItemCategory.GearEquipment)
        {
            string path = $"{RootPath}/Considerations/{name}.asset";
            var asset = AssetDatabase.LoadAssetAtPath<UnifiedMetricConsideration>(path);
            bool isNew = asset == null;
            if (isNew)
            {
                asset = ScriptableObject.CreateInstance<UnifiedMetricConsideration>();
                AssetDatabase.CreateAsset(asset, path);
            }

            if (!isNew && !overwrite) return asset;

            var so = new SerializedObject(asset);
            so.FindProperty("considerationName").stringValue = name;
            so.FindProperty("metricType").enumValueIndex = (int)metric;
            so.FindProperty("targetTierIndex").intValue = tier;
            so.FindProperty("targetCategory").enumValueIndex = (int)cat;
            so.FindProperty("responseCurve").animationCurveValue = curve;
            so.FindProperty("weight").floatValue = weight;
            so.ApplyModifiedProperties();
            EditorUtility.SetDirty(asset);
            return asset;
        }

        private static AdvisorAction CreateAction(
            string fileName, string displayName, string desc, float baseWeight,
            AdvisorActionType type, int tier, int timeCostDays, bool isFallback,
            params UtilityConsideration[] considerations)
        {
            string path = $"{RootPath}/Actions/{fileName}.asset";
            var asset = AssetDatabase.LoadAssetAtPath<AdvisorAction>(path);
            bool isNew = asset == null;
            if (isNew)
            {
                asset = ScriptableObject.CreateInstance<AdvisorAction>();
                AssetDatabase.CreateAsset(asset, path);
            }

            if (!isNew && !overwrite) return asset;

            var so = new SerializedObject(asset);
            so.FindProperty("actionName").stringValue = displayName;
            so.FindProperty("actionDescription").stringValue = desc;
            so.FindProperty("baseWeight").floatValue = baseWeight;
            so.FindProperty("actionType").enumValueIndex = (int)type;
            so.FindProperty("targetTierIndex").intValue = tier;
            so.FindProperty("timeCostDays").intValue = timeCostDays;
            so.FindProperty("isFallbackAction").boolValue = isFallback;

            var listProp = so.FindProperty("considerations");
            listProp.ClearArray();
            for (int i = 0; i < considerations.Length; i++)
            {
                listProp.InsertArrayElementAtIndex(i);
                listProp.GetArrayElementAtIndex(i).objectReferenceValue = considerations[i];
            }
            so.ApplyModifiedProperties();
            EditorUtility.SetDirty(asset);
            return asset;
        }

        private static AdvisorCatalogue CreateCatalogue(params AdvisorAction[] actions)
        {
            string path = $"{RootPath}/AdvisorCatalogue.asset";
            var asset = AssetDatabase.LoadAssetAtPath<AdvisorCatalogue>(path);
            bool isNew = asset == null;
            if (isNew)
            {
                asset = ScriptableObject.CreateInstance<AdvisorCatalogue>();
                AssetDatabase.CreateAsset(asset, path);
            }

            if (!isNew && !overwrite) return asset;

            var so = new SerializedObject(asset);
            var listProp = so.FindProperty("actions");
            listProp.ClearArray();
            for (int i = 0; i < actions.Length; i++)
            {
                listProp.InsertArrayElementAtIndex(i);
                listProp.GetArrayElementAtIndex(i).objectReferenceValue = actions[i];
            }
            so.ApplyModifiedProperties();
            EditorUtility.SetDirty(asset);
            return asset;
        }

        /// <summary>Hooks the catalogue up to any AdvisorBrain in the open scene that doesn't have one yet.</summary>
        private static void AssignCatalogueToBrains(AdvisorCatalogue catalogue)
        {
            var brains = UnityEngine.Object.FindObjectsByType<AdvisorBrain>();
            foreach (var brain in brains)
            {
                var so = new SerializedObject(brain);
                var prop = so.FindProperty("catalogue");
                if (prop.objectReferenceValue != null && !overwrite) continue;

                prop.objectReferenceValue = catalogue;
                so.ApplyModifiedProperties();
                EditorUtility.SetDirty(brain);
                EditorSceneManager.MarkSceneDirty(brain.gameObject.scene);
            }
        }
    }
}
#endif
