namespace LoanTracker.IntegrationTests;

using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;
using Testcontainers.PostgreSql;

/// <summary>
/// Hosts the API with the REAL ingestion engine and lender profiles (no fakes) and imports the
/// golden sample files from <c>samples/</c>: proves parsers, profiles, persistence and the API agree.
/// </summary>
public sealed class RealIngestionApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:16-alpine").Build();

    public async Task InitializeAsync() => await _postgres.StartAsync();

    async Task IAsyncLifetime.DisposeAsync()
    {
        await DisposeAsync();
        await _postgres.DisposeAsync();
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
            services.AddSingleton<TimeProvider>(new FakeTimeProvider(new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero)));
        });
    }
}

public class SampleFilesEndToEndTests(RealIngestionApiFactory factory) : IClassFixture<RealIngestionApiFactory>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private static string SamplePath(string fileName)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "samples")))
        {
            dir = dir.Parent;
        }

        return Path.Combine(dir?.FullName ?? throw new DirectoryNotFoundException("samples/ not found"), "samples", fileName);
    }

    private sealed record Batch(string Status, int TotalRows, int AcceptedRows, int RejectedRows, Dictionary<string, int> ErrorsByCode);

    [Theory]
    [InlineData("ACB", "ACB_portfolio_20261201.csv")]
    [InlineData("HCFCU", "HCFCU_loans_2026-12-01.json")]
    [InlineData("GCS", "GCS_PORTFOLIO_20261201.xml")]
    public async Task Import_SampleFile_WithRealEngine_AcceptsValidRowsAndReportsDefects(string lender, string fileName)
    {
        using var client = factory.CreateClient();
        using var content = new MultipartFormDataContent();
        using var file = new StreamContent(File.OpenRead(SamplePath(fileName)));
        content.Add(file, "file", fileName);
        content.Add(new StringContent(lender), "lenderCode");

        using var response = await client.PostAsync(new Uri("/api/imports", UriKind.Relative), content);

        Assert.True(response.StatusCode is HttpStatusCode.Created or HttpStatusCode.OK, $"Unexpected {response.StatusCode}");
        var batch = await response.Content.ReadFromJsonAsync<Batch>(Json);
        Assert.NotNull(batch);
        Assert.True(batch.Status is "CompletedWithErrors" or "Duplicate", $"Unexpected status {batch.Status}");
        Assert.True(batch.AcceptedRows > 0);
        Assert.True(batch.RejectedRows > 0);
        Assert.Equal(batch.TotalRows, batch.AcceptedRows + batch.RejectedRows);
        Assert.NotEmpty(batch.ErrorsByCode);
    }

    [Fact]
    public async Task Dashboard_AfterAllSamples_FlagsLoansNeedingAttention()
    {
        using var client = factory.CreateClient();
        foreach (var (lender, fileName) in new[]
        {
            ("ACB", "ACB_portfolio_20261201.csv"),
            ("HCFCU", "HCFCU_loans_2026-12-01.json"),
            ("GCS", "GCS_PORTFOLIO_20261201.xml"),
        })
        {
            using var content = new MultipartFormDataContent();
            using var file = new StreamContent(File.OpenRead(SamplePath(fileName)));
            content.Add(file, "file", fileName);
            content.Add(new StringContent(lender), "lenderCode");
            using var _ = await client.PostAsync(new Uri("/api/imports", UriKind.Relative), content);
        }

        using var doc = JsonDocument.Parse(await client.GetStringAsync(new Uri("/api/dashboard/summary", UriKind.Relative)));
        var root = doc.RootElement;
        var total = root.GetProperty("totalLoans").GetInt32();
        var compliant = root.GetProperty("byStatus").GetProperty("compliant").GetInt32();

        Assert.True(total >= 15, $"Expected the valid sample loans to be stored, got {total}");
        Assert.True(compliant < total, "Samples include lapsed/expiring loans that must be flagged");
        Assert.Equal(3, root.GetProperty("byLender").GetArrayLength());
    }
}
