# Spike C: first real dispatch run

**Question:** using real demand, a real fleet and published costs, how close does a least-cost dispatch get to the actual Victorian price?

**Answer:** it beats a simple forecast and catches many high-price periods, but it cannot produce negative prices. Over 5 days (1,440 intervals) the average error is $55/MWh.

This spike also covers Spike A2 (fleet, costs, and wind and solar availability).

## Run it

From this folder, with the AEMO files in `data/` at the repo root:

```
dotnet run -c Release                          # 8 to 12 Dec 2026
dotnet run -c Release 2026-12-12 2026-12-12    # one day
```

Per-interval results are written to `data/results/baseline.csv` (not in git).

## How it works

| File | Job |
|---|---|
| `MarketData.cs` | Loads one trading day of demand and actual prices, using the Spike A parser |
| `Fleet.cs` | Builds the fleet from AEMO's registration list and joins costs on `DUID` |
| `Scada.cs` | Reads each unit's actual output |
| `DispatchModel.cs` | Works out what each unit could supply, then solves the LP |
| `ErrorMetrics.cs` | MAE, RMSE, bias and correlation |

For each interval: minimise `sum(cost x MW)`, subject to total supply `= TOTALDEMAND + NETINTERCHANGE + DISPATCHABLELOAD`. The price is the dual of that constraint.

## Results

| Trading day | Actual avg | Simulated avg | MAE | RMSE | Bias | Correlation |
|---|---|---|---|---|---|---|
| 2026-12-08 | 40.29 | 24.29 | 47.4 | 51.5 | -16.0 | 0.14 |
| 2026-12-09 | -16.37 | 24.12 | 47.4 | 75.1 | +40.5 | 0.29 |
| 2026-12-10 | 30.81 | 37.23 | 55.5 | 64.9 | +6.4 | 0.34 |
| 2026-12-11 | 45.96 | 23.68 | 67.8 | 98.6 | -22.3 | 0.60 |
| 2026-12-12 | 131.10 | 92.45 | 57.5 | 88.4 | -38.7 | 0.82 |
| **All** | **46.36** | **40.35** | **55.1** | **77.5** | **-6.0** | **0.63** |

Prices and errors are in $/MWh.

**Against a simple forecast** (the same time yesterday, last 4 days): MAE 57.0 vs 59.0, RMSE 82.7 vs 96.8, correlation 0.65 vs 0.52.

**Speed:** about 0.15 s to load and 0.04 s to solve a day (NFR-1 allows 30 s). The very first run on this machine took 31 s to solve day 1. It did not happen again, and the cause was not investigated.

## Where the error comes from

- **Negative prices:** the actual price was below zero in 497 of 1,440 intervals. Every cost here is $0 or more, so the model never goes negative.
- **Only a few possible prices:** the marginal unit was always coal ($22.16 or $24.36) or gas ($191 to $200). Real generators bid at many prices in between.
- **A few intervals dominate:** the worst 5% make up 52% of the squared error.
- **High prices:** when the model went above $100, it was right 127 times out of 139. It missed 152 of the 279 real cases.

## Modelling choices

| Choice | Why |
|---|---|
| Only scheduled and semi-scheduled units | Their SCADA output matches `DISPATCHABLEGENERATION` with an average offset of about 9 MW. Adding non-scheduled units raises it to about 61 MW. |
| SCADA is read from the file stamped 5 minutes later | Readings are taken at the start of the stamped interval. This cut the average mismatch from 100 MW to 60 MW. |
| Wind, solar, hydro and batteries are capped at actual output | They are limited by weather, water or stored energy. Treating hydro as always available at $8.99 would make it run constantly. |
| Coal is available only if it was running | Coal takes hours to start. Assuming all 10 units were available raised the MAE from 55 to 67. |
| Gas is always available at full capacity | It can start quickly. Outages are ignored. |
| Coal minimum output is left out | It barely changed the MAE (55.1 to 54.5), and belongs with unit commitment, which is out of scope. |

## Limitations

- This is a **backtest, not a forecast**: it uses what wind, solar, hydro, batteries and coal units really did that day.
- Costs come from AEMO's 2025 Inputs and Assumptions Workbook, sheet `Existing Gen Data Summary`, as saved: **Slower Growth scenario, 2025-26**. The days simulated are in 2026-27.
- Four units use another row's cost because the IDs differ between AEMO's files (see `iasr_id` in `assumptions/vic1_srmc.csv`).
- Five days in one December week is a small sample.

## How it was checked

- A separate Python merit-order script gave the same price in all 1,440 intervals.
- Supply equals demand in every interval, and no demand went unserved.
