using System;
using System.Reflection;
using System.Threading;
using ImageInsight.Core;
using NINA.Core.Utility;
using NINA.Image.Interfaces;
using NINA.WPF.Base.Interfaces.Mediator;

namespace ImageInsight.Nina {

    /// <summary>
    /// Escolta ImageSaved i converteix cada imatge desada en un <see cref="FrameRecord"/>.
    /// ImageSaved arriba fora del fil de la UI: aquí només es copien dades; el consumidor
    /// s'encarrega de passar-les al fil de la UI.
    /// </summary>
    public sealed class FrameCollector : IDisposable {
        private readonly IImageSaveMediator mediator;
        private readonly Action<FrameRecord> sink;
        private int counter;

        public FrameCollector(IImageSaveMediator mediator, Action<FrameRecord> sink) {
            this.mediator = mediator;
            this.sink = sink;
            mediator.ImageSaved += OnImageSaved;
        }

        public void Dispose() => mediator.ImageSaved -= OnImageSaved;

        private void OnImageSaved(object sender, ImageSavedEventArgs e) {
            try {
                if (!FrameRecord.HasStars(e.MetaData?.Image?.ImageType)) return;
                var frame = Build(e, Interlocked.Increment(ref counter));
                if (frame != null) sink(frame);
            } catch (Exception ex) {
                Logger.Error($"ImageInsight: could not process saved image: {ex}");
            }
        }

        internal static FrameRecord Build(ImageSavedEventArgs e, int number) {
            var md = e.MetaData;
            var sda = e.StarDetectionAnalysis;

            var frame = new FrameRecord {
                Number = number,
                Timestamp = md?.Image?.ExposureStart is DateTime start && start != default ? start.ToLocalTime() : DateTime.Now,
                ImageType = string.IsNullOrWhiteSpace(md?.Image?.ImageType) ? "LIGHT" : md.Image.ImageType,
                Filter = string.IsNullOrWhiteSpace(e.Filter) ? Loc.Get("NoFilter") : e.Filter,
                ExposureSeconds = e.Duration,
                Gain = md?.Camera?.Gain ?? -1,
                Offset = md?.Camera?.Offset ?? -1,
                Binning = string.IsNullOrWhiteSpace(md?.Camera?.Binning) ? "1x1" : md.Camera.Binning,
                Detector = DetectorName(sda),
                FilePath = e.PathToImage?.LocalPath,
            };

            // Anàlisi d'estrelles. Amb 0 estrelles N.I.N.A. dona HFR = 0, que vol dir "sense dada".
            if (sda != null && sda.DetectedStars >= 0) {
                frame.SetMetric(MetricId.Stars, sda.DetectedStars);
                if (sda.DetectedStars > 0) {
                    frame.SetMetric(MetricId.HFR, Positive(sda.HFR));
                    frame.SetMetric(MetricId.HfrStDev, sda.HFRStDev);
                    // FWHM i excentricitat: Hocus Focus a la 3.2, natius a la 3.3. Es llegeixen per nom.
                    frame.SetMetric(MetricId.FWHM, Positive(ReadDouble(sda, "FWHM")));
                    frame.SetMetric(MetricId.Eccentricity, ReadDouble(sda, "Eccentricity"));
                }
            }

            var st = e.Statistics;
            if (st != null) {
                frame.SetMetric(MetricId.Median, st.Median);
                frame.SetMetric(MetricId.Mean, st.Mean);
                frame.SetMetric(MetricId.MAD, st.MedianAbsoluteDeviation);
            }

            // RMS de guiatge: sense punts registrats N.I.N.A. dona 0, que vol dir "sense dada".
            var rms = md?.Image?.RecordedRMS;
            if (rms != null && rms.DataPoints > 0) {
                double scale = rms.Scale > 0 ? rms.Scale : 1;
                frame.SetMetric(MetricId.GuidingRms, rms.Total * scale);
            }

            if (md?.Camera != null) frame.SetMetric(MetricId.SensorTemp, md.Camera.Temperature);

            return frame;
        }

        private static string DetectorName(IStarDetectionAnalysis sda) {
            if (sda == null) return Loc.Get("NoDetection");
            var name = sda.GetType().Name;
            return name.Contains("HocusFocus", StringComparison.OrdinalIgnoreCase) ? "Hocus Focus" : "NINA";
        }

        private static double? Positive(double? v) => v.HasValue && v.Value > 0 ? v : null;

        private static double? ReadDouble(object obj, string property) {
            var p = obj.GetType().GetProperty(property, BindingFlags.Public | BindingFlags.Instance);
            if (p == null) return null;
            var v = p.GetValue(obj);
            return v switch {
                double d => d,
                float f => f,
                _ => null
            };
        }
    }
}
