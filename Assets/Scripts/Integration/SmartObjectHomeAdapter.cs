using System.Collections.Generic;
using UnityEngine;
using DungeonHousehold.Advisor.Data;
using DungeonHousehold.Advisor.Interfaces;
using DungeonHousehold.Loop;
using DungeonHousehold.Loop.Data;
using DungeonHousehold.Loop.Interfaces;

namespace DungeonHousehold.Integration
{
    /// <summary>
    /// Connects the loop to the smart-object home (HeroSim / SmartObject / SimBrain / SimController).
    ///
    ///  * Home quality is DERIVED from the objects in the scene: the best "gain per minute" any SmartObject
    ///    advertises for the chosen need, relative to a reference rate (so placing a better bed raises it).
    ///  * "Rest = jump to the next morning": runs the needs simulation headless for a night (no walking),
    ///    letting the hero's own scoring (SimBrain.ScoreAction) pick what to do, then heals/repairs the hero.
    ///  * The autonomous SimController is paused whenever the loop is not in the Planning phase.
    /// </summary>
    public class SmartObjectHomeAdapter : MonoBehaviour, IHomeStateProvider, IHomeSimulation
    {
        [Header("smart-object system")]
        [SerializeField] private HeroSim heroSim;
        [SerializeField] private SimBrain brain;
        [SerializeField] private SimController controller;

        [Header("Loop wiring")]
        [SerializeField] private AutoBattlerAdventurerAdapter adventurer;
        [SerializeField] private GameLoopCoordinator coordinator;

        [Header("Which needs describe home quality")]
        [Tooltip("The need a bed satisfies (usually Energy / Sleep).")]
        [SerializeField] private NeedType restNeed;
        [Tooltip("Optional: a need that gear repair/maintenance objects satisfy. Empty = fixed fallback below.")]
        [SerializeField] private NeedType maintenanceNeed;
        [Tooltip("An object advertising this many need-points per minute counts as 100% quality.")]
        [SerializeField, Min(0.01f)] private float referenceGainPerMinute = 1f;
        [SerializeField, Range(0f, 1f)] private float fallbackRestQuality = 0.35f;
        [SerializeField, Range(0f, 1f)] private float fallbackMaintenanceQuality = 0.2f;

        [Header("Overnight fast-forward")]
        [SerializeField, Min(60f)] private float sleepMinutes = 480f;
        [SerializeField, Min(1f)] private float stepMinutes = 5f;
        [Tooltip("While asleep, needs decay at this fraction of the normal rate (a sleeping hero doesn't get hungry as fast).")]
        [SerializeField, Range(0f, 1f)] private float sleepDecayFactor = 0.25f;

        private void Awake()
        {
            if (heroSim == null) heroSim = FindAnyObjectByType<HeroSim>();
            if (brain == null) brain = FindAnyObjectByType<SimBrain>();
            if (controller == null) controller = FindAnyObjectByType<SimController>();
            if (adventurer == null) adventurer = FindAnyObjectByType<AutoBattlerAdventurerAdapter>();
            if (coordinator == null) coordinator = FindAnyObjectByType<GameLoopCoordinator>();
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

        // ------------------------------------------------------------------ IHomeStateProvider

        public HomeQualitySnapshot GetHomeSnapshot()
        {
            SmartObject[] objects = FindObjectsByType<SmartObject>(FindObjectsSortMode.None);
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
                {
                    ActionData action = actions[a];
                    if (action == null || action.Ads == null || action.durationMinutes <= 0f) continue;

                    for (int d = 0; d < action.Ads.Length; d++)
                    {
                        Advertisement ad = action.Ads[d];
                        if (ad.need == need && ad.gain > 0f)
                            bestRate = Mathf.Max(bestRate, ad.gain / action.durationMinutes);
                    }
                }
            }
            return Mathf.Clamp01(bestRate / referenceGainPerMinute);
        }

        // ------------------------------------------------------------------ IHomeSimulation

        public void SleepUntilMorning(float recoveryMultiplier)
        {
            float mult = Mathf.Clamp01(recoveryMultiplier);
            HomeQualitySnapshot home = GetHomeSnapshot();

            if (heroSim != null)
            {
                SmartObject[] objects = FindObjectsByType<SmartObject>(FindObjectsSortMode.None);
                bool restTracked = restNeed != null && heroSim.needs.ContainsKey(restNeed);

                // The hero SLEEPS: it uses the best bed on purpose, independent of the brain's urgency scoring
                // (which would not pick a bed while the need is very low).
                ActionData bed = restTracked ? FindBestRestAction(objects) : null;

                for (float t = 0f; t < sleepMinutes; t += stepMinutes)
                {
                    float dt = Mathf.Min(stepMinutes, sleepMinutes - t);

                    if (restTracked)
                    {
                        heroSim.Decay(dt * sleepDecayFactor);

                        // Scaling the minutes scales the gain exactly (HeroSim.Apply = gain / duration * minutes):
                        // an unpaid night (multiplier < 1) therefore restores less.
                        if (bed != null)
                        {
                            heroSim.Apply(bed, dt * mult);
                        }
                        else
                        {
                            // No bed in the scene: sleeping on the floor still helps a little (quality-based fallback).
                            float gain = 100f * (0.25f + 0.65f * home.restQualityNormalized) * mult * (dt / sleepMinutes);
                            heroSim.needs[restNeed] = Mathf.Clamp(heroSim.needs[restNeed] + gain, 0f, 100f);
                        }
                    }
                    else
                    {
                        // No rest need configured: let the hero's own scoring decide what to do overnight.
                        heroSim.Decay(dt);
                        ActionData best = PickBestAction(objects);
                        if (best != null) heroSim.Apply(best, dt * mult);
                    }
                }
            }

            if (adventurer != null)
                adventurer.RecoverOvernight(home.restQualityNormalized, home.maintenanceQualityNormalized, mult);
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

                    for (int d = 0; d < action.Ads.Length; d++)
                    {
                        Advertisement ad = action.Ads[d];
                        if (ad.need != restNeed || ad.gain <= 0f) continue;

                        float rate = ad.gain / action.durationMinutes;
                        if (rate > bestRate)
                        {
                            bestRate = rate;
                            best = action;
                        }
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