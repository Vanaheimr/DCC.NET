namespace org.GraphDefined.Vanaheimr.DCC
{

    /// <summary>Inclusive budgets for one simulation or sample stream, including all adaptive batches.</summary>
    /// <param name="MaxTrials">Maximum observations or model calls.</param>
    /// <param name="MaxValues">Maximum scalar values, counting both sides of paired observations.</param>
    public sealed record DCCSimulationLimits(Int32 MaxTrials = 1_000_000, Int32 MaxValues = 2_000_000)
    {
        /// <summary>Maximum matrix dimension or output vector width.</summary>
        public const Int32 MaxDimension = 64;

        internal static void NumericToken(String text)
        {
            if (text.Length > 4096) throw new DCCLimitException("METROLOGY", "numeric token length");
        }

        internal static void Dimension(Int32 size)
        {
            if (size > MaxDimension) throw new DCCLimitException("METROLOGY", "matrix dimension");
        }

        internal static IEnumerable<T> Axis<T>(IEnumerable<T> items)
        {
            var count = 0;
            foreach (var item in items)
            {
                Dimension(++count);
                yield return item;
            }
        }

        internal static void Check(Int32 trials, DCCSimulationLimits? limits, Int32 width = 1, Boolean paired = false)
        {
            Dimension(width);
            limits ??= Default;
            if (trials < 0 || trials > limits.MaxTrials || (Int64) trials * width * (paired ? 2 : 1) > limits.MaxValues)
                throw new DCCLimitException("METROLOGY", "trial or scalar value count");
        }

        private static readonly DCCSimulationLimits Default = new();

        internal static IEnumerable<T> Samples<T>(IEnumerable<T> samples, DCCSimulationLimits? limits = null,
                                                   Int32 width = 1, Boolean paired = false)
        {
            Check(0, limits, width, paired);
            if (samples.TryGetNonEnumeratedCount(out var size)) Check(size, limits, width, paired);
            var count = 0;
            foreach (var sample in samples)
            {
                Check(++count, limits, width, paired);
                yield return sample;
            }
        }
    }

}
