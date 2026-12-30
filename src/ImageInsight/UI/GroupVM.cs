using System.Collections.Generic;
using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using ImageInsight.Core;

namespace ImageInsight.UI {

    /// <summary>Un grup d'imatges equivalents amb els seus filtres de rebuig.</summary>
    public sealed class GroupVM : ObservableObject {
        private int frameCount;
        private int rejected;
        private int disabled;
        private int removed;

        public GroupVM(FrameGroupKey key) {
            Key = key;
            Filters = new ObservableCollection<RejectionFilter>(RejectionFilter.CreateDefaults());
        }

        public FrameGroupKey Key { get; }

        public string Label => Key.Label;

        public List<FrameRecord> Frames { get; } = new();

        /// <summary>Un filtre per mètrica, en l'ordre de <see cref="MetricId"/>.</summary>
        public ObservableCollection<RejectionFilter> Filters { get; }

        public RejectionFilter FilterFor(MetricId metric) => Filters[(int)metric];

        /// <summary>Imatges actives (al disc i incloses a les estadístiques).</summary>
        public int FrameCount { get => frameCount; private set => SetProperty(ref frameCount, value); }

        /// <summary>Imatges que es rebutjarien amb els filtres actuals.</summary>
        public int Rejected { get => rejected; private set => SetProperty(ref rejected, value); }

        public int Disabled { get => disabled; private set => SetProperty(ref disabled, value); }

        /// <summary>Imatges ja mogudes o eliminades.</summary>
        public int Removed { get => removed; private set => SetProperty(ref removed, value); }

        public void Update(SelectionSummary s) {
            FrameCount = s.Active;
            Rejected = s.Rejected;
            Disabled = s.Disabled;
            Removed = s.Removed;
        }
    }
}
