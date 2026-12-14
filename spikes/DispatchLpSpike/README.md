# Spike B: Dispatch LP findings

**Goal:** Solve a single-region economic dispatch LP with OR-Tools (GLOP), read the clearing price from the dual of the demand constraint, and check it against hand-calculated answers.

**Status:** Closed. All seven cases match the hand answers.

## Golden test stack (five generators)

| Generator | Max (MW) | Cost ($/MWh) | Cumulative (MW) |
|---|---|---|---|
| W | 50  | 0.00  | 50  |
| B | 285 | 6.00  | 335 |
| A | 140 | 7.50  | 475 |
| D | 85  | 10.00 | 560 |
| C | 90  | 14.00 | 650 |

MPC = $23,200/MWh.

## Results

| Demand (MW) | Unserved allowed | Price ($/MWh) | Marginal unit |
|---|---|---|---|
| 410.00 | no  | 7.50 | A |
| 474.99 | no  | 7.50 | A (139.99 MW) |
| 475.00 | no  | 7.50 | degenerate: A at max, D at 0 |
| 475.01 | no  | 10.00 | D (0.01 MW) |
| 490.00 | no  | 10.00 | D |
| 700.00 | no  | none (INFEASIBLE) | none |
| 700.00 | yes | 23,200 | unserved energy (50 MW) |

## 1. Correcting the kink (425 MW became 475 MW)

The 425 MW kink in DOMAIN.md §3 and §5 came from the original four-generator stack, before W was added. With W in the stack, A reaches its limit at 50 + 285 + 140 = **475 MW**, and the price steps from $7.50 to $10.00 there. §3 now points to this five-generator stack, and §5 uses 475 MW.

The first test cases (424.99, 425.00 and 425.01) all reported $7.50. The code was right; the test cases were stale. A at 90 MW, far from its 140 MW limit, gave this away. The hand-calculated values caught a wrong assumption before it became a test that passes for the wrong reason.

**At exactly 475 MW:** GLOP reports **$7.50**. At that point the LP is degenerate: A sits exactly at its maximum and D sits exactly at zero, so any price in [$7.50, $10.00] is a valid dual. GLOP happened to pick the lower end, and a different solver or version could pick another value.

**Rule for golden tests:** assert on either side of a kink (474.99 and 475.01), never exactly on it.

## 2. GLOP (LP) vs MIP

- This model has no integer decisions: no on/off commitment, no minimum stable generation that forces a unit to run, and no block bids. Every variable is continuous, so an LP is the exact model, not an approximation.
- The price is the dual of the demand constraint, and only LPs give clean duals. A MIP has no well-defined dual. To get a price out of one you have to fix the integers and re-solve as an LP.
- LPs solve in polynomial time and give the same answer on every run. MIPs are harder in general (NP-hard) and can stop at FEASIBLE without proving that the result is optimal.
- A MIP becomes necessary only if unit commitment or non-convex offers are added. That is out of scope for this project.

## 3. Sign of the dual

With `totalSupply == demand`, the dual is **+7.50** at 410 MW. The dual measures how much the objective changes per unit increase in the constraint's right-hand side. One more MW of demand costs one more MW from A at $7.50, so the dual is +7.50.

The sign depends on how the constraint is stored, not on which side of `==` you write things:

Tested in C# by changing L36 on a copy of the spike:

| Constraint as written | Price at 410 MW | Price at 490 MW |
|---|---|---|
| `totalSupply == demand` | **+7.50** | **+10.00** |
| `demand == totalSupply` | **+7.50** | **+10.00** |
| `-1 * totalSupply == -demand` | **−7.50** | **−10.00** |

- Swapping the sides of `==` stores the same constraint (coefficients +1, bounds [410, 410]), so the dual doesn't change.
- Negating both sides stores coefficients −1 and bounds [−410, −410]. Raising the stored bound by one now means *less* demand, so the dual flips sign.

**Lesson:** never assume the sign. Pin the convention with a golden test (price at 410 MW = +7.50), so that any change to how the constraint is built fails that test immediately.

## 4. Floating point

The raw dual came out as exactly `7.5` here, but that is not guaranteed. GLOP is a simplex solver working in floating point with tolerances. With other costs, scaling or presolve paths, the dual can come out as something like `7.4999999999` or `7.5000000001`. Prices that cannot be represented exactly in binary, such as $7.10, will never be exact.

A test must therefore compare with a tolerance, never with exact `==`. xUnit has two overloads for doubles:

- `Assert.Equal(double expected, double actual, int precision)` rounds both values to `precision` decimal places before comparing them.
- `Assert.Equal(double expected, double actual, double tolerance)` passes when `|expected − actual| ≤ tolerance`. Check that the xUnit version chosen for the project has this overload.

Use the tolerance form, for example `Assert.Equal(7.50, price, 1e-6)`. It states the allowed error directly and avoids rounding-boundary surprises with the `precision` form. A tolerance of 1e-6 $/MWh is far below anything that matters in the market, which settles prices to the cent.

## 5. Design lessons

- **Records instead of separate variables.** `Generator(Name, Min, Max, Cost)` keeps each unit's data together, so adding a generator means adding one line. Records are immutable and have value equality, which makes test fixtures easy to compare.
- **Returning a result instead of printing it.** `Solve` returns a `DispatchResult`, and `PrintResult` handles the output. The solve can now be unit-tested without capturing console output, and the same result can feed a printer, a chart or an API.
- **`double?` for "no price".** A failed solve used to return `Price = 0.0`, which looks exactly like a real $0 interval, and Victoria has many of those. `null` means "no price", and `result.Price is not double price` forces the caller to handle that case.
- **Keeping unserved energy separate from the generators.** `u` is not a physical unit, so it gets its own variable and cost (MPC), and it is reported separately as `UnservedCost`. It still sits in the `Dispatch` dictionary next to the real generators, which is acceptable for a spike. It must be split out before the generation-mix chart is built, or it will be drawn as if it were a generator.

### LLD decision: should production ever run with `useUnserved = false`?

**No.** Without `u`, a shortfall makes the LP INFEASIBLE, and an operator would see *no dispatch and no price* on exactly the interval that matters most. With `u` always on, the model stays solvable: the price goes to the MPC ($23,200), and the unserved MW shows how much load would have to be shed. That is how the real market expresses a shortfall.

`useUnserved = false` stays useful only as a test switch, to show that infeasibility is detected and reported as "no price" rather than $0.

## Next

Spike A: download one real Victoria day from NEMWeb, parse the AEMO CSV format, and test the TOTALDEMAND + NETINTERCHANGE hypothesis.