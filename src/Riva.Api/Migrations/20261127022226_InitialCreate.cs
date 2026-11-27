using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Riva.Api.Migrations;

/// <inheritdoc />
public partial class InitialCreate : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "Rooms",
            columns: table => new
            {
                Id = table.Column<int>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                Name = table.Column<string>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Rooms", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "Bookings",
            columns: table => new
            {
                Id = table.Column<int>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                RoomId = table.Column<int>(type: "INTEGER", nullable: false),
                BookerName = table.Column<string>(type: "TEXT", maxLength: 140, nullable: false),
                StartAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                EndAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                CancelledAt = table.Column<DateTime>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Bookings", x => x.Id);
                table.CheckConstraint("CK_Bookings_BookerName_MaxLength", "length(\"BookerName\") <= 140");
                table.CheckConstraint("CK_Bookings_BookerName_NotBlank", "length(trim(\"BookerName\", char(9, 10, 11, 12, 13, 32, 133, 160, 5760, 8192, 8193, 8194, 8195, 8196, 8197, 8198, 8199, 8200, 8201, 8202, 8232, 8233, 8239, 8287, 12288))) > 0");
                table.CheckConstraint("CK_Bookings_EndAt_After_StartAt", "\"EndAt\" > \"StartAt\"");
                table.ForeignKey(
                    name: "FK_Bookings_Rooms_RoomId",
                    column: x => x.RoomId,
                    principalTable: "Rooms",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.InsertData(
            table: "Rooms",
            columns: new[] { "Id", "Name" },
            values: new object[,]
            {
                { 1, "Room A" },
                { 2, "Room B" },
                { 3, "Room C" }
            });

        migrationBuilder.CreateIndex(
            name: "IX_Bookings_RoomId_StartAt_Active",
            table: "Bookings",
            columns: new[] { "RoomId", "StartAt" },
            unique: true,
            filter: "\"CancelledAt\" IS NULL");

        migrationBuilder.CreateIndex(
            name: "IX_Rooms_Name",
            table: "Rooms",
            column: "Name",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "Bookings");

        migrationBuilder.DropTable(
            name: "Rooms");
    }
}
