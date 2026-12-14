# NEM domain notes for the dispatch-cost simulator

> **What this is:** plain-English notes on how Australia's main electricity market works, written to guide the design of a simple simulator. The simulator works out which power stations should run, five minutes at a time, in one region. It is **not** a copy of AEMO's real dispatch engine. Prices and assumptions change every year, so they are treated as **dated inputs**, not fixed facts.

## Quick glossary

| Term | Plain meaning |
|---|---|
| **NEM** | National Electricity Market: the shared grid and wholesale market for eastern and southern Australia. |
| **AEMO** | The market *operator*. It runs the market day to day and publishes the data. |
| **AEMC** | The *rule-maker*. It writes the National Electricity Rules (NER). |
| **AER** | The *referee*. It checks that everyone follows the rules. |
| **NEMDE** | AEMO's computer program that decides, every 5 minutes, which generators run and what the price is. |
| **Region** | One of the five price zones (QLD, NSW, VIC, SA, TAS). Each one has its own price. |
| **RRP** | Regional Reference Price: the official wholesale price for a region in a given 5-minute interval. |
| **Merit order** | Lining generators up from cheapest to most expensive and using the cheapest first. |
| **Marginal generator** | The last generator needed to meet demand, which is the one that sets the price. |
| **SRMC** | Short-run marginal cost: what it costs an existing plant to make one more MWh (mostly fuel). |
| **LCOE** | Levelised cost of energy: a plant's *lifetime* cost (including construction) divided by its lifetime output. Used to compare technologies, not for running costs. |
| **LP** | Linear program: a maths problem of the form "choose some numbers to make a cost as small as possible, while obeying some rules". Solver libraries solve these. |
| **Shadow price / dual** | A by-product of solving an LP. It says how much the total cost would go up if you had to supply one more MW. |
| **Interconnector** | A high-voltage line that carries power between two regions. |
| **Curtailment** | Wind or solar output that *could* have been produced but was held back. |
| **UIGF** | AEMO's forecast of how much a wind or solar farm *could* produce given the weather. |
| **DUID** | The ID code of a single generating unit in AEMO data. |
| **MMS** | AEMO's market database. Its tables (such as `DISPATCHREGIONSUM`) are where the data comes from. |
| **AEST** | Australian Eastern Standard Time (UTC+10). The NEM uses it all year and never switches to daylight saving. |

---

## 1. Who does what

- **AEMO** runs the market, decides dispatch and publishes the data. It does **not** write the rules.
- **AEMC** writes and updates the National Electricity Rules.
- **AER** enforces the rules and regulates network companies.
- The NEM covers Queensland, NSW and the ACT, Victoria, South Australia and Tasmania. Western Australia and the Northern Territory have separate systems.
- In AEMO data, each region is identified by a `REGIONID`: `QLD1`, `NSW1`, `VIC1`, `SA1`, `TAS1`.

