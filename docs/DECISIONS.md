# Decisions

Every major choice in this project, with the reason for it.

| # | Decision | Why | What we gave up |
|---|---|---|---|
| 1 | **C# and ASP.NET Core** | One language for the model and the API, with strong typing and good speed | Python has more ready-made energy libraries |
| 2 | **PostgreSQL** with EF Core | Runs natively in Docker on both Apple and Intel machines | SQL Server is more common in .NET jobs |
| 3 | **Ordinary tables**, no time-series extension | Simplest option. Start here, and change only if measured queries are too slow (NFR-4) | Automatic time-based partitioning |
| 4 | **GLOP** as the LP solver | Free, fast, and gives the price directly as a dual value | It cannot make on/off decisions, so unit commitment will need a second solver |
| 5 | **`PUBLIC_PRICES`** for demand and price | One file covers exactly one trading day | It uses an older table format |
| 6 | **AEMO's published SRMC** for costs | Public, citable and specific to each power station | Real generators do not always bid at cost |
| 7 | **Imports and exports fixed** at their actual values | Keeps version 1 to one region | Flows do not react to a scenario |
| 8 | **Unserved energy** priced at the market cap ($23,200/MWh) | The model always gives an answer, even in a shortage | None worth noting |
| 9 | **Market time (AEST, UTC+10)** everywhere; a day runs 04:05 to 04:00 | Matches AEMO's files, with no daylight saving bugs | Must be labelled clearly on screen |
| 10 | **Solar scenarios mean solar farms**, not rooftop solar | Rooftop solar changes demand, not supply | Rooftop scenarios are left for later |
| 11 | **Same time yesterday** as the first price forecast | Simple, and any better model has to beat it | It misses sudden changes |
| 12 | **Three C# projects only**: Core, Api, Tests | Easy to find your way around | Less separation than a large system would need |
