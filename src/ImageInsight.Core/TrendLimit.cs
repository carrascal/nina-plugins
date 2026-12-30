using System;
using System.Collections.Generic;
using System.Linq;

namespace ImageInsight.Core {

    /// <summary>
    /// Les pitjors imatges d'un grup respecte de la mitjana de tota la sessió o de la mòbil. Amb la mòbil, un canvi lent
    /// durant la nit (altura, temperatura) mou la mitjana i no compta; un salt puntual (vent, núvol) sí.
    /// </summary>
    public sealed class TrendLimit {

        /// <summary>Mitjana mòbil: la de cada imatge es fa amb les 5 d'abans, ella mateixa i les 5 de després.</summary>
        public const int HalfWindow = 5;

        private readonly Dictionary<FrameRecord, double> averages = new();
        private readonly HashSet<FrameRecord> rejected = new();
        private readonly int badSide;
        private double margin = double.NaN;

        /// <param name="frames">Totes les imatges del grup, també les ja mogudes o desactivades.</param>
        public TrendLimit(IEnumerable<FrameRecord> frames, MetricInfo metric, double percent, bool sessionAverage = false) {
            badSide = metric.Preference switch {
                Preference.LowerIsBetter => 1,
                Preference.HigherIsBetter => -1,
                _ => 0
            };
            var measured = frames.Where(f => f.Get(metric.Id).HasValue).OrderBy(f => f.Number).ToList();
            var active = measured.Where(f => f.IsActive).ToList();
            var values = active.Select(f => f.Get(metric.Id).Value).ToArray();
            double session = sessionAverage && values.Length > 0 ? TrimmedMean(values[..]) : double.NaN;
            for (int i = 0; i < active.Count; i++) {
                if (sessionAverage) { averages[active[i]] = session; continue; }
                int from = Math.Max(0, i - HalfWindow), to = Math.Min(active.Count - 1, i + HalfWindow);
                averages[active[i]] = TrimmedMean(values[from..(to + 1)]);
            }

            // El percentatge és del total del grup. Les que ja s'han apartat hi compten: si no, després de cada
            // rebuig es tornaria a marcar un altre 5 % de les bones.
            int allowed = (int)Math.Round(measured.Count * percent / 100, MidpointRounding.AwayFromZero) - (measured.Count - active.Count);
            if (allowed <= 0) return;

            var worst = active.Select((f, i) => (frame: f, excess: Excess(values[i] - averages[f])))
                              .Where(x => x.excess > 1e-9)
                              .OrderByDescending(x => x.excess).ToList();
            foreach (var x in worst.Take(allowed)) rejected.Add(x.frame);
            if (rejected.Count == 0) return;
            double next = worst.Count > rejected.Count ? worst[rejected.Count].excess : 0;
            margin = (worst[rejected.Count - 1].excess + next) / 2;
        }

        public bool Rejects(FrameRecord frame) => rejected.Contains(frame);

        public double? AverageAt(FrameRecord frame) => averages.TryGetValue(frame, out var v) ? v : null;

        /// <summary>Límit que separa les marcades de les altres; null si no se'n marca cap o la mètrica no té costat dolent.</summary>
        public double? LimitAt(FrameRecord frame) =>
            badSide == 0 || double.IsNaN(margin) || AverageAt(frame) is not double a ? null : a + badSide * margin;

        private double Excess(double difference) => badSide == 0 ? Math.Abs(difference) : badSide * difference;

        /// <summary>Mitjana sense la cinquena part més alta ni la més baixa, perquè una imatge dolenta no l'arrossegui.</summary>
        private static double TrimmedMean(double[] window) {
            Array.Sort(window);
            int trim = window.Length / 5;
            return window[trim..^trim].Average();
        }
    }
}
