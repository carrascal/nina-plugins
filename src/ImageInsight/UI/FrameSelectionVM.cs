using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ImageInsight.Core;

namespace ImageInsight.UI {

    /// <summary>
    /// ViewModel del panell de selecció d'imatges (estil Frame Selection de WBPP).
    /// Tots els mètodes s'han de cridar des del fil de la UI.
    /// </summary>
    public sealed class FrameSelectionVM : ObservableObject {
        private readonly IFrameFileActions files;
        private readonly IUserPrompt prompt;
        private readonly Dictionary<FrameGroupKey, GroupVM> groupMap = new();
        private readonly List<DateTime> autofocusTimes = new();

        private GroupVM selectedGroup;
        private FrameRecord selectedFrame;
        private int chartColumns = 3;
        private bool framesExpanded;
        private bool followNewFrames = true;
        private string summary = Loc.Get("Summary_Waiting");
        private RejectActionOption selectedAction;
        private ChartTheme theme;
        private bool isAdvanced;
        private bool allowAdvanced;
        private FilterDefaults defaults;
        private MetricId compactMetricA = MetricId.HFR;
        private MetricId compactMetricB = MetricId.Stars;
        private bool showAllFrames = true;
        private bool showFilters;
        private bool updating;
        private bool renderPending;

        public FrameSelectionVM(IFrameFileActions files, IUserPrompt prompt) {
            this.files = files;
            this.prompt = prompt;
            selectedAction = RejectActions[0];

            Charts = new ObservableCollection<ChartPanelVM>(
                new[] { MetricId.HFR, MetricId.FWHM, MetricId.Eccentricity, MetricId.Stars, MetricId.Median, MetricId.GuidingRms }
                    .Select(m => new ChartPanelVM(m, ChartKind.Bars) { AutofocusTimes = autofocusTimes }));
            foreach (var c in Charts) c.ConfigurationChanged += (_, _) => RequestRender();
            CompactChart = new ChartPanelVM(compactMetricA, ChartKind.Line) { SecondMetric = compactMetricB, AutofocusTimes = autofocusTimes };
            CompactChart.ConfigurationChanged += (_, _) => RequestRender();
            ToggleModeCommand = new RelayCommand(() => IsAdvanced = !IsAdvanced);
            ToggleFiltersCommand = new RelayCommand(() => ShowFilters = !ShowFilters);

            DisableFrameCommand = new RelayCommand<FrameRecord>(f => f.Status = FrameStatus.Disabled, f => f?.Status == FrameStatus.Active);
            EnableFrameCommand = new RelayCommand<FrameRecord>(f => f.Status = FrameStatus.Active, f => f?.Status == FrameStatus.Disabled);
            DiscardFrameCommand = new AsyncRelayCommand<FrameRecord>(f => RemoveOneAsync(f, RejectAction.MoveToDiscard), f => f?.IsOnDisk == true);
            DeleteFrameCommand = new AsyncRelayCommand<FrameRecord>(f => RemoveOneAsync(f, RejectAction.Delete), f => f?.IsOnDisk == true);
            RevealFrameCommand = new RelayCommand<FrameRecord>(f => files.RevealInExplorer(f), f => f?.IsOnDisk == true);
            ShowInfoCommand = new RelayCommand<FrameRecord>(f => prompt.Info($"#{f.Number}", f.Describe()), f => f != null);
            SuggestThresholdCommand = new RelayCommand<RejectionFilter>(SuggestThreshold);
            ApplyFiltersToAllGroupsCommand = new RelayCommand(ApplyFiltersToAllGroups);
            ResetDisabledCommand = new RelayCommand(ResetDisabled);
            ExecuteRejectionCommand = new AsyncRelayCommand(ExecuteRejectionAsync);
            ClearSessionCommand = new RelayCommand(ClearSession);
        }

        // ---------------------------------------------------------------- dades

        public ObservableCollection<FrameRecord> AllFrames { get; } = new();

        public ObservableCollection<GroupVM> Groups { get; } = new();

        /// <summary>Imatges del grup seleccionat (inclou les mogudes i eliminades, amb el seu estat).</summary>
        public ObservableCollection<FrameRecord> GroupFrames { get; } = new();

        public ObservableCollection<ChartPanelVM> Charts { get; }

