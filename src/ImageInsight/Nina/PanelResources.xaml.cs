using System.ComponentModel.Composition;
using System.Windows;

namespace ImageInsight.Nina {

    [Export(typeof(ResourceDictionary))]
    public partial class PanelResources : ResourceDictionary {

        public PanelResources() {
            InitializeComponent();
        }
    }
}
