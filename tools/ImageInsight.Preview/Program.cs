using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ImageInsight.Core;
using ImageInsight.UI;
using OxyPlot;

namespace ImageInsight.Preview {

    /// <summary>Renderitza el panell amb dades sintètiques i comprova la detecció de clics als gràfics.</summary>
    public static class Program {

        [STAThread]
        public static int Main(string[] args) {
            string outDir = args.Length > 0 ? args[0] : Environment.CurrentDirectory;
            string lang = args.Length > 1 ? args[1] : "en";
            Loc.SetLanguage(lang);
            outDir = Path.Combine(outDir, Loc.Language);
            Directory.CreateDirectory(outDir);
            int exit = 0;

            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.Resources["PrimaryBrush"] = new SolidColorBrush(Color.FromRgb(0xDD, 0xDD, 0xDD));
            app.Resources["BorderBrush"] = new SolidColorBrush(Color.FromRgb(0x88, 0x88, 0x88));

            app.Startup += async (_, _) => {
                try {
                    if (args.Contains("bench")) {
                        await Benchmark.RunAsync((v, h, w) => Show(v, h, w), new FrameSelectionVM(new FakeFiles(), new FakePrompt()));
                        return;
                    }

                    // Rebuig en bloc: s'aparten exactament les imatges marcades; si una falla, es queda i s'avisa.
                    var bulkFiles = new FakeFiles { FailNumber = 31 };
                    var bulkPrompt = new FakePrompt();
                    var bulk = new FrameSelectionVM(bulkFiles, bulkPrompt);
                    SampleData.SeedLrgb(bulk);
                    bulk.SuggestThresholdCommand.Execute(bulk.CompactFilterA);
                    bulk.SuggestThresholdCommand.Execute(bulk.CompactFilterB);
                    var marked = bulk.AllFrames.Where(f => f.SimRejected).Select(f => f.Number).ToList();
                    bulk.ExecuteRejectionCommand.Execute(null);
                    await Task.Delay(300);
                    var moved = bulk.AllFrames.Where(f => f.Status == FrameStatus.Discarded).Select(f => f.Number).ToList();
                    Console.WriteLine($"Rebuig: marcades [{string.Join(",", marked)}], mogudes [{string.Join(",", moved)}], avisos {bulkPrompt.Warnings}");
                    if (!marked.Contains(31) || !moved.SequenceEqual(marked.Where(n => n != 31)) || bulkPrompt.Warnings != 1) exit = 1;

                    // Abans de la primera imatge: eixos buits i llegenda, i sense botó del mode avançat.
                    var none = new FrameSelectionVM(new FakeFiles(), new FakePrompt());
                    var noneWindow = Show(none, 380, 400);
                    await Task.Delay(800);
                    Save(noneWindow, Path.Combine(outDir, "preview_P_empty.png"));
                    if (none.CompactChart.Model.Axes.Count < 3 || none.AllowAdvanced) { Console.WriteLine("ERROR: gràfic buit"); exit = 1; }
                    none.AllowAdvanced = true;
                    none.IsAdvanced = true;
                    SampleData.SeedSingle(none);
                    none.SelectedGroup.FilterFor(MetricId.FWHM).Enabled = true;
                    none.CompactFilterA.Enabled = true;
                    none.AllowAdvanced = false;
                    if (none.IsAdvanced || none.SelectedGroup.FilterFor(MetricId.FWHM).Enabled || !none.CompactFilterA.Enabled) { Console.WriteLine("ERROR: amagar el mode avançat"); exit = 1; }
                    // Reacoblar el panell: la vista nova s'obre quan l'antiga encara hi és, i continuen arribant dades.
                    var redocked = Show(none, 380, 400);
                    for (int r = 0; r < 4; r++) { none.AddAutofocus(DateTime.Now); await Task.Delay(100); }
                    noneWindow.Close();
                    for (int r = 0; r < 4; r++) { none.AddAutofocus(DateTime.Now); await Task.Delay(100); }
                    var shown = (none.CompactChart.Model as IPlotModel) != null && ((PlotModel)none.CompactChart.Model).PlotView != null;
                    Console.WriteLine($"Reacoblar: la vista nova mostra el gràfic = {shown}");
                    if (!shown) exit = 1;
                    redocked.Close();

                    // Escenari I: un sol filtre en un panell estret. HFR per defecte encara que hi hagi FWHM.
                    var single = new FrameSelectionVM(new FakeFiles(), new FakePrompt());
                    SampleData.SeedSingle(single);
                    var singleWindow = Show(single, 380, 300);
                    await Task.Delay(1200);
                    var sm1 = single.CompactChart.Model;
                    var af = sm1.Series.OfType<OxyPlot.Series.ScatterSeries>().Single(s => s.MarkerType == MarkerType.Triangle).Points.Select(p => p.X).ToList();
                    Console.WriteLine($"Un filtre: {single.CompactMetricA} + {single.CompactMetricB}, autofocus a [{string.Join(" ", af)}]");
                    if (single.CompactMetricA != MetricId.HFR || !af.SequenceEqual(new[] { 10.5, 13.5, 47.5 })) exit = 1;
                    // Un sol gràfic amb dues escales: HFR a l'esquerra i a sota, estrelles a la dreta i a sobre.
                    var hfrAxis = sm1.Axes.First(a => a.Key == "A");
                    var starsAxis = sm1.Axes.First(a => a.Key == "B");
                    double hfrTop = single.AllFrames.Min(f => hfrAxis.Transform(f.Get(MetricId.HFR).Value));
                    double starsBottom = single.AllFrames.Max(f => starsAxis.Transform(f.Get(MetricId.Stars).Value));
                    Console.WriteLine($"Eixos: {hfrAxis.Position}/{starsAxis.Position}, separació mínima {hfrTop - starsBottom:0} px");
                    if (hfrAxis.Position != OxyPlot.Axes.AxisPosition.Left || starsAxis.Position != OxyPlot.Axes.AxisPosition.Right || hfrTop <= starsBottom) exit = 1;
                    Save(singleWindow, Path.Combine(outDir, "preview_I_single_narrow.png"));
                    // Seleccionar, desseleccionar amb un segon clic i desseleccionar clicant fora.
                    var f20 = single.AllFrames[19];
                    single.ToggleFrameFromChart(f20);
                    bool on = single.SelectedFrame == f20;
                    await Task.Delay(500);
                    Save(singleWindow, Path.Combine(outDir, "preview_J_selected.png"));
                    single.ToggleFrameFromChart(f20);
                    bool off = single.SelectedFrame == null;
                    single.ToggleFrameFromChart(f20);
                    single.ToggleFrameFromChart(null);
                    Console.WriteLine($"Selecció: clic={on}, segon clic treu={off}, clic fora treu={single.SelectedFrame == null}");
                    if (!on || !off || single.SelectedFrame != null) exit = 1;
                    // Doble clic: només sobre un punt; el fitxer es mou, el punt desapareix i no queda seleccionat.
                    var dm = single.CompactChart.Model;
                    var on20 = new ScreenPoint(dm.DefaultXAxis.Transform(20), dm.Axes.First(a => a.Key == "A").Transform(f20.Get(MetricId.HFR).Value));
                    var dbl = single.CompactChart.HitPoint(on20);
                    var empty = single.CompactChart.HitPoint(new ScreenPoint(on20.X, dm.PlotArea.Bottom - 2));
                    single.ToggleFrameFromChart(f20);
                    if (dbl != null) await single.DiscardFrameCommand.ExecuteAsync(dbl);
                    await Task.Delay(300);
                    Console.WriteLine($"Doble clic: punt #{dbl?.Number}, lloc buit #{empty?.Number}, estat {f20.Status}, seleccionada {single.SelectedFrame?.Number}");
                    if (dbl != f20 || empty != null || f20.Status != FrameStatus.Discarded || single.SelectedFrame != null) exit = 1;
                    singleWindow.Close();

                    // Escenari L: filtre per defecte, pitjor 5 % respecte de la mitjana mòbil, a HFR i estrelles.
                    var pct = new FrameSelectionVM(new FakeFiles(), new FakePrompt());
                    SampleData.SeedSingle(pct);
                    pct.CompactFilterA.Enabled = true;
                    var pctWindow = Show(pct, 380, 300);
                    await Task.Delay(800);
                    var pctMarked = pct.AllFrames.Where(f => f.SimRejected).Select(f => f.Number).ToList();
                    Save(pctWindow, Path.Combine(outDir, "preview_L_worst_percent.png"));
                    pct.CompactFilterB.Enabled = true;
                    await Task.Delay(500);
                    Save(pctWindow, Path.Combine(outDir, "preview_M_worst_percent_both.png"));
                    await ((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)pct.ExecuteRejectionCommand).ExecuteAsync(null);
                    int again = pct.AllFrames.Count(f => f.SimRejected);
                    Console.WriteLine($"Pitjor 5 %: HFR [{string.Join(",", pctMarked)}]; després de rebutjar en queden {again} de marcades; {pct.Summary}");
                    if (!pctMarked.SequenceEqual(new[] { 5, 30 }) || again != 0) exit = 1;
                    pctWindow.Close();
                    var pctLrgb = new FrameSelectionVM(new FakeFiles(), new FakePrompt());
                    SampleData.SeedLrgb(pctLrgb);
                    pctLrgb.CompactFilterA.Enabled = true;
                    pctLrgb.CompactFilterA.ThresholdText = "10";
                    if (pctLrgb.Groups.Any(g => g.FilterFor(MetricId.HFR).Percent != 10 || !g.FilterFor(MetricId.HFR).Enabled)) { Console.WriteLine("ERROR: el percentatge no passa a tots els grups"); exit = 1; }
                    var pctLrgbWindow = Show(pctLrgb, 470, 700);
                    await Task.Delay(800);
                    Save(pctLrgbWindow, Path.Combine(outDir, "preview_N_worst_percent_lrgb.png"));
                    pctLrgb.AllowAdvanced = true;
                    pctLrgb.IsAdvanced = true;
                    pctLrgbWindow.Width = 1600; pctLrgbWindow.Height = 1000;
                    await Task.Delay(1000);
                    Save(pctLrgbWindow, Path.Combine(outDir, "preview_O_worst_percent_advanced.png"));
                    pctLrgbWindow.Close();

                    // Escenari Q: valors per defecte de les opcions, i canvi de les opcions a mitja sessió.
                    var std = new FrameSelectionVM(new FakeFiles(), new FakePrompt());
                    std.ApplyDefaults(FilterDefaults.Standard);
                    SampleData.SeedSingle(std);
                    var stdWindow = Show(std, 420, 520);
                    await Task.Delay(800);
                    Save(stdWindow, Path.Combine(outDir, "readme_panel.png"));
                    var stdMarked = std.AllFrames.Where(f => f.SimRejected).Select(f => f.Number).ToList();
                    Console.WriteLine($"Per defecte: marcades [{string.Join(",", stdMarked)}] {std.AllFrames.First(f => f.SimRejected).RejectReasons}");
                    if (stdMarked.Count != 4 || !stdMarked.Contains(5) || !stdMarked.Contains(30)) { Console.WriteLine("ERROR: valors per defecte"); exit = 1; }
                    std.ApplyDefaults(new FilterDefaults(new(true, MetricId.FWHM, Core.Comparator.KeepBelow, double.NaN), new(false, MetricId.Stars, Core.Comparator.WorstPercent, 8), false));
                    await Task.Delay(300);
                    if (std.CompactMetricA != MetricId.FWHM || !std.CompactFilterA.AutoThreshold || !std.CompactFilterA.IsActive || std.CompactFilterB.Enabled
                        || std.SelectedGroup.FilterFor(MetricId.HFR).Enabled) { Console.WriteLine("ERROR: canvi d'opcions"); exit = 1; }
                    stdWindow.Close();

                    // Eix X: sempre enters, també amb molt poques imatges.
                    var few = new FrameSelectionVM(new FakeFiles(), new FakePrompt());
                    var fewWindow = Show(few, 380, 300);
                    foreach (var src in single.AllFrames.Take(12)) {
                        var c = new FrameRecord { Number = src.Number, Timestamp = src.Timestamp, ImageType = "LIGHT", Filter = "L", Binning = "1x1", Detector = "NINA", FilePath = src.FilePath };
                        c.SetMetric(MetricId.HFR, src.Get(MetricId.HFR));
                        c.SetMetric(MetricId.Stars, src.Get(MetricId.Stars));
                        few.AddFrame(c);
                        // Els passos de l'eix es calculen en dibuixar: s'espera que el gràfic nou s'hagi dibuixat.
                        for (int wait = 0; wait < 100 && !(few.CompactChart.Model.DefaultXAxis?.ActualMajorStep > 0); wait++) await Task.Delay(30);
                        few.CompactChart.Model.DefaultXAxis.GetTickValues(out _, out var major, out _);
                        if (major.Any(v => Math.Abs(v - Math.Round(v)) > 1e-6)) { Console.WriteLine($"ERROR: eix X amb decimals amb {src.Number} imatges: {string.Join(" ", major)}"); exit = 1; }
                        if (major.Count == 0 || major[0] != 1) { Console.WriteLine($"ERROR: l'eix X no comença a l'1 amb {src.Number} imatges: {string.Join(" ", major)}"); exit = 1; }
                        if (src.Number == 3) Save(fewWindow, Path.Combine(outDir, "preview_K_three_frames.png"));
                    }
                    fewWindow.Close();

                    exit |= await CheckZoom(outDir);

                    // Escenari E: vista "totes les imatges" (per defecte) amb filtres LRGB alternats.
                    var lrgb = new FrameSelectionVM(new FakeFiles(), new FakePrompt());
                    SampleData.SeedLrgb(lrgb);
                    lrgb.CompactMetricA = MetricId.FWHM;
                    Console.WriteLine($"LRGB: {lrgb.Groups.Count} grups, vista totes={lrgb.ShowAllFrames}, mètriques {lrgb.CompactMetricA} + {lrgb.CompactMetricB}");
                    lrgb.SuggestThresholdCommand.Execute(lrgb.CompactFilterA);
                    lrgb.SuggestThresholdCommand.Execute(lrgb.CompactFilterB);
                    int autoGroups = lrgb.Groups.Count(g => g.Filters.First(f => f.Metric == MetricId.FWHM).AutoThreshold);
                    Console.WriteLine($"LRGB: auto FWHM a {autoGroups} de {lrgb.Groups.Count} grups; {lrgb.Summary}");
                    if (autoGroups != lrgb.Groups.Count) exit = 1;
                    var lrgbWindow = Show(lrgb, 720);
                    await Task.Delay(1500);
                    Save(lrgbWindow, Path.Combine(outDir, "preview_E_all_frames.png"));

                    // Arrossegar el llindar FWHM del grup R (segment sobre la imatge #2, que és R).
                    var chartE = lrgb.CompactChart;
                    var rGroup = lrgb.Groups.First(g => g.Key.Filter == "R");
                    var rFwhm = rGroup.Filters.First(f => f.Metric == MetricId.FWHM);
                    var otherFwhm = lrgb.Groups.Where(g => g != rGroup).Select(g => g.Filters.First(f => f.Metric == MetricId.FWHM).Threshold).ToList();
                    var mE = chartE.Model;
                    var axisA = mE.Axes.First(a => a.Key == "A");
                    double before = rFwhm.Threshold;
                    var grab = new ScreenPoint(mE.DefaultXAxis.Transform(2), axisA.Transform(before));
                    var handle = chartE.HitThreshold(grab);
                    Console.WriteLine($"Arrossegar: llindar R abans {before}, línia trobada: {handle?.Filter.Metric} de {(handle == null ? "-" : lrgb.Groups.First(g => g.Filters.Contains(handle.Filter)).Key.Filter)}");
                    if (handle?.Filter != rFwhm) exit = 1;
                    if (handle != null) {
                        chartE.BeginThresholdDrag(handle);
                        for (int dy = 5; dy <= 60; dy += 5) { chartE.DragThresholdTo(grab.Y - dy); await Task.Delay(20); }
                        chartE.EndThresholdDrag();
                    }
                    var otherAfter = lrgb.Groups.Where(g => g != rGroup).Select(g => g.Filters.First(f => f.Metric == MetricId.FWHM).Threshold).ToList();
                    Console.WriteLine($"Arrossegar: llindar R després {rFwhm.Threshold}, auto={rFwhm.AutoThreshold}, altres grups iguals={otherFwhm.SequenceEqual(otherAfter)}; {lrgb.Summary}");
                    if (!(rFwhm.Threshold > before) || rFwhm.AutoThreshold || !otherFwhm.SequenceEqual(otherAfter)) exit = 1;
                    // Lluny de qualsevol línia no s'ha d'agafar res.
                    if (chartE.HitThreshold(new ScreenPoint(mE.DefaultXAxis.Transform(2), mE.PlotArea.Top + 2)) != null &&
                        Math.Abs(axisA.Transform(rFwhm.Threshold) - (mE.PlotArea.Top + 2)) > 6) { Console.WriteLine("ERROR: línia fantasma"); exit = 1; }
                    await Task.Delay(500);
                    Save(lrgbWindow, Path.Combine(outDir, "preview_E2_after_drag.png"));

                    // Clic a la imatge #18 (ràfega de vent): ha de seleccionar-la a ella i el seu grup.
                    var lm = lrgb.CompactChart.Model;
                    var f18 = lrgb.CompactChart.HitTest(new ScreenPoint(lm.DefaultXAxis.Transform(18), lm.PlotArea.Top + 10));
                    Console.WriteLine($"Totes: clic a x=18 -> #{f18?.Number} ({f18?.Filter})");
                    if (f18?.Number != 18) exit = 1;
                    lrgb.SelectFrameFromChart(f18);
                    if (lrgb.SelectedGroup?.Key != f18.GroupKey) { Console.WriteLine("ERROR: no ha seleccionat el grup"); exit = 1; }

                    // Enviar-la a la paperera: el punt ha de desaparèixer i les altres no s'han de desplaçar.
                    await lrgb.DeleteFrameCommand.ExecuteAsync(f18);
                    await Task.Delay(800);
                    lm = lrgb.CompactChart.Model;
                    var after18 = lrgb.CompactChart.HitTest(new ScreenPoint(lm.DefaultXAxis.Transform(18), lm.PlotArea.Top + 10));
                    var after19 = lrgb.CompactChart.HitTest(new ScreenPoint(lm.DefaultXAxis.Transform(19), lm.PlotArea.Top + 10));
                    Console.WriteLine($"Després d'eliminar #18: x=18 -> #{after18?.Number}, x=19 -> #{after19?.Number}");
                    if (after18 != null || after19?.Number != 19) exit = 1;
                    Save(lrgbWindow, Path.Combine(outDir, "preview_F_all_frames_after_delete.png"));
                    lrgbWindow.Close();

                    // Escenari G: panell estret com l'HFR History (~410 x 470 px).
                    var narrow = Show(lrgb, 470, 410);
                    await Task.Delay(1200);
                    Save(narrow, Path.Combine(outDir, "preview_G_narrow.png"));
                    lrgb.ToggleFiltersCommand.Execute(null);
                    await Task.Delay(1000);
                    Save(narrow, Path.Combine(outDir, "preview_H_narrow_filters.png"));
                    narrow.Close();

                    var vm = new FrameSelectionVM(new FakeFiles(), new FakePrompt());
                    vm.ShowAllFrames = false;
                    SampleData.Seed(vm);

                    var hf = vm.Groups.First(g => g.Key.Detector == "Hocus Focus");
                    var ninaGroup = vm.Groups.First(g => g.Key.Detector == "NINA");

                    // Escenari C: mode compacte (per defecte), grup Hocus Focus: FWHM + estrelles.
                    vm.SelectedGroup = hf;
                    Console.WriteLine($"Compacte, Hocus Focus: {vm.CompactMetricA} + {vm.CompactMetricB}");
                    if (vm.CompactMetricA != MetricId.HFR) exit = 1;
                    vm.SuggestThresholdCommand.Execute(vm.CompactFilterA);
                    vm.SuggestThresholdCommand.Execute(vm.CompactFilterB);
                    vm.SelectedFrame = hf.Frames[10];
                    var window = Show(vm, 720);
                    await Task.Delay(1500);
                    Save(window, Path.Combine(outDir, "preview_C_compacte_hocusfocus.png"));
                    var target = hf.Frames.OrderBy(f => f.Number).ToList()[7];
                    var cm = vm.CompactChart.Model;
                    var chit = vm.CompactChart.HitTest(new ScreenPoint(cm.DefaultXAxis.Transform(8), cm.PlotArea.Top + 10));
                    Console.WriteLine($"Compacte: esperat #{target.Number}, obtingut #{chit?.Number}");
                    if (chit != target) exit = 1;

                    // Escenari D: mode compacte, grup del detector natiu (sense FWHM).
                    vm.FollowNewFrames = false;
                    vm.SelectedGroup = ninaGroup;
                    Console.WriteLine($"Compacte, NINA: {vm.CompactMetricA} + {vm.CompactMetricB}");
                    if (vm.CompactMetricA != MetricId.HFR) exit = 1;
                    vm.SuggestThresholdCommand.Execute(vm.CompactFilterA);
                    vm.SelectedFrame = null;
                    await Task.Delay(1200);
                    Save(window, Path.Combine(outDir, "preview_D_compacte_nina.png"));

                    // Escenari A: mode avançat, grup Hocus Focus, tipus de gràfic variats, filtres actius.
                    vm.IsAdvanced = true;
                    window.Height = 1250;
                    vm.SelectedGroup = hf;
                    vm.SuggestThresholdCommand.Execute(hf.Filters.First(f => f.Metric == MetricId.FWHM));
                    vm.SuggestThresholdCommand.Execute(hf.Filters.First(f => f.Metric == MetricId.Eccentricity));
                    vm.Charts[1].Kind = ChartKind.Line;
                    vm.Charts[2].Kind = ChartKind.Scatter;
                    vm.Charts[2].XMetric = MetricId.FWHM;
                    vm.Charts[3].Kind = ChartKind.Radar;
                    vm.FramesExpanded = true;
                    vm.SelectedFrame = hf.Frames[10];
                    await Task.Delay(1500);
                    Save(window, Path.Combine(outDir, "preview_A_hocusfocus.png"));
                    exit |= CheckHits(vm);

                    // Mode avançat: arrossegar el llindar del gràfic FWHM (línia, un sol eix).
                    var fwhmChart = vm.Charts[1];
                    var fwhmFilter = hf.Filters.First(f => f.Metric == MetricId.FWHM);
                    var fm = fwhmChart.Model;
                    var fGrab = new ScreenPoint((fm.PlotArea.Left + fm.PlotArea.Right) / 2, fm.DefaultYAxis.Transform(fwhmFilter.Threshold));
                    var fHandle = fwhmChart.HitThreshold(fGrab);
                    double fBefore = fwhmFilter.Threshold;
                    if (fHandle != null) {
                        fwhmChart.BeginThresholdDrag(fHandle);
                        fwhmChart.DragThresholdTo(fGrab.Y + 30);
                        fwhmChart.EndThresholdDrag();
                    }
                    Console.WriteLine($"Avançat: llindar FWHM {fBefore} -> {fwhmFilter.Threshold} (línia trobada: {fHandle != null})");
                    if (fHandle == null || !(fwhmFilter.Threshold < fBefore)) exit = 1;

                    // Escenari B: grup NINA (sense FWHM ni excentricitat), tot barres, filtre d'HFR.
                    vm.SelectedGroup = ninaGroup;
                    vm.Charts[1].Kind = ChartKind.Bars;
                    vm.Charts[2].Kind = ChartKind.Bars;
                    vm.Charts[3].Kind = ChartKind.Bars;
                    vm.FramesExpanded = false;
                    vm.SelectedFrame = null;
                    await Task.Delay(1200);
                    Save(window, Path.Combine(outDir, "preview_B_nina.png"));

                    Console.WriteLine(vm.Summary);
                    window.Close();
                } catch (Exception ex) {
                    Console.WriteLine(ex);
                    exit = 2;
                } finally {
                    app.Shutdown(exit);
                }
            };
            app.Run();
            return exit;
        }