        /// <summary>Gràfic únic del mode compacte (dues mètriques, dos eixos).</summary>
        public ChartPanelVM CompactChart { get; }

        // ---------------------------------------------------------------- modes

        /// <summary>Mode avançat: sis gràfics i tots els filtres. Per defecte, el mode compacte.</summary>
        public bool IsAdvanced {
            get => isAdvanced;
            set {
                if (!SetProperty(ref isAdvanced, value)) return;
                OnPropertyChanged(nameof(IsCompact));
                OnPropertyChanged(nameof(OtherFiltersNote));
                RequestRender();
            }
        }

        public bool IsCompact => !IsAdvanced;

        /// <summary>
        /// Opció del plugin: mostra el botó del mode avançat. En amagar-lo es torna al mode compacte i es desactiven
        /// els filtres que només es veuen al mode avançat.
        /// </summary>
        public bool AllowAdvanced {
            get => allowAdvanced;
            set {
                if (!SetProperty(ref allowAdvanced, value) || value) return;
                IsAdvanced = false;
                UpdateAll(() => {
                    foreach (var f in Groups.SelectMany(g => g.Filters)) {
                        if (f.Metric != CompactMetricA && f.Metric != CompactMetricB) f.Enabled = false;
                    }
                });
            }
        }

        /// <summary>
        /// Mode compacte: totes les imatges de la sessió en un gràfic (com l'HFR History), per defecte.
        /// En aquesta vista, activar un filtre, canviar-ne el comparador o el botó "auto" s'apliquen a tots els grups.
        /// </summary>
        public bool ShowAllFrames {
            get => showAllFrames;
            set {
                if (!SetProperty(ref showAllFrames, value)) return;
                OnPropertyChanged(nameof(GroupLabel));
                RequestRender();
            }
        }

        /// <summary>Mode compacte: els filtres es despleguen sota la línia de resum (per defecte, plegats).</summary>
        public bool ShowFilters {
            get => showFilters;
            set { if (SetProperty(ref showFilters, value)) OnPropertyChanged(nameof(FiltersButtonText)); }
        }

        public ICommand ToggleFiltersCommand { get; }

        /// <summary>"Filters (2) ▾": quants filtres actius té el grup seleccionat.</summary>
        public string FiltersButtonText {
            get {
                int n = SelectedGroup?.Filters.Count(f => f.IsActive) ?? 0;
                return Loc.Get("UI_FiltersBtn") + (n > 0 ? $" ({n})" : string.Empty) + (ShowFilters ? " ▴" : " ▾");
            }
        }

        /// <summary>Resum curt per a la línia superior del mode compacte; el complet és a <see cref="Summary"/>.</summary>
        public string ShortSummary { get => shortSummary; private set => SetProperty(ref shortSummary, value); }

        private string shortSummary = Loc.Get("Summary_Waiting");

        /// <summary>A la vista de totes les imatges, el selector de grup només tria quins llindars s'editen.</summary>
        public string GroupLabel => Loc.Get(ShowAllFrames ? "UI_ThresholdsFor" : "UI_Group");

        /// <summary>Mètrica del primer filtre del mode compacte (eix esquerre).</summary>
        public MetricId CompactMetricA {
            get => compactMetricA;
            set {
                var old = compactMetricA;
                if (!SetProperty(ref compactMetricA, value)) return;
                OnCompactSlotChanged(old);
            }
        }

        /// <summary>Mètrica del segon filtre del mode compacte (eix dret).</summary>
        public MetricId CompactMetricB {
            get => compactMetricB;
            set {
                var old = compactMetricB;
                if (!SetProperty(ref compactMetricB, value)) return;
                OnCompactSlotChanged(old);
            }
        }

        public RejectionFilter CompactFilterA => SelectedGroup?.FilterFor(CompactMetricA);

        public RejectionFilter CompactFilterB => SelectedGroup?.FilterFor(CompactMetricB);

        /// <summary>Avís quan, a més dels dos filtres del mode compacte, n'hi ha d'altres actius des del mode avançat.</summary>
        public string OtherFiltersNote {
            get {
                if (SelectedGroup == null) return string.Empty;
                int n = SelectedGroup.Filters.Count(f => f.IsActive && f.Metric != CompactMetricA && f.Metric != CompactMetricB);
                return n == 0 ? string.Empty : Loc.Format("OtherFilters", n);
            }
        }

