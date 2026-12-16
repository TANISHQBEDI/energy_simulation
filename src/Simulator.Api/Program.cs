using Microsoft.EntityFrameworkCore;
using Simulator.Core.Data;

var builder = WebApplication.CreateBuilder(args);

// The connection string holds a password, so it is kept in user secrets and never in git.
string connectionString = builder.Configuration.GetConnectionString("Simulator")
    ?? throw new InvalidOperationException("Connection string 'Simulator' is not set. See the README.");

builder.Services.AddDbContext<SimulatorDbContext>(options => options.UseSqlServer(connectionString));
builder.Services.AddHealthChecks().AddDbContextCheck<SimulatorDbContext>();
builder.Services.AddOpenApi();

var app = builder.Build();

if (app.Environment.IsDevelopment())
    app.MapOpenApi();

// Returns "Healthy" only if the API can reach the database.
app.MapHealthChecks("/health");

app.Run();
