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


        protected bool IsAlive = true;
        public bool CheckAlive => IsAlive;

        public double CurrentHealth => Health;
        public double CurrentMaxHealth => MaxHealth;
        public double CurrentMana => Mana;
        public double CurrentMaxMana => MaxMana;
        public ulong CurrentLevel => Level;

        public event Action<Battler> OnBattlerDied;
        public event Action<double, double> OnHealthChanged; //(double current, double max)
        public event Action<double, double> OnManaChanged;   //(double current, double max)

        protected virtual void Awake()
        {
            PopulateAllSpells();
        }

        // Start is called once before the first execution of Update after the MonoBehaviour is created
        protected virtual void Start()
        {
            if (AllSpells == null || AllSpells.Length == 0)
            {
                PopulateAllSpells();
            }
        }

        // Update is called once per frame
        void Update()
        {
            
        }

        public void ResetVitals()
        {
            Health = MaxHealth;
            Mana = MaxMana;
            IsAlive = true;
            OnHealthChanged?.Invoke(Health, MaxHealth);
            OnManaChanged?.Invoke(Mana, MaxMana);
        }

        public double ChangeHealth(double Amount, DamageType InType)
        {
            if (Amount < 0.0)
            {
                double DamageDone = 0;
                if (InType == DamageType.PHYSICAL)
                {
                    DamageDone = Math.Clamp(Amount + CalculateDefense(), double.MinValue, -1.0);
                    Health = Math.Max(0, Health + DamageDone);
                }
                else if (InType == DamageType.MAGICAL)
                {
                    DamageDone = Math.Clamp(Amount + CalculateMagDefense(), double.MinValue, -1.0);
                    Health = Math.Max(0, Health + DamageDone);
                }

                OnHealthChanged?.Invoke(Health, MaxHealth);

                if (Health <= 0 && IsAlive)
                {
                    IsAlive = false;
                    OnDeath();
                }
                return DamageDone;
            }
            else
            {
                double previousHealth = Health;
                double Healing = Math.Clamp(Amount, 0, double.MaxValue);
                Health = Math.Clamp(Health + Healing, 0, MaxHealth);
                OnHealthChanged?.Invoke(Health, MaxHealth);
                return Health - previousHealth;
            }
        }

        public void ChangeMana(double Amount)
        {
            Mana = Math.Clamp(Mana + Amount, 0, MaxMana);
            OnManaChanged?.Invoke(Mana, MaxMana);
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

        protected virtual double CalculateDefense()
        {
            // Ensure no diminishing base defense by starting at 1
            double resultDef = 1.0;
            foreach (Equipment equip in EquippedGear)
            {
                resultDef += equip.DefenseBoost;
            }

            return resultDef * BaseDefense;
        }

        protected virtual double CalculateMagDefense()
        {
            double resultMagDef = 1.0;
            foreach (Equipment equip in EquippedGear)
            {
                resultMagDef += equip.MagDefenseBoost;
            }

            return resultMagDef * BaseMagDefense;
        }

        public double CalculateAttack()
        {
            double resultDamage = 1.0;
            foreach (Equipment equip in EquippedGear)
            {
                resultDamage += equip.AttackBoost;
            }

            return resultDamage * BaseAttack;
        }

        public double GetSpellManaCost(Spell spell)
        {
            return spell.ManaCost;
        }

        public double GetSpellDamageMultiplier(Spell spell)
        {
            return spell.DamageMultiplier;
        }

        public double CalculateMagAttack(Spell AttackSpell)
        {
            double resultMagDamage = 1.0;
            foreach (Equipment equip in EquippedGear)
            {
                resultMagDamage += equip.MagAttackBoost;
            }

            return resultMagDamage * BaseMagAttack * GetSpellDamageMultiplier(AttackSpell);
        }

        protected virtual (double damage, DamageType type, double manaCost, SpellName? spellUsed) DecideAttack(int turnNumber)
        {
            if (SpellTurnInterval > 0 && turnNumber % SpellTurnInterval == 0)
            {
                Spell? spellToCast = GetSpellToCast(turnNumber);
                if (spellToCast is Spell spell)
                {
                    double scaledManaCost = GetSpellManaCost(spell);
                    if (HasManaForCast(scaledManaCost))
                    {
                        double magDamage = CalculateMagAttack(spell);
                        if (magDamage > CalculateAttack())
                        {
                            return (magDamage, DamageType.MAGICAL, scaledManaCost, spell.Name);
                        }
                    }
                }
            }

            return (CalculateAttack(), DamageType.PHYSICAL, 0.0, null);
        }

        public (double damageDealt, DamageType type, SpellName? spellUsed) PerformAttack(Battler target, int turnNumber)
        {
            var (damage, type, manaCost, spellUsed) = DecideAttack(turnNumber);

            if (type == DamageType.MAGICAL)
            {
                ChangeMana(-manaCost);
            }

            double actualDamage = target.ChangeHealth(-damage, type);
            return (actualDamage, type, spellUsed);
        }
        protected virtual void OnDeath()
        {
            OnBattlerDied?.Invoke(this);
        }

        protected Spell? GetSpellToCast(int turnNumber)
        {
            if (AllSpells == null || AllSpells.Length == 0)
            {
                PopulateAllSpells();
            }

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
                //                       Name,       MinLv, Mana, DmgMult (1.25x -> 2.0x)
                new Spell(SpellName.Fireball,     2,  3,  1.25),
                new Spell(SpellName.Frost,        4,  4,  1.32),
                new Spell(SpellName.Zap,          6,  5,  1.39),
                new Spell(SpellName.Shock,        9,  7,  1.45),
                new Spell(SpellName.MagicMissile, 11, 8,  1.52),
                new Spell(SpellName.FireBlast,    14, 11, 1.59),
                new Spell(SpellName.IceBlast,     16, 13, 1.66),
                new Spell(SpellName.Electrocute,  19, 16, 1.72),
                new Spell(SpellName.Meteor,       22, 19, 1.79),
                new Spell(SpellName.Freeze,       25, 22, 1.86),
                new Spell(SpellName.Disintigrate, 28, 26, 1.93),
                new Spell(SpellName.ShadowBall,   30, 30, 2.00)
            };
        }
        
    }
}

