using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using ImageInsight.Core;
using OxyPlot;
using OxyPlot.Annotations;
using OxyPlot.Axes;
using OxyPlot.Legends;
using OxyPlot.Series;

namespace ImageInsight.UI {

    public enum ChartKind {
        Bars,
        Line,
        Scatter,
        Radar
    }

    public sealed record ChartKindOption(ChartKind Value, string Label);

    /// <summary>
    /// Un gràfic configurable de la graella. Es redibuixa sencer cada vegada (sessions de centenars d'imatges, cost menyspreable).
    /// </summary>
    public sealed class ChartPanelVM : ObservableObject {
        private const string HitSeriesTag = "frames";
        private const double HitRadius = 14;

        // Línies i punts fins, com a l'HFR History. Els valors fora d'escala i la imatge seleccionada, una mica més grans.
        private const double PointSize = 2;
        private const double BigPointSize = 3.5;
        private const double AxisFontSize = 13;

        private MetricId metric;
        private ChartKind kind;
        private MetricId xMetric = MetricId.HFR;
        private PlotModel model = new();
        private List<FrameRecord> ordered = new();

        public ChartPanelVM(MetricId metric, ChartKind kind) {
            this.metric = metric;
            this.kind = kind;
        }

        /// <summary>L'usuari ha canviat la mètrica o el tipus: cal redibuixar.</summary>
        public event EventHandler ConfigurationChanged;

        public static IReadOnlyList<MetricInfo> MetricOptions => Metrics.All;

        public static IReadOnlyList<ChartKindOption> KindOptions => new[] {
            new ChartKindOption(ChartKind.Bars, Loc.Get("Chart_Bars")),
            new ChartKindOption(ChartKind.Line, Loc.Get("Chart_Line")),
            new ChartKindOption(ChartKind.Scatter, Loc.Get("Chart_Scatter")),
            new ChartKindOption(ChartKind.Radar, Loc.Get("Chart_Radar")),
        };

        public MetricId Metric {
            get => metric;
            set { if (SetProperty(ref metric, value)) { OnPropertyChanged(nameof(Title)); ConfigurationChanged?.Invoke(this, EventArgs.Empty); } }
        }

        public ChartKind Kind {
            get => kind;
            set { if (SetProperty(ref kind, value)) { OnPropertyChanged(nameof(IsScatter)); ConfigurationChanged?.Invoke(this, EventArgs.Empty); } }
        }

        /// <summary>Mètrica de l'eix X en el gràfic de dispersió.</summary>
        public MetricId XMetric {
            get => xMetric;
            set { if (SetProperty(ref xMetric, value)) ConfigurationChanged?.Invoke(this, EventArgs.Empty); }
        }

        /// <summary>
        /// Segona mètrica (eix dret) del gràfic de línies de dues mètriques del mode compacte.
        /// Només s'usa amb <see cref="ChartKind.Line"/>.
        /// </summary>
        public MetricId? SecondMetric {
            get => secondMetric;
            set { if (SetProperty(ref secondMetric, value)) ConfigurationChanged?.Invoke(this, EventArgs.Empty); }
        }

        private MetricId? secondMetric;
        private bool allFramesMode;
        private List<double> autofocusX = new();

        /// <summary>Hora de cada autofocus de la sessió (llista compartida amb el ViewModel del panell).</summary>
        public IReadOnlyList<DateTime> AutofocusTimes { get; init; } = Array.Empty<DateTime>();

        /// <summary>
        /// Vista "totes les imatges" del mode compacte (com l'HFR History): totes les imatges de la sessió en ordre,
        /// cadascuna avaluada amb els filtres del seu grup.
        /// </summary>
        public void RenderAll(IEnumerable<FrameRecord> frames, Func<FrameRecord, RejectionFilter> filterA,
                              Func<FrameRecord, RejectionFilter> filterB, FrameRecord selected, ChartTheme theme) {
            allFramesMode = true;
            Prepare(frames);
            var pm = NewModel(theme);
            if (SecondMetric.HasValue) BuildDual(pm, theme, selected, filterA, filterB);
            Model = pm;
        }

        private bool IsDual => Kind == ChartKind.Line && SecondMetric.HasValue;

        public bool IsScatter => Kind == ChartKind.Scatter;

        public string Title => Metrics.Get(Metric).Label;

        /// <summary>La vista que mostra ara el gràfic (la gestiona <see cref="FrameSelectionView"/>).</summary>
        internal object View { get; set; }

        public PlotModel Model { get => model; private set => SetProperty(ref model, value); }

        // ---------------------------------------------------------------- dibuix

        public void Render(IEnumerable<FrameRecord> frames, RejectionFilter filter, FrameRecord selected, ChartTheme theme,
                           RejectionFilter secondFilter = null) {
            allFramesMode = false;
            Prepare(frames);
            var info = Metrics.Get(Metric);
            var pm = NewModel(theme);

            if (IsDual) {
                BuildDual(pm, theme, selected, _ => filter, _ => secondFilter);
                Model = pm;
                return;
            }

            var withValue = ordered.Where(f => f.Get(Metric).HasValue).ToList();
            if (withValue.Count == 0) {
                ShowMessage(pm, theme, Loc.Format("Chart_NoData", info.Name));
                Model = pm;
                return;
            }

            var activeValues = SelectionEngine.ActiveValues(ordered, Metric);
            if (activeValues.Count == 0) activeValues = withValue.Select(f => f.Get(Metric).Value).ToList();
            double median = RobustStats.Median(activeValues);
            double threshold = filter?.ActiveThreshold ?? double.NaN;
            var (min, max) = RobustRange(activeValues, median, threshold);
            ApplyFrozenRange("Y", ref min, ref max);
            if (!double.IsNaN(threshold) && Kind != ChartKind.Radar) handles.Add(new ThresholdHandle(filter, null, double.NaN, double.NaN));

            switch (Kind) {
                case ChartKind.Bars:
                    BuildBars(pm, theme, info, selected, median, threshold, min, max);
                    break;
                case ChartKind.Line:
                    BuildLine(pm, theme, info, selected, median, threshold, min, max);
                    break;
                case ChartKind.Scatter:
                    BuildScatter(pm, theme, info, selected, median, threshold, min, max);
                    break;
                case ChartKind.Radar:
                    BuildRadar(pm, theme, info, selected, median, threshold, min, max);
                    break;
            }
            if (Kind is ChartKind.Bars or ChartKind.Line) AddTrend(pm, null, theme.Threshold, _ => filter, GroupRuns(), min, max);
            Model = pm;
        }

