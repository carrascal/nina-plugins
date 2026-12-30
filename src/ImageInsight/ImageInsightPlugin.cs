using System.ComponentModel.Composition;
using NINA.Plugin;
using NINA.Plugin.Interfaces;
using NINA.Profile.Interfaces;

namespace ImageInsight {

    /// <summary>
    /// Punt d'entrada del plugin. La feina la fa el panell dockable (<see cref="Nina.ImageInsightPanelVM"/>).
    /// </summary>
    [Export(typeof(IPluginManifest))]
    public class ImageInsightPlugin : PluginBase {

        [ImportingConstructor]
        public ImageInsightPlugin(IProfileService profileService) {
            Options = Nina.PluginOptions.Get(profileService);
        }

        /// <summary>Opcions, enllaçades des de la plantilla "ImageInsight_Options".</summary>
        public Nina.PluginOptions Options { get; }
    }
}
