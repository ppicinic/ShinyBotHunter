using ShinyBotHunter.Emulators;
using ShinyBotHunter.Service.Pointers;

namespace ShinyBotHunter.Games.Dppt
{
    /// <summary>
    /// Diamond/Pearl and Platinum memory maps, from docs/research/dppt-starter.md, "Memory": US revision 5 for
    /// Diamond and Pearl, US revision 1 for Platinum. Every address differs between Diamond and Platinum, so there
    /// are two tables; Pearl shares Diamond's statics ("The pointer chain").
    ///
    /// The battle and enemy members and <see cref="BoxPokemonSize"/> are not mapped on these games, and nothing on
    /// these flavors reads them, so each throws rather than carrying an invented value.
    /// </summary>
    public class DpptPointerService : IPointerService
    {
        public static readonly DpptPointerService Dp = new()
        {
            Anchor = 0x02106FAC,
            PartySize = 0xD2A8,
            PartySlots = 0xD2AC,
            RunWatchX = 0x021CEF70,
            RunWatchY = 0x021CEF78,
        };

        public static readonly DpptPointerService Pt = new()
        {
            Anchor = 0x02101D2C,
            PartySize = 0xD090,
            PartySlots = 0xD094,
            RunWatchX = 0x021C5CE4,
            RunWatchY = 0x021C5CEC,
        };

        // The "save base" B, a static pointer whose value moves between boots; it is the top application, with the
        // save data at a fixed distance from it ("The pointer chain").
        // no symbol; root (Diamond 0x02106FAC, Platinum 0x02101D2C); observed on Diamond and Platinum, research "Memory";
        // Pearl shares Diamond's statics per "The pointer chain"
        public uint Anchor { get; private init; }

        // no symbol; offset (Diamond 0xD2A8, Platinum 0xD090); observed on Diamond and Platinum, research "Memory";
        // Pearl shares Diamond's statics per "The pointer chain"
        public int PartySize { get; private init; }

        // no symbol; offset (Diamond 0xD2AC, Platinum 0xD094); observed on Diamond and Platinum, research "Memory";
        // Pearl shares Diamond's statics per "The pointer chain"
        public int PartySlots { get; private init; }

        // no symbol; offset (0xEC on both, the HGSS format); research "Memory"
        public int PartyPokemonSize => 0xEC;

        // Position x as 16.16, for the M action.
        // no symbol; root (Diamond 0x021CEF70, Platinum 0x021C5CE4); observed on Diamond and Platinum, research "Memory"
        public uint RunWatchX { get; private init; }

        // Position y as 16.16, for the M action.
        // no symbol; root (Diamond 0x021CEF78, Platinum 0x021C5CEC); observed on Diamond and Platinum, research "Memory"
        public uint RunWatchY { get; private init; }

        // Layout flag, not an address.
        public PartyAddressing PartyAddressing => PartyAddressing.Anchor;

        // Layout flag, not an address.
        public PokemonScheme PokemonScheme => PokemonScheme.Gen4;

        // Box storage is not mapped.
        public BoxLayout? BoxLayout => null;

        public uint BattlePokemon => throw NotMapped(nameof(BattlePokemon));

        public uint BattleEnemyPokemon => throw NotMapped(nameof(BattleEnemyPokemon));

        public uint BattlePartyPokemon => throw NotMapped(nameof(BattlePartyPokemon));

        public uint EnemyCount => throw NotMapped(nameof(EnemyCount));

        public uint Enemy => throw NotMapped(nameof(Enemy));

        public int BoxPokemonSize => throw NotMapped(nameof(BoxPokemonSize));

        private static NotSupportedException NotMapped(string member) => new($"{member} is not mapped on Diamond, Pearl or Platinum.");
    }
}
