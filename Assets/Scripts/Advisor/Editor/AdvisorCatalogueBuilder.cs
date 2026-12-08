#if UNITY_EDITOR
using DungeonHousehold.Advisor.Considerations;
using DungeonHousehold.Advisor.Data;
using DungeonHousehold.Advisor.Framework;
using System.IO;
using UnityEditor;
using UnityEngine;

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

            // Considerations
            // Health & Energy (for embarking)
            var cHighHealth = CreateOrUpdateMetricConsideration("C_HighHealth", AdventurerMetricType.HealthNormalized,
                AnimationCurve.EaseInOut(0.35f, 0f, 1f, 1f)); // Vetoes dungeon if health < 35%

            var cHighEnergy = CreateOrUpdateMetricConsideration("C_HighEnergy", AdventurerMetricType.EnergyNormalized,
                AnimationCurve.EaseInOut(0.30f, 0f, 1f, 1f)); // Vetoes dungeon if energy < 30%

            // Vitality Deficit (Exponential urgency: resting becomes critically urgent as stats plunge)
            // Curve: Input 0.0 (full health/energy) -> Score 0.0 (vetoed)
            //        Input 0.5 (half health) -> Score 0.6
            //        Input 0.95 (near death) -> Score 1.0 (maximum urgency)
            var cVitalityDeficit = CreateOrUpdateMetricConsideration("C_VitalityDeficit", AdventurerMetricType.VitalityDeficit,
                new AnimationCurve(
                    new Keyframe(0f, 0f, 0f, 0.5f),
                    new Keyframe(0.4f, 0.2f, 0.8f, 1.2f),
                    new Keyframe(0.8f, 0.85f, 1.8f, 1.5f),
                    new Keyframe(1f, 1f, 0.5f, 0f)
                ));

            // Broken gear considerations
            var cNoBrokenGear = CreateOrUpdateMetricConsideration("C_NoBrokenGear", AdventurerMetricType.HasBrokenGear,
                new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(0.01f, 0f), new Keyframe(1f, 0f)));

            // Readiness Tier 1, 2, 3
            var cReadinessT1 = CreateOrUpdateReadinessConsideration("C_Readiness_Tier1", 1, AnimationCurve.EaseInOut(0.4f, 0.1f, 1f, 1f));
            var cReadinessT2 = CreateOrUpdateReadinessConsideration("C_Readiness_Tier2", 2, AnimationCurve.EaseInOut(0.5f, 0.1f, 1.1f, 1f));
            var cReadinessT3 = CreateOrUpdateReadinessConsideration("C_Readiness_Tier3", 3, AnimationCurve.EaseInOut(0.6f, 0.1f, 1.2f, 1f));

            // Unlocked checks
            var cUnlockedT1 = CreateOrUpdateUnlockConsideration("C_Unlock_Tier1", 1);
            var cUnlockedT2 = CreateOrUpdateUnlockConsideration("C_Unlock_Tier2", 2);
            var cUnlockedT3 = CreateOrUpdateUnlockConsideration("C_Unlock_Tier3", 3);

            // Affordability
            var cAffordGear = CreateOrUpdateAffordabilityConsideration("C_Afford_Gear", ShopItemCategory.GearEquipment);
            var cAffordHome = CreateOrUpdateAffordabilityConsideration("C_Afford_HomeObject", ShopItemCategory.HomeObject);

            // Actions with Balanced Base Weights
            // Rest action has base weight 1.3f so high vitality deficit is important
            CreateAction("Action_RestAtHome", "Rest and Recover", "Wait at home to satisfy needs and regain health/energy.", 1.3f,
                cVitalityDeficit);

            // Embark Actions (Weight 1.0f)
            CreateAction("Action_Embark_Tier1", "Embark: Rat Cellar (Tier 1)", "Enter dungeon tier 1 for quick gold and low risk.", 1.0f,
                cHighHealth, cHighEnergy, cNoBrokenGear, cUnlockedT1, cReadinessT1);

            CreateAction("Action_Embark_Tier2", "Embark: Goblin Caves (Tier 2)", "Enter dungeon tier 2 for moderate risk and solid loot.", 1.05f,
                cHighHealth, cHighEnergy, cNoBrokenGear, cUnlockedT2, cReadinessT2);

            CreateAction("Action_Embark_Tier3", "Embark: Crypt of Lich (Tier 3)", "Final dungeon run! High danger, real good loot", 1.1f,
                cHighHealth, cHighEnergy, cNoBrokenGear, cUnlockedT3, cReadinessT3);

            // Discretionary Purchases (Base weight 0.75f - 0.70f, good to do when stable, never prioritized over critical health)
            CreateAction("Action_Buy_Equipment", "Purchase Better Gear", "Buy upgraded equipment to boost attack/defense stats.", 0.75f,
                cAffordGear);

            CreateAction("Action_Buy_HomeObject", "Invest in Home Comfort", "Buy new furniture/smart objects to accelerate need recovery.", 0.70f,
                cAffordHome);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("<color=green>[AdvisorCatalogueBuilder] Regenerated with Vitality Deficit & Balanced Weights!</color>");
        }

        private static void EnsureDirectoryExists(string path)
        {
            if (!Directory.Exists(path))
            {
                Directory.CreateDirectory(path);
            }
        }

        private static AdventurerMetricConsideration CreateOrUpdateMetricConsideration(string name, AdventurerMetricType type, AnimationCurve curve)
        {
            string path = $"{RootPath}/Considerations/{name}.asset";
            var asset = AssetDatabase.LoadAssetAtPath<AdventurerMetricConsideration>(path);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<AdventurerMetricConsideration>();
                AssetDatabase.CreateAsset(asset, path);
            }
            var so = new SerializedObject(asset);
            so.FindProperty("considerationName").stringValue = name;
            so.FindProperty("metricType").enumValueIndex = (int)type;
            so.FindProperty("responseCurve").animationCurveValue = curve;
            so.FindProperty("weight").floatValue = 1.0f;
            so.ApplyModifiedProperties();
            return asset;
        }

        private static CombatReadinessConsideration CreateOrUpdateReadinessConsideration(string name, int tierIndex, AnimationCurve curve)
        {
            string path = $"{RootPath}/Considerations/{name}.asset";
            var asset = AssetDatabase.LoadAssetAtPath<CombatReadinessConsideration>(path);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<CombatReadinessConsideration>();
                AssetDatabase.CreateAsset(asset, path);
            }
            var so = new SerializedObject(asset);
            so.FindProperty("considerationName").stringValue = name;
            so.FindProperty("targetTierIndex").intValue = tierIndex;
            so.FindProperty("responseCurve").animationCurveValue = curve;
            so.FindProperty("weight").floatValue = 1.0f;
            so.ApplyModifiedProperties();
            return asset;
        }

        private static TierUnlockedConsideration CreateOrUpdateUnlockConsideration(string name, int tierIndex)
        {
            string path = $"{RootPath}/Considerations/{name}.asset";
            var asset = AssetDatabase.LoadAssetAtPath<TierUnlockedConsideration>(path);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<TierUnlockedConsideration>();
                AssetDatabase.CreateAsset(asset, path);
            }
            var so = new SerializedObject(asset);
            so.FindProperty("considerationName").stringValue = name;
            so.FindProperty("tierIndex").intValue = tierIndex;
            so.FindProperty("responseCurve").animationCurveValue = AnimationCurve.Linear(0f, 0f, 1f, 1f);
            so.ApplyModifiedProperties();
            return asset;
        }

        private static CategoryAffordabilityConsideration CreateOrUpdateAffordabilityConsideration(string name, ShopItemCategory category)
        {
            string path = $"{RootPath}/Considerations/{name}.asset";
            var asset = AssetDatabase.LoadAssetAtPath<CategoryAffordabilityConsideration>(path);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<CategoryAffordabilityConsideration>();
                AssetDatabase.CreateAsset(asset, path);
            }
            var so = new SerializedObject(asset);
            so.FindProperty("considerationName").stringValue = name;
            so.FindProperty("targetCategory").enumValueIndex = (int)category;
            so.FindProperty("responseCurve").animationCurveValue = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);
            so.ApplyModifiedProperties();
            return asset;
        }

        private static AdvisorAction CreateAction(string fileName, string displayName, string desc, float baseWeight, params UtilityConsideration[] considerations)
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