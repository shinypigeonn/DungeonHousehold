using UnityEngine;
using DungeonHousehold.Advisor.Data;
using DungeonHousehold.Advisor.Interfaces;
using DungeonHousehold.Loop;
using DungeonHousehold.Loop.Data;
using DungeonHousehold.Loop.Interfaces;

namespace DungeonHousehold.Integration
{
    /// <summary>
    /// Connects the loop to the home simulation (HeroSim / SmartObject / SimBrain / SimController).
    ///
    ///  * Home quality is DERIVED from the objects in the home: the best "gain per minute" any SmartObject advertises
    ///    for the rest need (bed) and the maintenance need (repair bench), relative to a reference rate.
    ///    A better bed / workbench therefore raises the quality the advisor sees.
    ///  * "Rest = skip to the next morning": runs the needs simulation headless for a night (no walking): the hero first
    ///    sleeps in the best bed, then follows its own routine (SimBrain scoring) for the rest of the time.
    ///    Afterwards the hero is re-synced so the advisor immediately sees the healed hero.
    ///  * The autonomous SimController is paused whenever the loop is not planning (e.g. while the battle plays).
    ///  * Smart objects are found under the home root, so this keeps working while the home is hidden during battles.
    /// </summary>
    public class SmartObjectHomeAdapter : MonoBehaviour, IHomeStateProvider, IHomeSimulation
    {
        private IGamePhaseSource coordinator;
        private IHeroFighter adventurer;
        [Header("Home simulation (teammate's smart-object system)")]
        [SerializeField] private HeroSim heroSim;
        [SerializeField] private SimBrain brain;
        [SerializeField] private SimController controller;
        [Tooltip("Parent of the hero and all smart objects. Empty = the hero's root object.")]
        [SerializeField] private Transform homeRoot;

        [Header("Loop wiring")]

        [Header("Which needs describe home quality")]
        [Tooltip("The need a bed satisfies (Energy).")]
        [SerializeField] private NeedType restNeed;
        [Tooltip("The need the repair object satisfies (Armor). Empty = fixed fallback below.")]
        [SerializeField] private NeedType maintenanceNeed;
        [Tooltip("An object advertising this many need-points per minute counts as 100% quality.")]
        [SerializeField, Min(0.01f)] private float referenceGainPerMinute = 5f;
        [SerializeField, Range(0f, 1f)] private float fallbackRestQuality = 0.35f;
        [SerializeField, Range(0f, 1f)] private float fallbackMaintenanceQuality = 0.2f;

        [Header("Overnight fast-forward")]
        [SerializeField, Min(60f)] private float sleepMinutes = 480f;
        [SerializeField, Min(1f)] private float stepMinutes = 5f;
        [Tooltip("While asleep, needs decay at this fraction of the normal rate.")]
        [SerializeField, Range(0f, 1f)] private float sleepDecayFactor = 0.25f;

        private void Awake()
        {
            if (heroSim == null) heroSim = FindAnyObjectByType<HeroSim>();
            if (brain == null) brain = FindAnyObjectByType<SimBrain>();
            if (controller == null) controller = FindAnyObjectByType<SimController>();
            if (adventurer == null) adventurer = DungeonHousehold.Loop.SceneServices.Find<IHeroFighter>();
            if (coordinator == null) coordinator = DungeonHousehold.Loop.SceneServices.Find<IGamePhaseSource>();
        }

        private void OnEnable()
        {
            if (coordinator != null) coordinator.OnPhaseChanged += HandlePhaseChanged;
        }

        private void Start()
        {
            if (coordinator != null) HandlePhaseChanged(coordinator.CurrentPhase);
        }

        private void OnDisable()
        {
            if (coordinator != null) coordinator.OnPhaseChanged -= HandlePhaseChanged;
        }

        /// <summary>The hero only wanders / decays in real time while the player is planning.</summary>
        private void HandlePhaseChanged(GamePhase phase)
        {
            if (controller != null) controller.enabled = phase == GamePhase.ExpeditionPlanning;
        }

        /// <summary>All smart objects of the home, including ones under a hidden root. Re-scanned so newly placed objects count.</summary>
        private SmartObject[] FindObjects()
        {
            Transform root = homeRoot != null ? homeRoot : (heroSim != null ? heroSim.transform.root : null);
            return root != null ? root.GetComponentsInChildren<SmartObject>(true) : FindObjectsByType<SmartObject>();
        }

        public HomeQualitySnapshot GetHomeSnapshot()
        {
            SmartObject[] objects = FindObjects();
            return new HomeQualitySnapshot
            {
                restQualityNormalized = Quality(objects, restNeed, fallbackRestQuality),
                maintenanceQualityNormalized = Quality(objects, maintenanceNeed, fallbackMaintenanceQuality)
            };
        }

        private float Quality(SmartObject[] objects, NeedType need, float fallback)
        {
            if (need == null) return fallback;

            float bestRate = 0f;
            for (int i = 0; i < objects.Length; i++)
            {
                ActionData[] actions = objects[i].actions;
                if (actions == null) continue;

                for (int a = 0; a < actions.Length; a++)
                    bestRate = Mathf.Max(bestRate, RateFor(actions[a], need));
            }
            return Mathf.Clamp01(bestRate / referenceGainPerMinute);
        }