        public ICommand ToggleModeCommand { get; }

        public static IReadOnlyList<ComparatorOption> ComparatorOptions => RejectionFilter.ComparatorOptions;

        public IReadOnlyList<RejectActionOption> RejectActions { get; } = new[] {
            new RejectActionOption(RejectAction.MoveToDiscard, Loc.Format("Action_Move", Loc.Get("DiscardFolder"))),
            new RejectActionOption(RejectAction.Delete, Loc.Get("Action_Recycle")),
        };

        public static IReadOnlyList<int> ColumnOptions { get; } = new[] { 1, 2, 3 };

        public GroupVM SelectedGroup {
            get => selectedGroup;
            set {
                if (!SetProperty(ref selectedGroup, value)) return;
                GroupFrames.Clear();
                if (value != null) foreach (var f in value.Frames.OrderBy(f => f.Number)) GroupFrames.Add(f);
                if (selectedFrame != null && value != null && !value.Frames.Contains(selectedFrame)) SelectedFrame = null;
                OnPropertyChanged(nameof(HasGroup));
                NotifyCompactFilters();
                UpdateSummary();
                RequestRender();
            }
        }

        /// <summary>Hi ha un grup seleccionat: els controls de filtre només s'activen llavors.</summary>
        public bool HasGroup => SelectedGroup != null;

        public FrameRecord SelectedFrame {
            get => selectedFrame;
            set { if (SetProperty(ref selectedFrame, value)) RequestRender(); }
        }

        public int ChartColumns { get => chartColumns; set => SetProperty(ref chartColumns, value); }

        public bool FramesExpanded { get => framesExpanded; set => SetProperty(ref framesExpanded, value); }

        /// <summary>Selecciona automàticament el grup de l'última imatge rebuda.</summary>
        public bool FollowNewFrames { get => followNewFrames; set => SetProperty(ref followNewFrames, value); }

        public string Summary { get => summary; private set => SetProperty(ref summary, value); }

        public RejectActionOption SelectedAction { get => selectedAction; set => SetProperty(ref selectedAction, value); }

        // ---------------------------------------------------------------- ordres

        public IRelayCommand<FrameRecord> DisableFrameCommand { get; }
        public IRelayCommand<FrameRecord> EnableFrameCommand { get; }
        public IAsyncRelayCommand<FrameRecord> DiscardFrameCommand { get; }
        public IAsyncRelayCommand<FrameRecord> DeleteFrameCommand { get; }
        public IRelayCommand<FrameRecord> RevealFrameCommand { get; }
        public IRelayCommand<FrameRecord> ShowInfoCommand { get; }
        public IRelayCommand<RejectionFilter> SuggestThresholdCommand { get; }
        public ICommand ApplyFiltersToAllGroupsCommand { get; }
        public ICommand ResetDisabledCommand { get; }
        public ICommand ExecuteRejectionCommand { get; }
        public ICommand ClearSessionCommand { get; }

        // ---------------------------------------------------------------- entrada d'imatges

        public void AddFrame(FrameRecord frame) {
            AllFrames.Add(frame);

            if (!groupMap.TryGetValue(frame.GroupKey, out var group)) {
                group = new GroupVM(frame.GroupKey);
                ApplyDefaultsTo(group);
                // A la vista de totes les imatges, un grup nou hereta la configuració dels dos filtres visibles.
                if (ShowAllFrames && SelectedGroup != null) {
                    group.FilterFor(CompactMetricA).CopyFrom(CompactFilterA);
                    group.FilterFor(CompactMetricB).CopyFrom(CompactFilterB);
                }
                foreach (var flt in group.Filters) flt.PropertyChanged += (s, e) => OnFilterChanged(group, (RejectionFilter)s, e);
                groupMap[frame.GroupKey] = group;
                Groups.Add(group);
            }
            frame.GroupIndex = group.Frames.Count + 1;
            group.Frames.Add(frame);
            frame.PropertyChanged += (_, e) => {
                if (e.PropertyName == nameof(FrameRecord.Status) && !updating) Recompute(group);
            };

            if (SelectedGroup == null || (FollowNewFrames && SelectedGroup != group)) {
                SelectedGroup = group;
            } else if (SelectedGroup == group) {
                GroupFrames.Add(frame);
            }
            Recompute(group);
        }

