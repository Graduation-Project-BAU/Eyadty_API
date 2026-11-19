using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Eyadty_API.Migrations
{
    /// <inheritdoc />
    public partial class AddDoctorBookingStatus : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsBookingEnabled",
                table: "Doctors",
                type: "bit",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "IsBookingEnabled",
                table: "Doctors");
        }
    }
}