        private void Prepare(IEnumerable<FrameRecord> frames) {
            handles.Clear();
            bandLabels.Clear();
            var all = frames.OrderBy(f => f.Number).ToList();
            ordered = all.Where(f => f.IsOnDisk).ToList();
            // En passar a un altre grup o a la vista de totes les imatges, el tram ampliat ja no vol dir res.
            object scope = allFramesMode ? "all" : all.FirstOrDefault()?.GroupKey;
            if (!Equals(scope, zoomScope)) zoom = null;
            zoomScope = scope;
            // Cada autofocus va entre l'última imatge començada abans i la següent (0,5 si va ser abans de la primera).
            autofocusX = ordered.Count == 0 ? new() : AutofocusTimes
                .Select(t => all.LastOrDefault(f => f.Timestamp <= t))
                .Select(f => f == null ? 0.5 : XOf(f) + 0.5)
                .Distinct().ToList();
        }

        /// <summary>
        /// Rang de l'eix robust: mediana ± 6·σ(MAD), sense sortir del rang real de les dades i cobrint com a mínim
        /// els percentils 10–90. Un outlier (núvol, error de guiatge) no aixafa la resta: es dibuixa retallat i marcat.
        /// </summary>
        private static (double min, double max) RobustRange(List<double> values, double median, params double[] thresholds) {
            double sigma = RobustStats.SigmaMad(values);
            if (!(sigma > 0)) sigma = Math.Max(Math.Abs(median) * 0.05, 1e-6);
            double lo = Math.Max(values.Min(), median - 6 * sigma);
            double hi = Math.Min(values.Max(), median + 6 * sigma);
            lo = Math.Min(lo, RobustStats.Percentile(values, 10));
            hi = Math.Max(hi, RobustStats.Percentile(values, 90));
            lo = Math.Min(lo, median);
            hi = Math.Max(hi, median);
            foreach (var threshold in thresholds.Where(t => !double.IsNaN(t))) { lo = Math.Min(lo, threshold); hi = Math.Max(hi, threshold); }
            double span = hi - lo;
            if (!(span > 0)) span = Math.Max(Math.Abs(hi) * 0.1, 1e-6);
            return (lo - span * 0.12, hi + span * 0.12);
        }

        /// <summary>
        /// Posició a l'eix X: número de sessió a la vista "totes les imatges", número dins el grup a la resta.
        /// És fix: eliminar una imatge no desplaça les altres.
        /// </summary>
        private double XOf(FrameRecord f) => allFramesMode ? f.Number : f.GroupIndex;

        private (double lo, double hi) XRange() {
            if (ordered.Count == 0) return (0.5, 100.5);
            double lo = XOf(ordered[0]) - 0.5, hi = XOf(ordered[^1]) + 0.5;
            // Una mica més de marge si hi ha un autofocus just a la vora: si no, la marca quedaria tallada.
            double margin = Math.Max(0.5, (hi - lo) * 0.025);
            if (autofocusX.Any(x => x <= lo)) lo -= margin;
            if (autofocusX.Any(x => x >= hi)) hi += margin;
            return (lo, hi);
        }

        /// <summary>Eix X amb el número d'imatge: només enters, encara que n'hi hagi molt poques, i sempre a partir de l'1.</summary>
        private LinearAxis FrameAxis(ChartTheme t) {
            var (lo, hi) = ViewRange();
            return new FrameNumberAxis {
                Position = AxisPosition.Bottom,
                Minimum = lo,
                Maximum = hi,
                TextColor = t.Text,
                AxislineColor = t.Grid,
                TicklineColor = t.Grid,
                IsZoomEnabled = false,
                IsPanEnabled = false,
                FontSize = AxisFontSize,
                MinimumMajorStep = 1,
                MinimumMinorStep = 1,
            };
        }

        /// <summary>La imatge 0 no existeix: les graduacions comencen a l'1 (1, 20, 40...), encara que l'eix tingui marge a l'esquerra.</summary>
        private sealed class FrameNumberAxis : LinearAxis {
            public override void GetTickValues(out IList<double> labels, out IList<double> major, out IList<double> minor) {
                base.GetTickValues(out labels, out major, out minor);
                labels = FromOne(labels);
                major = FromOne(major);
                minor = minor.Where(v => v > 0.5).ToList();
            }

            private List<double> FromOne(IList<double> values) {
                var result = values.Where(v => v > 0.5).ToList();
                bool visible = ActualMinimum <= 1 && ActualMaximum >= 1;
                if (visible && (result.Count == 0 || result[0] - 1 >= ActualMajorStep * 0.5)) result.Insert(0, 1);
                return result;
            }
        }

        // ---------------------------------------------------------------- zoom horitzontal

        private const double MinZoomFrames = 5;
        private (double lo, double hi)? zoom;
        private bool zoomAtEnd;
        private object zoomScope;
        private (double lo, double hi, double x) panStart;
        private readonly List<(TextAnnotation label, double x0, double x1)> bandLabels = new();

        /// <summary>Es veu només una part de les imatges.</summary>
        public bool IsZoomed => zoom.HasValue;

