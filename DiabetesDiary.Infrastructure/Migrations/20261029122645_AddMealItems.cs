using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DiabetesDiary.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddMealItems : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "CarbsGramsPerBreadUnit",
                table: "Meals",
                type: "numeric(5,2)",
                precision: 5,
                scale: 2,
                nullable: false,
                defaultValue: 12m);

            // DEFAULT нужен только для существующих строк, в итоговой модели его нет.
            migrationBuilder.AlterColumn<decimal>(name: "CarbsGramsPerBreadUnit", table: "Meals", type: "numeric(5,2)", precision: 5, scale: 2, nullable: false,
                oldClrType: typeof(decimal), oldType: "numeric(5,2)", oldPrecision: 5, oldScale: 2, oldDefaultValue: 12m);

            migrationBuilder.AlterColumn<decimal>(
                name: "CarbsPer100Grams",
                table: "FoodProducts",
                type: "numeric(5,2)",
                precision: 5,
                scale: 2,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric(7,4)",
                oldPrecision: 7,
                oldScale: 4);

            migrationBuilder.CreateTable(
                name: "MealItems",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    MealId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    FoodProductId = table.Column<Guid>(type: "uuid", nullable: true),
                    NameSnapshot = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    SnapshotCreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    WeightGrams = table.Column<decimal>(type: "numeric(8,2)", precision: 8, scale: 2, nullable: true),
                    CarbsPer100GramsSnapshot = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: true),
                    CarbsGrams = table.Column<decimal>(type: "numeric(6,2)", precision: 6, scale: 2, nullable: false),
                    CalculationVersion = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MealItems", x => x.Id);
                    table.CheckConstraint("CK_MealItems_CalculationVersion", "\"CalculationVersion\" = 1");
                    table.CheckConstraint("CK_MealItems_CarbsGrams_Range", "\"CarbsGrams\" >= 0 AND \"CarbsGrams\" <= 1000");
                    table.CheckConstraint("CK_MealItems_KindFields", "(\r\n    \"Kind\" = 'Product'\r\n    AND \"FoodProductId\" IS NOT NULL\r\n    AND \"SnapshotCreatedAt\" IS NOT NULL\r\n    AND \"WeightGrams\" IS NOT NULL\r\n    AND \"WeightGrams\" > 0\r\n    AND \"WeightGrams\" <= 5000\r\n    AND \"CarbsPer100GramsSnapshot\" IS NOT NULL\r\n    AND \"CarbsPer100GramsSnapshot\" >= 0\r\n    AND \"CarbsPer100GramsSnapshot\" <= 100\r\n)\r\nOR\r\n(\r\n    \"Kind\" = 'ManualCarbs'\r\n    AND \"FoodProductId\" IS NULL\r\n    AND \"SnapshotCreatedAt\" IS NULL\r\n    AND \"WeightGrams\" IS NULL\r\n    AND \"CarbsPer100GramsSnapshot\" IS NULL\r\n)");
                    table.CheckConstraint("CK_MealItems_NameSnapshot_NotBlank", "length(btrim(\"NameSnapshot\")) > 0");
                    table.ForeignKey(
                        name: "FK_MealItems_FoodProducts_FoodProductId",
                        column: x => x.FoodProductId,
                        principalTable: "FoodProducts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MealItems_Meals_MealId",
                        column: x => x.MealId,
                        principalTable: "Meals",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            // До появления состава известна только общая сумма углеводов.
            migrationBuilder.Sql("""
                INSERT INTO "MealItems" ("Id", "MealId", "Kind", "NameSnapshot", "CarbsGrams", "CalculationVersion")
                SELECT gen_random_uuid(), "Id", 'ManualCarbs', 'Углеводы до перехода на состав', "CarbsGrams", 1
                FROM "Meals";
                """);

            migrationBuilder.AddCheckConstraint(
                name: "CK_Meals_CarbsGrams_Range",
                table: "Meals",
                sql: "\"CarbsGrams\" >= 0 AND \"CarbsGrams\" <= 1000");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Meals_CarbsGramsPerBreadUnit",
                table: "Meals",
                sql: "\"CarbsGramsPerBreadUnit\" = 12");

            migrationBuilder.CreateIndex(
                name: "IX_MealItems_FoodProductId",
                table: "MealItems",
                column: "FoodProductId");

            migrationBuilder.CreateIndex(
                name: "IX_MealItems_MealId",
                table: "MealItems",
                column: "MealId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MealItems");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Meals_CarbsGrams_Range",
                table: "Meals");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Meals_CarbsGramsPerBreadUnit",
                table: "Meals");

            migrationBuilder.DropColumn(
                name: "CarbsGramsPerBreadUnit",
                table: "Meals");

            migrationBuilder.AlterColumn<decimal>(
                name: "CarbsPer100Grams",
                table: "FoodProducts",
                type: "numeric(7,4)",
                precision: 7,
                scale: 4,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric(5,2)",
                oldPrecision: 5,
                oldScale: 2);
        }
    }
}
