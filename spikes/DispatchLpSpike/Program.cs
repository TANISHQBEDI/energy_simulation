
using Google.OrTools.LinearSolver;

record Generator(string Name, double Min, double Max, double Cost);

record DispatchResult(
    Solver.ResultStatus Status,
    double GenerationCost,
    double UnservedCost,
    double? Price,                      // null = no price (solve failed); never confuse with a real $0 interval
    Dictionary<string, double> Dispatch
);

class Program
{
    static DispatchResult Solve(Generator[] generators, double demand, bool useUnserved, double mpc)
    {
        using Solver solver = Solver.CreateSolver("GLOP")
            ?? throw new InvalidOperationException("Could not create the solver");

        Variable[] genVars = new Variable[generators.Length];
        LinearExpr totalSupply = new LinearExpr();
        LinearExpr genCostExpr = new LinearExpr();

        for (int i = 0; i < generators.Length; i++)
        {
            genVars[i] = solver.MakeNumVar(generators[i].Min, generators[i].Max, generators[i].Name);
            totalSupply += genVars[i];
            genCostExpr += genVars[i] * generators[i].Cost;
        }

        // Unserved energy kept separate from physical generators; bounded by [0, demand]
        Variable u = solver.MakeNumVar(0.0, useUnserved ? demand : 0.0, "Unserved Energy");
        totalSupply += u;

        Constraint demandConstraint = solver.Add(totalSupply == demand);
        solver.Minimize(genCostExpr + (u * mpc));

        Solver.ResultStatus status = solver.Solve();

        // Only accept OPTIMAL; FEASIBLE means the solver stopped early before proving optimality
        if (status != Solver.ResultStatus.OPTIMAL)
        {
            return new DispatchResult(status, 0.0, 0.0, null, new Dictionary<string, double>());
        }

        var dispatch = new Dictionary<string, double>();
        double generationCost = 0.0;

        for (int i = 0; i < generators.Length; i++)
        {
            double mw = genVars[i].SolutionValue();
            dispatch[generators[i].Name] = mw;
            generationCost += mw * generators[i].Cost;
        }

        double unservedMw = u.SolutionValue();
        if (useUnserved)
        {
            dispatch["Unserved Energy"] = unservedMw;
        }

        double unservedCost = unservedMw * mpc;
        double price = demandConstraint.DualValue();

        return new DispatchResult(status, generationCost, unservedCost, price, dispatch);
    }

    static void PrintResult(double demand, bool useUnserved, DispatchResult result)
    {
        Console.WriteLine($"--- Demand: {demand:F2} MW (Unserved: {useUnserved}) ---");
        Console.WriteLine($"Status: {result.Status}");

        if (result.Price is not double price)
        {
            Console.WriteLine("No optimal dispatch found (no price).\n");
            return;
        }

        double totalCost = result.GenerationCost + result.UnservedCost;

        Console.WriteLine($"Generation Cost : ${result.GenerationCost:F2}/h");
        Console.WriteLine($"Unserved Cost   : ${result.UnservedCost:F2}/h");
        Console.WriteLine($"Total Cost      : ${totalCost:F2}/h (${totalCost / 12.0:F3} per 5-min)");
        Console.WriteLine($"Clearing Price  : ${price:F2}/MWh  (raw dual: {price:R})");

        foreach (var (name, mw) in result.Dispatch)
        {
            Console.WriteLine($"  {name,-15} = {mw:F2} MW");
        }
        Console.WriteLine();
    }

    static void Main()
    {
        Generator[] generators =
        {
            new("Generator A", 0.0, 140.0, 7.5),
            new("Generator B", 0.0, 285.0, 6.0),
            new("Generator C", 0.0, 90.0, 14.0),
            new("Generator D", 0.0, 85.0, 10.0),
            new("Generator W", 0.0, 50.0, 0.0)
        };

        // Single source of truth for the market price cap
        double mpc = 23200.0;

        // Kink in the 5-generator stack: W 50 + B 285 + A 140 = 475 MW ($7.50 -> $10.00)
        (double Demand, bool UseUnserved)[] cases =
        {
            (410.00, false),
            (474.99, false),
            (475.00, false),
            (475.01, false),
            (490.00, false),
            (700.00, false),
            (700.00, true)
        };

        foreach (var (demand, useUnserved) in cases)
        {
            DispatchResult result = Solve(generators, demand, useUnserved, mpc);
            PrintResult(demand, useUnserved, result);
        }
    }
}
