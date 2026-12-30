using System.Windows;
using System.Windows.Media;
using OxyPlot;

namespace ImageInsight.UI {

    /// <summary>Colors dels gràfics. El text i la quadrícula s'agafen del tema de N.I.N.A. si existeix.</summary>
    public sealed class ChartTheme {
        public OxyColor Text { get; init; } = OxyColor.FromRgb(0xDD, 0xDD, 0xDD);
        public OxyColor Grid { get; init; } = OxyColor.FromAColor(60, OxyColor.FromRgb(0xAA, 0xAA, 0xAA));
        public OxyColor Accepted { get; init; } = OxyColor.FromRgb(0x2F, 0x6F, 0xC6);
        public OxyColor Rejected { get; init; } = OxyColor.FromRgb(0xE0, 0x4F, 0x4F);
        public OxyColor Disabled { get; init; } = OxyColor.FromRgb(0x70, 0x70, 0x70);
        public OxyColor Selected { get; init; } = OxyColor.FromRgb(0xF5, 0xA6, 0x23);
        public OxyColor Median { get; init; } = OxyColor.FromRgb(0x9B, 0xD3, 0x8F);
        public OxyColor Threshold { get; init; } = OxyColor.FromRgb(0xFF, 0x6B, 0x6B);
        public OxyColor Line { get; init; } = OxyColor.FromAColor(140, OxyColor.FromRgb(0x5A, 0x9B, 0xF0));

        /// <summary>Colors de les dues sèries del gràfic compacte (els mateixos que els indicadors de la vista).</summary>
        public OxyColor SeriesA { get; init; } = OxyColor.FromRgb(0x5A, 0x9B, 0xF0);
        public OxyColor SeriesB { get; init; } = OxyColor.FromRgb(0x4D, 0xC9, 0xA0);

        public static ChartTheme Current() {
            var text = Lookup("PrimaryBrush");
            var border = Lookup("BorderBrush");
            return new ChartTheme {
                Text = text ?? OxyColor.FromRgb(0xDD, 0xDD, 0xDD),
                Grid = border.HasValue ? OxyColor.FromAColor(90, border.Value) : OxyColor.FromAColor(60, OxyColor.FromRgb(0xAA, 0xAA, 0xAA)),
            };
        }

        private static OxyColor? Lookup(string key) {
            if (Application.Current?.TryFindResource(key) is SolidColorBrush b) {
                var c = b.Color;
                return OxyColor.FromArgb(c.A, c.R, c.G, c.B);
            }
            return null;
        }
    }
}