        /// <summary>Hi ha hagut un autofocus: es marca als gràfics.</summary>
        public void AddAutofocus(DateTime time) {
            autofocusTimes.Add(time);
            RequestRender();
        }

        // ---------------------------------------------------------------- valors per defecte

        /// <summary>
        /// Configuració inicial dels dos filtres bàsics (opcions del plugin). Si canvia a mitja sessió, s'aplica de seguida.
        /// </summary>
        public void ApplyDefaults(FilterDefaults value) {
            if (value == defaults) return;
            defaults = value;
            var old = new[] { compactMetricA, compactMetricB };
            compactMetricA = value.A.Metric;
            compactMetricB = value.B.Metric;
            CompactChart.Metric = compactMetricA;
            CompactChart.SecondMetric = compactMetricB;
            UpdateAll(() => {
                foreach (var g in Groups) {
                    foreach (var m in old) g.FilterFor(m).Enabled = false;
                    ApplyDefaultsTo(g);
                }
            });
            OnPropertyChanged(nameof(CompactMetricA));
            OnPropertyChanged(nameof(CompactMetricB));
            NotifyCompactFilters();
        }

        private void ApplyDefaultsTo(GroupVM group) {
            if (defaults == null) return;
            foreach (var f in group.Filters) f.SessionAverage = defaults.SessionAverage;
            defaults.B.ApplyTo(group.FilterFor(defaults.B.Metric));
            defaults.A.ApplyTo(group.FilterFor(defaults.A.Metric));
        }

        // ---------------------------------------------------------------- simulació

        private void OnFilterChanged(GroupVM group, RejectionFilter filter, PropertyChangedEventArgs e) {
            if (updating) return;
            bool shared = e.PropertyName is nameof(RejectionFilter.Enabled) or nameof(RejectionFilter.Comparator) or nameof(RejectionFilter.Percent);
            if (!shared && e.PropertyName is not (nameof(RejectionFilter.Threshold) or nameof(RejectionFilter.AutoThreshold))) return;

            // Vista de totes les imatges: activar un filtre visible o canviar-ne el comparador o el percentatge s'aplica a tots els grups.
            // El llindar escrit a mà és de cada grup.
            if (shared && group == SelectedGroup && AppliesToAllGroups(filter)) {
                UpdateAll(() => {
                    foreach (var g in Groups) {
                        g.FilterFor(filter.Metric).Comparator = filter.Comparator;
                        g.FilterFor(filter.Metric).Percent = filter.Percent;
                        g.FilterFor(filter.Metric).Enabled = filter.Enabled;
                    }
                });
            } else {
                Recompute(group);
            }
        }

        private bool AppliesToAllGroups(RejectionFilter filter) =>
            IsCompact && ShowAllFrames && (filter.Metric == CompactMetricA || filter.Metric == CompactMetricB);

        /// <summary>Fa diversos canvis de cop i ho recalcula tot una sola vegada al final.</summary>
        private void UpdateAll(Action change) {
            updating = true;
            try { change(); } finally { updating = false; }
            RecomputeAll();
        }

        private void RecomputeAll() {
            foreach (var g in Groups) Evaluate(g);
            Refresh();
        }

        private void Recompute(GroupVM group) {
            Evaluate(group);
            Refresh();
        }

        private void Evaluate(GroupVM group) {
            // Els llindars automàtics canvien aquí mateix: no han de tornar a disparar el càlcul.
            bool was = updating;
            updating = true;
            try {
                SelectionEngine.UpdateAutoThresholds(group.Frames, group.Filters);
                group.Update(SelectionEngine.Evaluate(group.Frames, group.Filters));
            } finally {
                updating = was;
            }
        }

        private void Refresh() {
            OnPropertyChanged(nameof(OtherFiltersNote));
            UpdateSummary();
            RequestRender();
        }

        /// <summary>
        /// En canviar la mètrica d'un filtre compacte, el filtre anterior es desactiva (a tots els grups) perquè
        /// en mode compacte no quedin filtres invisibles actius.
        /// </summary>
        private void OnCompactSlotChanged(MetricId old) {
            CompactChart.Metric = CompactMetricA;
            CompactChart.SecondMetric = CompactMetricB;
            NotifyCompactFilters();
            UpdateAll(() => {
                if (old == CompactMetricA || old == CompactMetricB) return;
                foreach (var g in Groups) g.FilterFor(old).Enabled = false;
            });
        }

