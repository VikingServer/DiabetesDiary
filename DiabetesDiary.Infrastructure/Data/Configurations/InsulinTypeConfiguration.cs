using DiabetesDiary.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DiabetesDiary.Infrastructure.Data.Configurations;

public class InsulinTypeConfiguration : IEntityTypeConfiguration<InsulinType>
{
    public void Configure(EntityTypeBuilder<InsulinType> builder)
    {
        builder.ToTable("InsulinTypes");

        builder.HasKey(i => i.Id);

        builder.Property(i => i.Name)
            .IsRequired()
            .HasMaxLength(100);

        builder.Property(i => i.Kind)
            .HasConversion<string>()
            .HasMaxLength(20);

        builder.HasIndex(i => i.Name).IsUnique();
    }
}