Source: [AEMO – About the NEM](https://www.aemo.com.au/energy-systems/electricity/national-electricity-market-nem) · [AEMC – About us](https://www.aemc.gov.au/about-us) · [AER – About us](https://www.aer.gov.au/about)

**For my simulator:** Model one region at a time. AEMO's published data is my input and my benchmark. Rule-making (AEMC) and enforcement (AER) are not part of the dispatch logic.

---

## 2. How prices are set

### The 5-minute price

- Every 5 minutes, NEMDE looks at generators' offers, demand, plant limits and grid limits, and picks the cheapest way to keep supply equal to demand.
- The resulting price is the **cost of supplying one extra MW** at the region's reference point at that moment.
- The RRP is the *region's* price. It is not what any single generator offered.
- Neighbouring regions can end up with different prices when the lines between them are full or losing a lot of power.
- Rooftop solar sits behind household meters. It shows up as *lower demand*, not as a generator making offers.

Source: [AEMO – Dispatch information](https://www.aemo.com.au/energy-systems/electricity/national-electricity-market-nem/market-operations/dispatch-information) · [NER 3.9.2 – Determination of spot prices](https://energy-rules.aemc.gov.au/ner/175/23901)

**For my simulator:** Balance supply and demand for one region, and read the price from the LP's shadow price (see §5). Because I leave out grid limits, my price is a **simplified regional price**, not the official RRP.

### Price limits and negative prices

- **Price ceiling (Market Price Cap, MPC):** \$23,200/MWh for FY 2026–27.
- **Price floor (Market Floor Price, MFP):** −\$1,000/MWh.
- There are also emergency limits (the Administered Price Cap of \$600/MWh and floor of −\$600/MWh, plus a cumulative price threshold of \$2,225,900). These only apply during special "administered price periods" after prices have stayed very high for a long time.
- **Prices can go negative.** This happens when supply is greater than demand but some generators still want to keep running. They might want to avoid expensive shutdowns and restarts, have contracts that pay them anyway, or earn renewable certificates per MWh.
- Victoria has many negative-price intervals. Lots of wind and solar, brown-coal plants that can't easily turn down, low demand in spring and autumn, and grid bottlenecks can all happen at the same time.

Source: [AEMC – 2026–27 reliability settings update](https://www.aemc.gov.au/news-centre/media-releases/aemc-updates-market-price-cap-2026-27) · [AEMC – Schedule of reliability settings](https://www.aemc.gov.au/regulation/electricity-guidelines-and-standards)

**For my simulator:** Store the **MPC and MFP** as dated settings (they change each financial year). The administered-price settings are out of scope because they don't apply to a cost-based model like mine. The MPC still matters to my model for a separate reason. See the open question in §7.

---

## 3. Dispatch and bidding

### Merit order: cheapest first

Line up the generators from cheapest to most expensive, then switch them on in that order until demand is covered.

**Worked example:** demand is **410 MW**.

| Order | Generator | Can supply | Cost | Dispatched |
|---|---|---|---|---|
| 1st | B | 285 MW | \$6.00/MWh | **285 MW** (full) |
| 2nd | A | 140 MW | \$7.50/MWh | **125 MW** (partly) |
| 3rd | D | 85 MW | \$10.00/MWh | 0 MW |
| 4th | C | 90 MW | \$14.00/MWh | 0 MW |

- B runs flat out. A covers the remaining 125 MW. D and C aren't needed.
- **A is the marginal generator**, so the price is **\$7.50/MWh**.

```
Running cost per hour = (285 MW × $6.00/MWh) + (125 MW × $7.50/MWh)
                      = $1,710.00/h + $937.50/h
                      = $2,647.50 per hour
```

- If demand goes up to 411 MW, A supplies one more MW and the price stays at \$7.50.
- A can only go up to 140 MW, so B + A together top out at **425 MW**. Above that, D has to start and the price jumps to **\$10.00**.

Source: [AEMC – How power is dispatched across the system](https://www.aemc.gov.au/energy-system/electricity/electricity-market/how-power-dispatched-across-system)

**For my simulator:** My fixed test case ("golden test") is the **five-generator** stack below (this example plus wind W, 50 MW at \$0). Adding W moves the tipping point from 425 MW to **475 MW** (W 50 + B 285 + A 140). See §5 for why exactly 475 MW is tricky, and `spikes/DispatchLpSpike/README.md` for the solver results.

### The example as an LP (Checkpoint 0)

**Inputs**

| Generator | Max available (MW) | Price (\$/MWh) |
|---|---|---|
| A | 140 | 7.50 |
| B | 285 | 6.00 |
| C | 90 | 14.00 |
| D | 85 | 10.00 |
| W (wind) | 50 | 0.00 |

Demand: exactly **410 MW**.

**Variables**

$a, b, c, d, w$ = MW generated by each supplier

**Objective**

$$\min \; 7.5a + 6b + 14c + 10d + 0w$$

**Constraints**

$$a + b + c + d + w = 410 \quad \text{(need is met exactly)}$$

$$a \le 140, \quad b \le 285, \quad c \le 90, \quad d \le 85, \quad w \le 50$$

**Solution (410 MW)**

Selecting cheapest first:

| Generator | Dispatched (MW) |
|---|---|
| W | 50 |
| B | 285 |
| A | 75 |
| C | 0 |
| D | 0 |

- Total cost: $2272.50/MWh
- Per 5 min is: $189.375
- Price (shadow price of the demand constraint): $7.50/MWh

**Questions**

1. **Why `=` and not `≥`?** On a real grid, the power produced has to equal the power used at every moment, so `=` comes from physics. If W cost −\$20/MWh and we used `≥` with a demand of 30 MW, the solver would run W at its full 50 MW because every MW lowers the bill. That leaves 20 MW of surplus that has nowhere to go on a real grid. When all costs are \$0 or more, an extra MW never lowers the bill, so `≥` gives the same answer as `=`. (At 410 MW the test shows nothing, because W is already at its 50 MW cap either way.)

2. **Demand of 490 MW (+80 MW):** W 50 + B 285 + A 140 = 475 MW, so D supplies the last 15 MW. D is the marginal generator, so the price is **\$10.00/MWh**. Total cost = 0 + 1,710 + 1,050 + 150 = **\$2,910 per hour**.

3. **Demand of 700 MW:** all the generators together can only supply 50 + 285 + 140 + 85 + 90 = 650 MW, so there's no solution and the solver reports `INFEASIBLE`.
   - **Fix:** add a variable `u` = MW of demand not supplied.
     - **Cost:** the Market Price Cap, **\$23,200/MWh**. It's far above every generator's cost, so the solver only uses `u` when every generator is full. It also matches the real market, where the price goes to the cap when supply runs out.
     - **Bounds:** `0 ≤ u ≤ demand`.
     - **Demand constraint:** `a + b + c + d + w + u = demand`.
     - **Result:** every generator runs at full output (650 MW), `u` = 50 MW, and the **price is \$23,200/MWh**. Generation cost is \$4,870 per hour. The penalty (50 × 23,200 = \$1,160,000 per hour) isn't real spending, so report it separately.

### Offers and rebids

- Each generator sends AEMO a daily offer of up to **ten price bands**, each with a number of MW ("up to 100 MW at \$20, the next 50 MW at \$80…").
- The band **prices** are locked the day before. Generators can change **how many MW** sit in each band during the day. This is called a *rebid*, and it has to follow the rules.
- NEMDE also respects grid and technical limits, so the real dispatch doesn't always follow a simple cheapest-first order.

Source: [National Electricity Rules, Chapter 3 – Market Rules](https://energy-rules.aemc.gov.au/ner/175/23901) · [AEMO – Dispatch information](https://www.aemo.com.au/energy-systems/electricity/national-electricity-market-nem/market-operations/dispatch-information)

**For my simulator:** Each generator gets one cost and one available-MW figure per interval. Price bands and rebid history are out of scope for v1.

### Power flowing between regions

- Interconnectors let a region import or export power, but only up to the line's limit, and some power is lost along the way.
- In `DISPATCHREGIONSUM`, `NETINTERCHANGE` is the region's net flow across all its interconnectors. **Positive means exporting, negative means importing.**
- `TOTALDEMAND` is the region's demand. `DISPATCHABLELOAD` (for example batteries charging) is reported separately.

> **⚠ HYPOTHESIS: not yet verified.** If "positive = export" is correct, the power that local generators must produce is:
>
> ```
> Local generation needed (MW) = TOTALDEMAND + NETINTERCHANGE
>
> Illustration (made-up numbers):
>   Demand 6,000 MW, exporting 500 MW  (NETINTERCHANGE = +500)  →  need 6,500 MW locally
>   Demand 6,000 MW, importing 500 MW  (NETINTERCHANGE = −500)  →  need 5,500 MW locally
> ```
>
> **Check in Spike A:** take a few real intervals and see whether `TOTALDEMAND + NETINTERCHANGE` matches `DISPATCHABLEGENERATION`. Record any gap and work out what causes it (losses, `DISPATCHABLELOAD`, non-scheduled generation, and so on).

- Treating the interconnector flow as a fixed historical number is a v1 **scope choice**. It doesn't mean interconnectors can't be modelled.

Source: [AEMO MMS Data Model – DISPATCHREGIONSUM](https://tech-specs.docs.public.aemo.com.au/Content/TSP_EMMSDM53_April2024/Electricity_Data_Model_5.3.htm) · [AEMO – Dispatch data](https://www.aemo.com.au/energy-systems/electricity/national-electricity-market-nem/data-nem/market-management-system-mms-data/dispatch)

**For my simulator:** The plan is to use `TOTALDEMAND + NETINTERCHANGE` as the amount the LP has to supply, but only once Spike A confirms the sign and the arithmetic. Until then it stays a hypothesis.

---

## 4. Time conventions

- AEMO data comes in 5-minute intervals. Each interval's timestamp (`SETTLEMENTDATE`) marks when the interval **ends**, not when it starts.
- So the row stamped `04:05:00` covers 04:00–04:05. Interval 1 of the day is 04:05, and interval 288 ends at 04:00 the next morning.
- A **NEM trading day runs from 04:00 to 04:00**, not midnight to midnight. All times are AEST (no daylight saving).
- Since **1 October 2021**, money has been settled every 5 minutes. Before that, six 5-minute prices were averaged into one 30-minute price, so older data behaves differently.
- A "date" in the app has to mean either a trading day or a calendar date, because the two give different results around midnight.

Source: [AEMO – Spot Market Operations Timetable](https://www.aemo.com.au/energy-systems/electricity/national-electricity-market-nem/market-operations/dispatch-information) · [AEMC – Five Minute Settlement](https://www.aemc.gov.au/rule-changes/five-minute-settlement)

**For my simulator:** A selected date means a **NEM trading day** (04:00 AEST on that date up to, but not including, 04:00 AEST the next day), and the UI labels it that way. *How* timestamps are stored (AEST, UTC, or .NET `DateTimeOffset`) is a design decision. It goes in the **timezone ADR**, not here.

---

## 5. The economics

### Which costs belong in the model

- **SRMC** (short-run marginal cost) is the cost of making one more MWh from a plant that already exists, mostly fuel and wear and tear.
- **Capital cost** is the cost of building the plant. **LCOE** spreads construction and running costs over the plant's whole life, which is useful for asking "what's the cheapest kind of plant to build?".
- My LP decides which *existing* plants run in the next 5 minutes, so only **SRMC** belongs in its cost. Capital cost and LCOE don't.

**Converting to dollars per 5 minutes.** Cost × MW gives dollars *per hour*. One interval is 5 minutes, or 1/12 of an hour:

```
Cost of one 5-minute interval ($) = sum over all generators of [ cost ($/MWh) × output (MW) ] × (5 ÷ 60) hours

Example (410 MW case):  $2,647.50 per hour × 1/12 hour = $220.625 per interval
```

Source: [AEMO – 2025 Inputs, Assumptions and Scenarios](https://www.aemo.com.au/energy-systems/major-publications/integrated-system-plan-isp/2026-integrated-system-plan-isp/2025-26-inputs-assumptions-and-scenarios) · [CSIRO – GenCost 2025–26](https://www.csiro.au/en/work-with-us/services/consultancy-strategic-advice-services/csiro-futures/energy-and-resources/gencost)

**For my simulator:** Interval dollars = \$/MWh × MW × 1/12. Keep SRMC completely separate from capital cost and LCOE.

### Shadow price = the simulated market price

- When the LP is solved, the solver also reports a **shadow price** for the "supply must equal demand" rule. It answers the question: *if demand were 1 MW higher, how much more would the cheapest solution cost?*
- In a simple model with no grid limits, that is just the cost of the marginal generator, which is the price.

**The tipping-point problem.** In the five-generator golden stack, at exactly 475 MW, W, B and A are all completely full:

```
Demand just below 475 MW  →  the next MW comes from A  →  price = $7.50
Demand just above 475 MW  →  the next MW comes from D  →  price = $10.00
Demand exactly 475 MW     →  either answer is mathematically valid
```

The solver might report \$7.50 or \$10.00 at exactly 475 MW, depending on which solver it is and how it works internally. That value can't be used as a single "expected" answer in a test. (Measured in Spike B: GLOP 9.15 reported \$7.50.)

Source: [NER 3.9.2 – Determination of spot prices](https://energy-rules.aemc.gov.au/ner/175/23901) · [AEMC – Shadow pricing](https://www.aemc.gov.au/sites/default/files/content/9cb0a753-00a9-4cf0-b5c7-b39a4b61752a/Final-version-for-publication-ERC0208-Draft-determination.pdf)

**For my simulator:** Test for \$7.50 at 474.99 MW and \$10.00 at 475.01 MW. At exactly 475 MW, only check that the LP solves and that the total cost is right. Don't check the price.

### Wind and solar: available vs actually used

- **Curtailment** means wind or solar that *could* have run but was held back, either because the grid couldn't take it or because it wasn't economic.
- In `DISPATCHLOAD`, the `AVAILABILITY` field for a wind or solar farm is the **lower** of two numbers: what the farm offered (`MAXAVAIL`) and what the weather allowed (UIGF). For other plants it's what they offered.
- So `AVAILABILITY` is the *most they could have produced*. Actual output is a separate number and can be lower.
- If my model caps wind and solar at their **actual** output, it can never use more than what really happened, even if more was available. Real curtailment ends up built into the simulation, which can push simulated prices **higher** than they would be if all available renewable output had been used.
- Solar farms sometimes keep running at negative prices because contracts or certificates still make it worth it.

Source: [AEMO Data Model – DISPATCHLOAD](https://tech-specs.docs.public.aemo.com.au/Content/TSP_EMMSDM52May2023/Electricity_Data_Model_5_2.htm) · [AEMO 2025 Enhanced Locational Information, Appendix A2](https://www.aemo.com.au/-/media/files/electricity/nem/planning_and_forecasting/enhanced-locational-information/2025/2025-eli-report-appendix-a2-indicator-definitions-and-methodology.pdf)

**For my simulator:** v1 (FR-8) caps renewables at actual output, and I accept the bias described above. I'll keep `AVAILABILITY` in the data so a later version can tell "could have produced" apart from "did produce".

---

## 6. Data sources

### Demand, generation and storage

- `DISPATCHREGIONSUM` has 5-minute regional totals, including `TOTALDEMAND`, `NETINTERCHANGE`, `DISPATCHABLEGENERATION` and `DISPATCHABLELOAD`.
- `DISPATCHLOAD` has unit-by-unit targets and availability. Rows are joined using the unit ID (`DUID`).
- AEMO's **operational demand** is demand met by the larger generators plus imports. It **excludes** rooftop solar.
- **Rooftop solar** reduces demand, because it's behind the meter. **Utility-scale solar** is a generator and sits on the supply side.

Source: [AEMO – Operational demand data](https://www.aemo.com.au/energy-systems/electricity/national-electricity-market-nem/data-nem/operational-demand-data) · [AEMO – Dispatch data](https://www.aemo.com.au/energy-systems/electricity/national-electricity-market-nem/data-nem/market-management-system-mms-data/dispatch)

**For my simulator:**
- **Battery charging is counted once only.** `TOTALDEMAND` and `DISPATCHABLELOAD` are separate fields, so I need to check exactly what each one includes before adding charging anywhere.
- **Decision (v1): utility-scale solar only.** FR-11 changes capacity, cost and availability *per fuel type*. That covers utility solar (a generator) but not rooftop PV (a change in demand). Rooftop PV scenarios are a possible **future feature**, not part of v1.

### Cost and emissions assumptions

- **AEMO IASR** (Inputs, Assumptions and Scenarios Report) and its workbook: planning assumptions and technology data.
- **CSIRO GenCost:** yearly estimates of what new plants cost to *build*. Useful as a benchmark, but it can't replace SRMC.
- **NGA Factors** (National Greenhouse Accounts): official emissions factors, meaning tonnes of CO₂ per unit of fuel or energy.
- All of these are updated regularly, so every run must record *which version* it used.
- As of 13 December 2026, AEMO has published a **Draft 2027 IASR**. It's a draft and should be labelled as one.

Source: [AEMO – 2025–26 IASR](https://www.aemo.com.au/energy-systems/major-publications/integrated-system-plan-isp/2026-integrated-system-plan-isp/2025-26-inputs-assumptions-and-scenarios) · [AEMO – Draft 2027 IASR](https://www.aemo.com.au/consultations/current-and-closed-consultations/2027-iasr) · [CSIRO – GenCost 2025–26](https://www.csiro.au/en/work-with-us/services/consultancy-strategic-advice-services/csiro-futures/energy-and-resources/gencost) · [DCCEEW – NGA Factors 2026](https://www.dcceew.gov.au/climate-change/publications/national-greenhouse-accounts-factors-2026)

**For my simulator:** Save with every run the name, year and status (draft or final) of each assumptions source, plus a fingerprint (hash) of the input files. That way an old result can be reproduced after the sources are updated.

---

## 7. What this means for my design (v1 contract)

### What v1 is

- **Boundary:** one region, 5-minute steps, cheapest-cost dispatch. Interconnector flow is a fixed number taken from history. It is **not** a copy of NEMDE with grid limits.
- **What must be supplied:** `TOTALDEMAND + NETINTERCHANGE` (⚠ hypothesis until Spike A), with `DISPATCHABLELOAD` handled separately.
- **The LP in words:**

  ```
  Choose:      output[g] = MW from each generator g
  Minimise:    total cost per hour = sum over all g of ( cost[g] × output[g] )
  Rules:       sum over all g of output[g] = MW that must be supplied
               0 ≤ output[g] ≤ available[g]        for every generator g
  Then:        interval cost ($) = total cost per hour × 1/12
  ```

- **Price:** the shadow price of the supply rule, with tests on either side of each tipping point (§5).
- **Solar:** utility-scale only. Renewables are capped at actual output (known bias, §5).
- **Reproducibility:** each run records the date convention, region, data version, assumption versions, scenario settings, LP solver and version, and the price-limit settings.

### Open questions: ✏ TODO (mine)

> 1. **Negative prices.** All my costs are SRMC, which is never below \$0. Can my simulator ever produce a negative price? Victoria has many negative-price intervals. What will that do to my error measures (MAE, RMSE), and how will I explain it?
> 2. **Not enough supply.** What happens to the LP when demand is higher than all available capacity combined? How does the Market Price Cap (MPC) come into my model at that point?

### Changing the scope later

Any later feature (modelling interconnectors, grid limits, rebuilding price bands, using `AVAILABILITY` instead of actual output, or plant start-up and shut-down decisions) is an **explicit scope change** and needs new data and new golden tests.