        private void NotifyCompactFilters() {
            OnPropertyChanged(nameof(CompactFilterA));
            OnPropertyChanged(nameof(CompactFilterB));
            OnPropertyChanged(nameof(OtherFiltersNote));
        }

        private void UpdateSummary() {
            int active = Groups.Sum(g => g.FrameCount);
            int rejected = Groups.Sum(g => g.Rejected);
            int disabled = Groups.Sum(g => g.Disabled);
            int removed = Groups.Sum(g => g.Removed);
            OnPropertyChanged(nameof(FiltersButtonText));
            if (AllFrames.Count == 0) { Summary = ShortSummary = Loc.Get("Summary_Waiting"); return; }
            ShortSummary = Loc.Format("Summary_Short", rejected, active);

            string pct = (active > 0 ? (double)rejected / active : 0).ToString("P1", CultureInfo.CurrentCulture);
            var g = SelectedGroup;
            string groupPart = g == null ? string.Empty : Loc.Format("Summary_Group", g.Rejected, g.FrameCount);
            Summary = groupPart + Loc.Format("Summary_Session", rejected, active, pct) +
                      (disabled > 0 ? Loc.Format("Summary_Disabled", disabled) : string.Empty) +
                      (removed > 0 ? Loc.Format("Summary_Removed", removed) : string.Empty) + ".";
        }

        /// <summary>
        /// Botó "auto": llindar automàtic (mediana ± 2·σ del grup), que es recalcula a cada imatge nova.
        /// A la vista de totes les imatges s'activa a tots els grups, cadascun amb les seves dades.
        /// </summary>
        private void SuggestThreshold(RejectionFilter filter) {
            if (filter == null || SelectedGroup == null) return;
            var groups = AppliesToAllGroups(filter) ? Groups.ToList() : new List<GroupVM> { SelectedGroup };
            if (!groups.Any(g => g.Frames.Any(f => f.IsActive && f.Get(filter.Metric).HasValue))) {
                prompt.Warn("ImageInsight", Loc.Format("Prompt_NoValues", filter.Info.Name));
                return;
            }
            var comparator = filter.ThresholdComparator;
            UpdateAll(() => {
                foreach (var g in groups) {
                    var t = g.FilterFor(filter.Metric);
                    t.Comparator = comparator;
                    t.AutoThreshold = true;
                    t.Enabled = true;
                }
            });
        }

        private void ApplyFiltersToAllGroups() {
            if (SelectedGroup == null) return;
            UpdateAll(() => {
                foreach (var g in Groups.Where(g => g != SelectedGroup)) {
                    foreach (var src in SelectedGroup.Filters) g.FilterFor(src.Metric).CopyFrom(src);
                }
            });
        }

        private void ResetDisabled() {
            if (SelectedGroup == null) return;
            UpdateAll(() => {
                foreach (var f in SelectedGroup.Frames.Where(f => f.Status == FrameStatus.Disabled)) f.Status = FrameStatus.Active;
            });
        }

        private void ClearSession() {
            if (AllFrames.Count == 0 && autofocusTimes.Count == 0) return;
            if (!prompt.Confirm("ImageInsight", Loc.Get("Prompt_ClearSession"))) return;
            AllFrames.Clear();
            autofocusTimes.Clear();
            Groups.Clear();
            groupMap.Clear();
            GroupFrames.Clear();
            SelectedFrame = null;
            SelectedGroup = null;
            UpdateSummary();
            RequestRender();
        }

        // ---------------------------------------------------------------- accions sobre fitxers

        /// <summary>Mou o elimina el fitxer i actualitza l'estat de la imatge. Retorna false si ha fallat.</summary>
        private async Task<bool> RemoveAsync(FrameRecord f, RejectAction action) {
            if (action == RejectAction.Delete) {
                if (!await files.DeleteAsync(f)) return false;
                f.Status = FrameStatus.Deleted;
            } else {
                var path = await files.MoveToDiscardAsync(f);
                if (path == null) return false;
                f.FilePath = path;
                f.Status = FrameStatus.Discarded;
            }
            if (SelectedFrame == f) SelectedFrame = null;
            return true;
        }

