using DiabetesDiary.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DiabetesDiary.Infrastructure.Data.Configurations;

public class HbA1cRecordConfiguration : IEntityTypeConfiguration<HbA1cRecord>
{
    public void Configure(EntityTypeBuilder<HbA1cRecord> builder)
    {
        builder.ToTable("HbA1cRecords");

        builder.HasKey(h => h.Id);

        builder.Property(h => h.Value)
            .HasPrecision(3, 1);

        builder.Property(h => h.Notes)
            .HasMaxLength(500);

        builder.HasIndex(h => new { h.UserId, h.TestDate });
    }
}