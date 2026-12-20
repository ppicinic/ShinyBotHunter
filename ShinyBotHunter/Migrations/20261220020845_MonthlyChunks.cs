using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShinyBotHunter.Migrations
{
    /// <inheritdoc />
    public partial class MonthlyChunks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder) => Rewrite(migrationBuilder, "1 month");

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder) => Rewrite(migrationBuilder, "1 day");

        // merge_chunks refuses chunks with a gap between them, so the table is copied into a new hypertable instead.
        // Npgsql's idempotent script turns any line starting with SELECT into PERFORM, so only create_hypertable starts one.
        private static void Rewrite(MigrationBuilder migrationBuilder, string interval)
        {
            migrationBuilder.Sql(@"LOCK TABLE encounters IN EXCLUSIVE MODE;");
            migrationBuilder.Sql(@"CREATE TABLE encounters_new (LIKE encounters INCLUDING DEFAULTS INCLUDING CONSTRAINTS);");
            migrationBuilder.Sql($@"SELECT create_hypertable('encounters_new', by_range('Timestamp', INTERVAL '{interval}'), create_default_indexes => false);");
            migrationBuilder.Sql(@"INSERT INTO encounters_new SELECT * FROM encounters ORDER BY ""Timestamp"";");
            migrationBuilder.Sql(@"
                ALTER TABLE encounters_new ADD CONSTRAINT ""PK_encounters_new"" PRIMARY KEY (""Id"", ""Timestamp"");
                CREATE INDEX ""encounters_new_Timestamp_idx"" ON encounters_new (""Timestamp"" DESC);
                CREATE INDEX encounters_new_game_milestone_file_time ON encounters_new
                    (""Game"", ""Milestone"", ""GameFileName"", ""Timestamp"" DESC) INCLUDE (""IsShiny"", ""FormCode"", ""Species"");
                DROP TABLE encounters;
                ALTER TABLE encounters_new RENAME TO encounters;
                ALTER TABLE encounters RENAME CONSTRAINT ""PK_encounters_new"" TO ""PK_encounters"";
                ALTER INDEX ""encounters_new_Timestamp_idx"" RENAME TO ""encounters_Timestamp_idx"";
                ALTER INDEX encounters_new_game_milestone_file_time RENAME TO encounters_game_milestone_file_time;
            ");
            // PostgreSQL 18 names NOT NULL constraints after the table; earlier versions have none to rename.
            migrationBuilder.Sql(@"
                DO $rename$
                DECLARE c record;
                BEGIN
                    FOR c IN SELECT conname FROM pg_constraint WHERE conrelid = 'encounters'::regclass AND contype = 'n' AND conname LIKE 'encounters\_new\_%'
                    LOOP
                        EXECUTE format('ALTER TABLE encounters RENAME CONSTRAINT %I TO %I', c.conname, 'encounters_' || substr(c.conname, 16));
                    END LOOP;
                END
                $rename$;
            ");
            migrationBuilder.Sql(@"ANALYZE encounters;");
        }
    }
}
