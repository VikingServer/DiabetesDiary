using DiabetesDiary.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DiabetesDiary.Infrastructure.Data.Configurations;

public sealed class RecipePhotoConfiguration : IEntityTypeConfiguration<RecipePhoto>
{
    public void Configure(EntityTypeBuilder<RecipePhoto> builder)
    {
        builder.ToTable("RecipePhotos");

        builder.HasKey(photo => photo.RecipeId);

        builder.Property(photo => photo.RecipeId).ValueGeneratedNever();

        builder.Property(photo => photo.Content).HasColumnType("bytea").IsRequired();

        builder.Property(photo => photo.ContentType).HasMaxLength(32).IsRequired();

        builder.Property(photo => photo.UpdatedAt).HasColumnType("timestamp with time zone").IsRequired();

        builder.HasOne<Recipe>().WithOne().HasForeignKey<RecipePhoto>(photo => photo.RecipeId).OnDelete(DeleteBehavior.Cascade);
    }
}