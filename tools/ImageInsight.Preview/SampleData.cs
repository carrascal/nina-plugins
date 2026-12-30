using System;
using ImageInsight.Core;
using ImageInsight.UI;

namespace ImageInsight.Preview {

    /// <summary>Sessió sintètica amb valors semblants als reals i alguns outliers.</summary>
    public static class SampleData {

        public static void Seed(FrameSelectionVM vm) {
            var rnd = new Random(7);
            double Noise(double sigma) => (rnd.NextDouble() + rnd.NextDouble() + rnd.NextDouble() - 1.5) * sigma * 2;
            var start = new DateTime(2026, 11, 25, 22, 0, 0);
            int n = 0;

            // Grup 1: detector natiu (sense FWHM ni excentricitat), 30 imatges, un núvol i un error de guiatge.
            for (int i = 0; i < 30; i++) {
                n++;
                double hfr = 2.42 + i * 0.002 + Noise(0.03);
                double stars = 190 - (hfr - 2.42) * 150 + Noise(5);
                double median = 630 - i * 1.5 + Noise(3);
                double rms = 0.55 + Noise(0.08);
                if (i == 8) { hfr = 3.35; stars = 150; rms = 2.1; }          // error de guiatge
                if (i == 17) { hfr = 2.9; stars = 160; }
                if (i == 23) { hfr = 4.8; stars = 38; median = 1500; }      // núvol
                var f = new FrameRecord {
                    Number = n, Timestamp = start.AddSeconds(n * 185), ImageType = "LIGHT", Filter = "Ha Oiii",
                    ExposureSeconds = 180, Gain = 100, Offset = 200, Binning = "1x1", Detector = "NINA",
                    FilePath = $@"C:\Astro\2026-11-25\LIGHT\M81_HaOiii_180s_{n:0000}.fits",
                };
                f.SetMetric(MetricId.HFR, hfr);
                f.SetMetric(MetricId.HfrStDev, 0.32 + Noise(0.02));
                f.SetMetric(MetricId.Stars, Math.Round(stars));
                f.SetMetric(MetricId.Median, median);
                f.SetMetric(MetricId.Mean, median + 4);
                f.SetMetric(MetricId.MAD, 110 + Noise(2));
                f.SetMetric(MetricId.GuidingRms, rms);
                f.SetMetric(MetricId.SensorTemp, -10 + Noise(0.15));
                vm.AddFrame(f);
            }

            // Grup 2: Hocus Focus, amb FWHM i excentricitat; una ràfega de vent.
            for (int i = 0; i < 25; i++) {
                n++;
                double fwhm = 8.2 + Noise(0.12);
                double ecc = 0.40 + Noise(0.015);
                double hfr = 2.38 + Noise(0.025);
                double stars = 255 + Noise(5);
                if (i == 6) { fwhm = 9.7; ecc = 0.63; hfr = 2.75; stars = 210; }
                if (i == 19) { fwhm = 8.9; ecc = 0.52; }
                var f = new FrameRecord {
                    Number = n, Timestamp = start.AddSeconds(n * 185), ImageType = "LIGHT", Filter = "UV/IR Cut",
                    ExposureSeconds = 120, Gain = 100, Offset = 200, Binning = "1x1", Detector = "Hocus Focus",
                    FilePath = $@"C:\Astro\2026-11-25\LIGHT\M81_UVIR_120s_{n:0000}.fits",
                };
                f.SetMetric(MetricId.HFR, hfr);
                f.SetMetric(MetricId.FWHM, fwhm);
                f.SetMetric(MetricId.Eccentricity, ecc);
                f.SetMetric(MetricId.Stars, Math.Round(stars));
                f.SetMetric(MetricId.Median, 900 + Noise(4));
                f.SetMetric(MetricId.GuidingRms, 0.6 + Noise(0.08));
                f.SetMetric(MetricId.SensorTemp, -10 + Noise(0.15));
                vm.AddFrame(f);
            }

            // Una imatge desactivada a mà, per veure el color.
            vm.DisableFrameCommand.Execute(vm.AllFrames[40]);
        }

