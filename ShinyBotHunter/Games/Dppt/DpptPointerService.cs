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
            FieldSystem = 0x021C5A08,
            MapRunningOffset = 0x64,
            BattleOverlayId = 11,
            StarterChoiceOverlayId = 64,
            StartMenuTask = 0x020352E5,
            ScriptTask = 0x02038D49,
            MapAndTileOffset = 0xE44C,
            NameScreen = 0x021C5C54,
            NameScreenIgnoresAfterA = 16,
            IntroOverlayId = 59,
            OptionsOffset = 0x274,
        };

        public static readonly DpptPointerService Pt = new()
        {
            Anchor = 0x02101D2C,
            PartySize = 0xD090,
            PartySlots = 0xD094,
            RunWatchX = 0x021C5CE4,
            RunWatchY = 0x021C5CEC,
            FieldSystem = 0x021C07DC,
            MapRunningOffset = 0x68,
            BattleOverlayId = 16,
            StarterChoiceOverlayId = 78,
            StartMenuTask = 0x0203AC45,
            ScriptTask = 0x0203E951,
            MapAndTileOffset = 0xE274,
            NameScreen = 0x021C0A30,
            NameScreenIgnoresAfterA = 0,
            IntroOverlayId = 73,
            OptionsOffset = 0x78,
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

        // The field system FS: +0x00 the app slots, +0x10 the field task.
        // no symbol; static pointer (Diamond 0x021C5A08, Platinum 0x021C07DC); research "The pointer chain"; Pearl's
        // read the same
        public uint FieldSystem { get; private init; }

        // 1 while the field map runs.
        // no symbol; offset from FS (Diamond 0x64, Platinum 0x68); research "The pointer chain"; seen on both in
        // "free to move"
        public int MapRunningOffset { get; private init; }

        // The battle app's overlay id, at app + 0x0C.
        // no symbol; value (Diamond 11, Platinum 16); research "The pointer chain"
        public uint BattleOverlayId { get; private init; }

        // The starter choice app's overlay id, at app + 0x0C.
        // no symbol; value (Diamond 64, Platinum 78); research "The pointer chain"
        public uint StarterChoiceOverlayId { get; private init; }

        // The start menu's task function, at task + 0x04.
        // no symbol; value (Diamond 0x020352E5, Platinum 0x0203AC45); research "The pointer chain"
        public uint StartMenuTask { get; private init; }

        // The field script's task function, at task + 0x04.
        // no symbol; value (Diamond 0x02038D49, Platinum 0x0203E951); research "The pointer chain"
        public uint ScriptTask { get; private init; }

        // Map (u32), 4 bytes skipped, x (i32), y (i32), in tiles, from Anchor.
        // no symbol; offset (Diamond 0xE44C, Platinum 0xE274); observed on Diamond and Platinum, research "Memory"
        public int MapAndTileOffset { get; private init; }

        // The name screen's work P: cursor column and row, the page's keys, the name and its length.
        // no symbol; static pointer (Diamond 0x021C5C54, Platinum 0x021C0A30); observed on Diamond, Pearl and Platinum,
        // research "The name screen"
        public uint NameScreen { get; private init; }

        // Frames after an A's release in which the name screen drops a press of another key.
        // no symbol; value (Diamond 16, Platinum 0); observed on Diamond and Platinum, research "Making the save on
        // Diamond and Pearl (T7b)"
        public int NameScreenIgnoresAfterA { get; private init; }

        // Rowan's intro, the top application's overlay id at Anchor + 0x0C (0xFFFFFFFF on the title).
        // no symbol; value (Diamond and Pearl 59, Platinum 73 = 0x49); observed on Diamond, Pearl and Platinum, research
        // "Making the save: title, fast text, walk, first save (T7c)"
        public uint IntroOverlayId { get; private init; }

        // The options byte (text speed in the low 4 bits) in the save data SD = [FS + 0x0C]: the general block's body
        // (Diamond SD + 0x214, Platinum SD + 0x14) + its options offset (0x60, 0x64).
        // no symbol; offset (Diamond 0x274, Platinum 0x78); observed on Diamond and Platinum, research "Save file" and
        // "Making the save: title, fast text, walk, first save (T7c)"
        public int OptionsOffset { get; private init; }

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
