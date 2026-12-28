using System;

namespace DungeonHousehold.Stats
{
    // Gold. TEMPORARY until the teammate who owns gold has their version -
    // keep the same method names and the UI won't need changes.
    public class Wallet
    {
        public event Action<int> Changed;

        public int Gold { get; private set; }

        public Wallet(int startingGold = 0)
        {
            Gold = Math.Max(0, startingGold);
        }

        public bool CanAfford(int amount) => amount <= Gold;

        public bool TrySpend(int amount)
        {
            if (amount < 0 || !CanAfford(amount)) return false;

            Gold -= amount;
            Changed?.Invoke(Gold);
            return true;
        }

        public void Add(int amount)
        {
            if (amount <= 0) return;

            Gold += amount;
            Changed?.Invoke(Gold);
        }
    }
}
