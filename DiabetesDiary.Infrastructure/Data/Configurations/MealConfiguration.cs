using DiabetesDiary.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DiabetesDiary.Infrastructure.Data.Configurations;

public class MealConfiguration : IEntityTypeConfiguration<Meal>
{
    public void Configure(EntityTypeBuilder<Meal> builder)
    {
        builder.ToTable("Meals");

        builder.HasKey(m => m.Id);

        builder.Property(m => m.CarbsGrams)
            .HasPrecision(6, 2);

        builder.Property(m => m.Description)
            .HasMaxLength(500);

        builder.Property(m => m.MealType)
            .HasConversion<string>()
            .HasMaxLength(20);

        builder.HasIndex(m => new { m.UserId, m.DateTime });
    }
}