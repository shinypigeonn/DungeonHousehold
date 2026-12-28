using DungeonHousehold.Advisor.Data;
using DungeonHousehold.Advisor.Interfaces;

namespace DungeonHousehold.Loop
{
    /// <summary>The ids of the commands the game loop itself provides. Advisor action assets name one of them (or the id of any extra command).</summary>
    public static class LoopCommandIds
    {
        public const string Rest = "rest";
        public const string Embark = "embark";
        public const string BuyItem = "buy-item";
        public const string EquipItem = "equip-item";
        public const string BuyPotion = "buy-potion";
    }

    public delegate bool CommandHandler(ActionEvaluationReport recommendation, out string failReason);

    /// <summary>An advisor command that runs a method of the loop.</summary>
    public sealed class LoopCommand : IAdvisorCommand
    {
        private readonly CommandHandler handler;

        public string CommandId { get; }

        public LoopCommand(string commandId, CommandHandler handler)
        {
            CommandId = commandId;
            this.handler = handler;
        }

        public bool Execute(ActionEvaluationReport recommendation, out string failReason) => handler(recommendation, out failReason);
    }
}