        /// <summary>El zoom és sobre el número d'imatge: no n'hi ha a la dispersió ni a l'aranya.</summary>
        private bool CanZoom => Kind is ChartKind.Bars or ChartKind.Line && ordered.Count > 0 && Model?.DefaultXAxis is FrameNumberAxis;

        /// <summary>
        /// Tram d'imatges visible. El zoom es conserva quan arriben imatges noves; si es veia el final, continua veient-se.
        /// </summary>
        private (double lo, double hi) ViewRange() {
            var full = XRange();
            if (zoom is not { } z) return full;
            double width = z.hi - z.lo;
            if (width >= full.hi - full.lo) { zoom = null; return full; }
            double lo = zoomAtEnd ? full.hi - width : Clamp(z.lo, full.lo, full.hi - width);
            zoom = (lo, lo + width);
            return zoom.Value;
        }

        /// <summary>Rodeta: apropa (steps &gt; 0) o allunya al voltant del punter. Allunyant del tot es torna a veure tota la sessió.</summary>
        public bool ZoomAt(ScreenPoint p, double steps) {
            if (!CanZoom) return false;
            var axis = Model.DefaultXAxis;
            var full = XRange();
            var (lo, hi) = ViewRange();
            double x = Clamp(axis.InverseTransform(p.X), lo, hi);
            double width = Math.Max((hi - lo) * Math.Pow(0.8, steps), Math.Min(MinZoomFrames, full.hi - full.lo));
            SetView(x - (x - lo) / (hi - lo) * width, width);
            return true;
        }

        public void BeginPan(double screenX) {
            var (lo, hi) = ViewRange();
            panStart = (lo, hi, screenX);
        }

        /// <summary>Arrossegar amb el zoom posat: desplaça el tram visible.</summary>
        public void PanTo(double screenX) {
            if (!CanZoom || !IsZoomed || !(Model.PlotArea.Width > 0)) return;
            double width = panStart.hi - panStart.lo;
            SetView(panStart.lo - (screenX - panStart.x) * width / Model.PlotArea.Width, width);
        }

        /// <summary>Canvia el tram visible sense refer el gràfic: només es mou l'eix.</summary>
        private void SetView(double lo, double width) {
            var full = XRange();
            lo = Clamp(lo, full.lo, Math.Max(full.lo, full.hi - width));
            zoom = (lo, lo + width);
            zoomAtEnd = lo + width >= full.hi - 1e-6;
            var view = ViewRange();
            Model.DefaultXAxis.Minimum = view.lo;
            Model.DefaultXAxis.Maximum = view.hi;
            PlaceBandLabels();
            Model.InvalidatePlot(false);
        }

        /// <summary>El nom del filtre, al mig de la part visible de la seva franja.</summary>
        private void PlaceBandLabels() {
            var (lo, hi) = ViewRange();
            foreach (var (label, x0, x1) in bandLabels) {
                double a = Math.Max(x0, lo), b = Math.Min(x1, hi);
                label.TextPosition = new DataPoint(a < b ? (a + b) / 2 : (x0 + x1) / 2, label.TextPosition.Y);
            }
        }

        private static OxyColor ColorFor(FrameRecord f, FrameRecord selected, ChartTheme t, OxyColor accepted) {
            if (ReferenceEquals(f, selected)) return t.Selected;
            if (f.Status == FrameStatus.Disabled) return t.Disabled;
            return f.SimRejected ? t.Rejected : accepted;
        }

        private static void ShowMessage(PlotModel pm, ChartTheme t, string text) {
            pm.Title = text;
            pm.TitleFontSize = 12;
            pm.TitleFontWeight = FontWeights.Normal;
            pm.TitleColor = OxyColor.FromAColor(150, t.Text);
        }

        private static PlotModel NewModel(ChartTheme t) => new() {
            Background = OxyColors.Transparent,
            PlotAreaBorderThickness = new OxyThickness(0),
            TextColor = t.Text,
            Padding = new OxyThickness(4, 6, 10, 4),
            IsLegendVisible = false,
        };

        private static LinearAxis Axis(AxisPosition pos, ChartTheme t, double? min = null, double? max = null, string title = null) => new() {
            Position = pos,
            Minimum = min ?? double.NaN,
            Maximum = max ?? double.NaN,
            Title = title,
            TextColor = t.Text,
            TitleColor = t.Text,
            AxislineColor = t.Grid,
            TicklineColor = t.Grid,
            MajorGridlineStyle = pos == AxisPosition.Left ? LineStyle.Solid : LineStyle.None,
            MajorGridlineColor = t.Grid,
            IsZoomEnabled = false,
            IsPanEnabled = false,
            FontSize = AxisFontSize,
        };

        /// <summary>Afegeix un punt a la sèrie del seu color; OxyPlot dibuixa cada sèrie d'un sol cop.</summary>
        private static void AddPoint(Dictionary<OxyColor, ScatterSeries> byColor, OxyColor color, MarkerType marker, double size,
                                     FrameRecord f, double x, double y, double pointSize = double.NaN) {
            if (!byColor.TryGetValue(color, out var s)) byColor[color] = s = NewHitSeries(marker, size, color);
            s.Points.Add(new ScatterPoint(x, y, pointSize, double.NaN, f));
        }

        private static ScatterSeries NewHitSeries(MarkerType marker, double size, OxyColor fill) => new() {
            Tag = HitSeriesTag,
            MarkerType = marker,
            MarkerSize = size,
            MarkerFill = fill,
            MarkerStroke = OxyColors.Undefined,
            TrackerFormatString = "{Tag}",
        };

        private const string OverlayKey = "overlay";

