using System;
using System.Collections.Generic;

namespace DungeonHousehold.Stats
{
    public class Stat
    {
        public event Action<Stat> Changed;

        public StatType Type { get; }
        public float BaseValue => baseValue;
        public float MaxValue { get; }
        public IReadOnlyList<StatModifier> Modifiers => modifiers;

        public float Value
        {
            get
            {
                if (isDirty)
                {
                    cachedValue = Calculate();
                    isDirty = false;
                }

                return cachedValue;
            }
        }

        bool isDirty = true; // starts dirty so the first read calculates
        float baseValue;
        float cachedValue;
        readonly List<StatModifier> modifiers = new List<StatModifier>();

        public Stat(StatType type, float baseValue, float maxValue = float.MaxValue)
        {
            Type = type;
            this.baseValue = baseValue;
            MaxValue = maxValue;
        }

        public void SetBaseValue(float value)
        {
            if (baseValue == value) return;

            baseValue = value;
            MarkDirty();
        }

        public void Add(StatModifier mod)
        {
            if (mod.Type != Type)
                throw new ArgumentException($"Modifier for {mod.Type} added to {Type}");

            modifiers.Add(mod);
            MarkDirty();
        }

        public bool RemoveFromSource(object source)
        {
            int removed = modifiers.RemoveAll(mod => mod.Source == source);
            if (removed > 0) MarkDirty();
            return removed > 0;
        }

        public void Tick(float dt)
        {
            bool expired = false;

            for (int i = modifiers.Count - 1; i >= 0; i--)
            {
                var mod = modifiers[i];

                if (!mod.IsTimed) continue;

                mod.TimeLeft -= dt;

                if (mod.TimeLeft <= 0f)
                {
                    modifiers.RemoveAt(i);
                    expired = true;
                }
            }

            if (expired) MarkDirty();
        }

        private void MarkDirty()
        {
            isDirty = true;
            Changed?.Invoke(this);
        }

        // (base + all flats) * (1 + all percents summed)
        // Order of modifiers in the list does not matter.
        float Calculate()
        {
            float flatTotal = 0f;
            float percentTotal = 0f;

            foreach (var mod in modifiers)
            {
                flatTotal += mod.FlatValue;
                percentTotal += mod.PercentValue;
            }

            float result = (baseValue + flatTotal) * (1f + percentTotal / 100f);

            return Math.Clamp(result, 0f, MaxValue);
        }
    }
}
