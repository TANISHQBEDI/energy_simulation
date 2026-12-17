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
builder.Services.AddScoped<DayLoader>();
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
// Add ?model=Costs to use generation costs instead of the real bids.
app.MapPost("/days/{day}/simulate", async (DateOnly day, DaySimulator simulator, PriceModel model = PriceModel.Bids) =>
{
    SimulationRun? run = await simulator.SimulateDayAsync(dataFolder, "VIC1", day, model);
    if (run is null)
        return Results.NotFound(new { error = $"No prices for {day:yyyy-MM-dd}. Load the day first." });

    decimal averagePrice = Math.Round(run.Prices.Average(p => p.Price), 2);
    return Results.Ok(new { runId = run.Id, day, model = model.ToString(), intervals = run.Prices.Count, averagePrice });
});

// Returns actual and simulated prices side by side, from the day's newest run of the chosen model.
app.MapGet("/days/{day}/comparison", async (DateOnly day, SimulatorDbContext db, PriceModel model = PriceModel.Bids) =>
{
    SimulationRun? run = await db.SimulationRuns
        .Where(r => r.Region == "VIC1" && r.TradingDay == day && r.PriceModel == model)
        .OrderByDescending(r => r.Id)
        .FirstOrDefaultAsync();
    if (run is null)
        return Results.NotFound(new { error = $"No simulation using {model.ToString().ToLower()} for {day:yyyy-MM-dd}. Simulate the day first." });

    var prices = await (
        from s in db.SimulatedPrices
        join p in db.PriceIntervals on s.SettlementDate equals p.SettlementDate
        where s.RunId == run.Id && p.Region == run.Region
        orderby s.SettlementDate
        select new { time = s.SettlementDate, actual = p.Price, simulated = s.Price }
    ).ToListAsync();

    decimal mae = Math.Round(prices.Average(p => Math.Abs(p.simulated - p.actual)), 1);
    return Results.Ok(new { runId = run.Id, day, model = model.ToString(), mae, prices });
});

// What if Victoria had one more battery? Compares the day with and without it, using generation costs.
// Nothing is saved, because the same inputs always give the same answer.
app.MapGet("/days/{day}/battery", async (DateOnly day, double powerMw, double capacityMwh, DayLoader loader) =>
{
    if (powerMw is not (> 0 and <= 5000) || capacityMwh is not (> 0 and <= 50000))
        return Results.BadRequest(new { error = "Power must be above 0 and at most 5,000 MW. Capacity must be above 0 and at most 50,000 MWh." });

    List<IntervalInput>? intervals = await loader.LoadAsync(dataFolder, "VIC1", day, PriceModel.Costs);
    if (intervals is null)
        return Results.NotFound(new { error = $"No prices for {day:yyyy-MM-dd}. Load the day first." });

    BatteryDayResult without = BatteryModel.SolveDay(intervals, new Battery(0, 0));
    BatteryDayResult with = BatteryModel.SolveDay(intervals, new Battery(powerMw, capacityMwh));

    return Results.Ok(new
    {
        day,
        powerMw,
        capacityMwh,
        costWithout = Math.Round(without.TotalCost, 2),
        costWith = Math.Round(with.TotalCost, 2),
        intervals = without.Intervals.Zip(with.Intervals, (before, after) => new
        {
            time = after.SettlementDate,
            priceWithout = Math.Round(before.Price, 2),
            priceWith = Math.Round(after.Price, 2),
            batteryMw = Math.Round(after.DischargeMw - after.ChargeMw, 2), // positive = discharging
            storedMwh = Math.Round(after.StoredMwh, 2)
        })
    });
});

app.Run();