        /// <summary>Rodeta, arrossegar i clic amb zoom, amb esdeveniments de la vista; el zoom es conserva quan arriben imatges.</summary>
        private static async Task<int> CheckZoom(string outDir) {
            int errors = 0;
            void Check(bool ok, string what) { if (!ok) { Console.WriteLine("ERROR: zoom: " + what); errors = 1; } }
            var prompt = new FakePrompt();
            var vm = new FrameSelectionVM(new FakeFiles(), prompt);
            SampleData.SeedSingle(vm);
            vm.AddAutofocus(vm.AllFrames[0].Timestamp.AddMinutes(-5));   // marge a l'esquerra de la imatge 1
            var window = Show(vm, 380, 400);
            await Task.Delay(800);
            var chart = vm.CompactChart;
            OxyPlot.Axes.Axis X() => chart.Model.DefaultXAxis;
            X().GetTickValues(out var labels, out _, out _);
            Check(X().ActualMinimum <= 0.01 && labels[0] == 1, "graduacions " + string.Join(" ", labels));
            double lo0 = X().ActualMinimum, hi0 = X().ActualMaximum;
            Check(!chart.IsZoomed, "comença ampliat");

            // La rodeta, com a esdeveniment de WPF sobre el PlotView (el punter real és fora: compta com la vora).
            var pv = (UIElement)chart.Model.PlotView;
            var wheel = new System.Windows.Input.MouseWheelEventArgs(System.Windows.Input.Mouse.PrimaryDevice, Environment.TickCount, 120) { RoutedEvent = UIElement.PreviewMouseWheelEvent };
            pv.RaiseEvent(wheel);
            Check(wheel.Handled && chart.IsZoomed, "la rodeta no arriba al gràfic");
            chart.ZoomAt(new ScreenPoint(0, 0), -50);
            Check(!chart.IsZoomed, "allunyar del tot");

            var at = new ScreenPoint(X().Transform(20), chart.Model.PlotArea.Center.Y);
            await Task.Delay(100);
            for (int i = 0; i < 5; i++) { chart.ZoomAt(at, 1); await Task.Delay(50); }
            Check(Math.Abs(X().InverseTransform(at.X) - 20) < 0.05, $"el punt sota el punter s'ha mogut: {X().InverseTransform(at.X)}");
            Check(X().ActualMaximum - X().ActualMinimum < (hi0 - lo0) * 0.4, "no ha ampliat");
            Check(chart.HitTest(at)?.Number == 20, "clic amb zoom");
            Save(window, Path.Combine(outDir, "preview_R_zoom.png"));

            // Un redibuix (selecció, imatge nova) conserva el tram.
            double lo = X().ActualMinimum, hi = X().ActualMaximum;
            var model = chart.Model;
            vm.SelectedFrame = vm.AllFrames[19];
            await Task.Delay(200);
            Check(chart.Model != model && Math.Abs(X().ActualMinimum - lo) < 1e-6 && Math.Abs(X().ActualMaximum - hi) < 1e-6, "el redibuix perd el zoom");

            // Desplaçar cap al final: s'atura a la vora i després segueix les imatges noves.
            chart.BeginPan(200);
            chart.PanTo(150);
            await Task.Delay(100);
            Check(X().ActualMinimum > lo + 0.5, "desplaçar");
            chart.PanTo(-5000);
            await Task.Delay(100);
            Check(Math.Abs(X().ActualMaximum - hi0) < 0.01 && Math.Abs(X().ActualMaximum - X().ActualMinimum - (hi - lo)) < 0.01, "vora dreta");
            var last = vm.AllFrames[^1];
            var next = new FrameRecord { Number = last.Number + 1, Timestamp = last.Timestamp.AddMinutes(3), ImageType = last.ImageType, Filter = last.Filter, ExposureSeconds = last.ExposureSeconds,
                Gain = last.Gain, Offset = last.Offset, Binning = last.Binning, Detector = last.Detector, FilePath = last.FilePath };
            next.SetMetric(MetricId.HFR, last.Get(MetricId.HFR));
            next.SetMetric(MetricId.Stars, last.Get(MetricId.Stars));
            vm.AddFrame(next);
            await Task.Delay(200);
            Check(chart.IsZoomed && X().ActualMaximum >= next.Number && X().ActualMinimum > 1, "no segueix la imatge nova");

            // Un punt que queda just fora del tram visible no s'ha de poder descartar.
            int hidden = (int)Math.Floor(X().ActualMinimum);
            var hf = vm.AllFrames.First(f => f.Number == hidden);
            var edge = new ScreenPoint(X().Transform(hidden), chart.Model.Axes.First(a => a.Key == "A").Transform(hf.Get(MetricId.HFR).Value));
            Check(chart.HitPoint(edge) != hf, "es pot clicar un punt amagat");

            for (int i = 0; i < 30; i++) chart.ZoomAt(at, 1);
            await Task.Delay(100);
            X().GetTickValues(out var close, out _, out _);
            Check(X().ActualMaximum - X().ActualMinimum >= 4.99 && close.All(v => Math.Abs(v - Math.Round(v)) < 1e-6), "zoom màxim");
            for (int i = 0; i < 30; i++) chart.ZoomAt(at, -1);
            await Task.Delay(100);
            Check(!chart.IsZoomed && Math.Abs(X().ActualMinimum - lo0) < 0.1, "tornar a veure-ho tot");

            vm.ShowInfoCommand.Execute(vm.AllFrames[4]);
            Check(prompt.LastInfo?.Contains("HFR") == true && prompt.LastInfo.StartsWith("#5"), "Show info");
            if (errors == 0) Console.WriteLine("Zoom correcte. Show info:\n" + prompt.LastInfo);
            window.Close();
            return errors;
        }

