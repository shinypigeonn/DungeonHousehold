using System;
using UnityEngine;
using DungeonHousehold.Stats;

namespace DungeonHousehold.Integration
{
    /// <summary>
    /// Connects the stats teammate's character (StatsComponent: level, XP, vitals, equipment, inventory) to the combat
    /// teammate's fighter (AutoBattler.PlayerBattler) WITHOUT changing either of them.
    ///
    ///   StatsComponent  = the TRUTH for who the hero is (level, XP, HP, mana, attack / defense incl. equipped items).
    ///   PlayerBattler   = the hero as the combat code sees it. It is a COPY that this link keeps up to date:
    ///        PUSH  (stats -> fighter)  whenever a stat, the level, HP, mana or the equipment changes, and before every forecast.
    ///        PULL  (fighter -> stats)  once, when an expedition is over: remaining HP goes back to the stats vitals, the XP the
    ///                                  adventure earned is added with CharacterStats.AddExperience (so the level-up curve is the stats
    ///                                  teammate's, and the UI updates by itself).
    ///   While an expedition is playing the link is LOCKED (nothing is pushed over the running fight).
    ///
    /// Armor integrity, potions and the fighter's own gold counter stay with the fighter (the stats system has no such fields).
    /// The fighter's own XP / level-up is switched off on purpose (its XP is parked far below zero on every push), otherwise the hero would
    /// level up twice: once by the combat code's curve and once by the stats curve.
    ///
    /// Namespace-qualified names are used on purpose: AutoBattler.* and DungeonHousehold.* both define Equipment / EquipmentSlots / DamageType.
    /// </summary>
    public class HeroStatsLink : MonoBehaviour, IHeroStatsLink
    {
        [SerializeField] private StatsComponent stats;
        [SerializeField] private PlayerInventoryComponent inventory;
        [SerializeField] private AutoBattler.PlayerBattler player;

        /// <summary>Something the advisor reads has changed (stats, equipment, vitals).</summary>
        public event Action OnChanged;

        private const double ParkedXp = -1e12; // the fighter's own level-ups never trigger

        private bool initialized;
        private bool dirty;
        private bool suppress;
        private int initialLevel = 1;

        public bool Locked { get; private set; }
        public StatsComponent Stats => stats;
        public PlayerInventoryComponent Inventory => inventory;
        public bool IsLinked => EnsureInit();

        private void Awake()
        {
            Resolve();
        }

        private void Resolve()
        {
            if (stats == null) stats = FindAnyObjectByType<StatsComponent>();
            if (inventory == null) inventory = FindAnyObjectByType<PlayerInventoryComponent>();
            if (player == null) player = FindAnyObjectByType<AutoBattler.PlayerBattler>();
        }

        /// <summary>The stats are created in StatsComponent.Awake: link up lazily the first time somebody needs us.</summary>
        private bool EnsureInit()
        {
            if (initialized) return true;
            if (stats == null || player == null) Resolve();
            if (stats == null || player == null || stats.Stats == null) return false;

            CharacterStats c = stats.Stats;
            initialLevel = c.Level;

            c.StatChanged += HandleStatChanged;
            c.LevelChanged += HandleLevelChanged;
            c.Health.Changed += HandleVitalChanged;
            c.Mana.Changed += HandleVitalChanged;

            initialized = true;
            dirty = true;
            Flush();
            return true;
        }

        private void Start() => EnsureInit();

        private void OnDestroy()
        {
            if (!initialized || stats == null || stats.Stats == null) return;
            CharacterStats c = stats.Stats;
            c.StatChanged -= HandleStatChanged;
            c.LevelChanged -= HandleLevelChanged;
            c.Health.Changed -= HandleVitalChanged;
            c.Mana.Changed -= HandleVitalChanged;
        }

        private void HandleStatChanged(Stat _) => MarkDirty();
        private void HandleLevelChanged(int _) => MarkDirty();
        private void HandleVitalChanged(Vital _) => MarkDirty();

        private void MarkDirty()
        {
            if (suppress) return;
            dirty = true;
        }

        private void LateUpdate()
        {
            if (dirty) Flush();
        }

        public float HealthFraction
        {
            get
            {
                if (!EnsureInit()) return 0f;
                float max = Mathf.Max(1f, stats.Stats.Health.Max.Value);
                return Mathf.Clamp01(stats.Stats.Health.Current / max);
            }
        }

        public int Level => EnsureInit() ? stats.Stats.Level : 0;

        /// <summary>XP collected towards the next level (only useful together with Level).</summary>
        public float Experience => EnsureInit() ? stats.Stats.Experience : 0f;

        /// <summary>Total XP ever earned (level thresholds added up), handy for 'did the hero gain XP?' checks.</summary>
        public float TotalExperience
        {
            get
            {
                if (!EnsureInit()) return 0f;
                float total = stats.Stats.Experience;
                for (int l = 1; l < stats.Stats.Level; l++) total += 50f * l * l;
                return total;
            }
        }

