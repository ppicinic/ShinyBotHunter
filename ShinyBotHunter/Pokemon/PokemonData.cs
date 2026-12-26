using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace ShinyBotHunter.Pokemon
{
    public class PokemonData
    {
        public PokemonData()
        {
            Name = "Missingno";
            FormCode = "missingono";
        }
        // The decoded block, kept for legality analysis, which reads bytes; re-encoding could disagree with the game.
        [BsonIgnore]
        public byte[]? RawBytes { get; set; }

        // Int64: the driver stores a bare uint as a checked Int32, which overflows for half of all PIDs.
        [BsonRepresentation(BsonType.Int64)]
        public uint PID { get; set; }
        [BsonRepresentation(BsonType.Int32)]
        public ushort Checksum { get; set; }
        [BsonRepresentation(BsonType.Int32)]
        public ushort Species { get; set; }
        public byte Gender { get; set; }
        [BsonIgnore]
        public bool IsCorrupt { get; set; }
        public string FormCode { get; set; }
        public string Name { get; set; }
        public int FormIndex { get; set; }
        [BsonRepresentation(BsonType.Int32)]
        public ushort HeldItem { get; set; }
        [BsonRepresentation(BsonType.Int64)]
        public uint OTId { get; set; }
        [BsonRepresentation(BsonType.Int32)]
        public ushort TID { get; set; }
        [BsonRepresentation(BsonType.Int32)]
        public ushort SID { get; set; }
        public byte Ability { get; set; }
        [BsonRepresentation(BsonType.Int32)]
        public ushort Move1 { get; set; }
        [BsonRepresentation(BsonType.Int32)]
        public ushort Move2 { get; set; }
        [BsonRepresentation(BsonType.Int32)]
        public ushort Move3 { get; set; }
        [BsonRepresentation(BsonType.Int32)]
        public ushort Move4 { get; set; }
        [BsonRepresentation(BsonType.Int64)]
        public uint IVs { get; set; }
        public string Nickname { get; set; } = "";
        public string OTName { get; set; } = "";
        public byte Nature { get; set; }
        public byte Level { get; set; }
        [BsonRepresentation(BsonType.Int32)]
        public ushort HP { get; set; }
        [BsonRepresentation(BsonType.Int32)]
        public ushort MaxHP { get; set; }
        [BsonRepresentation(BsonType.Int32)]
        public ushort Attack { get; set; }
        [BsonRepresentation(BsonType.Int32)]
        public ushort Defense { get; set; }
        [BsonRepresentation(BsonType.Int32)]
        public ushort Speed { get; set; }
        [BsonRepresentation(BsonType.Int32)]
        public ushort SpAttack { get; set; }
        [BsonRepresentation(BsonType.Int32)]
        public ushort SpDefense { get; set; }

        public byte IVHp => (byte)(IVs & 0x1F);
        public byte IVAtk => (byte)((IVs >> 5) & 0x1F);
        public byte IVDef => (byte)((IVs >> 10) & 0x1F);
        public byte IVSpe => (byte)((IVs >> 15) & 0x1F);
        public byte IVSpAtk => (byte)((IVs >> 20) & 0x1F);
        public byte IVSpDef => (byte)((IVs >> 25) & 0x1F);

        [BsonRepresentation(BsonType.Int32)]

        public ushort ShinyValue => (ushort)(TID ^ SID ^ (PID & 0xFFFF) ^ (PID >> 16));

        [BsonRepresentation(BsonType.Boolean)]
        public bool IsShiny => ShinyValue < 8;

        // Bit 30 of the IV word at 0x38: the only thing that tells an egg from the pokemon it hatches into.
        // The game clears it when the hatch animation starts, which is how a hatch is detected.
        [BsonIgnore]
        public bool IsEgg => ((IVs >> 30) & 1) == 1;

        [BsonIgnore]
        public byte Move1PP { get; internal set; }
        [BsonIgnore]
        public byte Move2PP { get; internal set; }
        [BsonIgnore]
        public byte Move3PP { get; internal set; }
        [BsonIgnore]
        public byte Move4PP { get; internal set; }
        [BsonIgnore]
        public Move[] Moves { get
            {
                return [new Move() { Id = Move1, PP = Move1PP }, new Move() { Id = Move2, PP = Move2PP }, new Move() { Id = Move3, PP = Move3PP }, new Move() { Id = Move4, PP = Move4PP }];
            } 
        }
        [BsonIgnore]
        public byte EVHP { get; set; }
        [BsonIgnore]
        public byte EVAtk { get; set; }
        [BsonIgnore]
        public byte EVDef { get; set; }
        [BsonIgnore]
        public byte EVSpAtk { get; set; }
        [BsonIgnore]
        public byte EVSpDef { get; set; }
        [BsonIgnore]
        public byte EVSpeed { get; set; }
        [BsonIgnore]
        public byte Happiness { get; set; }
        [BsonIgnore]
        public byte Beauty { get; set; }

        // Status byte (0x88): bits 0-2 sleep rounds left; bit 3 poison, 4 burn, 5 freeze, 6 paralysis, 7 toxic.
        [BsonIgnore]
        public byte Status { get; set; }

        [BsonIgnore]
        public bool IsPoisoned => (Status & (StatusPoisoned | StatusToxic)) != 0;

        internal PokemonData EvolvedInto(PokemonData seen)
        {
            var evolved = (PokemonData)MemberwiseClone();
            evolved.Species = seen.Species;
            evolved.Name = seen.Name;
            evolved.FormCode = seen.FormCode;
            evolved.FormIndex = seen.FormIndex;
            evolved.Gender = seen.Gender;
            return evolved;
        }

        private const byte StatusPoisoned = 0x08;
        private const byte StatusToxic = 0x80;

        public static readonly Dictionary<byte, string> NATURE_NAMES = new Dictionary<byte, string>() {
            { 0, "Hardy" }, {  1, "Lonely" }, {  2, "Brave" }, {  3, "Adamant" }, {  4, "Naughty" },
            { 5, "Bold" }, {  6, "Docile" }, {  7, "Relaxed" }, {  8, "Impish" }, {  9, "Lax" },
            { 10, "Timid" }, {  11, "Hasty" }, {  12, "Serious" }, {  13, "Jolly" }, {  14, "Naive" },
            { 15, "Modest" }, { 16, "Mild" }, {  17, "Quiet" }, {  18, "Bashful" }, {  19, "Rash" },
            { 20, "Calm" }, {  21, "Gentle" }, {  22, "Sassy" }, {  23, "Careful" }, {  24, "Quirky" } };
    }

    public class Move
    {
        public int Id { get; set; }
        public int PP { get; set; }
    }
}
