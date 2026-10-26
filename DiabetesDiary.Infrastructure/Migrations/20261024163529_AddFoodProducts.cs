using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DiabetesDiary.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddFoodProducts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "FoodProducts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    CarbsPer100Grams = table.Column<decimal>(type: "numeric(7,4)", precision: 7, scale: 4, nullable: false),
                    OwnerId = table.Column<Guid>(type: "uuid", nullable: true),
                    Source = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    IsArchived = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FoodProducts", x => x.Id);
                    table.CheckConstraint("CK_FoodProducts_CarbsPer100Grams_Range", "\"CarbsPer100Grams\" >= 0 AND \"CarbsPer100Grams\" <= 100");
                    table.CheckConstraint("CK_FoodProducts_Name_NotBlank", "length(btrim(\"Name\")) > 0");
                    table.ForeignKey(
                        name: "FK_FoodProducts_AspNetUsers_OwnerId",
                        column: x => x.OwnerId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_FoodProducts_OwnerId_IsArchived",
                table: "FoodProducts",
                columns: new[] { "OwnerId", "IsArchived" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "FoodProducts");
        }
    }
}
