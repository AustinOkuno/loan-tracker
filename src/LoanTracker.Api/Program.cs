using LoanTracker.Api.Hosting;

var builder = WebApplication.CreateBuilder(args);
builder.AddLoanTrackerApi();

var app = builder.Build();
app.MapLoanTrackerApi();
app.Run();

/// <summary>Exposed so integration tests can host the app with WebApplicationFactory.</summary>
public partial class Program;
