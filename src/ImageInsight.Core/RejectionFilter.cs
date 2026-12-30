using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;

namespace ImageInsight.Core {

    /// <summary>
    /// Condició d'acceptació (com al Frame Selection de WBPP): "HFR &lt; 3,0" vol dir que s'accepten
    /// les imatges amb HFR menor que 3,0 i es rebutgen les altres.
    /// </summary>
    public enum Comparator {
        KeepBelow,
        KeepAbove,
        /// <summary>Rebutja el pitjor X % respecte de la mitjana del grup (<see cref="TrendLimit"/>).</summary>
        WorstPercent
    }

    public sealed record ComparatorOption(Comparator Value, string Label) {
        /// <summary>Només el símbol, per als panells estrets.</summary>
        public string Symbol => Value switch { Comparator.KeepBelow => "<", Comparator.KeepAbove => ">", _ => "%" };
    }

    public sealed class RejectionFilter : INotifyPropertyChanged {
        private bool enabled;
        private Comparator comparator;
        private double threshold = double.NaN;
        private bool autoThreshold;
        private double percent = DefaultPercent;

        public const double DefaultPercent = 5;

        public RejectionFilter(MetricId metric, Comparator comparator) {
            Metric = metric;
            this.comparator = comparator;
        }

        public event PropertyChangedEventHandler PropertyChanged;

        /// <summary>Es crea en cada accés perquè les etiquetes segueixin l'idioma triat en arrencar.</summary>
        public static IReadOnlyList<ComparatorOption> ComparatorOptions => new[] {
            new ComparatorOption(Comparator.KeepBelow, Loc.Get("Cmp_Below")),
            new ComparatorOption(Comparator.KeepAbove, Loc.Get("Cmp_Above")),
            new ComparatorOption(Comparator.WorstPercent, Loc.Get("Cmp_Worst")),
        };

        public MetricId Metric { get; }

        public MetricInfo Info => Metrics.Get(Metric);

        public bool Enabled {
            get => enabled;
            set { if (enabled != value) { enabled = value; OnChanged(); OnChanged(nameof(IsActive)); } }
        }

        public Comparator Comparator {
            get => comparator;
            set {
                if (comparator == value) return;
                comparator = value;
                if (value == Comparator.WorstPercent) AutoThreshold = false;
                OnChanged();
                OnChanged(nameof(ThresholdText));
                OnChanged(nameof(IsActive));
            }
        }

        /// <summary>Percentatge d'imatges que es rebutgen amb <see cref="Comparator.WorstPercent"/>.</summary>
        public double Percent {
            get => percent;
            set { if (percent != value) { percent = value; OnChanged(); OnChanged(nameof(ThresholdText)); } }
        }

        /// <summary>El percentatge es compara amb la mitjana de tota la sessió; si no, amb la mòbil.</summary>
        public bool SessionAverage { get; set; }

        /// <summary>Mitjana i imatges marcades; només amb <see cref="Comparator.WorstPercent"/> i el filtre actiu.</summary>
        public TrendLimit Trend { get; private set; }

        public void UpdateTrend(IEnumerable<FrameRecord> groupFrames) =>
            Trend = IsActive && Comparator == Comparator.WorstPercent ? new TrendLimit(groupFrames, Info, Percent, SessionAverage) : null;

        public double Threshold {
            get => threshold;
            set {
                if (threshold.Equals(value)) return;
                threshold = value;
                OnChanged();
                OnChanged(nameof(ThresholdText));
                OnChanged(nameof(IsActive));
            }
        }

        /// <summary>
        /// Llindar automàtic: es recalcula amb les dades del grup cada vegada que arriba una imatge
        /// (mediana ± 2·σ). Escriure un valor a mà el desactiva.
        /// </summary>
        public bool AutoThreshold {
            get => autoThreshold;
            set { if (autoThreshold != value) { autoThreshold = value; OnChanged(); } }
        }

        /// <summary>
        /// Text editable: el llindar o, amb "pitjor %", el percentatge. Accepta tant coma com punt decimal.
        /// Escriure-hi passa a llindar fix.
        /// </summary>
        public string ThresholdText {
            get => Comparator == Comparator.WorstPercent ? percent.ToString("0.##", CultureInfo.CurrentCulture)
                : double.IsNaN(threshold) ? string.Empty : threshold.ToString("0.####", CultureInfo.CurrentCulture);
            set {
                if (value == ThresholdText) return;
                if (Comparator == Comparator.WorstPercent) {
                    if (TryParse(value, out var p) && p >= 0 && p <= 100) Percent = p;
                    return;
                }
                if (string.IsNullOrWhiteSpace(value)) { AutoThreshold = false; Threshold = double.NaN; return; }
                if (TryParse(value, out var v)) {
                    AutoThreshold = false;
                    Threshold = v;
                }
            }
        }

        public static bool TryParse(string text, out double value) =>
            double.TryParse((text ?? string.Empty).Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out value);

        public bool IsActive => Enabled && (Comparator == Comparator.WorstPercent || !double.IsNaN(Threshold));

        /// <summary>Llindar horitzontal que s'aplica ara, o NaN si el filtre no està actiu o va per percentatge.</summary>
        public double ActiveThreshold => Enabled && Comparator != Comparator.WorstPercent ? Threshold : double.NaN;

        /// <summary>Una mètrica absent no rebutja mai la imatge.</summary>
        public bool Rejects(FrameRecord frame) {
            if (!IsActive) return false;
            if (Comparator == Comparator.WorstPercent) return Trend?.Rejects(frame) == true;
            var v = frame.Get(Metric);
            if (!v.HasValue) return false;
            return Comparator == Comparator.KeepBelow ? !(v.Value < Threshold) : !(v.Value > Threshold);
        }

        public string Describe() => Comparator == Comparator.WorstPercent
            ? Loc.Format(SessionAverage ? "Reason_WorstSession" : "Reason_Worst", Info.Name, ThresholdText)
            : $"{Info.Name} {(Comparator == Comparator.KeepBelow ? "<" : ">")} {Info.FormatValue(Threshold)}";

        public void CopyFrom(RejectionFilter other) {
            Comparator = other.Comparator;
            AutoThreshold = other.AutoThreshold;
            Percent = other.Percent;
            if (!other.AutoThreshold) Threshold = other.Threshold;
            Enabled = other.Enabled;
        }

        /// <summary>
        /// Un filtre per mètrica, desactivat. En activar-lo, per defecte rebutja el pitjor 5 % respecte de la mitjana.
        /// </summary>
        public static List<RejectionFilter> CreateDefaults() =>
            Metrics.All.Select(m => new RejectionFilter(m.Id, Comparator.WorstPercent)).ToList();

        /// <summary>
        /// Comparador per a un llindar: el triat o, si el filtre va per percentatge, el que deixa fora els valors dolents
        /// ("major que" si un valor alt és bo, com les estrelles; "menor que" en la resta).
        /// </summary>
        public Comparator ThresholdComparator => Comparator != Comparator.WorstPercent ? Comparator
            : Info.Preference == Preference.HigherIsBetter ? Comparator.KeepAbove : Comparator.KeepBelow;

        private void OnChanged([CallerMemberName] string name = null) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
