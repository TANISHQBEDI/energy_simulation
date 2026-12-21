# How much of Victoria's electricity price comes from bidding?

Every 5 minutes, Australia's electricity market picks the cheapest mix of generators that meets demand, and that sets the price. This project rebuilds that auction for Victoria using real public data, then asks two questions:

1. Do generators' **running costs** explain the price, or do their **bids**?
2. What would change if Victoria had **another big battery**?

![On 8 July 2026 the price reached $19,070. The bid model gave $18,908 and the cost model gave $24](docs/images/july-price-spike.png)

**The short answer: bids.** Over a full year, simulating with real bids had 65% less error than simulating with running costs.

## Results

I simulated a full year: 363 days from 2 November 2025 to 31 October 2026, or 104,544 five-minute intervals. Then I compared every one with the price the market really paid.

| | From running costs | From real bids |
|---|---|---|
| Average error | $45.5/MWh | **$15.9/MWh** |
| Median error | $33.5/MWh | **$4.9/MWh** |
| Correlation with the real price | 0.31 | **0.84** |
| Negative prices found (26,031 real) | 0 | **24,944 (96%)** |
| Prices above $100 found (18,265 real) | 7,834 | **14,958 (82%)** |

**Bids explain most of what costs cannot.** Swapping costs for bids cut the average error by 65%, and it was closer to the real price on 354 of the 363 days.

![Average error by month for both models](docs/images/error-by-month.png)

- **Costs alone are a poor guide.** Guessing "the same price as this time yesterday" has an average error of $41.9/MWh, which beats the cost model.
- **Bids explain extreme spikes too.** On 8 July 2026 the price reached $19,070/MWh. The bid model gave $18,908 for that interval, and the cost model gave $24. Timing is harder: five minutes earlier the real price was $10,569, and the bid model already said $18,908.
- **The bids really are the cause.** On 5 test days (8 to 12 December 2026), I gave the cost model the same availability data as the bid model. Its error did not improve ($57.8 instead of $55.1/MWh). With bids it was $14.2/MWh.

### A typical day up close

![Actual and simulated prices for 12 December 2026, from running costs and from real bids](docs/images/bids-vs-costs.png)

**Why prices go negative:** a generator can bid below $0 to stay running. Loy Yang A, a coal plant, offered 300 MW at -$983/MWh on one of its units on 12 December. A model based on costs can never show this.

### Adding a 200 MW / 400 MWh battery

I tested the battery on 5 days, 8 to 12 December 2026.

| Day | Generation cost saved | Why |
|---|---|---|
| 8 Dec | $167 | Almost no gas was needed |
| 9 Dec | $0 | Coal set the price all day |
| 10 Dec | $16,799 | It replaced gas for part of the day |
| 11 Dec | $0 | Coal set the price all day |
| 12 Dec | **$66,756** | It charged in the afternoon and replaced gas in the evening |

![Simulated price and energy stored in the battery on 12 December 2026](docs/images/battery-day.png)

**A battery is only worth using when the price gap is bigger than the energy lost in storage.** These savings are a best case, because the model knows the whole day in advance. They use running costs, not bids, so they are not a battery owner's profit.

## How it works