        /// <summary>Eix invisible de 0 (baix) a 1 (dalt) de tot el gràfic, per a les marques que no depenen de cap mètrica.</summary>
        private static void AddOverlayAxis(PlotModel pm) => pm.Axes.Add(new LinearAxis {
            Key = OverlayKey,
            Position = AxisPosition.Left,
            Minimum = 0,
            Maximum = 1,
            IsAxisVisible = false,
            IsZoomEnabled = false,
            IsPanEnabled = false,
        });

        /// <summary>Un triangle a la base del gràfic per cada autofocus, com a l'HFR History.</summary>
        private void AddAutofocusMarks(PlotModel pm, ChartTheme t) {
            var marks = new ScatterSeries {
                Title = "Autofocus",
                YAxisKey = OverlayKey,
                MarkerType = MarkerType.Triangle,
                MarkerSize = 3.5,
                MarkerFill = t.Text,
                TrackerFormatString = "Autofocus",
            };
            foreach (double x in autofocusX) marks.Points.Add(new ScatterPoint(x, 0.025));
            pm.Series.Add(marks);
        }

        /// <summary>Marc i llegenda a dalt, com a l'HFR History: primera mètrica, autofocus i segona mètrica.</summary>
        private void AddLegendAndMarks(PlotModel pm, ChartTheme t) {
            LineSeries Entry(MetricId id, OxyColor color) => new() {
                YAxisKey = OverlayKey,
                Title = Metrics.Get(id).Label,
                Color = color,
                StrokeThickness = 1,
                MarkerType = MarkerType.Circle,
                MarkerSize = PointSize,
                MarkerFill = color,
            };
            pm.PlotAreaBorderThickness = new OxyThickness(1);
            pm.PlotAreaBorderColor = t.Grid;
            pm.IsLegendVisible = true;
            pm.Legends.Add(new Legend {
                LegendPlacement = LegendPlacement.Outside,
                LegendPosition = LegendPosition.TopLeft,
                LegendOrientation = LegendOrientation.Horizontal,
                LegendTextColor = t.Text,
                LegendFontSize = 12,
                LegendPadding = 2,
                LegendMargin = 2,
                LegendItemSpacing = 10,
                LegendSymbolLength = 14,
                LegendSymbolMargin = 3,
            });
            AddOverlayAxis(pm);
            pm.Series.Add(Entry(Metric, t.SeriesA));
            AddAutofocusMarks(pm, t);
            pm.Series.Add(Entry(SecondMetric.Value, t.SeriesB));
        }

        private static double Clamp(double v, double min, double max) => Math.Min(Math.Max(v, min), max);

        private void AddReferenceLines(PlotModel pm, ChartTheme t, MetricInfo info, double median, double threshold) {
            pm.Annotations.Add(new LineAnnotation {
                Type = LineAnnotationType.Horizontal,
                Y = median,
                Color = t.Median,
                LineStyle = LineStyle.Dash,
                StrokeThickness = 1.2,
                Text = info.FormatValue(median),
                TextColor = t.Median,
                FontSize = 10,
                TextLinePosition = 0,
                TextHorizontalAlignment = HorizontalAlignment.Left,
                Layer = AnnotationLayer.AboveSeries,
            });
            if (!double.IsNaN(threshold)) {
                pm.Annotations.Add(new LineAnnotation {
                    Type = LineAnnotationType.Horizontal,
                    Y = threshold,
                    Color = t.Threshold,
                    LineStyle = LineStyle.Solid,
                    StrokeThickness = 1.2,
                    Text = Loc.Format("Chart_Threshold", info.FormatValue(threshold)),
                    TextColor = t.Threshold,
                    FontSize = 10,
                    TextLinePosition = 1,
                    TextHorizontalAlignment = HorizontalAlignment.Right,
                    Layer = AnnotationLayer.AboveSeries,
                });
            }
        }

        private void BuildBars(PlotModel pm, ChartTheme t, MetricInfo info, FrameRecord selected, double median, double threshold, double min, double max) {
            pm.Axes.Add(FrameAxis(t));
            pm.Axes.Add(Axis(AxisPosition.Left, t, min, max));

            var bars = new RectangleBarSeries { StrokeThickness = 0, TrackerFormatString = "" };
            var hits = NewHitSeries(MarkerType.None, 0, OxyColors.Transparent);
            var outliers = NewHitSeries(MarkerType.Triangle, 5, t.Rejected);

            foreach (var f in ordered) {
                var v = f.Get(Metric);
                if (!v.HasValue) continue;
                double x = XOf(f);
                double y = Clamp(v.Value, min, max);
                bars.Items.Add(new RectangleBarItem(x - 0.38, min, x + 0.38, y) { Color = ColorFor(f, selected, t, t.Accepted) });
                hits.Points.Add(new ScatterPoint(x, y, double.NaN, double.NaN, f));
                if (v.Value > max || v.Value < min) {
                    outliers.Points.Add(new ScatterPoint(x, v.Value > max ? max : min, double.NaN, double.NaN, f));
                }
            }
            pm.Series.Add(bars);
            pm.Series.Add(hits);
            pm.Series.Add(outliers);
            AddReferenceLines(pm, t, info, median, threshold);
            AddOverlayAxis(pm);
            AddAutofocusMarks(pm, t);
        }

        private void BuildLine(PlotModel pm, ChartTheme t, MetricInfo info, FrameRecord selected, double median, double threshold, double min, double max) {
            pm.Axes.Add(FrameAxis(t));
            pm.Axes.Add(Axis(AxisPosition.Left, t, min, max));

            var line = new LineSeries { Color = t.Line, StrokeThickness = 1, TrackerFormatString = "" };
            var groups = new Dictionary<OxyColor, ScatterSeries>();
            foreach (var f in ordered) {
                var v = f.Get(Metric);
                if (!v.HasValue) continue;
                double x = XOf(f);
                bool outlier = v.Value > max || v.Value < min;
                double y = Clamp(v.Value, min, max);
                line.Points.Add(new DataPoint(x, y));
                AddPoint(groups, ColorFor(f, selected, t, t.Accepted), MarkerType.Circle, PointSize, f, x, y,
                    outlier || ReferenceEquals(f, selected) ? BigPointSize : double.NaN);
            }
            pm.Series.Add(line);
            foreach (var s in groups.Values) pm.Series.Add(s);
            AddReferenceLines(pm, t, info, median, threshold);
            AddOverlayAxis(pm);
            AddAutofocusMarks(pm, t);
        }

