using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ImageInsight.Core;

int failures = 0;
int passed = 0;

void Check(string name, bool condition) {
    if (condition) { passed++; return; }
    failures++;
    Console.WriteLine("FALLA: " + name);
}

bool Near(double a, double b, double eps = 1e-9) => Math.Abs(a - b) < eps;

FrameRecord Frame(int n, double? hfr = null, double? stars = null, FrameStatus status = FrameStatus.Active) {
    var f = new FrameRecord { Number = n, FilePath = $@"C:\x\f{n}.fits", Status = status };
    f.SetMetric(MetricId.HFR, hfr);
    f.SetMetric(MetricId.Stars, stars);
    return f;
}

// ---- RobustStats
Check("mediana senar", Near(RobustStats.Median(new[] { 3.0, 1, 2 }), 2));
Check("mediana parell", Near(RobustStats.Median(new[] { 4.0, 1, 2, 3 }), 2.5));
Check("mediana buida = NaN", double.IsNaN(RobustStats.Median(Array.Empty<double>())));
Check("MAD", Near(RobustStats.Mad(new[] { 1.0, 1, 2, 2, 4, 6, 9 }), 1));
Check("MAD ignora outlier", Near(RobustStats.Mad(new[] { 2.0, 2.1, 1.9, 2.0, 50 }), 0.1, 1e-9));
Check("percentil 0", Near(RobustStats.Percentile(new[] { 5.0, 1, 3 }, 0), 1));
Check("percentil 100", Near(RobustStats.Percentile(new[] { 5.0, 1, 3 }, 100), 5));
Check("percentil 50 interpolat", Near(RobustStats.Percentile(new[] { 1.0, 2, 3, 4 }, 50), 2.5));

// ---- FrameRecord
var nan = new FrameRecord();
nan.SetMetric(MetricId.HFR, double.NaN);
Check("NaN no es desa", nan.Get(MetricId.HFR) == null);
nan.SetMetric(MetricId.HFR, 2.0);
nan.SetMetric(MetricId.HFR, null);
Check("null esborra", nan.Get(MetricId.HFR) == null);

var k1 = new FrameRecord { Filter = "Ha", Detector = "NINA", ExposureSeconds = 180 };
var k2 = new FrameRecord { Filter = "Ha", Detector = "Hocus Focus", ExposureSeconds = 180 };
var k3 = new FrameRecord { Filter = "Ha", Detector = "NINA", ExposureSeconds = 180 };
Check("el detector separa grups", k1.GroupKey != k2.GroupKey);
Check("mateixa clau = mateix grup", k1.GroupKey == k3.GroupKey);

foreach (var type in new[] { "LIGHT", "SNAPSHOT", "light", "", null }) Check($"es recull '{type}'", FrameRecord.HasStars(type));
foreach (var type in new[] { "FLAT", "DARK", "BIAS", "DARKFLAT" }) Check($"s'ignora {type}", !FrameRecord.HasStars(type));

// ---- RejectionFilter
var hfrFilter = new RejectionFilter(MetricId.HFR, Comparator.KeepBelow) { Threshold = 3.0, Enabled = true };
Check("HFR 2.5 < 3 s'accepta", !hfrFilter.Rejects(Frame(1, hfr: 2.5)));
Check("HFR 3.0 no és < 3: es rebutja", hfrFilter.Rejects(Frame(1, hfr: 3.0)));
Check("HFR 3.5 es rebutja", hfrFilter.Rejects(Frame(1, hfr: 3.5)));
Check("sense HFR no es rebutja", !hfrFilter.Rejects(Frame(1)));
hfrFilter.Enabled = false;
Check("filtre desactivat no rebutja", !hfrFilter.Rejects(Frame(1, hfr: 9)));

var starsFilter = new RejectionFilter(MetricId.Stars, Comparator.KeepAbove) { Threshold = 100, Enabled = true };
Check("estrelles 150 > 100 s'accepta", !starsFilter.Rejects(Frame(1, stars: 150)));
Check("estrelles 50 es rebutja", starsFilter.Rejects(Frame(1, stars: 50)));

var noThreshold = new RejectionFilter(MetricId.HFR, Comparator.KeepBelow) { Enabled = true };
Check("sense llindar no és actiu", !noThreshold.IsActive && !noThreshold.Rejects(Frame(1, hfr: 99)));

