namespace Spike.Baseline;

/// <summary>
/// How close simulated prices are to actual prices (FR-13).
///   MAE:         the average size of the error.
///   RMSE:        like MAE, but large errors count for more.
///   Bias:        negative means the simulation is too low on average.
///   Correlation: 1 means both prices rise and fall together, 0 means no relationship.
/// </summary>
public sealed record ErrorMetrics(double Mae, double Rmse, double Bias, double Correlation)
{
    public static ErrorMetrics Compare(IReadOnlyList<double> simulated, IReadOnlyList<double> actual)
    {
        if (simulated.Count != actual.Count || simulated.Count == 0)
            throw new ArgumentException("Both series must have the same, non-zero length.");

        double meanS = simulated.Average(), meanA = actual.Average();
        double abs = 0, squared = 0, cov = 0, varS = 0, varA = 0;

        for (int i = 0; i < actual.Count; i++)
        {
            double error = simulated[i] - actual[i];
            double ds = simulated[i] - meanS, da = actual[i] - meanA;
            abs += Math.Abs(error);
            squared += error * error;
            cov += ds * da;
            varS += ds * ds;
            varA += da * da;
        }

        int n = actual.Count;
        // NaN when either series is constant: correlation is undefined there.
        return new ErrorMetrics(abs / n, Math.Sqrt(squared / n), meanS - meanA, cov / Math.Sqrt(varS * varA));
    }
}
