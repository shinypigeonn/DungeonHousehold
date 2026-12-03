using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Net.NetworkInformation;
using Unity.Collections;
using Unity.VisualScripting;
using UnityEngine;
using UnityEngine.Categorization;

namespace AutoBattler
{
    public enum DamageType
    {
        PHYSICAL,
        MAGICAL,
        HEAL
    };

    public enum EquipmentSlots
    {
        HEAD,
        CHEST,
        HAND_LEFT,
        HAND_RIGHT,
        LEGS,
        FEET
    }

    [Serializable]
    public struct Equipment
    {
        public Equipment(EquipmentSlots eqSlot, double attBoost = 0.0, double magAttBoost = 0.0, 
                            double defBoost = 0.0, double magDefBoost = 0.0)
        {
            EquipmentSlot = eqSlot;
            AttackBoost = attBoost;
            MagAttackBoost = magAttBoost;
            DefenseBoost = defBoost;
            MagDefenseBoost = magDefBoost;
        }
        public EquipmentSlots EquipmentSlot {get; set;}
        public double AttackBoost {get; set;}
        public double MagAttackBoost {get; set;}
        public double DefenseBoost {get; set;}
        public double MagDefenseBoost {get; set;}

        // OUTLINE (for Prep Phase repairs & Shop):
        // - string Name (or ItemId)
        // - int Durability / MaxDurability  (if Durability <= 0, item gives 0 boost until repaired in Prep)
        // - bool IsBroken => Durability <= 0
        // - Method: TakeWear(int amount) / Repair()
    }
    
    public class Battler : MonoBehaviour
    {
        /*
        Two basic attributes for each "Battler" NPC monster or PC: Heath and Mana
        Four modifier attributes, Defense (reduces physical attacks), MagDefense (reduces magical attacks)
            Attack (increases physical damage), MagAttack (increases spell damage)
        Equipment modifies equipment * base

        */
        [SerializeField]
        protected double Health = 10;
        [SerializeField]
        protected double MaxHealth = 10;
        [SerializeField]
        protected double Mana = 10;
        [SerializeField]
        protected double MaxMana = 10;

        [SerializeField]
        protected double Level = 1;
        // EXP for player only, not needed yet

        [SerializeField]
        protected double BaseDefense = 1;

        [SerializeField]
        protected double BaseMagDefense = 1;

        [SerializeField]
        protected double BaseAttack = 1;

        [SerializeField]
        protected double BaseMagAttack = 1;


        // --- Equipment ---
        // HEADS UP (C# gotcha): sizeof(EquipmentSlots) returns the byte size of an int (4),
        // NOT the number of slots (6)! Look up Enum.GetValues(typeof(EquipmentSlots)).Length.
        protected Equipment[] EquippedGear = new Equipment[sizeof(EquipmentSlots)];

        // --- Lifecycle / Events ---
        protected bool IsAlive = true;
        public bool CheckAlive => IsAlive;

        // OUTLINE (Events for Battle / BattleManager / UI to listen to):
        // - public event Action<Battler> OnBattlerDied;
        // - public event Action<double, double> OnHealthChanged;  (current, max)
        
        // Start is called once before the first execution of Update after the MonoBehaviour is created
        void Start()
        {
            
        }

        // Update is called once per frame
        void Update()
        {
            
        }

        public double ChangeHealth(double Amount, DamageType InType)
        {
            if (Amount < 0.0)
            {
                double DamageDone = 0;
                if (InType == DamageType.PHYSICAL)
                {
                    DamageDone = Math.Clamp(Amount + CalculateDefense(), double.MinValue, 0);
                    Health += DamageDone;
                }
                else if (InType == DamageType.MAGICAL)
                {
                    DamageDone = Math.Clamp(Amount + CalculateMagDefense(), double.MinValue, 0);
                    Health += DamageDone;
                }
                
                if (Health <= 0)
                {
                    IsAlive = false;
                    OnDeath();
                }
                return DamageDone;
            }
            else
            {
                double Healing = Math.Clamp(Amount, 0, double.MaxValue);
                Health = Math.Clamp(Health + Healing, 0, MaxHealth);
                return Healing;
            }
        }

        public void ChangeMana(int Amount)
        {
            Mana = Math.Clamp(Mana + Amount, 0, MaxMana);
        }

        public bool HasManaForCast(int AmountNeeded)
        {
            if (Mana >= AmountNeeded)
            {
                return true;
            }
            else
            {
                return false;
            }
        }

        public void Equip(Equipment equipItem)
        {
            EquippedGear[(int)equipItem.EquipmentSlot] = equipItem;
        }

        // --- Stat Calculations ---
        protected double CalculateDefense()
        {
            double resultDef = 0;
            foreach (Equipment equip in EquippedGear)
            {
                resultDef += equip.DefenseBoost;
            }

            // HEADS UP: If total bonus is >= 1.0 (e.g. +120% = 1.2), this skips adding the base 1.0!
            // Check whether (1.0 + resultDef) * BaseDefense is all you need here.
            if (resultDef < 1.0)
            {
                resultDef = Math.Abs(resultDef) + 1.0;
            }

            return resultDef * BaseDefense;
        }

        protected double CalculateMagDefense()
        {
            double resultMagDef = 0;
            foreach (Equipment equip in EquippedGear)
            {
                resultMagDef += equip.MagDefenseBoost;
            }

            // HEADS UP: Same check as CalculateDefense above.
            if (resultMagDef < 1.0)
            {
                resultMagDef = Math.Abs(resultMagDef) + 1.0;
            }

            return resultMagDef * BaseMagDefense;
        }

        // OUTLINE (Missing Stat & Deterministic Combat Methods):
        // - public double CalculateAttack()         // Same pattern as Defense, using BaseAttack & AttackBoost
        // - public double CalculateMagAttack()      // Same pattern as MagDefense, using BaseMagAttack & MagAttackBoost
        // - public virtual DamageType DecideAttackType(int turnNumber)
        //       Deterministic rule for whether this battler uses PHYSICAL or MAGICAL this turn
        //       (e.g., use MAGICAL if HasManaForCast(spellCost) and MagAttack > Attack, else PHYSICAL).
        // - public double PerformAttack(Battler target, int turnNumber)
        //       Computes outgoing damage, spends mana if magical, calls target.ChangeHealth(-damage, type).
        // - public void ApplyGearWear(int amount)   // Optional: reduces durability of equipped gear after a fight/hit.

        // TIP: Mark OnDeath as 'protected virtual void OnDeath()' so PlayerBattler and Enemy
        // can override it, and invoke OnBattlerDied?.Invoke(this) here.
        protected void OnDeath()
        {
            
        }
    }
}

