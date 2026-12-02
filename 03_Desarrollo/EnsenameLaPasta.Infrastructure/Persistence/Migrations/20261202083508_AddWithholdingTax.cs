using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EnsenameLaPasta.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddWithholdingTax : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "WithholdingTax",
                table: "Dividend",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "WithholdingTax",
                table: "CashMovement",
                type: "TEXT",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "WithholdingTax",
                table: "Dividend");

            migrationBuilder.DropColumn(
                name: "WithholdingTax",
                table: "CashMovement");
        }
    }
}
