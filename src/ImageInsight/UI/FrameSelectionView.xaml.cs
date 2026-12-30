using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using ImageInsight.Core;
using OxyPlot;
using OxyPlot.Wpf;

namespace ImageInsight.UI {

    public partial class FrameSelectionView : UserControl {

        public FrameSelectionView() {
            InitializeComponent();
        }

        private FrameSelectionVM VM => DataContext as FrameSelectionVM;

        private void PlotView_Loaded(object sender, RoutedEventArgs e) {
            if (sender is PlotView pv) {
                // Res del comportament d'OxyPlot (ni finestres emergents): el ratolí el gestiona aquesta classe.
                var controller = new PlotController();
                controller.UnbindAll();
                pv.Controller = controller;
            }
            Attach(sender as PlotView);
            VM?.RefreshCharts();
        }

        private void PlotView_DataContextChanged(object sender, DependencyPropertyChangedEventArgs e) {
            if (sender is PlotView { IsLoaded: true } pv) Attach(pv);
        }

        private void PlotView_Unloaded(object sender, RoutedEventArgs e) => Release(sender as PlotView);

        /// <summary>
        /// Quan N.I.N.A. desacobla o torna a acoblar el panell, crea una vista nova i l'antiga pot continuar viva una estona.
        /// OxyPlot només admet una vista per gràfic ("This PlotModel is already in use by some other PlotView control"):
        /// el té l'última que s'ha obert i les altres el deixen anar.
        /// </summary>
        private static void Attach(PlotView pv) {
            if (pv?.DataContext is not ChartPanelVM chart) return;
            if (chart.View is PlotView old && old != pv) Release(old);
            chart.View = pv;
            pv.SetBinding(PlotViewBase.ModelProperty, new Binding(nameof(ChartPanelVM.Model)) { Source = chart });
        }

        private static void Release(PlotView pv) {
            if (pv == null) return;
            BindingOperations.ClearBinding(pv, PlotViewBase.ModelProperty);
            pv.Model = null;
        }
        private void PlotView_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e) {
            // Doble clic, línies de llindar (es poden arrossegar) i, si no, selecció.
            if (sender is PlotView pv && pv.DataContext is ChartPanelVM chart) {
                var p = e.GetPosition(pv);
                // Doble clic sobre un punt: mou el fitxer a la carpeta de descartats, com l'opció del menú.
                if (e.ClickCount == 2 && VM != null && chart.HitPoint(new ScreenPoint(p.X, p.Y)) is FrameRecord target) {
                    if (VM.DiscardFrameCommand.CanExecute(target)) VM.DiscardFrameCommand.Execute(target);
                    e.Handled = true;
                    return;
                }
                if (e.ClickCount > 2) return;
                var handle = chart.HitThreshold(new ScreenPoint(p.X, p.Y));
                if (handle != null) {
                    chart.BeginThresholdDrag(handle);
                    pv.CaptureMouse();
                    e.Handled = true;
                    return;
                }
                // Amb zoom, el botó esquerre també desplaça el gràfic: se sap si era un clic quan es deixa anar.
                if (chart.IsZoomed) {
                    panning = true;
                    panMoved = false;
                    panX = p.X;
                    chart.BeginPan(p.X);
                    pv.CaptureMouse();
                    e.Handled = true;
                    return;
                }
            }
            VM?.ToggleFrameFromChart(HitTest(sender, e));
        }

        private const double PanStartPixels = 4;
        private bool panning, panMoved;
        private double panX;

        /// <summary>Rodeta: zoom horitzontal al voltant del punter.</summary>
        private void PlotView_PreviewMouseWheel(object sender, MouseWheelEventArgs e) {
            if (sender is not PlotView pv || pv.DataContext is not ChartPanelVM chart) return;
            if (panning || chart.IsDraggingThreshold) { e.Handled = true; return; }
            var p = e.GetPosition(pv);
            e.Handled = chart.ZoomAt(new ScreenPoint(p.X, p.Y), e.Delta / 120.0);
        }