![AEMO data goes through C# loaders to the solver and SQL Server, then through the API to the React dashboard](docs/images/system-diagram.png)

For each interval, the solver chooses how much each generator produces:

- **Goal:** the lowest total cost.
- **Rule 1:** supply must equal demand.
- **Rule 2:** no generator can exceed what it has available.

The **price** is the cost of supplying one more megawatt, which the solver gives directly (the dual value of rule 1).

![Offers from generators sorted by price. The last one needed sets the price](docs/images/how-bids-set-the-price.png)

- **Bids:** each generator sends 10 price bands. Each band becomes one small offer, so the same solver handles costs and bids.
- **Battery:** energy stored at 1 pm can be used at 6 pm, so the 288 intervals of a day depend on each other. They are solved together as one problem.

| Folder | What is in it |
|---|---|
| `src/Simulator.Core` | Loaders, dispatch model, battery model, database tables |
| `src/Simulator.Api` | The web API |
| `web` | The React dashboard |
| `tests` | Automated tests, run on every push |
| `sql` | Queries that measure the error |
| `tools/YearBacktest` | Runs the full-year test above |
| `spikes` | Early experiments |

The reasons behind each choice are in [docs/DECISIONS.md](docs/DECISIONS.md).

## How I checked it

- **Hand-solved examples** for the price, a shortage and the battery saving are automated tests.
- **A separate Python version** gave the same price in all 1,440 intervals of 5 test days, for both costs and bids.
- **The battery model** matched a different solver (HiGHS) to the cent in 8 cases.

## What it cannot do

- **It is a replay, not a forecast.** It uses the bids, availability and demand from each day.
- **It covers one region.** Flows to and from other states are fixed at their real values.
- **It leaves out** ramp limits, network limits and backup services, so it misses some short price spikes.
- **The list of generators is from December 2026**, so plants that closed or opened during the year may be missing or misplaced. Running costs are also fixed for the whole year.
- **Two days are not in the year:** 1 November 2025 (no bid file in the archive) and 28 October 2026 (AEMO published two dispatch files).

## Run it

You need the .NET 10 SDK, Node.js and Docker.

**1. Get the data.** It comes from AEMO and is not stored in this repo. For each day, put these files in `data/`:

| Put it in | File | From |
|---|---|---|
| `data/public_prices/` | `PUBLIC_PRICES_<day>...CSV` (unzipped) | [Public_Prices](https://nemweb.com.au/Reports/Current/Public_Prices/) |
| `data/bids/` | `PUBLIC_BIDMOVE_COMPLETE_<day>...zip` | [Bidmove_Complete](https://nemweb.com.au/Reports/Current/Bidmove_Complete/) |
| `data/dispatch/` | `PUBLIC_NEXT_DAY_DISPATCH_<day>...zip` | [Next_Day_Dispatch](https://nemweb.com.au/Reports/Current/Next_Day_Dispatch/) |
| `data/` | `NEM Registration and Exemption List.xlsx` | AEMO's website |
| `data/scada/PUBLIC_DISPATCHSCADA_<day>/` | The day's small zips, and the next day's too | [Dispatch_SCADA](https://nemweb.com.au/Reports/Archive/Dispatch_SCADA/) (only for costs and the battery) |

AEMO removes older files from the "Current" folders after a while.

**2. Start the database and create the tables.**

```
cp .env.example .env          # then choose a password in .env
docker compose up -d
PW=$(cut -d= -f2 .env)
dotnet user-secrets set "ConnectionStrings:Simulator" "Server=localhost,1433;Database=Simulator;User Id=sa;Password=$PW;TrustServerCertificate=True" --project src/Simulator.Api
dotnet tool restore
dotnet ef database update -p src/Simulator.Core -s src/Simulator.Api
```

**3. Start the API, then load and simulate a day** from a second terminal.

```
dotnet run --project src/Simulator.Api

curl -X POST "http://localhost:5143/days/2026-12-12/load"
curl -X POST "http://localhost:5143/days/2026-12-12/simulate?model=Bids"
curl -X POST "http://localhost:5143/days/2026-12-12/simulate?model=Costs"
```

**4. Start the dashboard** and open the link it prints.

```
cd web
npm install
npm run dev
```

**Repeat the full-year test** with `tools/YearBacktest/run_year.sh`. It downloads about 6 GB from AEMO, one month at a time. It only needs the registration list from step 1.

**Run the tests** with `dotnet test`. They need no data or database.

## Data

Prices, bids, availability, output and generator details: Australian Energy Market Operator (AEMO). Running costs and battery efficiency: AEMO 2025 Inputs and Assumptions Workbook (Slower Growth scenario, 2025-26).
