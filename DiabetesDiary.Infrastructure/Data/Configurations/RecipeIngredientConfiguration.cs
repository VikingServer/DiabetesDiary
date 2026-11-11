using DiabetesDiary.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DiabetesDiary.Infrastructure.Data.Configurations;

public class RecipeIngredientConfiguration
    : IEntityTypeConfiguration<RecipeIngredient>
{
    public void Configure(EntityTypeBuilder<RecipeIngredient> builder)
    {
        builder.ToTable("RecipeIngredients", table =>
        {
            table.HasCheckConstraint(
                "CK_RecipeIngredients_ProductNameSnapshot_NotBlank",
                """length(btrim("ProductNameSnapshot")) > 0""");

            table.HasCheckConstraint(
                "CK_RecipeIngredients_WeightGrams_Range",
                """
                "WeightGrams" > 0 AND "WeightGrams" <= 100000
                """);

            table.HasCheckConstraint(
                "CK_RecipeIngredients_CarbsPer100GramsSnapshot_Range",
                """
                "CarbsPer100GramsSnapshot" >= 0
                AND "CarbsPer100GramsSnapshot" <= 100
                """.ReplaceLineEndings("\r\n"));
        });

        builder.HasKey(i => i.Id);

        builder.Property(i => i.ProductNameSnapshot).HasMaxLength(200).IsRequired();

        builder.Property(i => i.WeightGrams).HasPrecision(8, 2);

        builder.Property(i => i.CarbsPer100GramsSnapshot).HasPrecision(5, 2);

        builder.HasOne(i => i.Recipe).WithMany(r => r.Ingredients).HasForeignKey(i => i.RecipeId).OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(i => i.FoodProduct).WithMany().HasForeignKey(i => i.FoodProductId).OnDelete(DeleteBehavior.Restrict);
    }
}
