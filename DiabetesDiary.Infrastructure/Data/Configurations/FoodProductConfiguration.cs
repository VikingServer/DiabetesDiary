using DiabetesDiary.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DiabetesDiary.Infrastructure.Data.Configurations;

public class FoodProductConfiguration : IEntityTypeConfiguration<FoodProduct>
{
    public void Configure(EntityTypeBuilder<FoodProduct> builder)
    {
        builder.ToTable("FoodProducts", table =>
        {
            table.HasCheckConstraint(
                "CK_FoodProducts_Name_NotBlank",
                "length(btrim(\"Name\")) > 0");

            table.HasCheckConstraint(
                "CK_FoodProducts_CarbsPer100Grams_Range",
                "\"CarbsPer100Grams\" >= 0 AND \"CarbsPer100Grams\" <= 100");
        });

        builder.HasKey(p => p.Id);

        builder.Property(p => p.Name).IsRequired().HasMaxLength(200);

        builder.Property(p => p.CarbsPer100Grams).HasPrecision(5, 2).IsRequired();

        builder.Property(p => p.Source).HasMaxLength(500);

        builder.Property(p => p.IsArchived).IsRequired().HasDefaultValue(false);

        builder.HasOne(p => p.Owner).WithMany().HasForeignKey(p => p.OwnerId).IsRequired(false).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(p => new { p.OwnerId, p.IsArchived });
    }
}