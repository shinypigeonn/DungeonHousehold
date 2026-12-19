using System;
using UnityEngine;
using DungeonHousehold.Advisor.Data;
using DungeonHousehold.Advisor.Interfaces;
using DungeonHousehold.Loop.Data;
using DungeonHousehold.Loop.Interfaces;

namespace DungeonHousehold.Integration
{
    /// <summary>
    /// Connects the advisor/loop to the hero (AutoBattler.PlayerBattler).
    /// READS the hero into an AdventurerSnapshot and WRITES the consequences of a dungeon run back.
    ///
    /// Things the hero does not have, which this adapter fills in:
    ///  - Energy:  read from a HeroSim need (assign Energy Need), otherwise a simple internal value.
    ///  - Gear durability: owned here until another system claims it.
    ///  - Gold: NOT used. ResourceManager is the single authority for gold.
    /// NOTE: namespace-qualified names are used on purpose (AutoBattler.* and DungeonHousehold.* both define
    /// DamageType / EquipmentSlots / Equipment).
    /// </summary>
    public class AutoBattlerAdventurerAdapter : MonoBehaviour,
        IAdventurerDataProvider, IAdventurerStateWriter, IStateChangeNotifier, IResettable
    {
        [Header("Hero (combat system)")]
        [SerializeField] private AutoBattler.PlayerBattler player;

        [Header("Energy (optional: comes from the smart-object needs)")]
        [SerializeField] private HeroSim heroSim;
        [Tooltip("The NeedType that represents energy / tiredness. Empty = use the internal fallback energy below.")]
        [SerializeField] private NeedType energyNeed;
        [SerializeField, Range(0f, 1f)] private float fallbackEnergy = 1f;

        [Header("Gear durability (owned here)")]
        [SerializeField, Range(0f, 1f)] private float gearDurability = 1f;

        [Header("Change notification")]
        [Tooltip("The advisor is re-run when energy has moved by at least this much (needs decay every frame).")]
        [SerializeField, Range(0.005f, 0.2f)] private float energyNotifyStep = 0.02f;

        public event Action OnStateChanged;

        private AutoBattler.PlayerBattler.PlayerSnapshot initialSnapshot;
        private bool hasInitialSnapshot;
        private float lastReportedEnergy = -1f;

        public AutoBattler.PlayerBattler Player => player;
        public float GearDurability => gearDurability;

        private void Awake()
        {
            if (player == null) player = FindAnyObjectByType<AutoBattler.PlayerBattler>();
            if (heroSim == null) heroSim = FindAnyObjectByType<HeroSim>();

            if (player == null)
            {
                Debug.LogError("[AutoBattlerAdventurerAdapter] No PlayerBattler found/assigned!", this);
                return;
            }

            initialSnapshot = player.CreateSnapshot();
            hasInitialSnapshot = true;
        }

        private void OnEnable()
        {
            if (player == null) return;
            player.OnHealthChanged += HandleVitalsChanged;
            player.OnManaChanged += HandleVitalsChanged;
            player.OnLevelUp += HandleLevelUp;
        }

        private void OnDisable()
        {
            if (player == null) return;
            player.OnHealthChanged -= HandleVitalsChanged;
            player.OnManaChanged -= HandleVitalsChanged;
            player.OnLevelUp -= HandleLevelUp;
        }

        private void HandleVitalsChanged(double current, double max) => NotifyChanged();
        private void HandleLevelUp(ulong level) => NotifyChanged();

        private void Update()
        {
            // Needs decay continuously; only wake the advisor when energy moved noticeably.
            float energy = ReadEnergy();
            if (Mathf.Abs(energy - lastReportedEnergy) >= energyNotifyStep)
            {
                lastReportedEnergy = energy;
                NotifyChanged();
            }
        }

        public void NotifyExternalChange() => NotifyChanged();
        private void NotifyChanged() => OnStateChanged?.Invoke();

        // ------------------------------------------------------------------ IAdventurerDataProvider

        public AdventurerSnapshot GetAdventurerSnapshot()
        {
            if (player == null) return default;

            AutoBattler.PlayerBattler.PlayerSnapshot s = player.CreateSnapshot();
            double maxHealth = Math.Max(1.0, s.MaxHealth);

            return new AdventurerSnapshot
            {
                healthNormalized = Mathf.Clamp01((float)(s.Health / maxHealth)),
                energyNormalized = ReadEnergy(),
                gearDurabilityNormalized = gearDurability,
                attackPower = (float)player.CalculateAttack(),
                defensePower = (float)ComputeDefense(s)
            };
        }

        /// <summary>Defense = (1 + sum of gear boosts) * base defense (same formula as Battler.CalculateDefense, which is protected).</summary>
        public static double ComputeDefense(in AutoBattler.PlayerBattler.PlayerSnapshot s)
        {
            double sum = 1.0;
            AutoBattler.Equipment[] gear = s.EquippedGearCopy;
            if (gear != null)
            {
                for (int i = 0; i < gear.Length; i++) sum += gear[i].DefenseBoost;
            }
            return sum * s.BaseDefense;
        }

        // ------------------------------------------------------------------ IAdventurerStateWriter

        public void ApplyExpeditionResult(in ExpeditionResult result)
        {
            if (player == null) return;

            // Health: set exactly (ChangeHealth would apply the hero's defense to the damage).
            AutoBattler.PlayerBattler.PlayerSnapshot s = player.CreateSnapshot();
            double maxHealth = Math.Max(1.0, s.MaxHealth);
            s.Health = Math.Max(1.0, s.Health - result.healthLost * maxHealth); // beaten, never dead
            s.IsAlive = true;
            s.HealthPotions = Math.Max(0, s.HealthPotions - result.healthPotionsConsumed);
            s.ManaPotions = Math.Max(0, s.ManaPotions - result.manaPotionsConsumed);
            player.RestoreFromSnapshot(s);

            // RestoreFromSnapshot raises no events: poke the vitals so UI (health bars) refreshes.
            player.ChangeHealth(0.0, AutoBattler.DamageType.HEAL);
            player.ChangeMana(0.0);

            if (result.xpEarned > 0.0) player.AddXP(result.xpEarned); // may level up (heals a little, raises stats)

            AddEnergy(-result.energyConsumed);
            gearDurability = Mathf.Clamp01(gearDurability - result.durabilityLost);
            NotifyChanged();
        }

        /// <summary>Called by the home adapter after a night: heal and repair according to the home's quality.</summary>
        public void RecoverOvernight(float restQuality, float maintenanceQuality, float recoveryMultiplier)
        {
            if (player == null) return;

            float mult = Mathf.Clamp01(recoveryMultiplier);
            AutoBattler.PlayerBattler.PlayerSnapshot s = player.CreateSnapshot();

            player.ChangeHealth(s.MaxHealth * (0.20 + 0.60 * restQuality) * mult, AutoBattler.DamageType.HEAL);
            player.ChangeMana(player.CurrentMaxMana); // mana is fully restored overnight

            gearDurability = Mathf.Clamp01(gearDurability + (0.10f + 0.50f * maintenanceQuality) * mult);

            // With a real energy need the smart objects (beds) restore it; otherwise use the simple model.
            if (!HasEnergyNeed()) fallbackEnergy = Mathf.Clamp01(fallbackEnergy + (0.25f + 0.65f * restQuality) * mult);

            NotifyChanged();
        }

        // ------------------------------------------------------------------ IResettable

        public void ResetState()
        {
            if (player != null && hasInitialSnapshot)
            {
                player.RestoreFromSnapshot(initialSnapshot);
                player.ChangeHealth(0.0, AutoBattler.DamageType.HEAL);
                player.ChangeMana(0.0);
            }

            gearDurability = 1f;
            fallbackEnergy = 1f;
            if (HasEnergyNeed()) heroSim.needs[energyNeed] = energyNeed.startValue;

            lastReportedEnergy = -1f;
            NotifyChanged();
        }

        // ------------------------------------------------------------------ energy helpers

        private bool HasEnergyNeed() => heroSim != null && energyNeed != null && heroSim.needs.ContainsKey(energyNeed);

        private float ReadEnergy()
        {
            if (HasEnergyNeed()) return Mathf.Clamp01(heroSim.needs[energyNeed] / 100f);
            return fallbackEnergy;
        }

        private void AddEnergy(float deltaNormalized)
        {
            if (HasEnergyNeed())
                heroSim.needs[energyNeed] = Mathf.Clamp(heroSim.needs[energyNeed] + deltaNormalized * 100f, 0f, 100f);
            else
                fallbackEnergy = Mathf.Clamp01(fallbackEnergy + deltaNormalized);
        }
    }
}
