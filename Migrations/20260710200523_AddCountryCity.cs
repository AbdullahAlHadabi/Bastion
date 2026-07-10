using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Bastion.Migrations
{
    /// <inheritdoc />
    public partial class AddCountryCity : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "City",
                table: "LoginAttempts",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Country",
                table: "LoginAttempts",
                type: "nvarchar(max)",
                nullable: true);

        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "City",
                table: "LoginAttempts");

            migrationBuilder.DropColumn(
                name: "Country",
                table: "LoginAttempts");
        }
    }
}
