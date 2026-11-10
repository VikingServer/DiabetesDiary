using DiabetesDiary.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace DiabetesDiary.IntegrationTests;

public sealed class ModelMigrationTests
{
    [Fact]
    public void CurrentModel_MatchesMigrationSnapshot()
    {
        // Проверка модели не открывает соединение с PostgreSQL.
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql().Options;
        using var db = new ApplicationDbContext(options);
        Assert.False(db.Database.HasPendingModelChanges(), "Модель EF отличается от снимка миграций. Проверьте схему и окончания строк SQL-ограничений.");
    }
}
