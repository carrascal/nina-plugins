using System;
using System.Collections.Generic;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using ImageInsight.Core;
using NINA.Profile;
using NINA.Profile.Interfaces;

namespace ImageInsight.Nina {

    /// <summary>Opcions del plugin (Plugins > ImageInsight > Options). Es desen al perfil de N.I.N.A.</summary>
    public sealed class PluginOptions : ObservableObject {
        private static PluginOptions instance;
        private readonly PluginOptionsAccessor accessor;

        private PluginOptions(IProfileService profileService) {
            accessor = new PluginOptionsAccessor(profileService, Guid.Parse("14bd24fc-67c5-4b23-a027-a6f9f40e8180"));
            FilterA = new FilterOption(accessor, "FilterA", Core.FilterDefaults.Standard.A);
            FilterB = new FilterOption(accessor, "FilterB", Core.FilterDefaults.Standard.B);
            FilterA.PropertyChanged += (_, _) => OnPropertyChanged(nameof(FilterDefaults));
            FilterB.PropertyChanged += (_, _) => OnPropertyChanged(nameof(FilterDefaults));
            profileService.ProfileChanged += (_, _) => {
                FilterA.Reload();
                FilterB.Reload();
                OnPropertyChanged(string.Empty);
            };
        }

        /// <summary>La pàgina d'opcions i el panell comparteixen el mateix objecte: un canvi es veu a l'instant.</summary>
        public static PluginOptions Get(IProfileService profileService) => instance ??= new PluginOptions(profileService);

        /// <summary>Mostra el botó del mode avançat al panell. Per defecte, amagat.</summary>
        public bool ShowAdvanced {
            get => accessor.GetValueBoolean(nameof(ShowAdvanced), false);
            set {
                if (value == ShowAdvanced) return;
                accessor.SetValueBoolean(nameof(ShowAdvanced), value);
                OnPropertyChanged();
            }
        }

        public FilterOption FilterA { get; }

        public FilterOption FilterB { get; }

        /// <summary>Els percentatges es comparen amb la mitjana de tota la sessió; si no, amb la mòbil.</summary>
        public bool SessionAverage {
            get => accessor.GetValueBoolean(nameof(SessionAverage), Core.FilterDefaults.Standard.SessionAverage);
            set {
                if (value == SessionAverage) return;
                accessor.SetValueBoolean(nameof(SessionAverage), value);
                OnPropertyChanged();
            }
        }

        public static IReadOnlyList<AverageOption> AverageOptions => new[] {
            new AverageOption(true, Loc.Get("Opt_AverageSession")),
            new AverageOption(false, Loc.Get("Opt_AverageMoving")),
        };

        public FilterDefaults FilterDefaults => new(FilterA.Value, FilterB.Value, SessionAverage);
    }

    public sealed record AverageOption(bool Value, string Label);

    /// <summary>Un dels dos filtres bàsics a la pàgina d'opcions.</summary>
    public sealed class FilterOption : ObservableObject {
        private readonly PluginOptionsAccessor accessor;
        private readonly string prefix;
        private readonly FilterDefault standard;

        public FilterOption(PluginOptionsAccessor accessor, string prefix, FilterDefault standard) {
            this.accessor = accessor;
            this.prefix = prefix;
            this.standard = standard;
        }

        public bool Enabled {
            get => accessor.GetValueBoolean(prefix + nameof(Enabled), standard.Enabled);
            set { if (value != Enabled) { accessor.SetValueBoolean(prefix + nameof(Enabled), value); Reload(); } }
        }

        public MetricId Metric {
            get => ReadEnum(nameof(Metric), standard.Metric);
            set {
                if (value == Metric) return;
                Write(nameof(Threshold), string.Empty);   // un llindar d'HFR no té sentit per a les estrelles
                Write(nameof(Metric), value.ToString());
                Reload();
            }
        }

        public Comparator Comparator {
            get => ReadEnum(nameof(Comparator), standard.Comparator);
            set { if (value != Comparator) { Write(nameof(Comparator), value.ToString()); Reload(); } }
        }

        /// <summary>El percentatge o el llindar. Un llindar buit és automàtic; un valor incorrecte s'ignora.</summary>
        public string ValueText {
            get {
                double v = Value.Value;
                return double.IsNaN(v) ? string.Empty : v.ToString("0.####", CultureInfo.CurrentCulture);
            }
            set {
                bool percent = Comparator == Comparator.WorstPercent;
                bool empty = string.IsNullOrWhiteSpace(value);
                if (RejectionFilter.TryParse(value, out var v) ? !percent || (v >= 0 && v <= 100) : empty && !percent) {
                    Write(percent ? nameof(Percent) : nameof(Threshold), empty ? string.Empty : v.ToString("R", CultureInfo.InvariantCulture));
                }
                Reload();
            }
        }

        public FilterDefault Value => new(Enabled, Metric, Comparator, Comparator == Comparator.WorstPercent ? Percent : Threshold);

        private double Percent => RejectionFilter.TryParse(Read(nameof(Percent)), out var v) ? v : standard.Value;

        private double Threshold => RejectionFilter.TryParse(Read(nameof(Threshold)), out var v) ? v : double.NaN;

        public void Reload() => OnPropertyChanged(string.Empty);

        private T ReadEnum<T>(string name, T fallback) where T : struct, Enum =>
            Enum.TryParse<T>(Read(name), out var v) && Enum.IsDefined(v) ? v : fallback;

        private string Read(string name) => accessor.GetValueString(prefix + name, string.Empty);

        private void Write(string name, string value) => accessor.SetValueString(prefix + name, value);
    }
}