        private void PlotView_PreviewMouseMove(object sender, MouseEventArgs e) {
            if (sender is not PlotView pv || pv.DataContext is not ChartPanelVM chart) return;
            var p = e.GetPosition(pv);
            if (chart.IsDraggingThreshold) {
                chart.DragThresholdTo(p.Y);
                e.Handled = true;
                return;
            }
            if (panning) {
                if (!panMoved && System.Math.Abs(p.X - panX) < PanStartPixels) return;
                panMoved = true;
                pv.Cursor = Cursors.SizeWE;
                chart.PanTo(p.X);
                e.Handled = true;
                return;
            }
            pv.Cursor = chart.HitThreshold(new ScreenPoint(p.X, p.Y)) != null ? Cursors.SizeNS : null;
        }

        private void PlotView_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e) {
            if (sender is PlotView pv && pv.DataContext is ChartPanelVM chart && chart.IsDraggingThreshold) {
                pv.ReleaseMouseCapture();   // LostMouseCapture acaba l'arrossegament
                e.Handled = true;
            } else if (panning) {
                bool click = !panMoved;
                ((UIElement)sender).ReleaseMouseCapture();
                if (click) VM?.ToggleFrameFromChart(HitTest(sender, e));
                e.Handled = true;
            }
        }

        private void PlotView_LostMouseCapture(object sender, MouseEventArgs e) {
            panning = false;
            if (sender is PlotView pv && pv.DataContext is ChartPanelVM chart) {
                chart.EndThresholdDrag();
                pv.Cursor = null;
            }
        }

        private void PlotView_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e) {
            var frame = HitTest(sender, e);
            if (frame == null || VM == null) return;
            VM.SelectFrameFromChart(frame);
            ShowFrameMenu((FrameworkElement)sender, frame);
            e.Handled = true;
        }

        private static FrameRecord HitTest(object sender, MouseEventArgs e) {
            if (sender is PlotView pv && pv.DataContext is ChartPanelVM chart) {
                var p = e.GetPosition(pv);
                return chart.HitTest(new ScreenPoint(p.X, p.Y));
            }
            return null;
        }

        private void FramesGrid_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e) {
            var dep = e.OriginalSource as DependencyObject;
            while (dep != null && dep is not DataGridRow) dep = VisualTreeHelper.GetParent(dep);
            if (dep is DataGridRow row && row.Item is FrameRecord frame && VM != null) {
                VM.SelectedFrame = frame;
                ShowFrameMenu(row, frame);
                e.Handled = true;
            }
        }

        private void ShowFrameMenu(FrameworkElement target, FrameRecord frame) {
            var vm = VM;
            var menu = new ContextMenu { PlacementTarget = target, Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint };
            menu.Items.Add(new MenuItem { Header = Text($"#{frame.Number}  {frame.FileName}"), IsEnabled = false });
            Add(menu, Loc.Get("Menu_Info"), vm.ShowInfoCommand, frame);
            menu.Items.Add(new Separator());
            Add(menu, Loc.Get("Menu_Disable"), vm.DisableFrameCommand, frame);
            Add(menu, Loc.Get("Menu_Enable"), vm.EnableFrameCommand, frame);
            menu.Items.Add(new Separator());
            Add(menu, Loc.Format("Menu_Discard", Loc.Get("DiscardFolder")), vm.DiscardFrameCommand, frame);
            Add(menu, Loc.Get("Menu_Delete"), vm.DeleteFrameCommand, frame);
            menu.Items.Add(new Separator());
            Add(menu, Loc.Get("Menu_Reveal"), vm.RevealFrameCommand, frame);
            menu.IsOpen = true;
        }

        private static void Add(ContextMenu menu, string header, ICommand command, object parameter) {
            menu.Items.Add(new MenuItem { Header = Text(header), Command = command, CommandParameter = parameter });
        }

        // Un TextBlock evita que WPF interpreti "_" com a tecla d'accés.
        private static TextBlock Text(string s) => new() { Text = s };
    }
}
