using DiabetesDiary.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DiabetesDiary.Infrastructure.Data.Configurations;

public class GlucoseMeasurementConfiguration : IEntityTypeConfiguration<GlucoseMeasurement>
{
    public void Configure(EntityTypeBuilder<GlucoseMeasurement> builder)
    {
        builder.ToTable("GlucoseMeasurements");

        builder.HasKey(g => g.Id);

        builder.Property(g => g.Value)
            .HasPrecision(4, 1);

        builder.Property(g => g.MeasurementType)
            .HasConversion<string>()
            .HasMaxLength(20);

        builder.HasOne(g => g.Meal)
            .WithMany(m => m.GlucoseMeasurements)
            .HasForeignKey(g => g.MealId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasIndex(g => new { g.UserId, g.DateTime });
    }
}