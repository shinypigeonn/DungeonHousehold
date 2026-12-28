using System;
using UnityEngine;
using DungeonHousehold.Advisor.Data;
using DungeonHousehold.Advisor.Interfaces;
using DungeonHousehold.Loop.Data;
using DungeonHousehold.Loop.Interfaces;

namespace DungeonHousehold.Integration
{
    /// <summary>
    /// Connects the advisor/loop to the hero (AutoBattler.PlayerBattler) and keeps it in step with the home simulation.
    ///
    ///  * With a HeroStatsLink in the scene (the real game) the stats system is the truth for HP / level / XP / attack / defense
    ///    and the PlayerBattler is its combat copy. Without one the PlayerBattler is used on its own (stand-alone combat tests).
    ///  * READS the hero into an AdventurerSnapshot. Gear durability IS the hero's armor integrity (single source of truth).
    ///  * WRITES the consequences of an expedition back (see ExpeditionResult.stateAlreadyApplied).
    ///  * SYNCS the home needs with the hero both ways, so what the hero does at home matters on the next run:
    ///      Health need  &lt;-&gt; HP %          (sleeping in the bed heals the real hero)
    ///      Armor need   &lt;-&gt; armor integrity (repairing at the workbench repairs the real armor)
    ///      Energy need  -> read for the advisor (the fight itself doesn't use it)
    ///  * Gold is NOT used here: ResourceManager is the only wallet (the hero's own Gold is zeroed after each run).
    /// Namespace-qualified names are used on purpose (AutoBattler.* and DungeonHousehold.* both define DamageType / Equipment).
    /// </summary>
    public class AutoBattlerAdventurerAdapter : MonoBehaviour,
        IAdventurerDataProvider, IAdventurerStateWriter, IStateChangeNotifier, IResettable, IHeroFighter
    {
        private IHeroStatsLink statsLink;
        [Header("Hero (teammate's combat system)")]
        [SerializeField] private AutoBattler.PlayerBattler player;

        [Header("Home needs (HeroSim) that mirror the hero. Leave empty to ignore.")]
        [SerializeField] private HeroSim heroSim;
        [Tooltip("Read-only: how rested the hero is.")]
        [SerializeField] private NeedType energyNeed;
        [Tooltip("Two-way link with the hero's HP percentage.")]
        [SerializeField] private NeedType healthNeed;
        [Tooltip("Two-way link with the hero's armor integrity percentage.")]
        [SerializeField] private NeedType armorNeed;
        [SerializeField] private bool syncNeeds = true;
        [Tooltip("Used when there is no Energy need: a simple stamina value drained by runs and restored by sleep.")]
        [SerializeField, Range(0f, 1f)] private float fallbackEnergy = 1f;

        [Header("Change notification")]
        [Tooltip("The advisor is re-run when energy has moved by at least this much (needs decay every frame).")]
        [SerializeField, Range(0.005f, 0.2f)] private float energyNotifyStep = 0.02f;

        public event Action OnStateChanged;

        private AutoBattler.PlayerBattler.PlayerSnapshot initialSnapshot;
        private bool hasInitialSnapshot;
        private float lastReportedEnergy = -1f;

        // two-way sync memory
        private float lastHealthNeed = -1f, lastHealthPct = -1f;
        private float lastArmorNeed = -1f;
        private int lastArmor = -1;

        public AutoBattler.PlayerBattler Player => player;
        private bool Linked => statsLink != null && statsLink.IsLinked;

        /// <summary>The hero's level (stats system when linked, otherwise the combat code's).</summary>
        public int HeroLevel => Linked ? statsLink.Level : (player != null ? (int)player.CurrentLevel : 0);
        /// <summary>Total XP ever earned (monotonic), for 'did the hero gain XP' checks.</summary>
        public double HeroTotalXp => Linked ? statsLink.TotalExperience : (player != null ? player.CurrentXP : 0.0);

        private void Awake()
        {
            if (player == null) player = FindAnyObjectByType<AutoBattler.PlayerBattler>();
            if (heroSim == null) heroSim = FindAnyObjectByType<HeroSim>();
            if (statsLink == null) statsLink = DungeonHousehold.Loop.SceneServices.Find<IHeroStatsLink>();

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
            if (statsLink != null) statsLink.OnChanged += NotifyChanged;
        }

        private void OnDisable()
        {
            if (player == null) return;
            player.OnHealthChanged -= HandleVitalsChanged;
            player.OnManaChanged -= HandleVitalsChanged;
            player.OnLevelUp -= HandleLevelUp;
            if (statsLink != null) statsLink.OnChanged -= NotifyChanged;
        }

        private void HandleVitalsChanged(double current, double max) => NotifyChanged();
        private void HandleLevelUp(ulong level) => NotifyChanged();

        private void Update()
        {
            SyncNow();

            float energy = ReadEnergy();
            if (Mathf.Abs(energy - lastReportedEnergy) >= energyNotifyStep)
            {
                lastReportedEnergy = energy;
                NotifyChanged();
            }
        }

        public void NotifyExternalChange() => NotifyChanged();
        private void NotifyChanged() => OnStateChanged?.Invoke();

        public AdventurerSnapshot GetAdventurerSnapshot()
        {
            if (player == null) return default;

            SyncNow();

            AutoBattler.PlayerBattler.PlayerSnapshot s = player.CreateSnapshot();
            double maxHealth = Math.Max(1.0, s.MaxHealth);

            return new AdventurerSnapshot
            {
                healthNormalized = Linked ? statsLink.HealthFraction : Mathf.Clamp01((float)(s.Health / maxHealth)),
                energyNormalized = ReadEnergy(),
                gearDurabilityNormalized = Mathf.Clamp01(s.ArmorIntegrity / 100f),
                attackPower = (float)player.CalculateAttack(),
                defensePower = (float)ComputeDefense(s)
            };
        }

        /// <summary>Defense = (1 + gear boosts) x base defense x armor integrity (same as PlayerBattler.CalculateDefense, which is protected).</summary>
        public static double ComputeDefense(in AutoBattler.PlayerBattler.PlayerSnapshot s)
        {
            double sum = 1.0;
            AutoBattler.Equipment[] gear = s.EquippedGearCopy;
            if (gear != null)
            {
                for (int i = 0; i < gear.Length; i++) sum += gear[i].DefenseBoost;
            }
            return sum * s.BaseDefense * (s.ArmorIntegrity / 100.0);
        }

        public void ApplyExpeditionResult(in ExpeditionResult result)
        {
            if (player == null) return;
            if (Linked) statsLink.Flush();

            if (result.stateAlreadyApplied)
                ReviveAndEmptyWallet();
            else
                ApplyOutcomeToHero(result);

            AddEnergy(-result.energyConsumed);

            SyncResetMemory();
            SyncNow();
            NotifyChanged();
        }

        private void ApplyOutcomeToHero(in ExpeditionResult result)
        {
            AutoBattler.PlayerBattler.PlayerSnapshot s = player.CreateSnapshot();
            s.HealthPotions = Math.Max(0, s.HealthPotions - result.healthPotionsConsumed);
            s.ManaPotions = Math.Max(0, s.ManaPotions - result.manaPotionsConsumed);
            s.ArmorIntegrity = Mathf.Clamp(s.ArmorIntegrity - Mathf.RoundToInt(result.durabilityLost * 100f), 0, 100);

            if (Linked)
            {
                // The stats system owns HP and XP: potions and armor stay with the fighter.
                player.RestoreFromSnapshot(s);
                statsLink.SetHealthFraction(statsLink.HealthFraction - result.healthLost);
                statsLink.AddExperience(result.xpEarned);
                statsLink.Push();
                return;
            }

            double maxHealth = Math.Max(1.0, s.MaxHealth);
            double fraction = Mathf.Clamp01((float)(s.Health / maxHealth)) - result.healthLost;
            s.Health = Math.Max(1.0, maxHealth * Math.Max(0.0, fraction));
            s.IsAlive = true;
            player.RestoreFromSnapshot(s);
            PokeVitals();

            if (result.xpEarned > 0.0) player.AddXP(result.xpEarned);
        }

        /// <summary>After a BattleManager adventure: the hero is 'beaten, not dead', and its own gold counter is not a second wallet.</summary>
        private void ReviveAndEmptyWallet()
        {
            AutoBattler.PlayerBattler.PlayerSnapshot s = player.CreateSnapshot();
            s.Gold = 0;
            if (s.Health < 1.0) s.Health = 1.0;
            s.IsAlive = true;
            player.RestoreFromSnapshot(s);
            PokeVitals();
            if (Linked) statsLink.SetHealthFraction(statsLink.HealthFraction);
        }

        /// <summary>The hero must be alive before an adventure starts (the BattleManager would otherwise heal it for free).</summary>
        public void EnsureAlive()
        {
            if (player == null) return;
            if (Linked) statsLink.Flush();
            if (player.CheckAlive && player.CurrentHealth >= 1.0) return;
            ReviveAndEmptyWallet();
        }

        /// <summary>RestoreFromSnapshot raises no events: poke the vitals so UI (health bars) refresh.</summary>
        private void PokeVitals()
        {
            player.ChangeHealth(0.0, AutoBattler.DamageType.HEAL);
            player.ChangeMana(0.0);
        }

        /// <summary>Fallback recovery for anything the home sim does not already do (needs not linked). Called after a night.</summary>
        public void RecoverOvernight(float restQuality, float maintenanceQuality, float recoveryMultiplier)
        {
            if (player == null) return;

            float mult = Mathf.Clamp01(recoveryMultiplier);

            if (!NeedLinked(healthNeed))
                SetHealthPercent(Mathf.Min(100f, HealthPercent() + 100f * (0.20f + 0.60f * restQuality) * mult));

            if (!NeedLinked(armorNeed))
                player.SetArmorIntegrity(player.CurrentArmorIntegrity + Mathf.RoundToInt((10f + 50f * maintenanceQuality) * mult));

            if (Linked) statsLink.RefillMana();
            else player.ChangeMana(player.CurrentMaxMana);

            if (!HasEnergyNeed()) fallbackEnergy = Mathf.Clamp01(fallbackEnergy + (0.25f + 0.65f * restQuality) * mult);

            SyncNow();
            NotifyChanged();
        }

        public HeroVitalsSnapshot CaptureVitals()
        {
            if (player == null) return default;
            SyncNow();
            return new HeroVitalsSnapshot { healthPercent = HealthPercent(), armor = player.CurrentArmorIntegrity, energy = ReadEnergy() };
        }

        /// <summary>
        /// Safety net after a night: whatever the home sim did (a poor or missing bed, needs that were not linked),
        /// the hero ends up with at LEAST the fallback recovery. Without it a weak home could leave the hero too hurt
        /// to ever embark again, and the loop would rest forever.
        /// </summary>
        public void EnsureMinimumRecovery(in HeroVitalsSnapshot before, float restQuality, float maintenanceQuality, float recoveryMultiplier)
        {
            if (player == null) return;

            float mult = Mathf.Clamp01(recoveryMultiplier);
            SyncNow();

            float minHealth = Mathf.Min(100f, before.healthPercent + (20f + 60f * restQuality) * mult);
            if (HealthPercent() < minHealth) SetHealthPercent(minHealth);

            int minArmor = Mathf.Min(100, before.armor + Mathf.RoundToInt((10f + 50f * maintenanceQuality) * mult));
            if (player.CurrentArmorIntegrity < minArmor) player.SetArmorIntegrity(minArmor);

            float minEnergy = Mathf.Min(1f, before.energy + (0.25f + 0.65f * restQuality) * mult);
            if (ReadEnergy() < minEnergy) AddEnergy(minEnergy - ReadEnergy());

            SyncResetMemory();
            SyncNow();
            NotifyChanged();
        }

        public void ResetState()
        {
            if (player != null && hasInitialSnapshot)
            {
                player.RestoreFromSnapshot(initialSnapshot);
                PokeVitals();
            }
            if (Linked) statsLink.ResetHero();

            fallbackEnergy = 1f;
            if (HasEnergyNeed()) heroSim.needs[energyNeed] = energyNeed.startValue;

            SyncResetMemory();
            lastReportedEnergy = -1f;
            SyncNow();
            NotifyChanged();
        }

        private bool NeedLinked(NeedType need) => syncNeeds && heroSim != null && need != null && heroSim.needs.ContainsKey(need);

        /// <summary>Forget what was synced: the next sync treats the HERO as the truth and updates the needs from it.</summary>
        private void SyncResetMemory()
        {
            lastHealthNeed = -1f;
            lastArmorNeed = -1f;
        }

        public void SyncNow()
        {
            if (player == null) return;
            if (statsLink != null) statsLink.Flush();
            SyncHealth();
            SyncArmor();
        }

        private float HealthPercent()
        {
            if (Linked) return statsLink.HealthFraction * 100f;
            double max = Math.Max(1.0, player.CurrentMaxHealth);
            return (float)(player.CurrentHealth / max * 100.0);
        }

        private void SyncHealth()
        {
            if (!NeedLinked(healthNeed)) return;

            float need = heroSim.needs[healthNeed];
            float pct = HealthPercent();

            if (lastHealthNeed < 0f)
            {
                heroSim.needs[healthNeed] = pct;
                lastHealthNeed = pct;
                lastHealthPct = pct;
                return;
            }

            bool needMoved = Mathf.Abs(need - lastHealthNeed) > 0.05f;
            bool heroMoved = Mathf.Abs(pct - lastHealthPct) > 0.05f;

            if (heroMoved) heroSim.needs[healthNeed] = pct;
            else if (needMoved) SetHealthPercent(need);

            lastHealthNeed = heroSim.needs[healthNeed];
            lastHealthPct = HealthPercent();
        }

        private void SetHealthPercent(float percent)
        {
            if (Linked)
            {
                statsLink.SetHealthFraction(percent / 100f);
                return;
            }

            AutoBattler.PlayerBattler.PlayerSnapshot s = player.CreateSnapshot();
            double max = Math.Max(1.0, s.MaxHealth);
            s.Health = Math.Max(1.0, Math.Min(max, max * percent / 100.0));
            s.IsAlive = true;
            player.RestoreFromSnapshot(s);
            PokeVitals();
        }

        private void SyncArmor()
        {
            if (!NeedLinked(armorNeed)) return;

            float need = heroSim.needs[armorNeed];
            int armor = player.CurrentArmorIntegrity;

            if (lastArmorNeed < 0f)
            {
                heroSim.needs[armorNeed] = armor;
                lastArmorNeed = armor;
                lastArmor = armor;
                return;
            }

            bool needMoved = Mathf.Abs(need - lastArmorNeed) > 0.05f;
            bool armorMoved = armor != lastArmor;

            if (armorMoved) heroSim.needs[armorNeed] = armor;
            else if (needMoved) player.SetArmorIntegrity(Mathf.RoundToInt(need));

            lastArmorNeed = heroSim.needs[armorNeed];
            lastArmor = player.CurrentArmorIntegrity;
        }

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