        /// <summary>Sessió LRGB amb els filtres alternats (L, R, G, B, L, R...), com en una nit real amb roda de filtres.</summary>
        public static void SeedLrgb(FrameSelectionVM vm) {
            var rnd = new Random(11);
            double Noise(double sigma) => (rnd.NextDouble() + rnd.NextDouble() + rnd.NextDouble() - 1.5) * sigma * 2;
            var filters = new[] { ("L", 7.6, 420.0), ("R", 8.3, 260.0), ("G", 8.0, 300.0), ("B", 8.9, 210.0) };
            var start = new DateTime(2026, 11, 25, 22, 0, 0);
            int n = 0;
            for (int cycle = 0; cycle < 11; cycle++) {
                foreach (var (name, fwhm0, stars0) in filters) {
                    n++;
                    double fwhm = fwhm0 + cycle * 0.03 + Noise(0.12);
                    double stars = stars0 - cycle * 2 + Noise(8);
                    if (n == 18) { fwhm += 1.6; stars *= 0.6; }       // ràfega de vent
                    if (n == 31) { fwhm += 0.9; stars *= 0.35; }      // núvol
                    var f = new FrameRecord {
                        Number = n, Timestamp = start.AddSeconds(n * 125), ImageType = "LIGHT", Filter = name, ExposureSeconds = 120, Gain = 100, Offset = 50,
                        Binning = "1x1", Detector = "Hocus Focus", FilePath = $@"C:\Astro\M101\LIGHT\M101_{name}_120s_{n:0000}.fits",
                    };
                    f.SetMetric(MetricId.FWHM, fwhm);
                    f.SetMetric(MetricId.HFR, fwhm / 3.4);
                    f.SetMetric(MetricId.Eccentricity, 0.4 + Noise(0.02));
                    f.SetMetric(MetricId.Stars, Math.Round(stars));
                    f.SetMetric(MetricId.Median, 700 + Noise(5));
                    vm.AddFrame(f);
                }
            }
            // Autofocus després de les imatges #12 i #30.
            vm.AddAutofocus(start.AddSeconds(12 * 125 + 124));
            vm.AddAutofocus(start.AddSeconds(30 * 125 + 124));
        }

        /// <summary>Un sol filtre, amb valors semblants als d'una sessió real (HFR 2,4-3, 2000-4500 estrelles).</summary>
        public static void SeedSingle(FrameSelectionVM vm) {
            var rnd = new Random(5);
            double Noise(double sigma) => (rnd.NextDouble() + rnd.NextDouble() + rnd.NextDouble() - 1.5) * sigma * 2;
            var start = new DateTime(2026, 12, 28, 20, 0, 0);
            for (int n = 1; n <= 47; n++) {
                var f = new FrameRecord {
                    Number = n, Timestamp = start.AddSeconds(n * 185), ImageType = "LIGHT", Filter = "UV/IR Cut", ExposureSeconds = 180,
                    Gain = 100, Offset = 50, Binning = "1x1", Detector = "Hocus Focus", FilePath = $@"C:\Astro\LIGHT\UVIR_{n:0000}.fits",
                };
                f.SetMetric(MetricId.HFR, n is 5 or 30 ? 2.95 : 2.55 + Noise(0.1));
                f.SetMetric(MetricId.FWHM, 4 + Noise(0.1));
                f.SetMetric(MetricId.Stars, Math.Round(n < 4 ? 2400 : 3600 + 500 * Math.Sin(n / 12.0) + Noise(150)));
                vm.AddFrame(f);
            }
            vm.AddAutofocus(start.AddSeconds(10 * 185 + 184));
            vm.AddAutofocus(start.AddSeconds(13 * 185 + 184));
            vm.AddAutofocus(start.AddSeconds(47 * 185 + 184));
        }
    }
}
