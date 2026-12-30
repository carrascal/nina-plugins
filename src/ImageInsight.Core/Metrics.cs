using System.Collections.Generic;
using System.Globalization;

namespace ImageInsight.Core {

    public enum MetricId {
        HFR,
        FWHM,
        Eccentricity,
        Stars,
        Median,
        MAD,
        Mean,
        GuidingRms,
        HfrStDev,
        SensorTemp
    }

    public enum Preference {
        LowerIsBetter,
        HigherIsBetter,
        Neutral
    }

    public sealed class MetricInfo {

        public MetricInfo(MetricId id, string unit, string format, Preference preference) {
            Id = id;
            Unit = unit;
            Format = format;
            Preference = preference;
        }

        public MetricId Id { get; }

        /// <summary>Nom traduït a l'idioma de N.I.N.A.</summary>
        public string Name => Loc.Get("Metric_" + Id);
        public string Unit { get; }
        public string Format { get; }
        public Preference Preference { get; }

        public string Label => string.IsNullOrEmpty(Unit) ? Name : $"{Name} ({Unit})";

        /// <summary>Decimals amb què es mostra la mètrica (els llindars suggerits s'arrodoneixen igual).</summary>
        public int Decimals => Format.Contains('.') ? Format.Length - Format.IndexOf('.') - 1 : 0;

        public string FormatValue(double? value) =>
            value.HasValue ? value.Value.ToString(Format, CultureInfo.CurrentCulture) : "–";

        public override string ToString() => Label;
    }

    public static class Metrics {

        public static IReadOnlyList<MetricInfo> All { get; } = new[] {
            new MetricInfo(MetricId.HFR, "px", "0.00", Preference.LowerIsBetter),
            new MetricInfo(MetricId.FWHM, "\"", "0.00", Preference.LowerIsBetter),
            new MetricInfo(MetricId.Eccentricity, "", "0.000", Preference.LowerIsBetter),
            new MetricInfo(MetricId.Stars, "", "0", Preference.HigherIsBetter),
            new MetricInfo(MetricId.Median, "ADU", "0", Preference.LowerIsBetter),
            new MetricInfo(MetricId.MAD, "ADU", "0.0", Preference.LowerIsBetter),
            new MetricInfo(MetricId.Mean, "ADU", "0", Preference.LowerIsBetter),
            new MetricInfo(MetricId.GuidingRms, "\"", "0.00", Preference.LowerIsBetter),
            new MetricInfo(MetricId.HfrStDev, "px", "0.00", Preference.LowerIsBetter),
            new MetricInfo(MetricId.SensorTemp, "°C", "0.0", Preference.Neutral),
        };

        /// <summary><see cref="All"/> segueix el mateix ordre que <see cref="MetricId"/>.</summary>
        public static MetricInfo Get(MetricId id) => All[(int)id];
    }
}
