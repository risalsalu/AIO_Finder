using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LocalLeadAi.Migrations.Postgres.Migrations
{
    /// <inheritdoc />
    public partial class AddCompanyTenants : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CompanySlug",
                table: "Users",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CompanySlug",
                table: "SearchHistories",
                type: "character varying(50)",
                maxLength: 50,
                nullable: false,
                defaultValue: "neoriz");

            migrationBuilder.AddColumn<string>(
                name: "CompanySlug",
                table: "LocationHistories",
                type: "character varying(50)",
                maxLength: 50,
                nullable: false,
                defaultValue: "neoriz");

            migrationBuilder.AddColumn<string>(
                name: "CompanySlug",
                table: "Leads",
                type: "character varying(50)",
                maxLength: 50,
                nullable: false,
                defaultValue: "neoriz");

            migrationBuilder.CreateIndex(
                name: "IX_Users_CompanySlug",
                table: "Users",
                column: "CompanySlug");

            migrationBuilder.CreateIndex(
                name: "IX_SearchHistories_CompanySlug",
                table: "SearchHistories",
                column: "CompanySlug");

            migrationBuilder.CreateIndex(
                name: "IX_LocationHistories_CompanySlug",
                table: "LocationHistories",
                column: "CompanySlug");

            migrationBuilder.CreateIndex(
                name: "IX_Leads_CompanySlug",
                table: "Leads",
                column: "CompanySlug");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Users_CompanySlug",
                table: "Users");

            migrationBuilder.DropIndex(
                name: "IX_SearchHistories_CompanySlug",
                table: "SearchHistories");

            migrationBuilder.DropIndex(
                name: "IX_LocationHistories_CompanySlug",
                table: "LocationHistories");

            migrationBuilder.DropIndex(
                name: "IX_Leads_CompanySlug",
                table: "Leads");

            migrationBuilder.DropColumn(
                name: "CompanySlug",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "CompanySlug",
                table: "SearchHistories");

            migrationBuilder.DropColumn(
                name: "CompanySlug",
                table: "LocationHistories");

            migrationBuilder.DropColumn(
                name: "CompanySlug",
                table: "Leads");
        }
    }
}
