# Decisions

Every major choice in this project, with the reason for it.

| # | Decision | Why | What we gave up |
|---|---|---|---|
| 1 | **C# and ASP.NET Core** | One language for the model and the API, with strong typing and good speed | Python has more ready-made energy libraries |
| 2 | **SQL Server 2022** with EF Core | Widely used with .NET. Tested in Docker on an Apple silicon Mac | It runs under emulation there and used about 1 GB of memory, where PostgreSQL would run natively |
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
| 13 | **`decimal` for prices, `double` for MW** | Prices are money and are stored exactly as published. MW values are measurements | `decimal` is slower to calculate with, so the solver converts to `double` |
| 14 | **"Generation needed" is calculated**, not stored | It is the sum of three stored columns, so it can never disagree with them | None worth noting |
| 15 | **One feature to finish: adding a battery** | It is a core energy modelling problem and uses the whole stack | Unit commitment, bidding and multiple regions wait |
| 16 | **The battery day is one LP**, not 288 | Stored energy links the intervals together | A bigger problem to solve, and the battery knows the whole day in advance, so the saving is a best case |
| 17 | **92% efficiency each way** for the battery | AEMO's figure for a 2-hour battery (2025 Inputs and Assumptions Workbook, sheet `Storage properties`) | Other battery sizes differ slightly (up to 93%) |
| 18 | **The battery starts and ends the day empty** | It cannot give away free energy, so the comparison is fair | It cannot carry energy over from the day before |
| 19 | **Battery results are not saved** | The same inputs always give the same answer, in under a second | No history of past experiments |
