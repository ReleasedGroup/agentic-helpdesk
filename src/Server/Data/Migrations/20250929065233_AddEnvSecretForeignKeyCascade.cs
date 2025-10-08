using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Helpdesk.Server.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddEnvSecretForeignKeyCascade : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_EnvironmentSecrets_EnvironmentItemId",
                table: "EnvironmentSecrets",
                column: "EnvironmentItemId");

            migrationBuilder.AddForeignKey(
                name: "FK_EnvironmentSecrets_EnvironmentItems_EnvironmentItemId",
                table: "EnvironmentSecrets",
                column: "EnvironmentItemId",
                principalTable: "EnvironmentItems",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_EnvironmentSecrets_EnvironmentItems_EnvironmentItemId",
                table: "EnvironmentSecrets");

            migrationBuilder.DropIndex(
                name: "IX_EnvironmentSecrets_EnvironmentItemId",
                table: "EnvironmentSecrets");
        }
    }
}
