using System;
using System.Collections.Generic;

namespace DungeonHousehold.Stats
{
    // Plain C# class: works for the player and enemies, with or without a scene.
    public class CharacterStats
    {
        // TEMPORARY formulas - change the numbers here, nowhere else
        const float HealthPerVitality = 10f;
        const float ManaPerMagic = 5f;
        const float AttackPerStrength = 2f;
        const float MagicAttackPerMagic = 2f;
        const float DefensePerVitality = 1f;
        const float MagicDefensePerMagic = 1f;
        const float CritPerAgility = 1f;   // 1 Agility = 1% crit
        const float SpeedPerAgility = 1f;

        public const float MaxCritChance = 75f;
        public const float CritMultiplier = 2f;

        public string ClassName { get; }
        public int Level { get; private set; }

        public Vital Health { get; }
        public Vital Mana { get; }

        public event Action<Stat> StatChanged;
        public event Action<int> LevelChanged;

        readonly Dictionary<StatType, Stat> stats = new Dictionary<StatType, Stat>();
        readonly CharacterStatsData data;

        public CharacterStats() : this(CharacterStatsData.Default) { }

        public CharacterStats(CharacterStatsData data, int level = 1)
        {
            this.data = data ?? throw new ArgumentNullException(nameof(data));
            ClassName = data.ClassName;
            Level = Math.Max(1, level);

            foreach (StatType type in Enum.GetValues(typeof(StatType)))
            {
                float max = type == StatType.CRIT_CHANCE ? MaxCritChance : float.MaxValue;
                Create(type, max);
            }

            ApplyLevel();
            UpdateDerived();

            Health = new Vital(stats[StatType.MAX_HEALTH]);
            Mana = new Vital(stats[StatType.MAX_MANA]);
        }

        // ---------- Reading ----------

        public float Get(StatType type) => stats[type].Value;

        public Stat GetStat(StatType type) => stats[type];

        // HEAL uses Magic Attack as healing power
        public float GetAttack(DamageType damageType)
        {
            switch (damageType)
            {
                case DamageType.PHYSICAL: return Get(StatType.ATTACK);
                case DamageType.MAGICAL:  return Get(StatType.MAGIC_ATTACK);
                case DamageType.HEAL:     return Get(StatType.MAGIC_ATTACK);
                default: throw new ArgumentOutOfRangeException(nameof(damageType), damageType, null);
            }
        }

        // Healing is never reduced by defense
        public float GetDefense(DamageType damageType)
        {
            switch (damageType)
            {
                case DamageType.PHYSICAL: return Get(StatType.DEFENSE);
                case DamageType.MAGICAL:  return Get(StatType.MAGIC_DEFENSE);
                case DamageType.HEAL:     return 0f;
                default: throw new ArgumentOutOfRangeException(nameof(damageType), damageType, null);
            }
        }

        public static bool IsPrimary(StatType type) => type <= StatType.VITALITY;

        // ---------- Modifiers ----------

        public void AddModifier(StatModifier mod) => stats[mod.Type].Add(mod);

        public void RemoveModifiersFromSource(object source)
        {
            foreach (var stat in stats.Values)
                stat.RemoveFromSource(source);
        }

        // Call every frame (or every battle turn) if timed buffs are used
        public void Tick(float dt)
        {
            foreach (var stat in stats.Values)
                stat.Tick(dt);
        }

        // ---------- Level ----------

        public void SetLevel(int level)
        {
            level = Math.Max(1, level);
            if (level == Level) return;

            Level = level;
            ApplyLevel();
            LevelChanged?.Invoke(Level);
        }

        public void LevelUp() => SetLevel(Level + 1);

        // ---------- Internals ----------

        void ApplyLevel()
        {
            int gained = Level - 1;

            stats[StatType.STRENGTH].SetBaseValue(data.Strength + data.StrengthPerLevel * gained);
            stats[StatType.MAGIC].SetBaseValue(data.Magic + data.MagicPerLevel * gained);
            stats[StatType.AGILITY].SetBaseValue(data.Agility + data.AgilityPerLevel * gained);
            stats[StatType.VITALITY].SetBaseValue(data.Vitality + data.VitalityPerLevel * gained);
        }

        // Derived base values come from the FINAL primaries,
        // so +5 Strength from a sword also raises Attack.
        void UpdateDerived()
        {
            float strength = Get(StatType.STRENGTH);
            float magic = Get(StatType.MAGIC);
            float agility = Get(StatType.AGILITY);
            float vitality = Get(StatType.VITALITY);

            stats[StatType.MAX_HEALTH].SetBaseValue(vitality * HealthPerVitality);
            stats[StatType.MAX_MANA].SetBaseValue(magic * ManaPerMagic);
            stats[StatType.ATTACK].SetBaseValue(strength * AttackPerStrength);
            stats[StatType.MAGIC_ATTACK].SetBaseValue(magic * MagicAttackPerMagic);
            stats[StatType.DEFENSE].SetBaseValue(vitality * DefensePerVitality);
            stats[StatType.MAGIC_DEFENSE].SetBaseValue(magic * MagicDefensePerMagic);
            stats[StatType.CRIT_CHANCE].SetBaseValue(agility * CritPerAgility);
            stats[StatType.SPEED].SetBaseValue(agility * SpeedPerAgility);
        }

        void Create(StatType type, float maxValue)
        {
            var stat = new Stat(type, 0f, maxValue);
            stat.Changed += changed => StatChanged?.Invoke(changed);

            if (IsPrimary(type))
                stat.Changed += _ => UpdateDerived();

            stats[type] = stat;
        }
    }
}