        private void BuildScatter(PlotModel pm, ChartTheme t, MetricInfo info, FrameRecord selected, double median, double threshold, double min, double max) {
            var xInfo = Metrics.Get(XMetric);
            var pairs = ordered.Where(f => f.Get(Metric).HasValue && f.Get(XMetric).HasValue).ToList();
            if (pairs.Count == 0) {
                ShowMessage(pm, t, Loc.Format("Chart_NoData", xInfo.Name));
                return;
            }
            var xValues = SelectionEngine.ActiveValues(pairs, XMetric);
            if (xValues.Count == 0) xValues = pairs.Select(f => f.Get(XMetric).Value).ToList();
            double xMedian = RobustStats.Median(xValues);
            var (xMin, xMax) = RobustRange(xValues, xMedian, double.NaN);

            pm.Axes.Add(Axis(AxisPosition.Bottom, t, xMin, xMax, xInfo.Label));
            pm.Axes.Add(Axis(AxisPosition.Left, t, min, max));

            var groups = new Dictionary<OxyColor, ScatterSeries>();
            foreach (var f in pairs) {
                AddPoint(groups, ColorFor(f, selected, t, t.Accepted), MarkerType.Circle, 4, f,
                    Clamp(f.Get(XMetric).Value, xMin, xMax), Clamp(f.Get(Metric).Value, min, max));
            }
            foreach (var s in groups.Values) pm.Series.Add(s);

            AddReferenceLines(pm, t, info, median, threshold);
            pm.Annotations.Add(new LineAnnotation {
                Type = LineAnnotationType.Vertical,
                X = xMedian,
                Color = OxyColor.FromAColor(120, t.Median),
                LineStyle = LineStyle.Dash,
                StrokeThickness = 1,
            });
        }

        private void BuildRadar(PlotModel pm, ChartTheme t, MetricInfo info, FrameRecord selected, double median, double threshold, double min, double max) {
            pm.PlotType = PlotType.Polar;
            pm.PlotMargins = new OxyThickness(2);
            pm.Padding = new OxyThickness(2);
            int n = Math.Max(ordered.Count, 1);
            double step = 360.0 / n;

            pm.Axes.Add(new AngleAxis {
                Minimum = 0,
                Maximum = 360,
                MajorStep = 45,
                MinorStep = 45,
                StartAngle = 90,
                EndAngle = 450,
                MajorGridlineStyle = LineStyle.Solid,
                MajorGridlineColor = t.Grid,
                TextColor = OxyColors.Transparent,
                TicklineColor = OxyColors.Transparent,
                AxislineColor = OxyColors.Transparent,
                IsZoomEnabled = false,
                IsPanEnabled = false,
            });
            pm.Axes.Add(new MagnitudeAxis {
                Minimum = min,
                Maximum = max,
                MajorGridlineStyle = LineStyle.Solid,
                MajorGridlineColor = t.Grid,
                TextColor = t.Text,
                TicklineColor = t.Grid,
                AxislineColor = t.Grid,
                FontSize = 9,
                IsZoomEnabled = false,
                IsPanEnabled = false,
            });

            // A la vista polar d'OxyPlot, X és el radi (magnitud) i Y l'angle.
            var polygon = new LineSeries { Color = t.Line, StrokeThickness = 1.2, TrackerFormatString = "" };
            var groups = new Dictionary<OxyColor, ScatterSeries>();
            DataPoint? first = null;
            for (int i = 0; i < ordered.Count; i++) {
                var f = ordered[i];
                var v = f.Get(Metric);
                if (!v.HasValue) continue;
                double r = Clamp(v.Value, min, max);
                double angle = i * step;
                var p = new DataPoint(r, angle);
                first ??= p;
                polygon.Points.Add(p);
                AddPoint(groups, ColorFor(f, selected, t, t.Accepted), MarkerType.Circle, 4, f, r, angle);
            }
            if (first.HasValue) polygon.Points.Add(new DataPoint(first.Value.X, 360));
            pm.Series.Add(polygon);
            pm.Series.Add(Circle(median, t.Median, LineStyle.Dash));
            if (!double.IsNaN(threshold)) pm.Series.Add(Circle(threshold, t.Threshold, LineStyle.Solid));
            foreach (var s in groups.Values) pm.Series.Add(s);
        }

