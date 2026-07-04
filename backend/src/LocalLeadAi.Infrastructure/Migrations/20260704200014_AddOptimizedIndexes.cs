using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LocalLeadAi.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddOptimizedIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_Businesses_Latitude_Longitude",
                table: "Businesses",
                columns: new[] { "Latitude", "Longitude" });

            migrationBuilder.CreateIndex(
                name: "IX_Businesses_Name",
                table: "Businesses",
                column: "Name");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Businesses_Latitude_Longitude",
                table: "Businesses");

            migrationBuilder.DropIndex(
                name: "IX_Businesses_Name",
                table: "Businesses");
        }
    }
}
