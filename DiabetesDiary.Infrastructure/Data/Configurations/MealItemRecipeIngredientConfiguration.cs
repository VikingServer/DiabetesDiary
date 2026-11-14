using DiabetesDiary.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DiabetesDiary.Infrastructure.Data.Configurations;

public class MealItemRecipeIngredientConfiguration : IEntityTypeConfiguration<MealItemRecipeIngredient>
{
    public void Configure(EntityTypeBuilder<MealItemRecipeIngredient> builder)
    {
        builder.ToTable("MealItemRecipeIngredients", table =>
        {
            table.HasCheckConstraint("CK_MealItemRecipeIngredients_ProductNameSnapshot_NotBlank", """length(btrim("ProductNameSnapshot")) > 0""");
            table.HasCheckConstraint("CK_MealItemRecipeIngredients_WeightGramsSnapshot_Range", "\"WeightGramsSnapshot\" > 0 AND \"WeightGramsSnapshot\" <= 100000");
            table.HasCheckConstraint("CK_MealItemRecipeIngredients_CarbsPer100GramsSnapshot_Range", "\"CarbsPer100GramsSnapshot\" >= 0 AND \"CarbsPer100GramsSnapshot\" <= 100");
        });

        builder.HasKey(i => i.Id);
        builder.Property(i => i.ProductNameSnapshot).HasMaxLength(200).IsRequired();
        builder.Property(i => i.WeightGramsSnapshot).HasPrecision(8, 2);
        builder.Property(i => i.CarbsPer100GramsSnapshot).HasPrecision(5, 2);

        builder.HasOne(i => i.MealItem).WithMany(i => i.RecipeIngredients).HasForeignKey(i => i.MealItemId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(i => i.FoodProduct).WithMany().HasForeignKey(i => i.FoodProductId).OnDelete(DeleteBehavior.Restrict);
    }
}
