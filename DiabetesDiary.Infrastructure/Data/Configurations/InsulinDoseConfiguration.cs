using DiabetesDiary.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DiabetesDiary.Infrastructure.Data.Configurations;

public class InsulinDoseConfiguration : IEntityTypeConfiguration<InsulinDose>
{
    public void Configure(EntityTypeBuilder<InsulinDose> builder)
    {
        builder.ToTable("InsulinDoses");

        builder.HasKey(d => d.Id);

        builder.Property(d => d.Units)
            .HasPrecision(4, 1);

        builder.Property(d => d.DoseKind)
            .HasConversion<string>()
            .HasMaxLength(20);

        builder.HasOne(d => d.InsulinType)
            .WithMany(t => t.InsulinDoses)
            .HasForeignKey(d => d.InsulinTypeId)
            .OnDelete(DeleteBehavior.Restrict); // нельзя удалить тип инсулина, если есть дозы

        builder.HasOne(d => d.Meal)
            .WithMany(m => m.InsulinDoses)
            .HasForeignKey(d => d.MealId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.SetNull); // при удалении Meal доза остаётся, просто MealId = null

        builder.HasIndex(d => new { d.UserId, d.DateTime });
    }
}