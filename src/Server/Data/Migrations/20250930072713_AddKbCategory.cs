using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Helpdesk.Server.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddKbCategory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Category",
                table: "KnowledgeArticles",
                type: "TEXT",
                maxLength: 100,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Category",
                table: "KnowledgeArticles");
        }
    }
}