        private static float RateFor(ActionData action, NeedType need)
        {
            if (action == null || action.Ads == null || action.durationMinutes <= 0f) return 0f;

            float rate = 0f;
            for (int d = 0; d < action.Ads.Length; d++)
            {
                Advertisement ad = action.Ads[d];
                if (ad.need == need && ad.gain > 0f) rate = Mathf.Max(rate, ad.gain / action.durationMinutes);
            }
            return rate;
        }

        public void SleepUntilMorning(float recoveryMultiplier)
        {
            float mult = Mathf.Clamp01(recoveryMultiplier);
            HomeQualitySnapshot home = GetHomeSnapshot();
            HeroVitalsSnapshot before = adventurer != null ? adventurer.CaptureVitals() : default;

            if (heroSim != null)
            {
                SmartObject[] objects = FindObjects();
                bool restTracked = restNeed != null && heroSim.needs.ContainsKey(restNeed);
                ActionData bed = restTracked ? FindBestRestAction(objects) : null;

                float t = 0f;

                if (bed != null)
                {
                    float maxSleep = sleepMinutes * 0.75f;
                    while (t < maxSleep && !IsFullyRestored(bed))
                    {
                        float dt = Mathf.Min(stepMinutes, maxSleep - t);
                        heroSim.Decay(dt * sleepDecayFactor);
                        // Scaling the minutes scales the gain exactly (HeroSim.Apply = gain / duration * minutes):
                        // an unpaid night (multiplier < 1) therefore restores less.
                        heroSim.Apply(bed, dt * mult);
                        t += dt;
                    }
                }
                else if (restTracked)
                {
                    float gain = 100f * (0.25f + 0.65f * home.restQualityNormalized) * mult;
                    heroSim.needs[restNeed] = Mathf.Clamp(heroSim.needs[restNeed] + gain, 0f, 100f);
                    heroSim.Decay(sleepMinutes * sleepDecayFactor);
                    t = sleepMinutes;
                }

                while (t < sleepMinutes)
                {
                    float dt = Mathf.Min(stepMinutes, sleepMinutes - t);
                    heroSim.Decay(dt);

                    ActionData best = PickBestAction(objects);
                    if (best != null) heroSim.Apply(best, dt * mult);
                    t += dt;
                }
            }

            if (adventurer != null)
            {
                adventurer.SyncNow();
                adventurer.RecoverOvernight(home.restQualityNormalized, home.maintenanceQualityNormalized, mult);
                // Guarantee: a night always helps, even with a poor/missing bed or unlinked needs (prevents a rest-forever trap).
                adventurer.EnsureMinimumRecovery(before, home.restQualityNormalized, home.maintenanceQualityNormalized, mult);
            }
        }

        /// <summary>True when every need the action raises is (practically) full.</summary>
        private bool IsFullyRestored(ActionData action)
        {
            for (int i = 0; i < action.Ads.Length; i++)
            {
                Advertisement ad = action.Ads[i];
                if (ad.gain > 0f && heroSim.needs.TryGetValue(ad.need, out float value) && value < 99.5f) return false;
            }
            return true;
        }

        /// <summary>The action with the highest gain per minute for the rest need (the best bed).</summary>
        private ActionData FindBestRestAction(SmartObject[] objects)
        {
            ActionData best = null;
            float bestRate = 0f;

            for (int i = 0; i < objects.Length; i++)
            {
                SmartObject obj = objects[i];
                if (obj.actions == null || !(obj.IsFree || obj.occupant == heroSim)) continue;

                for (int a = 0; a < obj.actions.Length; a++)
                {
                    ActionData action = obj.actions[a];
                    if (!IsApplicable(action)) continue;

                    float rate = RateFor(action, restNeed);
                    if (rate > bestRate)
                    {
                        bestRate = rate;
                        best = action;
                    }
                }
            }
            return best;
        }

        /// <summary>Same scoring the hero uses (SimBrain.ScoreAction), but ignoring walking distance.</summary>
        private ActionData PickBestAction(SmartObject[] objects)
        {
            if (brain == null) return null;

            ActionData best = null;
            float bestScore = brain.minAcceptableScore;

            for (int i = 0; i < objects.Length; i++)
            {
                SmartObject obj = objects[i];
                if (obj.actions == null || !(obj.IsFree || obj.occupant == heroSim)) continue;

                for (int a = 0; a < obj.actions.Length; a++)
                {
                    ActionData action = obj.actions[a];
                    if (!IsApplicable(action)) continue;

                    float score = brain.ScoreAction(action);
                    if (score > bestScore)
                    {
                        bestScore = score;
                        best = action;
                    }
                }
            }
            return best;
        }

        /// <summary>HeroSim/SimBrain index needs[...] directly, so skip actions advertising a need the hero doesn't track.</summary>
        private bool IsApplicable(ActionData action)
        {
            if (action == null || action.Ads == null || action.durationMinutes <= 0f) return false;

            for (int i = 0; i < action.Ads.Length; i++)
            {
                if (action.Ads[i].need == null || !heroSim.needs.ContainsKey(action.Ads[i].need)) return false;
            }
            return true;
        }
    }
}
