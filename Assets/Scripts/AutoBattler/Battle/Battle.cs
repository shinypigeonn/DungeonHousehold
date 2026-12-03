using UnityEngine;

namespace AutoBattler
{
    /*
     * Battle: Resolves ONE deterministic encounter between a PlayerBattler and an Enemy.
     *
     * ARCHITECTURE NOTE:
     * Consider making Battle a plain C# class (remove ': MonoBehaviour') instead of a Unity Component.
     * Why? A plain class can be created with 'new Battle(player, enemy)' both during the live Adventure
     * AND inside a fast, invisible dry-run simulation for the Utility AI—with zero GameObjects needed.
     */
    public class Battle : MonoBehaviour
    {
        // --- Participants & State ---
        // OUTLINE - Properties to add:
        // - Player (PlayerBattler)
        // - Enemy (Enemy)
        // - TurnNumber (int)
        // - IsBattleOver (bool)
        // - PlayerWon (bool)

        // OUTLINE - Optional Result Struct (returned when battle ends):
        // struct BattleResult
        // {
        //     bool PlayerWon;
        //     int TurnsTaken;
        //     double DamageTakenByPlayer;
        //     int PotionsUsed;
        //     double XPEarned;
        //     int GoldEarned;
        // }

        void Start()
        {
            
        }

        void Update()
        {
            
        }

        // --- Core Deterministic Combat Loop ---
        // OUTLINE:
        // - public void Initialize(PlayerBattler player, Enemy enemy)
        //       Stores references, resets TurnNumber = 0, IsBattleOver = false.
        //
        // - public bool StepTurn()
        //       Runs ONE deterministic round (great for visual pacing via BattleManager timer):
        //         1. Increment TurnNumber
        //         2. Player auto-uses potion if below threshold
        //         3. Player attacks Enemy -> if !Enemy.CheckAlive, mark PlayerWon = true, IsBattleOver = true, return
        //         4. Enemy attacks Player -> if !Player.CheckAlive, mark PlayerWon = false, IsBattleOver = true, return
        //       Returns true while the battle is still ongoing, false when finished.
        //
        // - public BattleResult RunToCompletion(int maxTurns = 100)
        //       Loops StepTurn() until IsBattleOver (with a maxTurns safety cap to prevent infinite loops
        //       if defense >= attack on both sides!). Ideal for instant simulation / Utility AI forecasting.
    }
}