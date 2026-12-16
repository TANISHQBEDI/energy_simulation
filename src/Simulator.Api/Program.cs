using Microsoft.EntityFrameworkCore;
using Simulator.Core.Data;
using Simulator.Core.Ingestion;

var builder = WebApplication.CreateBuilder(args);

// The connection string holds a password, so it is kept in user secrets and never in git.
string connectionString = builder.Configuration.GetConnectionString("Simulator")
    ?? throw new InvalidOperationException("Connection string 'Simulator' is not set. See the README.");

builder.Services.AddDbContext<SimulatorDbContext>(options => options.UseSqlServer(connectionString));
builder.Services.AddScoped<PriceLoader>();
builder.Services.AddHealthChecks().AddDbContextCheck<SimulatorDbContext>();
builder.Services.AddOpenApi();

var app = builder.Build();

if (app.Environment.IsDevelopment())
    app.MapOpenApi();

// Returns "Healthy" only if the API can reach the database.
app.MapHealthChecks("/health");

string priceFolder = builder.Configuration["PriceFolder"] ?? "../../data/public_prices";

// Loads one trading day from its AEMO file into the database.
app.MapPost("/days/{day}/load", async (DateOnly day, PriceLoader loader) =>
{
    int rows = await loader.LoadDayAsync(priceFolder, "VIC1", day);
    return Results.Ok(new { day, rows });
});

// Returns one trading day of prices, in time order.
app.MapGet("/days/{day}/prices", async (DateOnly day, SimulatorDbContext db) =>
{
    DateTime first = day.ToDateTime(new TimeOnly(4, 5));
    return await db.PriceIntervals
        .Where(p => p.Region == "VIC1" && p.SettlementDate >= first && p.SettlementDate < first.AddDays(1))
        .OrderBy(p => p.SettlementDate)
        .ToListAsync();
});

app.Run();