var text = new RejectionFilter(MetricId.HFR, Comparator.KeepBelow);
text.ThresholdText = "2,75";
Check("llindar amb coma", Near(text.Threshold, 2.75));
text.ThresholdText = "3.25";
Check("llindar amb punt", Near(text.Threshold, 3.25));
text.ThresholdText = "abc";
Check("text invàlid no canvia el llindar", Near(text.Threshold, 3.25));
text.ThresholdText = "";
Check("text buit esborra el llindar", double.IsNaN(text.Threshold));

// ---- SelectionEngine
var frames = new List<FrameRecord> {
    Frame(1, hfr: 2.4, stars: 200),
    Frame(2, hfr: 2.5, stars: 190),
    Frame(3, hfr: 3.8, stars: 120),                         // dolenta per HFR
    Frame(4, hfr: 2.45, stars: 40),                          // dolenta per estrelles
    Frame(5, hfr: 9.0, stars: 10, status: FrameStatus.Disabled),
    Frame(6, hfr: 2.4, stars: 200, status: FrameStatus.Discarded),
};
var filters = new List<RejectionFilter> {
    new(MetricId.HFR, Comparator.KeepBelow) { Threshold = 3.0, Enabled = true },
    new(MetricId.Stars, Comparator.KeepAbove) { Threshold = 100, Enabled = true },
};
var s = SelectionEngine.Evaluate(frames, filters);
Check("actives", s.Active == 4);
Check("es rebutjarien 2", s.Rejected == 2);
Check("desactivades 1", s.Disabled == 1);
Check("mogudes 1", s.Removed == 1);
Check("es conserven 2", s.Kept == 2);
Check("motiu HFR", frames[2].SimRejected && frames[2].RejectReasons.Contains("HFR"));
Check("motiu estrelles", frames[3].SimRejected && frames[3].RejectReasons.Contains(Metrics.Get(MetricId.Stars).Name));

// ---- Llindar automàtic
var autoFrames = new List<FrameRecord>();
for (int i = 0; i < 12; i++) autoFrames.Add(Frame(i, hfr: 2.4 + (i % 4) * 0.02));
var autoFilter = new RejectionFilter(MetricId.HFR, Comparator.KeepBelow) { Enabled = true, AutoThreshold = true };
SelectionEngine.UpdateAutoThresholds(autoFrames.Take(2).ToList(), new[] { autoFilter });
Check("auto amb menys de 3 imatges: sense llindar", double.IsNaN(autoFilter.Threshold) && !autoFilter.IsActive);
SelectionEngine.UpdateAutoThresholds(autoFrames, new[] { autoFilter });
double firstAuto = autoFilter.Threshold;
Check($"auto calcula llindar ({firstAuto.ToString(CultureInfo.InvariantCulture)})", firstAuto > 2.44 && firstAuto < 2.7);
Check("auto arrodoneix als decimals de la mètrica", Near(firstAuto, Math.Round(firstAuto, 2)));
for (int i = 0; i < 12; i++) autoFrames.Add(Frame(100 + i, hfr: 3.0 + (i % 4) * 0.02));
SelectionEngine.UpdateAutoThresholds(autoFrames, new[] { autoFilter });
Check("auto es recalcula amb imatges noves", autoFilter.Threshold > firstAuto);
autoFilter.ThresholdText = "2,9";
Check("escriure un valor desactiva l'auto", !autoFilter.AutoThreshold && Near(autoFilter.Threshold, 2.9));
SelectionEngine.UpdateAutoThresholds(autoFrames, new[] { autoFilter });
Check("llindar fix no es recalcula", Near(autoFilter.Threshold, 2.9));
var copyTarget = new RejectionFilter(MetricId.HFR, Comparator.KeepBelow) { Threshold = 5 };
copyTarget.CopyFrom(new RejectionFilter(MetricId.HFR, Comparator.KeepAbove) { Enabled = true, AutoThreshold = true, Threshold = 1 });
Check("CopyFrom copia l'auto sense el llindar del grup d'origen", copyTarget.AutoThreshold && copyTarget.Enabled && copyTarget.Comparator == Comparator.KeepAbove && Near(copyTarget.Threshold, 5));

