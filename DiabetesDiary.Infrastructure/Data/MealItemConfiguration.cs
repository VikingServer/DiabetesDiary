using DiabetesDiary.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DiabetesDiary.Infrastructure.Data.Configurations;

public class MealItemConfiguration : IEntityTypeConfiguration<MealItem>
{
    public void Configure(EntityTypeBuilder<MealItem> builder)
    {
        builder.ToTable("MealItems", table =>
        {
            table.HasCheckConstraint(
                "CK_MealItems_NameSnapshot_NotBlank",
                """length(btrim("NameSnapshot")) > 0""");

            table.HasCheckConstraint(
                "CK_MealItems_CarbsGrams_Range",
                """
                "CarbsGrams" >= 0 AND "CarbsGrams" <= 1000
                """);

            table.HasCheckConstraint(
                "CK_MealItems_CalculationVersion",
                """
                "CalculationVersion" = 1
                """);

            table.HasCheckConstraint(
                "CK_MealItems_KindFields",
                """
                (
                    "Kind" = 'Product'
                    AND "FoodProductId" IS NOT NULL
                    AND "RecipeId" IS NULL
                    AND "FinishedWeightGramsSnapshot" IS NULL
                    AND "SnapshotCreatedAt" IS NOT NULL
                    AND "WeightGrams" IS NOT NULL
                    AND "WeightGrams" > 0
                    AND "WeightGrams" <= 5000
                    AND "CarbsPer100GramsSnapshot" IS NOT NULL
                    AND "CarbsPer100GramsSnapshot" >= 0
                    AND "CarbsPer100GramsSnapshot" <= 100
                )
                OR
                (
                    "Kind" = 'ManualCarbs'
                    AND "FoodProductId" IS NULL
                    AND "RecipeId" IS NULL
                    AND "FinishedWeightGramsSnapshot" IS NULL
                    AND "SnapshotCreatedAt" IS NULL
                    AND "WeightGrams" IS NULL
                    AND "CarbsPer100GramsSnapshot" IS NULL
                )
                OR
                (
                    "Kind" = 'RecipePortion'
                    AND "RecipeId" IS NOT NULL
                    AND "FoodProductId" IS NULL
                    AND "CarbsPer100GramsSnapshot" IS NULL
                    AND "SnapshotCreatedAt" IS NOT NULL
                    AND "WeightGrams" IS NOT NULL
                    AND "WeightGrams" > 0
                    AND "WeightGrams" <= 5000
                    AND "FinishedWeightGramsSnapshot" IS NOT NULL
                    AND "FinishedWeightGramsSnapshot" > 0
                    AND "FinishedWeightGramsSnapshot" <= 100000
                    AND "WeightGrams" <= "FinishedWeightGramsSnapshot"
                )
                """.ReplaceLineEndings("\r\n"));
        });

        builder.HasKey(i => i.Id);

        builder.Property(i => i.Kind).HasConversion<string>().HasMaxLength(20).IsRequired();

        builder.Property(i => i.NameSnapshot).HasMaxLength(200).IsRequired();

        builder.Property(i => i.SnapshotCreatedAt).HasColumnType("timestamp with time zone");

        builder.Property(i => i.WeightGrams).HasPrecision(8, 2);

        builder.Property(i => i.CarbsPer100GramsSnapshot).HasPrecision(5, 2);

        builder.Property(i => i.FinishedWeightGramsSnapshot).HasPrecision(8, 2);

        builder.Property(i => i.CarbsGrams).HasPrecision(6, 2);

        builder.HasOne(i => i.Meal).WithMany(m => m.Items).HasForeignKey(i => i.MealId).OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(i => i.FoodProduct).WithMany().HasForeignKey(i => i.FoodProductId).IsRequired(false).OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(i => i.Recipe).WithMany().HasForeignKey(i => i.RecipeId).IsRequired(false).OnDelete(DeleteBehavior.Restrict);
    }
}
