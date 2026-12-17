using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Simulator.Core.Migrations
{
    /// <inheritdoc />
    public partial class AddPriceModel : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "PriceModel",
                table: "SimulationRuns",
                type: "nvarchar(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "Costs"); // every run saved before this change used costs
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PriceModel",
                table: "SimulationRuns");
        }
    }
}
