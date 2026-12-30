using System;
using System.Collections.Specialized;
using System.ComponentModel.Composition;
using System.Windows;
using System.Windows.Media;
using ImageInsight.Core;
using ImageInsight.UI;
using NINA.Equipment.Interfaces.ViewModel;
using NINA.Profile.Interfaces;
using NINA.WPF.Base.Interfaces.Mediator;
using NINA.WPF.Base.Interfaces.ViewModel;
using NINA.WPF.Base.ViewModel;

namespace ImageInsight.Nina {

    /// <summary>
    /// Panell dockable de la pantalla Imaging. N.I.N.A. el crea en arrencar, encara que estigui tancat,
    /// de manera que la recollida d'imatges funciona sempre.
    /// </summary>
    [Export(typeof(IDockableVM))]
    public class ImageInsightPanelVM : DockableVM {
        private readonly FrameCollector collector;

        [ImportingConstructor]
        public ImageInsightPanelVM(IProfileService profileService, IImageSaveMediator imageSaveMediator,
                                   IImageHistoryVM imageHistory) : base(profileService) {
            Title = "ImageInsight";

            // Idioma de la interfície: el de N.I.N.A. (anglès si no hi ha traducció).
            string culture = null;
            try { culture = profileService.ActiveProfile?.ApplicationSettings?.Culture; } catch { }
            Loc.SetLanguage(culture ?? System.Globalization.CultureInfo.CurrentUICulture.Name);

            var geometry = new GeometryGroup();
            geometry.Children.Add(Geometry.Parse("M0,16 L0,9 L3,9 L3,16 Z M5,16 L5,4 L8,4 L8,16 Z M10,16 L10,7 L13,7 L13,16 Z M15,16 L15,1 L18,1 L18,16 Z"));
            geometry.Freeze();
            ImageGeometry = geometry;

            Selection = new FrameSelectionVM(new FrameFileActions(), new MessageBoxPrompt());

            var options = PluginOptions.Get(profileService);
            void ApplyOptions() {
                Selection.AllowAdvanced = options.ShowAdvanced;
                Selection.ApplyDefaults(options.FilterDefaults);
            }
            ApplyOptions();
            options.PropertyChanged += (_, _) => Application.Current?.Dispatcher?.BeginInvoke(ApplyOptions);

            // La roda dentada de la capçalera del panell (com a l'HFR History) obre i tanca els filtres.
            HasSettings = true;
            PropertyChanged += (_, e) => {
                if (e.PropertyName == nameof(SettingsVisible) && Selection.ShowFilters != SettingsVisible) Selection.ShowFilters = SettingsVisible;
            };
            Selection.PropertyChanged += (_, e) => {
                if (e.PropertyName == nameof(FrameSelectionVM.ShowFilters) && SettingsVisible != Selection.ShowFilters) SettingsVisible = Selection.ShowFilters;
            };
            collector = new FrameCollector(imageSaveMediator,
                frame => Application.Current?.Dispatcher?.BeginInvoke(() => Selection.AddFrame(frame)));

            // Autofocus: la mateixa llista que fa servir l'HFR History.
            imageHistory.AutoFocusPoints.CollectionChanged += (_, e) => {
                if (e.Action != NotifyCollectionChangedAction.Add) return;
                var time = DateTime.Now;
                Application.Current?.Dispatcher?.BeginInvoke(() => Selection.AddAutofocus(time));
            };
        }

        public FrameSelectionVM Selection { get; }
    }
}
