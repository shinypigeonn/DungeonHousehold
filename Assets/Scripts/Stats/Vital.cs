using System;

namespace DungeonHousehold.Stats
{
    // A value that goes up and down during play (Health, Mana), capped by a Stat (MaxHealth, MaxMana)
    public class Vital
    {
        public float Current => current;
        public bool IsEmpty => current <= 0f;

        public readonly Stat Max;
        public event Action<Vital> Changed;

        float current;

        public Vital(Stat max)
        {
            Max = max;
            current = max.Value;

            Max.Changed += _ =>
            {
                Clamp();
                Changed?.Invoke(this);
            };
        }

        // Negative = damage, positive = heal
        public void Change(float amount)
        {
            current += amount;
            Clamp();
            Changed?.Invoke(this);
        }

        public void Fill()
        {
            current = Max.Value;
            Changed?.Invoke(this);
        }

        private void Clamp()
        {
            current = Math.Clamp(current, 0f, Max.Value);
        }
    }
}
