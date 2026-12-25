using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShinyBotHunter.Migrations
{
    /// <inheritdoc />
    public partial class EncounterCountsGender : Migration
    {
        // The SHARE lock makes inserts wait for the fill. The fill is one line: Npgsql's idempotent script turns a line starting with SELECT into PERFORM.
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"LOCK TABLE encounters IN SHARE MODE;");
            migrationBuilder.Sql(@"DROP TABLE encounter_counts;");
            migrationBuilder.Sql(@"
                CREATE TABLE encounter_counts (
                    ""Game"" integer NOT NULL,
                    ""Milestone"" text NOT NULL,
                    ""GameFileName"" text NOT NULL,
                    ""FormCode"" text NOT NULL,
                    ""Species"" smallint NOT NULL,
                    ""Gender"" smallint NOT NULL,
                    ""Encounters"" bigint NOT NULL,
                    ""ShinyEncounters"" bigint NOT NULL,
                    CONSTRAINT ""PK_encounter_counts"" PRIMARY KEY (""Game"", ""Milestone"", ""GameFileName"", ""FormCode"", ""Species"", ""Gender""));
            ");
            migrationBuilder.Sql(@"INSERT INTO encounter_counts (""Game"", ""Milestone"", ""GameFileName"", ""FormCode"", ""Species"", ""Gender"", ""Encounters"", ""ShinyEncounters"") SELECT ""Game"", ""Milestone"", ""GameFileName"", ""FormCode"", ""Species"", ""Gender"", COUNT(*), COUNT(*) FILTER (WHERE ""IsShiny"") FROM encounters GROUP BY 1, 2, 3, 4, 5, 6;");
            migrationBuilder.Sql(@"ANALYZE encounter_counts;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"LOCK TABLE encounters IN SHARE MODE;");
            migrationBuilder.Sql(@"DROP TABLE encounter_counts;");
            migrationBuilder.Sql(@"
                CREATE TABLE encounter_counts (
                    ""Game"" integer NOT NULL,
                    ""Milestone"" text NOT NULL,
                    ""GameFileName"" text NOT NULL,
                    ""FormCode"" text NOT NULL,
                    ""Species"" smallint NOT NULL,
                    ""Encounters"" bigint NOT NULL,
                    ""ShinyEncounters"" bigint NOT NULL,
                    CONSTRAINT ""PK_encounter_counts"" PRIMARY KEY (""Game"", ""Milestone"", ""GameFileName"", ""FormCode"", ""Species""));
            ");
            migrationBuilder.Sql(@"INSERT INTO encounter_counts (""Game"", ""Milestone"", ""GameFileName"", ""FormCode"", ""Species"", ""Encounters"", ""ShinyEncounters"") SELECT ""Game"", ""Milestone"", ""GameFileName"", ""FormCode"", ""Species"", COUNT(*), COUNT(*) FILTER (WHERE ""IsShiny"") FROM encounters GROUP BY 1, 2, 3, 4, 5;");
            migrationBuilder.Sql(@"ANALYZE encounter_counts;");
        }
    }
}
