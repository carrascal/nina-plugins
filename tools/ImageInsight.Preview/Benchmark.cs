using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using ImageInsight.Core;
using ImageInsight.UI;

namespace ImageInsight.Preview {

    /// <summary>
    /// Mesura el cost real al fil de la UI (lògica + dibuix de WPF) d'una nit llarga amb filtres alternats.
    /// Ús: ImageInsight.Preview.exe carpeta bench
    /// </summary>
    public static class Benchmark {
        private const int Frames = 400;

        public static async Task RunAsync(Func<FrameSelectionVM, double, double, Window> show, FrameSelectionVM vm) {
            int models = 0;
            foreach (var c in vm.Charts.Append(vm.CompactChart)) {
                c.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(ChartPanelVM.Model)) models++; };
            }
            var window = show(vm, 470, 410);
            await Settle();

            var rnd = new Random(5);
            string[] filters = { "L", "R", "G", "B" };
            FrameRecord Next(int n) {
                var f = new FrameRecord {
                    Number = n, Filter = filters[n % 4], ExposureSeconds = 120, Gain = 100, Offset = 50,
                    Detector = "Hocus Focus", FilePath = $@"C:\Astro\f{n:0000}.fits",
                };
                f.SetMetric(MetricId.FWHM, 8 + n % 4 * 0.3 + rnd.NextDouble() * 0.4);
                f.SetMetric(MetricId.HFR, 2.4 + rnd.NextDouble() * 0.2);
                f.SetMetric(MetricId.Eccentricity, 0.4 + rnd.NextDouble() * 0.05);
                f.SetMetric(MetricId.Stars, 200 + n % 4 * 50 + rnd.Next(40));
                f.SetMetric(MetricId.Median, 700 + rnd.Next(20));
                f.SetMetric(MetricId.GuidingRms, 0.5 + rnd.NextDouble() * 0.2);
                return f;
            }

            int number = 0;
            for (int i = 0; i < 8; i++) vm.AddFrame(Next(++number));
            vm.SuggestThresholdCommand.Execute(vm.CompactFilterA);
            vm.SuggestThresholdCommand.Execute(vm.CompactFilterB);
            await Settle();
            while (number < Frames) vm.AddFrame(Next(++number));
            await Settle();

            async Task Measure(string name, int times, Action<int> action) {
                var ms = new List<double>();
                int before = models;
                for (int i = 0; i < times; i++) {
                    var sw = Stopwatch.StartNew();
                    action(i);
                    await Settle();
                    ms.Add(sw.Elapsed.TotalMilliseconds);
                }
                ms.Sort();
                Console.WriteLine($"{name,-34} {ms[ms.Count / 2],8:0.0} ms   {(models - before) / (double)times,6:0.0} redibuixos");
            }

            var filter = vm.CompactFilterA;
            await Measure("imatge nova (compacte)", 20, _ => vm.AddFrame(Next(++number)));
            await Measure("seleccionar un punt", 20, i => vm.SelectFrameFromChart(vm.AllFrames[i * 7]));
            filter = vm.CompactFilterA;
            await Measure("moure un llindar", 20, i => { filter.AutoThreshold = false; filter.Threshold = 8.3 + i * 0.01; });
            vm.IsAdvanced = true;
            window.Width = 1600;
            window.Height = 1100;
            await Settle();
            await Measure("imatge nova (avançat)", 10, _ => vm.AddFrame(Next(++number)));
            await Measure("aplicar filtres a tots els grups", 5, i => {
                vm.SelectedGroup.Filters[0].Threshold = 3 + i * 0.1;
                vm.SelectedGroup.Filters[0].Enabled = true;
                vm.ApplyFiltersToAllGroupsCommand.Execute(null);
            });
            await Measure("executar rebuig", 1, _ => vm.ExecuteRejectionCommand.Execute(null));
            window.Close();
        }

        /// <summary>Espera que la UI hagi acabat de calcular i dibuixar.</summary>
        private static async Task Settle() =>
            await Application.Current.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
    }
}