        /// <summary>
        /// Gràfic del mode compacte, com l'HFR History: dues mètriques en el mateix gràfic, la primera amb l'escala a
        /// l'esquerra i la segona a la dreta. Cada escala deixa marge perquè la primera quedi a la meitat de baix i la
        /// segona a la de dalt. A dalt de tot, el nom dels filtres; a baix de tot, les marques d'autofocus.
        /// Les imatges que es rebutjarien queden marcades amb una franja vermella.
        /// </summary>
        private void BuildDual(PlotModel pm, ChartTheme t, FrameRecord selected,
                               Func<FrameRecord, RejectionFilter> filterA, Func<FrameRecord, RejectionFilter> filterB) {
            // Encara no hi ha imatges: els eixos buits, com l'HFR History.
            if (ordered.Count == 0) {
                foreach (var side in new[] { AxisPosition.Bottom, AxisPosition.Left, AxisPosition.Right }) {
                    var axis = side == AxisPosition.Bottom ? FrameAxis(t) : Axis(side, t, 0, 100);
                    axis.MajorStep = 20;
                    pm.Axes.Add(axis);
                }
                AddLegendAndMarks(pm, t);
                return;
            }

            pm.Axes.Add(FrameAxis(t));
            var runs = GroupRuns();

            // Si només una de les dues mètriques té dades, ocupa tota l'alçada.
            bool hasA = ordered.Any(f => f.Get(Metric).HasValue);
            bool hasB = ordered.Any(f => f.Get(SecondMetric.Value).HasValue);
            if (!hasA && !hasB) {
                ShowMessage(pm, t, Loc.Get("Chart_NoDataGroup"));
                return;
            }
            if (hasA) AddDualSeries(pm, t, Metric, "A", AxisPosition.Left, 0.07, hasB ? 0.48 : 0.93, t.SeriesA, filterA, selected, runs);
            if (hasB) AddDualSeries(pm, t, SecondMetric.Value, "B", AxisPosition.Right, hasA ? 0.5 : 0.07, 0.93, t.SeriesB, filterB, selected, runs);
            AddLegendAndMarks(pm, t);
            const double labelY = 0.97;

            // Vista de totes les imatges: una franja suau per tram de cada grup, amb el nom del filtre.
            // Amb massa trams (filtres alternats tota la nit) serien ratlles il·legibles i cares de dibuixar.
            if (allFramesMode && runs.Count <= MaxBands) {
                var palette = new[] { 0x3D85C6, 0xE69138, 0x6AA84F, 0x8E7CC3, 0xF1C232, 0x45B7C4, 0xC27BA0 };
                var keys = ordered.Select(f => f.GroupKey).Distinct().ToList();
                foreach (var run in runs) {
                    int rgb = palette[keys.IndexOf(run.Key) % palette.Length];
                    var c = OxyColor.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
                    double x0 = XOf(ordered[run.Start]) - 0.5, x1 = XOf(ordered[run.End]) + 0.5;
                    pm.Annotations.Add(new RectangleAnnotation {
                        YAxisKey = OverlayKey,
                        MinimumX = x0,
                        MaximumX = x1,
                        Fill = OxyColor.FromAColor(24, c),
                        Layer = AnnotationLayer.BelowSeries,
                    });
                    var label = new TextAnnotation {
                        YAxisKey = OverlayKey,
                        Text = run.Key.Filter,
                        TextPosition = new DataPoint((x0 + x1) / 2, labelY),
                        TextVerticalAlignment = VerticalAlignment.Middle,
                        TextColor = OxyColor.FromAColor(200, c),
                        FontSize = 10,
                        Stroke = OxyColors.Transparent,
                        Background = OxyColors.Transparent,
                        Layer = AnnotationLayer.BelowSeries,
                    };
                    pm.Annotations.Add(label);
                    bandLabels.Add((label, x0, x1));
                }
                PlaceBandLabels();
            }

            foreach (var f in ordered.Where(f => f.SimRejected)) {
                pm.Annotations.Add(new RectangleAnnotation {
                    YAxisKey = OverlayKey,
                    MinimumX = XOf(f) - 0.5,
                    MaximumX = XOf(f) + 0.5,
                    Fill = OxyColor.FromAColor(55, t.Rejected),
                    Layer = AnnotationLayer.BelowSeries,
                });
            }
        }

        /// <summary>Segments solts (cada parella de punts) dibuixats com un sol element.</summary>
        private sealed class SegmentSeries : LineSeries {
            public override void Render(IRenderContext rc) {
                var points = Points.Select(p => this.Transform(p)).ToList();
                rc.DrawLineSegments(points, ActualColor, StrokeThickness, EdgeRenderingMode, LineStyle.GetDashArray(), LineJoin);
            }
        }

        private const int MaxBands = 120;

        private sealed record Run(FrameGroupKey Key, int Start, int End);

        /// <summary>Trams consecutius d'imatges del mateix grup (en ordre de sessió).</summary>
        private List<Run> GroupRuns() {
            var runs = new List<Run>();
            for (int i = 0; i < ordered.Count; i++) {
                var key = ordered[i].GroupKey;
                if (runs.Count > 0 && runs[^1].Key == key) runs[^1] = runs[^1] with { End = i };
                else runs.Add(new Run(key, i, i));
            }
            return runs;
        }

