namespace ImageInsight.Core {

    /// <summary>
    /// Com comença un dels dos filtres bàsics. <paramref name="Value"/> és el percentatge o el llindar segons el
    /// comparador; un llindar NaN vol dir automàtic (mediana ± 2·σ).
    /// </summary>
    public sealed record FilterDefault(bool Enabled, MetricId Metric, Comparator Comparator, double Value) {

        public void ApplyTo(RejectionFilter filter) {
            filter.Comparator = Comparator;
            if (Comparator == Comparator.WorstPercent) {
                filter.Percent = Value;
            } else {
                filter.AutoThreshold = double.IsNaN(Value);
                filter.Threshold = Value;
            }
            filter.Enabled = Enabled;
        }
    }

    /// <summary>Configuració inicial dels filtres, triada a les opcions del plugin.</summary>
    /// <param name="SessionAverage">Els percentatges es comparen amb la mitjana de tota la sessió, no amb la mòbil.</param>
    public sealed record FilterDefaults(FilterDefault A, FilterDefault B, bool SessionAverage) {

        /// <summary>El pitjor 5 % d'HFR i d'estrelles respecte de la mitjana de la sessió.</summary>
        public static FilterDefaults Standard { get; } = new(
            new(true, MetricId.HFR, Comparator.WorstPercent, RejectionFilter.DefaultPercent),
            new(true, MetricId.Stars, Comparator.WorstPercent, RejectionFilter.DefaultPercent), true);
    }
}
