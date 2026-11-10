using DiabetesDiary.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DiabetesDiary.Infrastructure.Data.Configurations;

public class RecipeConfiguration : IEntityTypeConfiguration<Recipe>
{
    public void Configure(EntityTypeBuilder<Recipe> builder)
    {
        builder.ToTable("Recipes", table =>
        {
            table.HasCheckConstraint(
                "CK_Recipes_Name_NotBlank",
                """length(btrim("Name")) > 0""");

            table.HasCheckConstraint(
                "CK_Recipes_FinishedWeightGrams_Range",
                """
                "FinishedWeightGrams" > 0
                AND "FinishedWeightGrams" <= 100000
                """.ReplaceLineEndings("\r\n"));
        });

        builder.HasKey(r => r.Id);

        builder.Property(r => r.Name).HasMaxLength(200).IsRequired();

        builder.Property(r => r.FinishedWeightGrams).HasPrecision(8, 2);

        builder.Property(r => r.IsArchived).HasDefaultValue(false);

        builder.HasOne(r => r.User).WithMany().HasForeignKey(r => r.UserId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(r => new { r.UserId, r.IsArchived });
    }
}
