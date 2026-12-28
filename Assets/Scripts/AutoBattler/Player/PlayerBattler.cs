using System;
using UnityEngine;

namespace AutoBattler
{
    /*
     * PlayerBattler: The hero controlled indirectly through Prep & Shop phases.
     * Inherits core stats, equipment, and combat math from Battler.
     * Adds progression (XP/Level), consumables (potions), currency, and home-base prep hooks.
     */
    public class PlayerBattler : Battler
    {
        public struct PlayerSnapshot
        {
            public double Health;
            public double MaxHealth;
            public double Mana;
            public double MaxMana;
            public ulong Level;
            public double XP;
            public int Gold;
            public double BaseDefense;
            public double BaseMagDefense;
            public double BaseAttack;
            public double BaseMagAttack;
            public int HealthPotions;
            public int ManaPotions;
            public bool IsAlive;
            public Equipment[] EquippedGearCopy;
            public int ArmorIntegrity;
        }

        [Header("Progression")]
        [SerializeField]
        private double XP = 0.0;
        [SerializeField]
        private int Gold = 0;

        public double CurrentXP => XP;
        public double XPToNextLevel => Math.Round(15.0 * Math.Pow(Level, 1.5));
        public int CurrentGold => Gold;

        [Header("Equipment / Armor")]
        [SerializeField, Range(0, 100)]
        private int ArmorIntegrity = 100;

        public int CurrentArmorIntegrity => ArmorIntegrity;

        public void SetArmorIntegrity(int percent)
        {
            ArmorIntegrity = Mathf.Clamp(percent, 0, 100);
        }

        public void RepairArmor(int percent = 100)
        {
            ArmorIntegrity = Mathf.Clamp(percent, 0, 100);
        }

        protected override double CalculateDefense()
        {
            return base.CalculateDefense() * (ArmorIntegrity / 100.0);
        }

        protected override double CalculateMagDefense()
        {
            return base.CalculateMagDefense() * (ArmorIntegrity / 100.0);
        }

        [Header("Consumables")]
        [SerializeField]
        private int HealthPotions = 2;
        [SerializeField]
        private int ManaPotions = 1;
        [SerializeField]
        private double PotionHealAmount = 15.0;
        [SerializeField]
        private double PotionManaAmount = 10.0;
        [SerializeField, Range(0f, 1f)]
        private double AutoUseHealthPotionThreshold = 0.35;
        [SerializeField, Range(0f, 1f)]
        private double AutoUseManaPotionThreshold = 0.25;

        [SerializeField]
        Sprite PlayerIcon;
        public Sprite Icon => PlayerIcon;
        public int CurrentHealthPotions => HealthPotions;
        public int CurrentManaPotions => ManaPotions;
        // How much HP one health potion heals
        public double PotionHeal { get => PotionHealAmount; set => PotionHealAmount = Math.Max(0.0, value); }

        public event Action<ulong> OnLevelUp;

        public void AddXP(double amount)
        {
            if (amount <= 0) return;

            XP += amount;
            while (XP >= XPToNextLevel)
            {
                XP -= XPToNextLevel;
                LevelUp();
            }
        }

        private void LevelUp()
        {
            Level++;

            double healthGain = 5.0;
            double manaGain = 3.0;
            MaxHealth += healthGain;
            MaxMana += manaGain;
            Health = Math.Min(MaxHealth, Health + healthGain);
            Mana = Math.Min(MaxMana, Mana + manaGain);

            BaseAttack += 1.0;
            BaseMagAttack += 1.0;
            BaseDefense += 0.5;
            BaseMagDefense += 0.5;

            OnLevelUp?.Invoke(Level);
        }

        public void AddGold(int amount)
        {
            if (amount > 0)
            {
                Gold += amount;
            }
        }

        public bool TryAutoUseHealthPotion(out double healedAmount)
        {
            healedAmount = 0.0;
            if (HealthPotions <= 0 || MaxHealth <= 0 || !IsAlive) return false;

            if (Health / MaxHealth <= AutoUseHealthPotionThreshold)
            {
                HealthPotions--;
                healedAmount = ChangeHealth(PotionHealAmount, DamageType.HEAL);
                return true;
            }

            return false;
        }

        public bool TryAutoUseManaPotion(out double restoredAmount)
        {
            restoredAmount = 0.0;
            if (ManaPotions <= 0 || MaxMana <= 0 || !IsAlive) return false;

            if (Mana / MaxMana <= AutoUseManaPotionThreshold)
            {
                ManaPotions--;
                double before = Mana;
                ChangeMana(PotionManaAmount);
                restoredAmount = Mana - before;
                return true;
            }

            return false;
        }

        public void RestAtBase()
        {
            ResetVitals();
        }

        // Not sure if these sould be here or just hand the autobattler an amount of potions once the phase changes
        public bool TryBuyHealthPotion(int cost, int count = 1)
        {
            if (count <= 0 || Gold < cost * count) return false;
            Gold -= cost * count;
            HealthPotions += count;
            return true;
        }

        public bool TryBuyManaPotion(int cost, int count = 1)
        {
            if (count <= 0 || Gold < cost * count) return false;
            Gold -= cost * count;
            ManaPotions += count;
            return true;
        }

        public bool TryBuyEquipment(Equipment item, int cost)
        {
            if (Gold < cost) return false;
            Gold -= cost;
            Equip(item);
            return true;
        }

        // Snapshots player stats for deterministic autobattles
        public PlayerSnapshot CreateSnapshot()
        {
            Equipment[] gearCopy = new Equipment[EquippedGear.Length];
            Array.Copy(EquippedGear, gearCopy, EquippedGear.Length);

            return new PlayerSnapshot
            {
                Health = Health,
                MaxHealth = MaxHealth,
                Mana = Mana,
                MaxMana = MaxMana,
                Level = Level,
                XP = XP,
                Gold = Gold,
                BaseDefense = BaseDefense,
                BaseMagDefense = BaseMagDefense,
                BaseAttack = BaseAttack,
                BaseMagAttack = BaseMagAttack,
                HealthPotions = HealthPotions,
                ManaPotions = ManaPotions,
                IsAlive = IsAlive,
                EquippedGearCopy = gearCopy,
                ArmorIntegrity = ArmorIntegrity
            };
        }

        public void RestoreFromSnapshot(PlayerSnapshot snapshot)
        {
            Health = snapshot.Health;
            MaxHealth = snapshot.MaxHealth;
            Mana = snapshot.Mana;
            MaxMana = snapshot.MaxMana;
            Level = snapshot.Level;
            XP = snapshot.XP;
            Gold = snapshot.Gold;
            BaseDefense = snapshot.BaseDefense;
            BaseMagDefense = snapshot.BaseMagDefense;
            BaseAttack = snapshot.BaseAttack;
            BaseMagAttack = snapshot.BaseMagAttack;
            HealthPotions = snapshot.HealthPotions;
            ManaPotions = snapshot.ManaPotions;
            IsAlive = snapshot.IsAlive;
            ArmorIntegrity = snapshot.ArmorIntegrity;

            if (snapshot.EquippedGearCopy != null && snapshot.EquippedGearCopy.Length == EquippedGear.Length)
            {
                Array.Copy(snapshot.EquippedGearCopy, EquippedGear, EquippedGear.Length);
            }
        }
    }
}