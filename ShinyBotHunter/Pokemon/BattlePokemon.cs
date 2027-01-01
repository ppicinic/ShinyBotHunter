namespace ShinyBotHunter.Pokemon
{
    public class BattlePokemon
    {
        public ushort Species { get; set; }
        public ushort HP { get; set; }
        public byte Level { get; set; }
        public ushort MaxHP { get; set; }
        public ushort Attack { get; set; }
        public ushort Defense { get; set; }
        public ushort Speed { get; set; }
        public ushort SpAttack { get; set; }
        public ushort SpDefense { get; set; }
        public byte Move1PP { get; set; }
        public byte Move2PP { get; set; }
        public byte Move3PP { get; set; }
        public byte Move4PP { get; set; }
        public uint PID { get; set; }
        public uint Status { get; set; }
        public uint Status2 { get; set; }
        public int TauntTurns { get; set; }
        public ushort DisabledMove { get; set; }
        public ushort EncoredMove { get; set; }
        public ushort MoveNoChoice { get; set; }
        public ushort[] MoveIds { get; set; } = [];
        public sbyte[] StatStages { get; set; } = [];
        public byte Type1 { get; set; }
        public byte Type2 { get; set; }
        public byte Ability { get; set; }
        public ushort HeldItem { get; set; }
        public PokemonData Pokemon { get; set; } = null!;

        public byte[] MovePP
        {
            get
            {
                return [Move1PP, Move2PP, Move3PP, Move4PP];
            }
        }

        public Move[] Moves
        {
            get
            {
                var moves = Pokemon.Moves;
                var movePP = MovePP;
                for (int i = 0; i < moves.Length; i++)
                {
                    moves[i].PP = movePP[i];
                }
                return moves;
            }
        }
    }
}