// ---- Idiomes
Loc.SetLanguage("en-GB");
Check("anglès per a en-GB", Loc.Language == "en" && Metrics.Get(MetricId.Stars).Name == "Stars");
Loc.SetLanguage("ca-ES");
Check("català per a ca-ES", Loc.Language == "ca" && Metrics.Get(MetricId.Stars).Name == "Estrelles");
Loc.SetLanguage("es");
Check("castellà", Metrics.Get(MetricId.Stars).Name == "Estrellas");
Check("clau absent en castellà cau a l'anglès", Loc.Get("Metric_HFR") == "HFR");
Loc.SetLanguage("de-DE");
Check("idioma sense traducció: anglès", Loc.Language == "en");
Loc.SetLanguage("xx-invalid");
Check("cultura invàlida: anglès", Loc.Language == "en");
Check("clau inexistent retorna la clau", Loc.Get("NoSuchKey") == "NoSuchKey");
foreach (var key in Strings.Ca.Keys.Concat(Strings.Es.Keys)) Check($"clau {key} existeix en anglès", Strings.En.ContainsKey(key));
Loc.SetLanguage("en");
Check("desactivada no es marca", !frames[4].SimRejected);

filters[0].Enabled = false;
s = SelectionEngine.Evaluate(frames, filters);
Check("desmarca en desactivar filtre", s.Rejected == 1 && !frames[2].SimRejected);

// Llindar suggerit: mediana ± 2·σMAD, sense que l'outlier l'arrossegui.
var series = new List<FrameRecord>();
for (int i = 0; i < 20; i++) series.Add(Frame(i, hfr: 2.4 + (i % 5) * 0.02));
series.Add(Frame(99, hfr: 6.0));
double t = SelectionEngine.SuggestThreshold(series, MetricId.HFR, Comparator.KeepBelow);
Check($"llindar suggerit raonable ({t.ToString(CultureInfo.InvariantCulture)})", t > 2.45 && t < 2.7);
double tAbove = SelectionEngine.SuggestThreshold(series, MetricId.HFR, Comparator.KeepAbove);
Check("llindar per sota de la mediana", tAbove < 2.44);
Check("sense valors = NaN", double.IsNaN(SelectionEngine.SuggestThreshold(series, MetricId.FWHM, Comparator.KeepBelow)));

var constant = Enumerable.Range(0, 5).Select(i => Frame(i, hfr: 2.0)).ToList();
double tc = SelectionEngine.SuggestThreshold(constant, MetricId.HFR, Comparator.KeepBelow);
Check("valors constants: llindar per sobre", tc > 2.0);

// ---- Filtres per defecte: un per mètrica, comparador segons la preferència
var defaults = RejectionFilter.CreateDefaults();
Check("un filtre per mètrica", defaults.Count == Metrics.All.Count && defaults.Select(f => f.Metric).Distinct().Count() == Metrics.All.Count);
Check("per defecte, pitjor 5 %", defaults.All(f => f.Comparator == Comparator.WorstPercent && f.Percent == 5 && f.ThresholdText == "5"));
Check("llindar d'estrelles: major que", defaults.First(f => f.Metric == MetricId.Stars).ThresholdComparator == Comparator.KeepAbove);
Check("llindar de FWHM: menor que", defaults.First(f => f.Metric == MetricId.FWHM).ThresholdComparator == Comparator.KeepBelow);
Check("per defecte desactivats", defaults.All(f => !f.Enabled && !f.IsActive));

// ---- Pitjor X % respecte de la mitjana mòbil
RejectionFilter Worst(MetricId m, double p = 5) => new(m, Comparator.WorstPercent) { Enabled = true, Percent = p };
int[] Marked(IEnumerable<FrameRecord> fs) => fs.Where(f => f.SimRejected).Select(f => f.Number).ToArray();
double Wobble(int i) => (i * 7 % 5 - 2) * 0.01;

// L'HFR puja a poc a poc de 2 a 3: #10 (2,55) és més baixa que totes les del final, però destaca de les veïnes.
var drift = Enumerable.Range(1, 40).Select(i => Frame(i, hfr: i == 10 ? 2.55 : i == 25 ? 3.0 : 2.0 + i * 0.025 + Wobble(i))).ToList();
var worst = Worst(MetricId.HFR);
var sw = SelectionEngine.Evaluate(drift, new[] { worst });
Check($"marca les que destaquen de la mitjana mòbil [{string.Join(",", Marked(drift))}]", Marked(drift).SequenceEqual(new[] { 10, 25 }) && sw.Rejected == 2);
Check("motiu amb el percentatge", drift[9].RejectReasons.Contains("5"));
Check("el límit separa la marcada de la seva mitjana", worst.Trend.LimitAt(drift[9]) < 2.55 && worst.Trend.LimitAt(drift[9]) > worst.Trend.AverageAt(drift[9]));
Check("l'outlier no arrossega la mitjana", Near(worst.Trend.AverageAt(drift[9]).Value, 2.25, 0.03));

