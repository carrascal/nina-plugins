using System;
using System.Collections.Generic;
using System.Linq;

namespace ImageInsight.Core {

    public sealed record SelectionSummary(int Active, int Rejected, int Disabled, int Removed) {
        public int Kept => Active - Rejected;
    }

    /// <summary>Aplica els filtres d'un grup en mode simulació: marca, però no toca cap fitxer.</summary>
    public static class SelectionEngine {

        public static SelectionSummary Evaluate(IReadOnlyCollection<FrameRecord> frames, IReadOnlyCollection<RejectionFilter> filters) {
            foreach (var f in filters) f.UpdateTrend(frames);
            var active = filters.Where(f => f.IsActive).Select(f => (filter: f, text: f.Describe())).ToList();
            int act = 0, rej = 0, dis = 0, removed = 0;

            foreach (var frame in frames) {
                if (frame.Status == FrameStatus.Active) {
                    act++;
                    var reasons = active.Where(a => a.filter.Rejects(frame)).Select(a => a.text).ToList();
                    frame.RejectReasons = string.Join("; ", reasons);
                    frame.SimRejected = reasons.Count > 0;
                    if (frame.SimRejected) rej++;
                } else {
                    frame.SimRejected = false;
                    frame.RejectReasons = string.Empty;
                    if (frame.Status == FrameStatus.Disabled) dis++;
                    else removed++;
                }
            }
            return new SelectionSummary(act, rej, dis, removed);
        }

        /// <summary>Mínim d'imatges d'un grup perquè un llindar automàtic tingui sentit.</summary>
        public const int MinAutoSamples = 3;

        /// <summary>Recalcula els llindars automàtics d'un grup. Amb massa poques imatges, el filtre queda sense llindar.</summary>
        public static void UpdateAutoThresholds(IReadOnlyCollection<FrameRecord> frames, IEnumerable<RejectionFilter> filters) {
            foreach (var f in filters.Where(f => f.AutoThreshold)) {
                int n = ActiveValues(frames, f.Metric).Count;
                double t = n >= MinAutoSamples ? SuggestThreshold(frames, f.Metric, f.Comparator) : double.NaN;
                f.Threshold = double.IsNaN(t) ? double.NaN : Math.Round(t, f.Info.Decimals);
            }
        }

        /// <summary>Valors presents d'una mètrica per a les imatges actives.</summary>
        public static List<double> ActiveValues(IEnumerable<FrameRecord> frames, MetricId metric) =>
            frames.Where(f => f.IsActive)
                  .Select(f => f.Get(metric))
                  .Where(v => v.HasValue)
                  .Select(v => v.Value)
                  .ToList();

        /// <summary>
        /// Llindar suggerit: mediana ± k·σ(MAD), en el sentit que deixa fora les imatges dolentes.
        /// </summary>
        public static double SuggestThreshold(IEnumerable<FrameRecord> frames, MetricId metric, Comparator comparator, double k = 2.0) {
            var values = ActiveValues(frames, metric);
            if (values.Count == 0) return double.NaN;
            double median = RobustStats.Median(values);
            double sigma = RobustStats.SigmaMad(values);
            if (!(sigma > 0)) sigma = Math.Abs(median) * 0.05;
            if (!(sigma > 0)) sigma = 1e-6;
            return comparator == Comparator.KeepBelow ? median + k * sigma : median - k * sigma;
        }
    }
}
