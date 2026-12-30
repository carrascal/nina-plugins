using System;
using System.Collections.Generic;
using System.Linq;

namespace ImageInsight.Core {

    /// <summary>Estadístiques robustes: un outlier no mou ni la mediana ni la MAD.</summary>
    public static class RobustStats {

        /// <summary>Factor que converteix la MAD en una estimació de la desviació estàndard (distribució normal).</summary>
        public const double MadToSigma = 1.4826;

        public static double Median(IEnumerable<double> values) {
            var s = values.OrderBy(v => v).ToArray();
            if (s.Length == 0) return double.NaN;
            int mid = s.Length / 2;
            return s.Length % 2 == 1 ? s[mid] : (s[mid - 1] + s[mid]) / 2.0;
        }

        public static double Mad(IEnumerable<double> values) {
            var arr = values as IList<double> ?? values.ToList();
            if (arr.Count == 0) return double.NaN;
            double med = Median(arr);
            return Median(arr.Select(v => Math.Abs(v - med)));
        }

        public static double SigmaMad(IEnumerable<double> values) => MadToSigma * Mad(values);

        /// <summary>Percentil amb interpolació lineal; <paramref name="p"/> entre 0 i 100.</summary>
        public static double Percentile(IEnumerable<double> values, double p) {
            var s = values.OrderBy(v => v).ToArray();
            if (s.Length == 0) return double.NaN;
            if (s.Length == 1) return s[0];
            double pos = Math.Clamp(p, 0, 100) / 100.0 * (s.Length - 1);
            int lo = (int)Math.Floor(pos);
            int hi = (int)Math.Ceiling(pos);
            return s[lo] + (s[hi] - s[lo]) * (pos - lo);
        }
    }
}