        /// <summary>Sets HP to a fraction of max. 'beaten, never dead': at least 1 HP.</summary>
        public void SetHealthFraction(float fraction)
        {
            if (!EnsureInit()) return;
            Vital hp = stats.Stats.Health;
            float max = Mathf.Max(1f, hp.Max.Value);
            float target = Mathf.Clamp(max * Mathf.Clamp01(fraction), 1f, max);
            hp.Change(target - hp.Current);
            Flush();
        }

        public void RefillMana()
        {
            if (!EnsureInit()) return;
            stats.Stats.Mana.Fill();
            Flush();
        }

        public void AddExperience(double amount)
        {
            if (!EnsureInit() || amount <= 0.0) return;
            stats.Stats.AddExperience((float)amount);
            Flush();
        }

        /// <summary>Pushes a pending change to the fighter. Call before reading the fighter or simulating a fight.</summary>
        public void Flush()
        {
            if (!initialized) { if (!EnsureInit()) return; }
            if (!dirty || Locked) return;
            Push();
        }

        /// <summary>Unconditionally copies the stats onto the fighter.</summary>
        public void Push()
        {
            if (!EnsureInit() || Locked) return;
            dirty = false;

            CharacterStats c = stats.Stats;
            AutoBattler.PlayerBattler.PlayerSnapshot s = player.CreateSnapshot();

            double maxHealth = Math.Max(1.0, c.Get(StatType.MAX_HEALTH));
            s.MaxHealth = maxHealth;
            s.Health = Math.Min(maxHealth, Math.Max(1.0, c.Health.Current));
            double maxMana = Math.Max(0.0, c.Get(StatType.MAX_MANA));
            s.MaxMana = maxMana;
            s.Mana = Math.Min(maxMana, Math.Max(0.0, c.Mana.Current));

            s.Level = (ulong)Math.Max(1, c.Level);
            s.XP = ParkedXp;

            // Equipment is already inside these numbers (items modify the stats): the fighter's own gear stays empty.
            s.BaseAttack = c.Get(StatType.ATTACK);
            s.BaseMagAttack = c.Get(StatType.MAGIC_ATTACK);
            s.BaseDefense = c.Get(StatType.DEFENSE);
            s.BaseMagDefense = c.Get(StatType.MAGIC_DEFENSE);

            int slots = s.EquippedGearCopy != null ? s.EquippedGearCopy.Length : 0;
            var gear = new AutoBattler.Equipment[slots];
            for (int i = 0; i < slots; i++) gear[i] = new AutoBattler.Equipment((AutoBattler.EquipmentSlots)i);
            s.EquippedGearCopy = gear;
            s.IsAlive = true;

            player.RestoreFromSnapshot(s);
            // RestoreFromSnapshot raises no events: poke the vitals so the battle UI's bars refresh.
            player.ChangeHealth(0.0, AutoBattler.DamageType.HEAL);
            player.ChangeMana(0.0);

            OnChanged?.Invoke();
        }

        /// <summary>Called right before the BattleManager starts: nothing may be pushed over the running fight.</summary>
        public void LockForExpedition()
        {
            if (!EnsureInit()) return;
            Flush();
            Locked = true;
        }

        /// <summary>
        /// The expedition is over: bring the result back into the stats (HP, mana, XP), unlock and re-sync the fighter.
        /// </summary>
        public void PullAfterExpedition(double xpEarned)
        {
            if (!EnsureInit()) { Locked = false; return; }

            suppress = true;
            try
            {
                CharacterStats c = stats.Stats;
                float hp = (float)Math.Max(1.0, player.CurrentHealth);
                c.Health.Change(hp - c.Health.Current);
                c.Mana.Fill();
                if (xpEarned > 0.0) c.AddExperience((float)xpEarned);
            }
            finally
            {
                suppress = false;
                Locked = false;
            }

            dirty = true;
            Push();
        }

        /// <summary>Back to the starting hero: starting level, full vitals, nothing equipped, bag back to its starting items.</summary>
        public void ResetHero()
        {
            if (!EnsureInit()) return;

            suppress = true;
            try
            {
                Locked = false;
                CharacterStats c = stats.Stats;

                foreach (EquipmentSlots slot in Enum.GetValues(typeof(EquipmentSlots)))
                    stats.Equipment.Unequip(slot);

                if (inventory != null && inventory.Inventory != null)
                {
                    var items = new System.Collections.Generic.List<Item>(inventory.Inventory.Items);
                    foreach (Item item in items) inventory.Inventory.Remove(item);

                    var starting = inventory.StartingItems;
                    if (starting != null)
                    {
                        foreach (ItemData data in starting) if (data != null) inventory.Inventory.Add(data.CreateItem());
                    }
                }

                c.ResetExperience();
                c.SetLevel(initialLevel);
                c.Health.Fill();
                c.Mana.Fill();
            }
            finally
            {
                suppress = false;
            }

            dirty = true;
            Push();
        }
    }
}
