namespace LoanTracker.Api.Hosting;

using System.Text.Json.Serialization;
using LoanTracker.Api.Endpoints;
using LoanTracker.Infrastructure;
using LoanTracker.Ingestion;
using Scalar.AspNetCore;

internal static class ApiServiceCollectionExtensions
{
    public const string DevCorsPolicy = "web-dev";

    public static WebApplicationBuilder AddLoanTrackerApi(this WebApplicationBuilder builder)
    {
        var services = builder.Services;

        services.AddOpenApi();
        services.AddProblemDetails();
        services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

        services.AddLoanIngestion();
        services.AddInfrastructure();
        services.AddLoanTrackerHealthChecks();

        // Order matters: the schema must exist before the re-evaluation job's first run.
        services.AddHostedService<DatabaseInitializerHostedService>();
        services.Configure<CoverageReevaluationOptions>(builder.Configuration.GetSection(CoverageReevaluationOptions.SectionName));
        services.AddHostedService<CoverageReevaluationJob>();

        // Singleton + hosted service, so tests (and future admin endpoints) can trigger a scan directly.
        services.Configure<InboxOptions>(builder.Configuration.GetSection(InboxOptions.SectionName));
        services.AddSingleton<InboxWatcherService>();
        services.AddHostedService(sp => sp.GetRequiredService<InboxWatcherService>());

        if (builder.Environment.IsDevelopment())
        {
            services.AddCors(o => o.AddPolicy(DevCorsPolicy, p => p
                .WithOrigins("http://localhost:5173")
                .AllowAnyHeader()
                .AllowAnyMethod()
                .WithExposedHeaders("Location")));
        }

        return builder;
    }

    public static WebApplication MapLoanTrackerApi(this WebApplication app)
    {
        app.UseExceptionHandler();
        app.UseStatusCodePages();
        if (app.Environment.IsDevelopment())
        {
            app.UseCors(DevCorsPolicy);
        }

        app.MapOpenApi();
        app.MapScalarApiReference();
        app.MapHealthEndpoint();

        var api = app.MapGroup("/api");
        api.MapDashboardEndpoints()
            .MapLoanEndpoints()
            .MapLenderEndpoints()
            .MapImportEndpoints()
            .MapCoverageEndpoints();
        return app;
    }
}
