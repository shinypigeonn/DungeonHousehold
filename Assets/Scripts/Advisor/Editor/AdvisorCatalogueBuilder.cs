#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEngine;
using DungeonHousehold.Advisor.Considerations;
using DungeonHousehold.Advisor.Data;
using DungeonHousehold.Advisor.Framework;

namespace DungeonHousehold.Advisor.Editor
{
    public static class AdvisorCatalogueBuilder
    {
        private const string RootPath = "Assets/_Project/AdvisorAssets";

        [MenuItem("Tools/Dungeon Household/Generate Default Actions & Considerations")]
        public static void GenerateDefaultCatalogue()
        {
            EnsureDirectoryExists($"{RootPath}/Considerations");
            EnsureDirectoryExists($"{RootPath}/Actions");

            // ================= 1. CONSIDERATIONS =================

            // HEALTH & ENERGY: Under 65% health, embarking is vetoed
            var cHealth = CreateConsideration("C_Health_Prudent", EvaluatorMetric.HealthNormalized,
                new AnimationCurve(new Keyframe(0f, 0f), new Keyframe(0.60f, 0.0f), new Keyframe(0.75f, 0.60f), new Keyframe(1f, 1f)));

            var cEnergy = CreateConsideration("C_Energy_Prudent", EvaluatorMetric.EnergyNormalized,
                AnimationCurve.EaseInOut(0.35f, 0f, 1f, 1f));

            // REST URGENCY: drops to 0 once health/energy is >85% (prevents rest spam)
            var cVitalityDeficit = CreateConsideration("C_VitalityDeficit", EvaluatorMetric.VitalityDeficit,
                new AnimationCurve(new Keyframe(0f, 0f), new Keyframe(0.15f, 0.05f), new Keyframe(0.35f, 0.50f), new Keyframe(0.60f, 0.90f), new Keyframe(1f, 1f)));

            var cGearDurability = CreateConsideration("C_GearDurability", EvaluatorMetric.GearDurability,
                AnimationCurve.EaseInOut(0.30f, 0f, 1f, 1f));

            // TIER ACCESSIBILITY
            var cUnlockT1 = CreateConsideration("C_Unlock_Tier1", EvaluatorMetric.TierAccessibility, AnimationCurve.Linear(0, 0, 1, 1), 1);
            var cUnlockT2 = CreateConsideration("C_Unlock_Tier2", EvaluatorMetric.TierAccessibility, AnimationCurve.Linear(0, 0, 1, 1), 2);
            var cUnlockT3 = CreateConsideration("C_Unlock_Tier3", EvaluatorMetric.TierAccessibility, AnimationCurve.Linear(0, 0, 1, 1), 3);

            // SMOOTH WIN PROBABILITY CURVE: No artificial cliff at 55%
            var winCurve = new AnimationCurve(
                new Keyframe(0f, 0f),
                new Keyframe(0.40f, 0.10f),
                new Keyframe(0.65f, 0.50f),
                new Keyframe(0.80f, 0.85f),
                new Keyframe(1.0f, 1.0f)
            );
            var cWinOddsT1 = CreateConsideration("C_WinOdds_Tier1", EvaluatorMetric.CompoundWinProbability, winCurve, 1, 1.1f);
            var cWinOddsT2 = CreateConsideration("C_WinOdds_Tier2", EvaluatorMetric.CompoundWinProbability, winCurve, 2, 1.1f);
            var cWinOddsT3 = CreateConsideration("C_WinOdds_Tier3", EvaluatorMetric.CompoundWinProbability, winCurve, 3, 1.1f);

            // SHOP & UPGRADE CONSIDERATIONS
            var cAffordGear = CreateConsideration("C_Afford_Gear", EvaluatorMetric.CategoryAffordability, AnimationCurve.EaseInOut(0, 0.2f, 1, 1), 0, 1.0f, ShopItemCategory.GearEquipment);
            var cAffordHome = CreateConsideration("C_Afford_Home", EvaluatorMetric.CategoryAffordability, AnimationCurve.EaseInOut(0, 0.2f, 1, 1), 0, 1.0f, ShopItemCategory.HomeObject);
            var cAffordSupplies = CreateConsideration("C_Afford_Supplies", EvaluatorMetric.CategoryAffordability, AnimationCurve.EaseInOut(0, 0.3f, 1, 1), 0, 1.0f, ShopItemCategory.Consumable);

            var cGearUrgency = CreateConsideration("C_GearUpgradeUrgency", EvaluatorMetric.GearUpgradeUrgency, AnimationCurve.Linear(0f, 0f, 1f, 1f), 0, 1.0f);
            var cHomeNeed = CreateConsideration("C_HomeComfortNeed", EvaluatorMetric.HomeComfortDeficit, AnimationCurve.EaseInOut(0.1f, 0f, 1f, 1f));
            var cSmartSupplies = CreateConsideration("C_SmartSuppliesNeed", EvaluatorMetric.SmartSuppliesNeed, AnimationCurve.Linear(0, 0, 1, 1));

            // ================= 2. PROGRESSION ACTIONS =================

            // Rest
            CreateAction("Action_RestAtHome", "Rest and Recover", "Wait at home to satisfy needs and regain health/energy.", 1.25f,
                false, ShopItemCategory.GearEquipment, cVitalityDeficit);

            // Buy Gear: Points to the specific best weapon/armor!
            CreateAction("Action_Buy_Equipment", "Purchase Better Gear", "Buy upgraded equipment to permanently boost attack/defense stats.", 1.15f,
                true, ShopItemCategory.GearEquipment, cAffordGear, cGearUrgency);

            // Buy Home Object: Points to the specific furniture!
            CreateAction("Action_Buy_HomeObject", "Invest in Home Comfort", "Buy new furniture to permanently accelerate sleep recovery.", 0.55f,
                true, ShopItemCategory.HomeObject, cAffordHome, cHomeNeed);

            // Embark Tiers
            CreateAction("Action_Embark_Tier1", "Embark: Rat Cellar (Tier 1)", "Enter dungeon tier 1 for quick gold and low risk.", 0.85f,
                false, ShopItemCategory.GearEquipment, cHealth, cEnergy, cGearDurability, cUnlockT1, cWinOddsT1);

            CreateAction("Action_Embark_Tier2", "Embark: Goblin Caves (Tier 2)", "Enter dungeon tier 2 for moderate risk and solid loot.", 1.10f,
                false, ShopItemCategory.GearEquipment, cHealth, cEnergy, cGearDurability, cUnlockT2, cWinOddsT2);

            CreateAction("Action_Embark_Tier3", "Embark: Crypt of Lich (Tier 3)", "Final dungeon run! High danger, ultimate glory.", 1.30f,
                false, ShopItemCategory.GearEquipment, cHealth, cEnergy, cGearDurability, cUnlockT3, cWinOddsT3);

            // Stock Supplies
            CreateAction("Action_Buy_Supplies", "Stock Trail Rations", "Purchase provisions to gain +25% combat buffer and halve energy drain.", 1.05f,
                false, ShopItemCategory.Consumable, cAffordSupplies, cSmartSupplies);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("<color=green>[AdvisorCatalogueBuilder] Dynamic Progression Hierarchy Generated!</color>");
        }

