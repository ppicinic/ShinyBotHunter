namespace ShinyBotHunter.Emulators
{
    public static class EmulatorGrid
    {
        public static int ColumnsFor(int maxEmulators, int rows)
        {
            if (rows <= 0)
                throw new ArgumentOutOfRangeException(nameof(rows), rows, "An emulator grid needs at least one row.");

            return Math.Max(1, maxEmulators / rows);
        }

        // The six-pixel pull is the window border, which the window rectangle includes but the visible edge does not.
        public static (int X, int Y) PositionFor(int placeId, int maxEmulators, int rows, int width, int height, int widthOffset)
        {
            int columns = ColumnsFor(maxEmulators, rows);
            return (placeId % columns * width - 6 + widthOffset,
                    placeId / columns * height);
        }
    }
}
