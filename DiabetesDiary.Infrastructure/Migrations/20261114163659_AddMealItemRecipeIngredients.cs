using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DiabetesDiary.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddMealItemRecipeIngredients : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_MealItems_KindFields",
                table: "MealItems");

            migrationBuilder.AddColumn<decimal>(
                name: "FinishedWeightGramsSnapshot",
                table: "MealItems",
                type: "numeric(8,2)",
                precision: 8,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "RecipeId",
                table: "MealItems",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "MealItemRecipeIngredients",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    MealItemId = table.Column<Guid>(type: "uuid", nullable: false),
                    FoodProductId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProductNameSnapshot = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    WeightGramsSnapshot = table.Column<decimal>(type: "numeric(8,2)", precision: 8, scale: 2, nullable: false),
                    CarbsPer100GramsSnapshot = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MealItemRecipeIngredients", x => x.Id);
                    table.CheckConstraint("CK_MealItemRecipeIngredients_CarbsPer100GramsSnapshot_Range", "\"CarbsPer100GramsSnapshot\" >= 0 AND \"CarbsPer100GramsSnapshot\" <= 100");
                    table.CheckConstraint("CK_MealItemRecipeIngredients_ProductNameSnapshot_NotBlank", "length(btrim(\"ProductNameSnapshot\")) > 0");
                    table.CheckConstraint("CK_MealItemRecipeIngredients_WeightGramsSnapshot_Range", "\"WeightGramsSnapshot\" > 0 AND \"WeightGramsSnapshot\" <= 100000");
                    table.ForeignKey(
                        name: "FK_MealItemRecipeIngredients_FoodProducts_FoodProductId",
                        column: x => x.FoodProductId,
                        principalTable: "FoodProducts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MealItemRecipeIngredients_MealItems_MealItemId",
                        column: x => x.MealItemId,
                        principalTable: "MealItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MealItems_RecipeId",
                table: "MealItems",
                column: "RecipeId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_MealItems_KindFields",
                table: "MealItems",
                sql: "(\r\n    \"Kind\" = 'Product'\r\n    AND \"FoodProductId\" IS NOT NULL\r\n    AND \"RecipeId\" IS NULL\r\n    AND \"FinishedWeightGramsSnapshot\" IS NULL\r\n    AND \"SnapshotCreatedAt\" IS NOT NULL\r\n    AND \"WeightGrams\" IS NOT NULL\r\n    AND \"WeightGrams\" > 0\r\n    AND \"WeightGrams\" <= 5000\r\n    AND \"CarbsPer100GramsSnapshot\" IS NOT NULL\r\n    AND \"CarbsPer100GramsSnapshot\" >= 0\r\n    AND \"CarbsPer100GramsSnapshot\" <= 100\r\n)\r\nOR\r\n(\r\n    \"Kind\" = 'ManualCarbs'\r\n    AND \"FoodProductId\" IS NULL\r\n    AND \"RecipeId\" IS NULL\r\n    AND \"FinishedWeightGramsSnapshot\" IS NULL\r\n    AND \"SnapshotCreatedAt\" IS NULL\r\n    AND \"WeightGrams\" IS NULL\r\n    AND \"CarbsPer100GramsSnapshot\" IS NULL\r\n)\r\nOR\r\n(\r\n    \"Kind\" = 'RecipePortion'\r\n    AND \"RecipeId\" IS NOT NULL\r\n    AND \"FoodProductId\" IS NULL\r\n    AND \"CarbsPer100GramsSnapshot\" IS NULL\r\n    AND \"SnapshotCreatedAt\" IS NOT NULL\r\n    AND \"WeightGrams\" IS NOT NULL\r\n    AND \"WeightGrams\" > 0\r\n    AND \"WeightGrams\" <= 5000\r\n    AND \"FinishedWeightGramsSnapshot\" IS NOT NULL\r\n    AND \"FinishedWeightGramsSnapshot\" > 0\r\n    AND \"FinishedWeightGramsSnapshot\" <= 100000\r\n    AND \"WeightGrams\" <= \"FinishedWeightGramsSnapshot\"\r\n)");

            migrationBuilder.CreateIndex(
                name: "IX_MealItemRecipeIngredients_FoodProductId",
                table: "MealItemRecipeIngredients",
                column: "FoodProductId");

            migrationBuilder.CreateIndex(
                name: "IX_MealItemRecipeIngredients_MealItemId",
                table: "MealItemRecipeIngredients",
                column: "MealItemId");

            migrationBuilder.AddForeignKey(
                name: "FK_MealItems_Recipes_RecipeId",
                table: "MealItems",
                column: "RecipeId",
                principalTable: "Recipes",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_MealItems_Recipes_RecipeId",
                table: "MealItems");

            migrationBuilder.DropTable(
                name: "MealItemRecipeIngredients");

            migrationBuilder.DropIndex(
                name: "IX_MealItems_RecipeId",
                table: "MealItems");

            migrationBuilder.DropCheckConstraint(
                name: "CK_MealItems_KindFields",
                table: "MealItems");

            migrationBuilder.DropColumn(
                name: "FinishedWeightGramsSnapshot",
                table: "MealItems");

            migrationBuilder.DropColumn(
                name: "RecipeId",
                table: "MealItems");

            migrationBuilder.AddCheckConstraint(
                name: "CK_MealItems_KindFields",
                table: "MealItems",
                sql: "(\r\n    \"Kind\" = 'Product'\r\n    AND \"FoodProductId\" IS NOT NULL\r\n    AND \"SnapshotCreatedAt\" IS NOT NULL\r\n    AND \"WeightGrams\" IS NOT NULL\r\n    AND \"WeightGrams\" > 0\r\n    AND \"WeightGrams\" <= 5000\r\n    AND \"CarbsPer100GramsSnapshot\" IS NOT NULL\r\n    AND \"CarbsPer100GramsSnapshot\" >= 0\r\n    AND \"CarbsPer100GramsSnapshot\" <= 100\r\n)\r\nOR\r\n(\r\n    \"Kind\" = 'ManualCarbs'\r\n    AND \"FoodProductId\" IS NULL\r\n    AND \"SnapshotCreatedAt\" IS NULL\r\n    AND \"WeightGrams\" IS NULL\r\n    AND \"CarbsPer100GramsSnapshot\" IS NULL\r\n)");
        }
    }
}