        private async Task RemoveOneAsync(FrameRecord f, RejectAction action) {
            bool delete = action == RejectAction.Delete;
            if (delete && !prompt.Confirm(Loc.Get("Prompt_DeleteTitle"), Loc.Format("Prompt_Delete", f.FilePath))) return;
            if (!await RemoveAsync(f, action)) {
                prompt.Warn("ImageInsight", Loc.Format(delete ? "Prompt_DeleteFailed" : "Prompt_MoveFailed", f.FileName));
            }
        }

        /// <summary>Executa la simulació: actua sobre totes les imatges que es rebutjarien, de tots els grups.</summary>
        private async Task ExecuteRejectionAsync() {
            var targets = AllFrames.Where(f => f.IsActive && f.SimRejected).OrderBy(f => f.Number).ToList();
            if (targets.Count == 0) {
                prompt.Warn("ImageInsight", Loc.Get("Prompt_NothingToReject"));
                return;
            }
            var action = SelectedAction.Value;
            string list = string.Join("\n", targets.Take(12).Select(f => $"  #{f.Number}  {f.FileName}  ({f.RejectReasons})"));
            if (targets.Count > 12) list += "\n" + Loc.Format("Prompt_RejectMore", targets.Count - 12);
            if (!prompt.Confirm(Loc.Get("Prompt_RejectTitle"), Loc.Format("Prompt_Reject", SelectedAction.Label, targets.Count, list))) return;

            // Es recalcula una sola vegada al final, no per cada fitxer.
            int failed = 0;
            updating = true;
            try {
                foreach (var f in targets) {
                    if (f.IsOnDisk && !await RemoveAsync(f, action)) failed++;
                }
            } finally {
                updating = false;
                RecomputeAll();
            }
            if (failed > 0) prompt.Warn("ImageInsight", Loc.Format("Prompt_SomeFailed", failed, targets.Count));
        }

        // ---------------------------------------------------------------- gràfics

        /// <summary>
        /// Demana un redibuix. Tots els canvis fets en el mateix instant (imatge nova, grup, llindars...) en donen un de sol.
        /// </summary>
        private void RequestRender() {
            if (renderPending) return;
            renderPending = true;
            Application.Current.Dispatcher.BeginInvoke(DispatcherPriority.Render, () => {
                renderPending = false;
                RenderCharts();
            });
        }

        /// <summary>La vista s'ha obert: torna a dibuixar amb els colors actuals del tema.</summary>
        public void RefreshCharts() {
            theme = null;
            RequestRender();
        }

        /// <summary>Només es dibuixa el que es veu: el gràfic compacte o els sis del mode avançat.</summary>
        private void RenderCharts() {
            theme ??= ChartTheme.Current();
            if (IsCompact && ShowAllFrames) {
                CompactChart.RenderAll(AllFrames, f => groupMap[f.GroupKey].FilterFor(CompactMetricA),
                    f => groupMap[f.GroupKey].FilterFor(CompactMetricB), SelectedFrame, theme);
                return;
            }
            IEnumerable<FrameRecord> frames = SelectedGroup?.Frames ?? Enumerable.Empty<FrameRecord>();
            if (IsCompact) {
                CompactChart.Render(frames, CompactFilterA, SelectedFrame, theme, CompactFilterB);
            } else {
                foreach (var c in Charts) c.Render(frames, SelectedGroup?.FilterFor(c.Metric), SelectedFrame, theme);
            }
        }

        /// <summary>
        /// Seleccionar una imatge (clic al gràfic). A la vista de totes les imatges també selecciona el seu grup,
        /// perquè els quadres de llindar mostrin els d'aquella imatge.
        /// </summary>
        public void SelectFrameFromChart(FrameRecord frame) {
            if (frame == null) return;
            if (IsCompact && ShowAllFrames && groupMap.TryGetValue(frame.GroupKey, out var g) && g != SelectedGroup) {
                SelectedGroup = g;
            }
            SelectedFrame = frame;
        }

        /// <summary>Clic esquerre: selecciona la imatge. Si ja ho estava, o el clic és fora de les imatges, treu la selecció.</summary>
        public void ToggleFrameFromChart(FrameRecord frame) {
            if (frame == null || frame == SelectedFrame) SelectedFrame = null;
            else SelectFrameFromChart(frame);
        }
    }
}
