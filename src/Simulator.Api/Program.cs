using Microsoft.EntityFrameworkCore;
using Simulator.Core.Data;
using Simulator.Core.Dispatch;
using Simulator.Core.Ingestion;

var builder = WebApplication.CreateBuilder(args);

// The connection string holds a password, so it is kept in user secrets and never in git.
string connectionString = builder.Configuration.GetConnectionString("Simulator")
    ?? throw new InvalidOperationException("Connection string 'Simulator' is not set. See the README.");

builder.Services.AddDbContext<SimulatorDbContext>(options => options.UseSqlServer(connectionString));
builder.Services.AddScoped<PriceLoader>();
builder.Services.AddScoped<DaySimulator>();
builder.Services.AddHealthChecks().AddDbContextCheck<SimulatorDbContext>();
builder.Services.AddOpenApi();

var app = builder.Build();

if (app.Environment.IsDevelopment())
    app.MapOpenApi();

// Returns "Healthy" only if the API can reach the database.
app.MapHealthChecks("/health");

string dataFolder = builder.Configuration["DataFolder"] ?? "../../data";
string priceFolder = Path.Combine(dataFolder, "public_prices");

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

// Simulates one loaded trading day and saves the result as a new run.
app.MapPost("/days/{day}/simulate", async (DateOnly day, DaySimulator simulator) =>
{
    SimulationRun? run = await simulator.SimulateDayAsync(dataFolder, "VIC1", day);
    if (run is null)
        return Results.NotFound(new { error = $"No prices for {day:yyyy-MM-dd}. Load the day first." });

    decimal averagePrice = Math.Round(run.Prices.Average(p => p.Price), 2);
    return Results.Ok(new { runId = run.Id, day, intervals = run.Prices.Count, averagePrice });
});

// Returns actual and simulated prices side by side, from the day's newest run.
app.MapGet("/days/{day}/comparison", async (DateOnly day, SimulatorDbContext db) =>
{
    SimulationRun? run = await db.SimulationRuns
        .Where(r => r.Region == "VIC1" && r.TradingDay == day)
        .OrderByDescending(r => r.Id)
        .FirstOrDefaultAsync();
    if (run is null)
        return Results.NotFound(new { error = $"No simulation for {day:yyyy-MM-dd}. Simulate the day first." });

    var prices = await (
        from s in db.SimulatedPrices
        join p in db.PriceIntervals on s.SettlementDate equals p.SettlementDate
        where s.RunId == run.Id && p.Region == run.Region
        orderby s.SettlementDate
        select new { time = s.SettlementDate, actual = p.Price, simulated = s.Price }
    ).ToListAsync();

    decimal mae = Math.Round(prices.Average(p => Math.Abs(p.simulated - p.actual)), 1);
    return Results.Ok(new { runId = run.Id, day, mae, prices });
});

app.Run();