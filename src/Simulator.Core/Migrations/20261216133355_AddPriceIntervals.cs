using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Simulator.Core.Migrations
{
    /// <inheritdoc />
    public partial class AddPriceIntervals : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "PriceIntervals",
                columns: table => new
                {
                    Region = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    SettlementDate = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Price = table.Column<decimal>(type: "decimal(18,5)", precision: 18, scale: 5, nullable: false),
                    TotalDemandMw = table.Column<double>(type: "float", nullable: false),
                    NetInterchangeMw = table.Column<double>(type: "float", nullable: false),
                    DispatchableLoadMw = table.Column<double>(type: "float", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PriceIntervals", x => new { x.Region, x.SettlementDate });
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PriceIntervals");
        }
    }
}
