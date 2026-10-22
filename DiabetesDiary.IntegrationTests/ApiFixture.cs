using DiabetesDiary.Infrastructure.Data;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Testcontainers.PostgreSql;
using Xunit;

namespace DiabetesDiary.IntegrationTests;

// Запускает приложение с отдельными настройками для тестов.
public sealed class ApiFactory : WebApplicationFactory<Program>
{
    private readonly string _connectionString;

    public ApiFactory(string connectionString)
    {
        _connectionString = connectionString;
    }

    protected override IHost CreateHost(IHostBuilder builder)
    {
        // Передаём настройки до выполнения Program.cs:
        // там Jwt:Key читается сразу при запуске.
        builder.ConfigureHostConfiguration(configuration =>
        {
            configuration.AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["ConnectionStrings:DefaultConnection"] =
                        _connectionString,

                    ["Jwt:Key"] =
                        "integration-tests-only-key-0123456789-abcdef",

                    ["Jwt:Issuer"] = "DiabetesDiary.Tests",
                    ["Jwt:Audience"] = "DiabetesDiary.Tests",
                    ["Jwt:ExpiryMinutes"] = "60"
                });
        });

        return base.CreateHost(builder);
    }
}

// xUnit создаёт этот объект один раз для класса тестов.
public sealed class ApiFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres =
        new PostgreSqlBuilder()
            .WithImage("postgres:16-alpine")
            .WithDatabase("diabetes_diary_tests")
            .WithUsername("test_user")
            .WithPassword("test_password")
            .Build();

    public ApiFactory Factory { get; private set; } = null!;

    public async ValueTask InitializeAsync()
    {
        await _postgres.StartAsync();

        var connectionString = _postgres.GetConnectionString();

        // Применяем настоящие миграции только к контейнерной БД.
        var options =
            new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseNpgsql(connectionString)
                .Options;

        await using (var db = new ApplicationDbContext(options))
        {
            await db.Database.MigrateAsync();
        }

        Factory = new ApiFactory(connectionString);
    }

    public HttpClient CreateClient()
    {
        return Factory.CreateClient(
            new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri("https://localhost"),
                AllowAutoRedirect = false,
                HandleCookies = false
            });
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            if (Factory is not null)
            {
                await Factory.DisposeAsync();
            }
        }
        finally
        {
            await _postgres.DisposeAsync();
        }
    }
}