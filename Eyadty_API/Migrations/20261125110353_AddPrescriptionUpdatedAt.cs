using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Eyadty_API.Migrations
{
    /// <inheritdoc />
    public partial class AddPrescriptionUpdatedAt : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "UpdatedAt",
                table: "Prescriptions",
                type: "datetimeoffset",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "UpdatedAt",
                table: "Prescriptions");
        }
    }
}