        private static void EnsureDirectoryExists(string path)
        {
            if (!Directory.Exists(path)) Directory.CreateDirectory(path);
        }

        private static UnifiedMetricConsideration CreateConsideration(
            string name, EvaluatorMetric metric, AnimationCurve curve, int tier = 1, float weight = 1.0f, ShopItemCategory cat = ShopItemCategory.GearEquipment)
        {
            string path = $"{RootPath}/Considerations/{name}.asset";
            var asset = AssetDatabase.LoadAssetAtPath<UnifiedMetricConsideration>(path);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<UnifiedMetricConsideration>();
                AssetDatabase.CreateAsset(asset, path);
            }
            var so = new SerializedObject(asset);
            so.FindProperty("considerationName").stringValue = name;
            so.FindProperty("metricType").enumValueIndex = (int)metric;
            so.FindProperty("targetTierIndex").intValue = tier;
            so.FindProperty("targetCategory").enumValueIndex = (int)cat;
            so.FindProperty("responseCurve").animationCurveValue = curve;
            so.FindProperty("weight").floatValue = weight;
            so.ApplyModifiedProperties();
            return asset;
        }

        private static AdvisorAction CreateAction(
                    string fileName, string displayName, string desc, float baseWeight,
                    bool specificItem = false, ShopItemCategory itemCategory = ShopItemCategory.GearEquipment,
                    params UtilityConsideration[] considerations)
        {
            string path = $"{RootPath}/Actions/{fileName}.asset";
            var asset = AssetDatabase.LoadAssetAtPath<AdvisorAction>(path);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<AdvisorAction>();
                AssetDatabase.CreateAsset(asset, path);
            }
            var so = new SerializedObject(asset);
            so.FindProperty("actionName").stringValue = displayName;
            so.FindProperty("actionDescription").stringValue = desc;
            so.FindProperty("baseWeight").floatValue = baseWeight;
            so.FindProperty("targetsSpecificShopItem").boolValue = specificItem;
            so.FindProperty("shopCategoryTarget").enumValueIndex = (int)itemCategory;

            var listProp = so.FindProperty("considerations");
            listProp.ClearArray();
            for (int i = 0; i < considerations.Length; i++)
            {
                listProp.InsertArrayElementAtIndex(i);
                listProp.GetArrayElementAtIndex(i).objectReferenceValue = considerations[i];
            }
            so.ApplyModifiedProperties();
            return asset;
        }
    }
}
#endif