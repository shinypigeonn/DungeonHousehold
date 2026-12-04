using System;
using UnityEngine;
using System.Collections.Generic;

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

    public enum SpellName
    {
        Fireball,
        Frost,
        Zap,
        Shock,
        MagicMissile,
        FireBlast,
        IceBlast,
        Electrocute,
        Meteor,
        Freeze,
        Disintigrate,
        ShadowBall
    }

    public struct Spell
    {
        public Spell(SpellName sName, ulong mLevel, double mCost, double dMult)
        {
            this.Name = sName;
            this.MinLevel = mLevel;
            this.ManaCost = mCost;
            this.DamageMultiplier = dMult;
        }
        public SpellName Name;
        public ulong MinLevel;
        public double ManaCost;
        public double DamageMultiplier;
    }

    [Serializable]
    public struct Equipment
    {
        // The auto battler doens't really need to know the durability if we don't want it to. The prep phase can keep track of duribiltiy and 
        //      on return after the auto battler is done just randomly degrade the equipment.
        // The prep phase calculates each boost and just hands those to create each piece of equipement that will be the stats for the run.
        // If we really want to have the durabilty of a random piece of equipment on each hit we can do that too but I don't think it's really
        //      necissary for this project.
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

        // OUTLINE (for Prep Phase repairs & Shop) if we decide to implement degradation of equipment during adventure pahse:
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
        protected ulong Level = 1;
        // EXP for player only, not needed yet

        [SerializeField]
        protected double BaseDefense = 1;

        [SerializeField]
        protected double BaseMagDefense = 1;

        [SerializeField]
        protected double BaseAttack = 1;

        [SerializeField]
        protected double BaseMagAttack = 1;

        [SerializeField]
        protected int SpellTurnInterval = 1;



        protected Equipment[] EquippedGear = new Equipment[Enum.GetValues(typeof(EquipmentSlots)).Length];
        protected Spell[] AllSpells = new Spell[Enum.GetValues(typeof(SpellName)).Length];

        // --- Lifecycle / Events ---
        protected bool IsAlive = true;
        public bool CheckAlive => IsAlive;

        // OUTLINE (Events for Battle / BattleManager / UI to listen to):
        public event Action<Battler> OnBattlerDied;
        public event Action<double, double> OnHealthChanged; //(double current, double max)
        
        // Start is called once before the first execution of Update after the MonoBehaviour is created
        void Start()
        {
            PopulateAllSpells();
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

        public void ChangeMana(double Amount)
        {
            Mana = Math.Clamp(Mana + Amount, 0, MaxMana);
        }

        public bool HasManaForCast(double AmountNeeded)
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
            // Ensure no diminishing base defense by starting at 1
            double resultDef = 1.0;
            foreach (Equipment equip in EquippedGear)
            {
                resultDef += equip.DefenseBoost;
            }

            return resultDef * BaseDefense;
        }

        protected double CalculateMagDefense()
        {
            double resultMagDef = 1.0;
            foreach (Equipment equip in EquippedGear)
            {
                resultMagDef += equip.MagDefenseBoost;
            }

            return resultMagDef * BaseMagDefense;
        }

        // OUTLINE (Missing Stat & Deterministic Combat Methods):
        public double CalculateAttack()         // Same pattern as Defense, using BaseAttack & AttackBoost
        {
            double resultDamage = 1.0;
            foreach (Equipment equip in EquippedGear)
            {
                resultDamage += equip.AttackBoost;
            }

            return resultDamage * BaseAttack;
        }

        public double CalculateMagAttack(Spell AttackSpell)      // Same pattern as MagDefense, using BaseMagAttack & MagAttackBoost
        {
            double resultMagDamage = 1.0;
            foreach (Equipment equip in EquippedGear)
            {
                resultMagDamage += equip.MagAttackBoost;
            }

            return resultMagDamage * BaseMagAttack * AttackSpell.DamageMultiplier;
        }

        protected virtual (double damage, DamageType type, double manaCost) DecideAttack(int turnNumber)
        {
            if (SpellTurnInterval > 0 && turnNumber % SpellTurnInterval == 0)
            {
                Spell? spellToCast = GetSpellToCast(turnNumber);
                if (spellToCast is Spell spell && HasManaForCast(spell.ManaCost))
                {
                    double magDamage = CalculateMagAttack(spell);
                    if (magDamage > CalculateAttack())
                    {
                        return (magDamage, DamageType.MAGICAL, spell.ManaCost);
                    }
                }
            }

            return (CalculateAttack(), DamageType.PHYSICAL, 0.0);
        }

        public (double damageDealt, DamageType type) PerformAttack(Battler target, int turnNumber)
        {
            var (damage, type, manaCost) = DecideAttack(turnNumber);

            if (type == DamageType.MAGICAL)
            {
                ChangeMana(-manaCost);
            }

            double actualDamage = target.ChangeHealth(-damage, type);
            return (actualDamage, type);
        }
        protected virtual void OnDeath()
        {
            OnBattlerDied?.Invoke(this);
        }

        protected Spell? GetSpellToCast(int turnNumber)
        {
            List<Spell> ViableSpells = new List<Spell>();
            if (AllSpells.Length > 0)
            {
                foreach (Spell s in AllSpells)
                {
                    if (s.MinLevel <= Level)
                    {
                        ViableSpells.Add(s);
                    }
                }

                return ViableSpells.Count > 0 ? ViableSpells[turnNumber % ViableSpells.Count] : (Spell?)null;
            }

            return null;
        }
   

        protected virtual void PopulateAllSpells()
        {
            AllSpells = new Spell[]
            {
                new Spell(SpellName.Fireball,     2,  3,  7),
                new Spell(SpellName.Frost,        4,  4,  9),
                new Spell(SpellName.Zap,          6,  5,  11),
                new Spell(SpellName.Shock,        9,  7,  14),
                new Spell(SpellName.MagicMissile, 11, 8,  17),
                new Spell(SpellName.FireBlast,    14, 11, 21),
                new Spell(SpellName.IceBlast,     16, 13, 25),
                new Spell(SpellName.Electrocute,  19, 16, 30),
                new Spell(SpellName.Meteor,       22, 19, 36),
                new Spell(SpellName.Freeze,       25, 22, 42),
                new Spell(SpellName.Disintigrate, 28, 26, 50),
                new Spell(SpellName.ShadowBall,   30, 30, 58)
            };
        }
        
    }
}

