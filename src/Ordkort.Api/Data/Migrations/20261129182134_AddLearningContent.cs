using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ordkort.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddLearningContent : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "AudioUrl",
                table: "Cards",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ExampleZh",
                table: "Cards",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Pronunciation",
                table: "Cards",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PronunciationText",
                table: "Cards",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Usage",
                table: "Cards",
                type: "text",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AudioUrl",
                table: "Cards");

            migrationBuilder.DropColumn(
                name: "ExampleZh",
                table: "Cards");

            migrationBuilder.DropColumn(
                name: "Pronunciation",
                table: "Cards");

            migrationBuilder.DropColumn(
                name: "PronunciationText",
                table: "Cards");

            migrationBuilder.DropColumn(
                name: "Usage",
                table: "Cards");
        }
    }
}
