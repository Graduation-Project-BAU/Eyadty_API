using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Eyadty_API.Migrations.Postgres
{
    /// <inheritdoc />
    public partial class AddAppointmentRatingsPostgres : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AppointmentRatings",
                columns: table => new
                {
                    AppointmentId = table.Column<int>(type: "integer", nullable: false),
                    Stars = table.Column<int>(type: "integer", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AppointmentRatings", x => x.AppointmentId);
                    table.CheckConstraint("CK_AppointmentRatings_Stars", "\"Stars\" BETWEEN 1 AND 5");
                    table.ForeignKey(
                        name: "FK_AppointmentRatings_Appointments_AppointmentId",
                        column: x => x.AppointmentId,
                        principalTable: "Appointments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });
            migrationBuilder.Sql("INSERT INTO \"AppointmentRatings\" (\"AppointmentId\", \"Stars\", \"UpdatedAt\") SELECT v.\"AppointmentId\", r.\"Stars\", r.\"UpdatedAt\" FROM \"DoctorRatings\" r JOIN \"Visits\" v ON v.\"Id\" = r.\"VisitId\"");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AppointmentRatings");
        }
    }
}
