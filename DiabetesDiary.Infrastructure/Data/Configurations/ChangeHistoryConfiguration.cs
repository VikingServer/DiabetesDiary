using DiabetesDiary.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DiabetesDiary.Infrastructure.Data.Configurations;

public class ChangeHistoryConfiguration : IEntityTypeConfiguration<ChangeHistory>
{
    public void Configure(EntityTypeBuilder<ChangeHistory> builder)
    {
        builder.ToTable("ChangeHistory");

        builder.HasKey(c => c.Id);

        builder.Property(c => c.EntityName)
            .IsRequired()
            .HasMaxLength(100);

        builder.Property(c => c.OldValue)
            .HasColumnType("jsonb");

        builder.Property(c => c.NewValue)
            .HasColumnType("jsonb");

        builder.Property(c => c.ChangeDescription)
            .HasMaxLength(1000);

        builder.HasIndex(c => new { c.EntityName, c.EntityId });
    }
}