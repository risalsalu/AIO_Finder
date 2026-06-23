using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LocalLeadAi.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddBusinessStatus : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "BusinessStatus",
                table: "Businesses",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "BusinessStatus",
                table: "Businesses");
        }
    }
}
