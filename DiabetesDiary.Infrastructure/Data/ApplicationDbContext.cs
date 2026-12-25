using DiabetesDiary.Domain.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace DiabetesDiary.Infrastructure.Data;

public class ApplicationDbContext : IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>
{
    public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options) : base(options) { }

    public DbSet<Meal> Meals => Set<Meal>();
    public DbSet<MealItem> MealItems => Set<MealItem>();
    public DbSet<MealItemRecipeIngredient> MealItemRecipeIngredients => Set<MealItemRecipeIngredient>();
    public DbSet<InsulinType> InsulinTypes => Set<InsulinType>();
    public DbSet<InsulinDose> InsulinDoses => Set<InsulinDose>();
    public DbSet<GlucoseMeasurement> GlucoseMeasurements => Set<GlucoseMeasurement>();
    public DbSet<HbA1cRecord> HbA1cRecords => Set<HbA1cRecord>();
    public DbSet<ChangeHistory> ChangeHistories => Set<ChangeHistory>();

    public DbSet<FoodProduct> FoodProducts => Set<FoodProduct>();

    public DbSet<Recipe> Recipes => Set<Recipe>();
    public DbSet<RecipePhoto> RecipePhotos => Set<RecipePhoto>();
    public DbSet<RecipeIngredient> RecipeIngredients => Set<RecipeIngredient>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ApplicationDbContext).Assembly);
    }
}
