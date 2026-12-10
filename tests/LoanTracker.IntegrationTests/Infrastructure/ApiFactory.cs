namespace LoanTracker.IntegrationTests.Infrastructure;

using LoanTracker.Infrastructure.Persistence;
using LoanTracker.Ingestion.Abstractions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;
using Testcontainers.PostgreSql;

/// <summary>
/// Hosts the real API against a throwaway PostgreSQL container, with the ingestion engine replaced by
/// scripted fakes, the daily job disabled and a controllable clock. Shared by every test class.
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public static readonly DateTimeOffset DefaultNow = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder()
        .WithImage("postgres:16-alpine")
        .Build();

    public FakeTimeProvider Clock { get; } = new(DefaultNow);

    public FakeLoanFileReader Reader { get; } = new();

    public DateOnly Today => DateOnly.FromDateTime(Clock.GetUtcNow().UtcDateTime);

    public async Task InitializeAsync() => await _postgres.StartAsync();

    async Task IAsyncLifetime.DisposeAsync()
    {
        await DisposeAsync();
        await _postgres.DisposeAsync();
    }

    /// <summary>Empties all tables except lenders and rewinds the clock and the fake reader.</summary>
    public async Task ResetAsync()
    {
        await using var scope = Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LoanTrackerDbContext>();
        await db.Database.ExecuteSqlRawAsync(
            "TRUNCATE import_errors, insurance_policies, loans, import_batches RESTART IDENTITY CASCADE");
        Clock.SetUtcNow(DefaultNow);
        Reader.Reset();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:LoanTracker", _postgres.GetConnectionString());
        builder.UseSetting("Database:MigrateOnStartup", "true");
        builder.UseSetting("CoverageReevaluation:Enabled", "false");

        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(Clock);
            services.RemoveAll<ILoanFileReader>();
            services.AddSingleton<ILoanFileReader>(Reader);
            services.RemoveAll<ILenderProfileProvider>();
            services.AddSingleton<ILenderProfileProvider, FakeLenderProfileProvider>();
        });
    }
}

[CollectionDefinition(Name)]
public sealed class ApiCollection : ICollectionFixture<ApiFactory>
{
    public const string Name = "api";
}
