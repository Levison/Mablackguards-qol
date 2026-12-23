namespace Mablackguards.CombatWalkDebug
{
    public sealed class CombatWalkSnapshot
    {
        public bool InBattle;
        public bool Paused;
        public bool Walking;
        public int MovingUnitCount;
        public string WalkerName;
        public string BattleSignal;
        public string WalkSignal;

        public bool IsOpen
        {
            get { return InBattle && Walking && !Paused; }
        }

        public CombatWalkSnapshot()
        {
            WalkerName = "";
            BattleSignal = "none";
            WalkSignal = "none";
        }

        public CombatWalkSnapshot Clone()
        {
            CombatWalkSnapshot copy = new CombatWalkSnapshot();
            copy.InBattle = InBattle;
            copy.Paused = Paused;
            copy.Walking = Walking;
            copy.MovingUnitCount = MovingUnitCount;
            copy.WalkerName = WalkerName;
            copy.BattleSignal = BattleSignal;
            copy.WalkSignal = WalkSignal;
            return copy;
        }
    }
}