        private static Window Show(FrameSelectionVM vm, double height, double width = 1600) {
            var window = new Window {
                Width = width,
                Height = height,
                Left = -20000,
                Top = 0,
                WindowStartupLocation = WindowStartupLocation.Manual,
                ShowActivated = false,
                ShowInTaskbar = false,
                Background = new SolidColorBrush(Color.FromRgb(0x20, 0x22, 0x2C)),
                Foreground = new SolidColorBrush(Color.FromRgb(0xDD, 0xDD, 0xDD)),
                Content = new FrameSelectionView { DataContext = vm },
            };
            window.Show();
            return window;
        }

        private static void Save(Window window, string path) {
            var content = (FrameworkElement)window.Content;
            content.UpdateLayout();
            var bmp = new RenderTargetBitmap((int)content.ActualWidth, (int)content.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            var bg = new DrawingVisual();
            using (var dc = bg.RenderOpen()) dc.DrawRectangle(window.Background, null, new Rect(0, 0, content.ActualWidth, content.ActualHeight));
            bmp.Render(bg);
            bmp.Render(content);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(bmp));
            using var fs = File.Create(path);
            enc.Save(fs);
            Console.WriteLine("Desat: " + path);
        }

        /// <summary>Comprova que un clic al centre d'una barra o d'un punt retorna la imatge correcta.</summary>
        private static int CheckHits(FrameSelectionVM vm) {
            int errors = 0;
            var bars = vm.Charts[0];
            var frames = vm.SelectedGroup.Frames.OrderBy(f => f.Number).ToList();
            var target = frames[7];
            var m = bars.Model;
            double x = m.DefaultXAxis.Transform(8);
            double y = m.PlotArea.Bottom - 5;
            var hit = bars.HitTest(new ScreenPoint(x, y));
            Console.WriteLine($"Barres: esperat #{target.Number}, obtingut #{hit?.Number}");
            if (hit != target) errors = 1;

            var scatter = vm.Charts[2];
            var sm = scatter.Model;
            var sp = sm.Series.OfType<OxyPlot.Series.ScatterSeries>().SelectMany(s => s.Points).First(p => p.Tag == target);
            var screen = sm.DefaultXAxis.Transform(sp.X, sp.Y, sm.DefaultYAxis);
            hit = scatter.HitTest(screen);
            Console.WriteLine($"Dispersió: esperat #{target.Number}, obtingut #{hit?.Number}");
            if (hit != target) errors = 1;

            var radar = vm.Charts[3];
            var rm = radar.Model;
            var rp = rm.Series.OfType<OxyPlot.Series.ScatterSeries>().SelectMany(s => s.Points).First(p => p.Tag == target);
            var magnitude = rm.Axes.OfType<OxyPlot.Axes.MagnitudeAxis>().First();
            var angle = rm.Axes.OfType<OxyPlot.Axes.AngleAxis>().First();
            var rscreen = magnitude.Transform(rp.X, rp.Y, angle);
            hit = radar.HitTest(rscreen);
            Console.WriteLine($"Aranya: esperat #{target.Number}, obtingut #{hit?.Number}");
            if (hit != target) errors = 1;
            return errors;
        }

        private sealed class FakeFiles : IFrameFileActions {
            public int FailNumber { get; init; }

            public async Task<string> MoveToDiscardAsync(FrameRecord frame) {
                await Task.Delay(5);   // com a la realitat, el fitxer es mou fora del fil de la UI
                return frame.Number == FailNumber ? null : frame.FilePath + ".descartat";
            }
            public Task<bool> DeleteAsync(FrameRecord frame) => Task.FromResult(true);
            public void RevealInExplorer(FrameRecord frame) { }
        }

        private sealed class FakePrompt : IUserPrompt {
            public bool Confirm(string title, string message) => true;
            public int Warnings { get; private set; }
            public string LastInfo { get; private set; }

            public void Info(string title, string message) => LastInfo = title + "\n" + message;

            public void Warn(string title, string message) {
                Warnings++;
                Console.WriteLine("AVÍS: " + message);
            }
        }
    }
}
