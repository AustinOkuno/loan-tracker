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

    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:16-alpine").Build();

    private readonly SwitchableTimeProvider _time = new(new FakeTimeProvider(DefaultNow));

    /// <summary>The app's clock. Replaced (not rewound) on reset, since a FakeTimeProvider only moves forward.</summary>
    public FakeTimeProvider Clock => _time.Current;

    public FakeLoanFileReader Reader { get; } = new();

    /// <summary>Inbox root for <c>InboxWatcherService</c>. The background loop stays disabled; tests call <c>ScanAsync</c>.</summary>
    public string InboxPath { get; } = Path.Combine(Path.GetTempPath(), $"loantracker-inbox-{Guid.NewGuid():N}");

    public DateOnly Today => DateOnly.FromDateTime(Clock.GetUtcNow().UtcDateTime);

    public async Task InitializeAsync() => await _postgres.StartAsync();

    async Task IAsyncLifetime.DisposeAsync()
    {
        await DisposeAsync();
        await _postgres.DisposeAsync();
        if (Directory.Exists(InboxPath))
        {
            Directory.Delete(InboxPath, recursive: true);
        }
    }

    /// <summary>Empties all tables except lenders and the inbox, and rewinds the clock and the fake reader.</summary>
    public async Task ResetAsync()
    {
        await using var scope = Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LoanTrackerDbContext>();
        await db.Database.ExecuteSqlRawAsync(
            "TRUNCATE import_errors, insurance_policies, loans, import_batches RESTART IDENTITY CASCADE");
        _time.Current = new FakeTimeProvider(DefaultNow);
        Reader.Reset();

        if (Directory.Exists(InboxPath))
        {
            Directory.Delete(InboxPath, recursive: true);
        }

        Directory.CreateDirectory(InboxPath);
        // A scan of the empty inbox makes the watcher forget files it was tracking for the previous test.
        await scope.ServiceProvider.GetRequiredService<LoanTracker.Api.Hosting.InboxWatcherService>().ScanAsync(CancellationToken.None);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:LoanTracker", _postgres.GetConnectionString());
        builder.UseSetting("Database:MigrateOnStartup", "true");
        builder.UseSetting("CoverageReevaluation:Enabled", "false");
        builder.UseSetting("Inbox:Enabled", "false");
        builder.UseSetting("Inbox:Path", InboxPath);

        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(_time);
            services.RemoveAll<ILoanFileReader>();
            services.AddSingleton<ILoanFileReader>(Reader);
            services.RemoveAll<ILenderProfileProvider>();
            services.AddSingleton<ILenderProfileProvider, FakeLenderProfileProvider>();
        });
    }
}

/// <summary>Forwards to a swappable <see cref="FakeTimeProvider"/> so each test starts at <see cref="ApiFactory.DefaultNow"/>.</summary>
public sealed class SwitchableTimeProvider(FakeTimeProvider initial) : TimeProvider
{
    public FakeTimeProvider Current { get; set; } = initial;

    public override DateTimeOffset GetUtcNow() => Current.GetUtcNow();

    public override TimeZoneInfo LocalTimeZone => Current.LocalTimeZone;

    public override long TimestampFrequency => Current.TimestampFrequency;

    public override long GetTimestamp() => Current.GetTimestamp();

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        => Current.CreateTimer(callback, state, dueTime, period);
}

[CollectionDefinition(Name)]
public sealed class ApiTestGroup : ICollectionFixture<ApiFactory>
{
    public const string Name = "api";
}