        /// <summary>
        /// Dibuixa una mètrica amb una escala que situa els valors normals entre les alçades bottom i top (0 = baix, 1 = dalt).
        /// Els valors extrems surten d'aquest tram i es dibuixen al seu lloc fins on arriba l'eix.
        /// </summary>
        private void AddDualSeries(PlotModel pm, ChartTheme t, MetricId metricId, string key, AxisPosition position, double bottom, double top, OxyColor color,
                                   Func<FrameRecord, RejectionFilter> filterOf, FrameRecord selected, List<Run> runs) {
            var info = Metrics.Get(metricId);
            var values = SelectionEngine.ActiveValues(ordered, metricId);
            if (values.Count == 0) values = ordered.Where(f => f.Get(metricId).HasValue).Select(f => f.Get(metricId).Value).ToList();
            double median = RobustStats.Median(values);

            // Llindar de cada tram: el del filtre del seu grup.
            double ThresholdOf(Run r) => filterOf(ordered[r.Start])?.ActiveThreshold ?? double.NaN;
            var runThresholds = runs.Select(ThresholdOf).ToArray();
            double threshold = !allFramesMode && runs.Count > 0 ? runThresholds[0] : double.NaN;
            var (min, max) = RobustRange(values, median, runThresholds);
            double span = (max - min) / (top - bottom);
            min -= bottom * span;
            max = min + span;
            ApplyFrozenRange(key, ref min, ref max);

            var axis = Axis(position, t, min, max);
            axis.Key = key;
            axis.IntervalLength = 40;
            // El marge de sota pot baixar de zero: un nombre negatiu d'estrelles o d'HFR no s'escriu.
            if (values.Min() >= 0) axis.LabelFormatter = v => v < -1e-9 ? string.Empty : v.ToString("G6", CultureInfo.CurrentCulture);
            axis.TextColor = color;
            pm.Axes.Add(axis);

            var line = new LineSeries { YAxisKey = key, Color = OxyColor.FromAColor(210, color), StrokeThickness = 1, TrackerFormatString = "" };
            var groups = new Dictionary<OxyColor, ScatterSeries>();
            foreach (var f in ordered) {
                var v = f.Get(metricId);
                if (!v.HasValue) continue;
                double x = XOf(f);
                bool outlier = v.Value > max || v.Value < min;
                double y = Clamp(v.Value, min, max);
                line.Points.Add(new DataPoint(x, y));

                AddPoint(groups, ColorFor(f, selected, t, color), MarkerType.Circle, PointSize, f, x, y,
                    outlier || ReferenceEquals(f, selected) ? BigPointSize : double.NaN);
            }
            pm.Series.Add(line);
            foreach (var s in groups.Values) {
                s.YAxisKey = key;
                pm.Series.Add(s);
            }

            AddTrend(pm, key, color, filterOf, runs, min, max);

            if (allFramesMode) {
                // Cada grup té el seu llindar: un segment sobre les seves imatges (tots els segments en una sola sèrie).
                var segments = new SegmentSeries {
                    YAxisKey = key,
                    Color = color,
                    LineStyle = LineStyle.Dash,
                    StrokeThickness = 1.2,
                    TrackerFormatString = "",
                };
                pm.Series.Add(segments);
                for (int r = 0; r < runs.Count; r++) {
                    if (double.IsNaN(runThresholds[r])) continue;
                    double y = runThresholds[r];
                    double x0 = XOf(ordered[runs[r].Start]) - 0.5, x1 = XOf(ordered[runs[r].End]) + 0.5;
                    handles.Add(new ThresholdHandle(filterOf(ordered[runs[r].Start]), key, x0, x1));
                    segments.Points.Add(new DataPoint(x0, y));
                    segments.Points.Add(new DataPoint(x1, y));
                }
                return;
            }

            pm.Annotations.Add(new LineAnnotation {
                Type = LineAnnotationType.Horizontal,
                Y = median,
                YAxisKey = key,
                Color = OxyColor.FromAColor(110, color),
                LineStyle = LineStyle.Dot,
                StrokeThickness = 1,
                Layer = AnnotationLayer.BelowSeries,
            });
            if (!double.IsNaN(threshold)) {
                handles.Add(new ThresholdHandle(filterOf(ordered[runs[0].Start]), key, double.NaN, double.NaN));
                pm.Annotations.Add(new LineAnnotation {
                    Type = LineAnnotationType.Horizontal,
                    Y = threshold,
                    YAxisKey = key,
                    Color = color,
                    LineStyle = LineStyle.Dash,
                    StrokeThickness = 1.2,
                    Text = Loc.Format("Chart_ThresholdOf", info.Name, info.FormatValue(threshold)),
                    TextColor = color,
                    FontSize = 10,
                    TextLinePosition = position == AxisPosition.Left ? 0 : 1,
                    TextHorizontalAlignment = position == AxisPosition.Left ? HorizontalAlignment.Left : HorizontalAlignment.Right,
                    Layer = AnnotationLayer.AboveSeries,
                });
            }
        }

        /// <summary>
        /// Filtre per percentatge: la mitjana mòbil (puntejada) i, a trams, el límit a partir del qual es rebutja.
        /// No s'arrossega: segueix les dades.
        /// </summary>
        private void AddTrend(PlotModel pm, string key, OxyColor color, Func<FrameRecord, RejectionFilter> filterOf,
                              List<Run> runs, double min, double max) {
            SegmentSeries NewSeries(byte alpha, LineStyle style) => new() {
                YAxisKey = key,
                Color = OxyColor.FromAColor(alpha, color),
                LineStyle = style,
                StrokeThickness = 1,
                TrackerFormatString = "",
            };
            var average = NewSeries(130, LineStyle.Dot);
            var limit = NewSeries(255, LineStyle.Dash);

            void AddCurve(SegmentSeries series, Run run, Func<TrendLimit, FrameRecord, double?> valueOf) {
                var points = new List<DataPoint>();
                for (int i = run.Start; i <= run.End; i++) {
                    var trend = filterOf(ordered[i])?.Trend;
                    if (trend != null && valueOf(trend, ordered[i]) is double y) points.Add(new DataPoint(XOf(ordered[i]), Clamp(y, min, max)));
                }
                // Una sola imatge del grup en aquest tram: un segment curt.
                if (points.Count == 1) points = new() { new(points[0].X - 0.5, points[0].Y), new(points[0].X + 0.5, points[0].Y) };
                for (int i = 1; i < points.Count; i++) {
                    series.Points.Add(points[i - 1]);
                    series.Points.Add(points[i]);
                }
            }
            foreach (var run in runs) {
                AddCurve(average, run, (t, f) => t.AverageAt(f));
                AddCurve(limit, run, (t, f) => t.LimitAt(f));
            }
            if (average.Points.Count > 0) pm.Series.Add(average);
            if (limit.Points.Count > 0) pm.Series.Add(limit);
        }

        private static LineSeries Circle(double radius, OxyColor color, LineStyle style) {
            var s = new LineSeries { Color = color, LineStyle = style, StrokeThickness = 1.2, TrackerFormatString = "" };
            for (int a = 0; a <= 360; a += 5) s.Points.Add(new DataPoint(radius, a));
            return s;
        }

        // ---------------------------------------------------------------- arrossegar llindars

        /// <summary>Línia de llindar arrossegable: el filtre, l'eix vertical i el tram X que ocupa (NaN = tot l'ample).</summary>
        public sealed record ThresholdHandle(RejectionFilter Filter, string AxisKey, double X0, double X1);

