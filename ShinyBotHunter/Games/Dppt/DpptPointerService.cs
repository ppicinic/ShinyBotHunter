using ShinyBotHunter.Emulators;

namespace ShinyBotHunter.Games.Dppt
{
    // US revision 5 for Diamond and Pearl, US revision 1 for Platinum (dppt-starter.md "Memory", "The pointer chain",
    // "The name screen"). Pearl shares Diamond's statics; battle and enemy members are unmapped, unread, throw.
    public class DpptPointerService : IPointerService
    {
        public static readonly DpptPointerService Dp = new()
        {
            Anchor = 0x02106FAC,
            PartySize = 0xD2A8,
            PartySlots = 0xD2AC,
            BoxLayout = new(0x19318, 18, 30, 30 * 136),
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
            BoxLayout = new(0x19F24, 18, 30, 30 * 136),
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

        // Save base B, top app, save data a fixed distance on; moves each boot; root; observed Diamond and Platinum
        public uint Anchor { get; private init; }

        // The party count, from B; no symbol; offset; observed Diamond and Platinum
        public int PartySize { get; private init; }

        // The first party slot, from B; no symbol; offset; observed Diamond and Platinum
        public int PartySlots { get; private init; }

        // Bytes in a party Pokemon, 0xEC on both, the HGSS format; no symbol
        public int PartyPokemonSize => 0xEC;

        // Position x as 16.16, for the M action; no symbol; root; observed Diamond and Platinum
        public uint RunWatchX { get; private init; }

        // Position y as 16.16, for the M action; no symbol; root; observed Diamond and Platinum
        public uint RunWatchY { get; private init; }

        // The field system FS: + 0x00 app slots, + 0x10 field task; no symbol; static pointer; Pearl read the same
        public uint FieldSystem { get; private init; }

        // 1 while the field map runs, from FS; no symbol; offset; observed Diamond and Platinum
        public int MapRunningOffset { get; private init; }

        // The battle app's overlay id, at app + 0x0C; no symbol; value
        public uint BattleOverlayId { get; private init; }

        // The starter choice app's overlay id, at app + 0x0C; no symbol; value
        public uint StarterChoiceOverlayId { get; private init; }

        // The start menu's task function, at task + 0x04; no symbol; value
        public uint StartMenuTask { get; private init; }

        // The field script's task function, at task + 0x04; no symbol; value
        public uint ScriptTask { get; private init; }

        // Map (u32), 4 skipped, x and y (i32) in tiles, from Anchor; no symbol; offset; observed Diamond and Platinum
        public int MapAndTileOffset { get; private init; }

        // Name screen: cursor col/row, page keys, name, length; static pointer; observed Diamond, Pearl and Platinum
        public uint NameScreen { get; private init; }

        // Frames after an A's release the name screen drops other keys; no symbol; value; observed Diamond and Platinum
        public int NameScreenIgnoresAfterA { get; private init; }

        // Rowan's intro's overlay id at Anchor + 0x0C (title 0xFFFFFFFF); value; observed Diamond, Pearl and Platinum
        public uint IntroOverlayId { get; private init; }

        // The options byte (text speed, low 4 bits) in SD = [FS + 0x0C]; offset; observed Diamond and Platinum
        public int OptionsOffset { get; private init; }

        // Layout flag, not an address.
        public PartyAddressing PartyAddressing => PartyAddressing.Anchor;

        // Layout flag, not an address.
        public PokemonScheme PokemonScheme => PokemonScheme.Gen4;

        // PC boxes from B, 18 x 30, unpadded; PCBoxes.boxMons; offset; from decomps and save files, not observed
        public BoxLayout? BoxLayout { get; private init; }

        public int BoxPokemonSize => 136;

        public uint BattlePokemon => throw NotMapped(nameof(BattlePokemon));

        public uint BattleEnemyPokemon => throw NotMapped(nameof(BattleEnemyPokemon));

        public uint BattlePartyPokemon => throw NotMapped(nameof(BattlePartyPokemon));

        public uint EnemyCount => throw NotMapped(nameof(EnemyCount));

        public uint Enemy => throw NotMapped(nameof(Enemy));

        private static NotSupportedException NotMapped(string member) => new($"{member} is not mapped on Diamond, Pearl or Platinum.");
    }
}
