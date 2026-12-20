using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShinyBotHunter.Migrations
{
    /// <inheritdoc />
    public partial class EncountersShinyIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "encounters_shiny_game_milestone_file_time",
                table: "encounters",
                columns: new[] { "Game", "Milestone", "GameFileName", "Timestamp" },
                descending: new[] { false, false, false, true },
                filter: "\"IsShiny\"");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "encounters_shiny_game_milestone_file_time",
                table: "encounters");
        }
    }
}
