using ShinyBotHunter.Emulators;

namespace ShinyBotHunter.Games.Dppt
{
    // US revision 5 for Diamond and Pearl, 1 for Platinum (dppt-starter.md "Memory", "The pointer chain", "The name screen"). Pearl shares Diamond's statics; the shared battle and enemy members are unmapped, unread, throw.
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
            YesNoWait = 0x0203AB01,
            ButtonWait = 0x0203A4E1,
            TrainerChallengeScript = 3850,
            MapAndTileOffset = 0xE44C,
            NameScreen = 0x021C5C54,
            NameScreenIgnoresAfterA = 16,
            IntroOverlayId = 59,
            OptionsOffset = 0x274,
            FacingHops = [0x38, 0x2C, 0x28],
            ClockHour = 0x021C4828,
            RepelSteps = 0x145F4,
            TextPrinters = 0x021C5714,
            TextPrinterStateOffset = 0x24,
            MoveListMenuByte = 3,
            SummaryCursorOffset = 0x68D,
            BottomScreenOffset = 0x69F,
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
            YesNoWait = 0x02040825,
            ButtonWait = 0x02040205,
            TrainerChallengeScript = 3928,
            MapAndTileOffset = 0xE274,
            NameScreen = 0x021C0A30,
            NameScreenIgnoresAfterA = 0,
            IntroOverlayId = 73,
            OptionsOffset = 0x78,
            FacingHops = [0x3C, 0x30, 0x28],
            ClockHour = 0x021BF5E8,
            RepelSteps = 0x15067,
            TextPrinters = 0x021C04E0,
            TextPrinterStateOffset = 0x28,
            MoveListMenuByte = 4,
            SummaryCursorOffset = 0x6A5,
            BottomScreenOffset = 0x68B,
        };

        // Save base B, top app, save data a fixed distance on; moves each boot; root; observed Diamond and Platinum
        public uint Anchor { get; private init; }

        // The party count, and the first party slot, from B; no symbol; offsets; observed Diamond and Platinum
        public int PartySize { get; private init; }

        public int PartySlots { get; private init; }

        public int PartyPokemonSize => 0xEC;

        // Position x and y as 16.16, for the M action; no symbol; roots; observed Diamond and Platinum
        public uint RunWatchX { get; private init; }

        public uint RunWatchY { get; private init; }

        // The field system FS: + 0x00 app slots, + 0x10 field task; no symbol; static pointer; Pearl read the same
        public uint FieldSystem { get; private init; }

        // 1 while the field map runs, from FS; no symbol; offset; observed Diamond and Platinum
        public int MapRunningOffset { get; private init; }

        // The battle app's and the starter choice app's overlay ids, at app + 0x0C; no symbol; values
        public uint BattleOverlayId { get; private init; }

        public uint StarterChoiceOverlayId { get; private init; }

        // Task functions at task + 0x04, a script's wait functions at context + 0x04, a trainer's script id (3000 + the number of trainers); no symbol; values; observed Diamond, Pearl and Platinum
        public uint StartMenuTask { get; private init; }

        public uint ScriptTask { get; private init; }

        public uint YesNoWait { get; private init; }

        public uint ButtonWait { get; private init; }

        public int TrainerChallengeScript { get; private init; }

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

        // Facing, 0 up, 1 down, 2 left, 3 right; hops from FieldSystem; playerAvatar; observed Diamond, Pearl and Platinum
        public int[] FacingHops { get; private init; } = [];

        // Setup flags (u32), in battle only, and wild count (u32), then the first Pokemon; hops from FieldSystem; BattleSetup; observed Diamond, Pearl and Platinum
        public int[] BattleSetupFlagsHops { get; } = [0x00, 0x04, 0x18, 0x00];

        public int[] WildPartyHops { get; } = [0x00, 0x04, 0x18, 0x08, 0x04];

        // Battle menu byte, 1 at FIGHT/BAG/POKeMON/RUN; hops from FieldSystem; no symbol; observed Diamond, Pearl and Platinum
        public int[] BattleMenuHops { get; } = [0x00, 0x04, 0x1C, 0x30, 0x00];

        // The battle menu byte with the move list up; curCommandState; value; and the bottom screen's menu number (s8), from [BS + 0x19C]; activeMenuConfigIndex; offset; observed Diamond, Pearl and Platinum
        public byte MoveListMenuByte { get; private init; }

        public int BottomScreenOffset { get; private init; }

        // The cursor (u8) of the evolution's forget list, from the summary app's work; no symbol; offset; observed Diamond and Platinum
        public int SummaryCursorOffset { get; private init; }

        // The live clock's hour (i32, 0 to 23); sGFRTCWork + 0x20; static; observed Diamond and Platinum
        public uint ClockHour { get; private init; }

        // Repel steps left (u8), 0 with no Repel, from B; no symbol; offset; observed Diamond and Platinum
        public int RepelSteps { get; private init; }

        // The printers' task pointers, slot 0 first, and a printer's state (u8); sTextPrinterTasks; root, offset; observed Diamond, Pearl and Platinum
        public uint TextPrinters { get; private init; }

        public int TextPrinterStateOffset { get; private init; }

        public PartyAddressing PartyAddressing => PartyAddressing.Anchor;

        public PokemonScheme PokemonScheme => PokemonScheme.Gen4;

        // PC boxes from B, 18 x 30, unpadded; PCBoxes.boxMons; offset; read on Diamond, Pearl and Platinum
        public BoxLayout? BoxLayout { get; private init; }

        public int BoxPokemonSize => 136;

        public uint BattlePokemon => throw NotMapped(nameof(BattlePokemon));

        public uint BattleEnemyPokemon => throw NotMapped(nameof(BattleEnemyPokemon));

        public uint BattlePartyPokemon => throw NotMapped(nameof(BattlePartyPokemon));

        public uint EnemyCount => throw NotMapped(nameof(EnemyCount));

        public uint Enemy => throw NotMapped(nameof(Enemy));

        private static NotSupportedException NotMapped(string member) => new($"{member} is not mapped on this game's table.");
    }
}