        private const double ThresholdGrabPixels = 6;
        private readonly List<ThresholdHandle> handles = new();
        private readonly Dictionary<string, (double min, double max)> frozenRanges = new();
        private ThresholdHandle dragging;
        private double dragY1, dragV1, dragY2, dragV2;

        public bool IsDraggingThreshold => dragging != null;

        /// <summary>Mentre s'arrossega, l'escala no canvia: si no, la línia "fugiria" del cursor.</summary>
        private void ApplyFrozenRange(string key, ref double min, ref double max) {
            if (frozenRanges.TryGetValue(key ?? "Y", out var r)) { min = r.min; max = r.max; }
        }

        private Axis VerticalAxis(string key) =>
            key == null ? Model?.DefaultYAxis : Model?.Axes.FirstOrDefault(a => a.Key == key);

        /// <summary>Línia de llindar sota el punter (a menys de 6 px), o null.</summary>
        public ThresholdHandle HitThreshold(ScreenPoint p) {
            if (Model == null || Model.PlotType == PlotType.Polar) return null;
            var area = Model.PlotArea;
            if (p.X < area.Left || p.X > area.Right || p.Y < area.Top - ThresholdGrabPixels || p.Y > area.Bottom + ThresholdGrabPixels) return null;
            ThresholdHandle best = null;
            double bestDist = ThresholdGrabPixels;
            foreach (var h in handles) {
                if (h.Filter == null || !h.Filter.IsActive) continue;
                var axis = VerticalAxis(h.AxisKey);
                if (axis == null) continue;
                double d = Math.Abs(axis.Transform(h.Filter.Threshold) - p.Y);
                if (d > bestDist) continue;
                if (!double.IsNaN(h.X0) && Model.DefaultXAxis != null) {
                    double sx0 = Model.DefaultXAxis.Transform(h.X0), sx1 = Model.DefaultXAxis.Transform(h.X1);
                    if (p.X < Math.Min(sx0, sx1) || p.X > Math.Max(sx0, sx1)) continue;
                }
                best = h;
                bestDist = d;
            }
            return best;
        }

        public void BeginThresholdDrag(ThresholdHandle handle) {
            var axis = VerticalAxis(handle.AxisKey);
            if (axis == null) return;
            // Relació pantalla → valor de tot l'eix, presa abans que el gràfic es redibuixi.
            dragV1 = axis.ActualMaximum;
            dragY1 = axis.Transform(dragV1);
            dragV2 = axis.ActualMinimum;
            dragY2 = axis.Transform(dragV2);
            frozenRanges.Clear();
            foreach (var a in Model.Axes.Where(a => a.IsVertical())) frozenRanges[a.Key ?? "Y"] = (a.ActualMinimum, a.ActualMaximum);
            dragging = handle;
        }

        /// <summary>Mou el llindar a la posició vertical del punter. El llindar passa a ser fix (no automàtic).</summary>
        public void DragThresholdTo(double screenY) {
            if (dragging == null || dragY2 == dragY1) return;
            screenY = Clamp(screenY, dragY1, dragY2);   // sense sortir del gràfic
            double v = dragV1 + (screenY - dragY1) * (dragV2 - dragV1) / (dragY2 - dragY1);
            v = Math.Round(v, dragging.Filter.Info.Decimals);
            if (v.Equals(dragging.Filter.Threshold)) return;
            dragging.Filter.AutoThreshold = false;
            dragging.Filter.Threshold = v;
        }

        public void EndThresholdDrag() {
            if (dragging == null) return;
            dragging = null;
            frozenRanges.Clear();
            ConfigurationChanged?.Invoke(this, EventArgs.Empty);   // redibuixar amb l'escala normal
        }

        // ---------------------------------------------------------------- interacció

        /// <summary>Imatge sota el punter (coordenades de pantalla del PlotView), o null.</summary>
        public FrameRecord HitTest(ScreenPoint p) {
            if (Model == null) return null;

            // Barres i línia: n'hi ha prou amb la columna (com al WBPP, es pot clicar a qualsevol alçada).
            if ((Kind == ChartKind.Bars || Kind == ChartKind.Line) && Model.DefaultXAxis != null && ordered.Count > 0) {
                var area = Model.PlotArea;
                if (p.X >= area.Left && p.X <= area.Right && p.Y >= area.Top && p.Y <= area.Bottom) {
                    double x = Model.DefaultXAxis.InverseTransform(p.X);
                    var nearest = ordered
                        .Where(f => f.Get(Metric).HasValue || (IsDual && f.Get(SecondMetric.Value).HasValue))
                        .MinBy(f => Math.Abs(XOf(f) - x));
                    if (nearest != null && Math.Abs(XOf(nearest) - x) <= 0.5) return nearest;
                }
                return null;
            }
            return HitPoint(p);
        }

        /// <summary>Imatge amb un punt dibuixat a prop del punter. Als gràfics de barres, la de la columna.</summary>
        public FrameRecord HitPoint(ScreenPoint p) {
            if (Model == null) return null;
            if (Kind == ChartKind.Bars) return HitTest(p);
            FrameRecord best = null;
            double bestDist = HitRadius;
            foreach (var s in Model.Series.OfType<ScatterSeries>().Where(s => Equals(s.Tag, HitSeriesTag))) {
                var hit = s.GetNearestPoint(p, false);
                if (hit?.Item is ScatterPoint sp && sp.Tag is FrameRecord f) {
                    // Amb zoom, mai una imatge que queda fora del tram visible.
                    if (Model.DefaultXAxis is FrameNumberAxis axis && (sp.X < axis.ActualMinimum || sp.X > axis.ActualMaximum)) continue;
                    double d = hit.Position.DistanceTo(p);
                    if (d < bestDist) { bestDist = d; best = f; }
                }
            }
            return best;
        }
    }
}
