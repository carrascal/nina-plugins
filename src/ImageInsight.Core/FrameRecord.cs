using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text;

namespace ImageInsight.Core {

    public enum FrameStatus {
        /// <summary>Imatge al disc i inclosa a les estadístiques.</summary>
        Active,
        /// <summary>Exclosa manualment de les estadístiques; el fitxer no es toca.</summary>
        Disabled,
        /// <summary>Moguda a la carpeta de descartats.</summary>
        Discarded,
        /// <summary>Enviada a la paperera.</summary>
        Deleted
    }

    /// <summary>
    /// Clau d'agrupació: només es comparen imatges equivalents. El detector forma part de la clau perquè
    /// el detector natiu i Hocus Focus donen valors diferents sobre les mateixes dades.
    /// </summary>
    public sealed record FrameGroupKey(string ImageType, string Filter, double ExposureSeconds, int Gain, int Offset, string Binning, string Detector) {

        public string Label {
            get {
                var sb = new StringBuilder();
                sb.Append(ImageType).Append(", ").Append(Filter).Append(", ")
                  .Append(ExposureSeconds.ToString("0.##", CultureInfo.CurrentCulture)).Append("s");
                if (Gain >= 0) sb.Append(", G").Append(Gain);
                if (Offset >= 0) sb.Append("/O").Append(Offset);
                sb.Append(", ").Append(Binning).Append(", ").Append(Detector);
                return sb.ToString();
            }
        }

        public override string ToString() => Label;
    }

    /// <summary>Una imatge de la sessió amb les seves mètriques.</summary>
    public sealed class FrameRecord : INotifyPropertyChanged {
        private readonly Dictionary<MetricId, double> metrics = new();
        private FrameGroupKey groupKey;
        private string filePath;
        private FrameStatus status = FrameStatus.Active;
        private bool simRejected;
        private string rejectReasons = string.Empty;

        public event PropertyChangedEventHandler PropertyChanged;

        /// <summary>
        /// Tipus d'imatge que es recullen: LIGHT i SNAPSHOT. Els flats, darks i bias no tenen estrelles per avaluar.
        /// Sense tipus, es tracta com a LIGHT.
        /// </summary>
        public static bool HasStars(string imageType) =>
            string.IsNullOrWhiteSpace(imageType) || imageType.Trim().ToUpperInvariant() is "LIGHT" or "SNAPSHOT";

        /// <summary>Número de la imatge a la sessió (1, 2, 3...). No canvia en eliminar-ne d'altres.</summary>
        public int Number { get; init; }

        /// <summary>Número de la imatge dins el seu grup (1, 2, 3...). L'assigna qui la incorpora al grup.</summary>
        public int GroupIndex { get; set; }
        public DateTime Timestamp { get; init; }
        public string ImageType { get; init; } = "LIGHT";
        public string Filter { get; init; } = Loc.Get("NoFilter");
        public double ExposureSeconds { get; init; }
        public int Gain { get; init; } = -1;
        public int Offset { get; init; } = -1;
        public string Binning { get; init; } = "1x1";
        public string Detector { get; init; } = "NINA";

        public FrameGroupKey GroupKey =>
            groupKey ??= new FrameGroupKey(ImageType, Filter, ExposureSeconds, Gain, Offset, Binning, Detector);

        public string FilePath {
            get => filePath;
            set {
                if (filePath == value) return;
                filePath = value;
                OnChanged();
                OnChanged(nameof(FileName));
            }
        }

        public string FileName => string.IsNullOrEmpty(FilePath) ? string.Empty : Path.GetFileName(FilePath);

        public FrameStatus Status {
            get => status;
            set {
                if (status == value) return;
                status = value;
                OnChanged();
                OnChanged(nameof(IsActive));
                OnChanged(nameof(IsOnDisk));
                OnChanged(nameof(StatusGlyph));
                OnChanged(nameof(StatusText));
            }
        }

        /// <summary>La imatge no passa algun filtre de la simulació.</summary>
        public bool SimRejected {
            get => simRejected;
            set {
                if (simRejected == value) return;
                simRejected = value;
                OnChanged();
                OnChanged(nameof(StatusGlyph));
                OnChanged(nameof(StatusText));
            }
        }

        public string RejectReasons {
            get => rejectReasons;
            set {
                if (rejectReasons == value) return;
                rejectReasons = value ?? string.Empty;
                OnChanged();
                OnChanged(nameof(StatusText));
            }
        }

        public bool IsActive => Status == FrameStatus.Active;

        public bool IsOnDisk => Status == FrameStatus.Active || Status == FrameStatus.Disabled;

        public string StatusGlyph => Status switch {
            FrameStatus.Disabled => "⊘",
            FrameStatus.Discarded => "→",
            FrameStatus.Deleted => "✕",
            _ => SimRejected ? "✗" : "✓"
        };

        public string StatusText => Status switch {
            FrameStatus.Disabled => Loc.Get("Status_Disabled"),
            FrameStatus.Discarded => Loc.Get("Status_Discarded"),
            FrameStatus.Deleted => Loc.Get("Status_Deleted"),
            _ => SimRejected ? Loc.Format("Status_WouldReject", RejectReasons) : Loc.Get("Status_Accepted")
        };

        public void SetMetric(MetricId id, double? value) {
            if (value.HasValue && double.IsFinite(value.Value)) metrics[id] = value.Value;
            else metrics.Remove(id);
        }

        public double? Get(MetricId id) => metrics.TryGetValue(id, out var v) ? v : null;

        /// <summary>Accés per a enllaços de dades (p. ex. <c>[HFR]</c> a XAML).</summary>
        public double? this[MetricId id] => Get(id);

        /// <summary>Fitxer, hora, grup, mètriques i estat: el que mostra "Show info".</summary>
        public string Describe() {
            var sb = new StringBuilder();
            sb.Append(FileName).AppendLine();
            sb.Append(Timestamp.ToString("G", CultureInfo.CurrentCulture)).AppendLine();
            sb.Append(GroupKey.Label).AppendLine().AppendLine();
            foreach (var m in Metrics.All) {
                var v = Get(m.Id);
                if (v.HasValue) sb.Append(m.Name).Append(": ").Append(m.FormatValue(v)).AppendLine();
            }
            sb.AppendLine().Append(StatusText);
            return sb.ToString();
        }

        public override string ToString() => Describe();

        private void OnChanged([CallerMemberName] string name = null) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