// Després d'apartar-les, no se'n marquen de noves.
foreach (var f in drift.Where(f => f.SimRejected).ToList()) f.Status = FrameStatus.Discarded;
sw = SelectionEngine.Evaluate(drift, new[] { worst });
Check("apartat el 5 %, no se'n marquen més", sw.Rejected == 0 && worst.Trend.LimitAt(drift[0]) == null);
worst.Percent = 10;
SelectionEngine.Evaluate(drift, new[] { worst });
Check("pujar al 10 % en marca dues més", Marked(drift).Length == 2);

var starDrift = Enumerable.Range(1, 20).Select(i => Frame(i, stars: i == 7 ? 100 : i == 14 ? 400 : 200 + i)).ToList();
SelectionEngine.Evaluate(starDrift, new[] { Worst(MetricId.Stars) });
Check("estrelles: marca la baixada, no la pujada", Marked(starDrift).SequenceEqual(new[] { 7 }));
var fewFrames = Enumerable.Range(1, 9).Select(i => Frame(i, hfr: i == 4 ? 9 : 2)).ToList();
SelectionEngine.Evaluate(fewFrames, new[] { Worst(MetricId.HFR) });
Check("amb 9 imatges, el 5 % és cap", Marked(fewFrames).Length == 0);
var same = Enumerable.Range(1, 30).Select(i => Frame(i, hfr: 2)).ToList();
SelectionEngine.Evaluate(same, new[] { Worst(MetricId.HFR) });
Check("totes iguals: cap", Marked(same).Length == 0);
SelectionEngine.Evaluate(Enumerable.Range(1, 30).Select(i => Frame(i)).ToList(), new[] { Worst(MetricId.HFR) });
Check("sense valors no falla", true);
// Mitjana de la sessió: compta el valor respecte de totes, no de les veïnes.
var drift2 = Enumerable.Range(1, 40).Select(i => Frame(i, hfr: i == 10 ? 2.55 : 2.0 + i * 0.025)).ToList();
var bySession = Worst(MetricId.HFR);
bySession.SessionAverage = true;
SelectionEngine.Evaluate(drift2, new[] { bySession });
Check("mitjana de la sessió: marca les de valor més alt", Marked(drift2).SequenceEqual(new[] { 39, 40 }));
Check("mitjana de la sessió: la mateixa per a totes", bySession.Trend.AverageAt(drift2[0]) == bySession.Trend.AverageAt(drift2[39]) && Near(bySession.Trend.AverageAt(drift2[0]).Value, 2.51, 0.03));
var std = FilterDefaults.Standard;
Check("per defecte: pitjor 5 % d'HFR i estrelles, mitjana de la sessió", std.SessionAverage && std.A == new FilterDefault(true, MetricId.HFR, Comparator.WorstPercent, 5) && std.B.Metric == MetricId.Stars && std.B.Enabled);
var fromDefault = new RejectionFilter(MetricId.HFR, Comparator.WorstPercent);
new FilterDefault(true, MetricId.HFR, Comparator.KeepBelow, double.NaN).ApplyTo(fromDefault);
Check("llindar per defecte buit: automàtic", fromDefault.AutoThreshold && fromDefault.Enabled);
new FilterDefault(true, MetricId.HFR, Comparator.KeepBelow, 3).ApplyTo(fromDefault);
Check("llindar per defecte fix", !fromDefault.AutoThreshold && fromDefault.Threshold == 3 && fromDefault.IsActive);

var pct = Worst(MetricId.HFR);
pct.ThresholdText = "7,5";
Check("percentatge editable", pct.Percent == 7.5 && double.IsNaN(pct.Threshold) && double.IsNaN(pct.ActiveThreshold));
pct.ThresholdText = "";
pct.ThresholdText = "150";
Check("percentatge buit o impossible s'ignora", pct.Percent == 7.5);
pct.Comparator = Comparator.KeepBelow;
Check("en passar a llindar, no hereta el percentatge", !pct.IsActive && pct.ThresholdText == "");

Check("decimals HFR = 2", Metrics.Get(MetricId.HFR).Decimals == 2);
Check("decimals estrelles = 0", Metrics.Get(MetricId.Stars).Decimals == 0);

Console.WriteLine($"{passed} proves correctes, {failures} errors.");
return failures == 0 ? 0 : 1;
