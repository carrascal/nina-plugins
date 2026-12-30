using System.Windows;
using ImageInsight.UI;
using NINA.Core.MyMessageBox;

namespace ImageInsight.Nina {

    /// <summary>Preguntes i avisos amb el quadre de diàleg de N.I.N.A., que segueix el seu tema.</summary>
    public sealed class MessageBoxPrompt : IUserPrompt {

        public bool Confirm(string title, string message) =>
            MyMessageBox.Show(message, title, MessageBoxButton.YesNo, MessageBoxResult.No) == MessageBoxResult.Yes;

        public void Warn(string title, string message) =>
            MyMessageBox.Show(message, title, MessageBoxButton.OK, MessageBoxResult.OK);

        public void Info(string title, string message) => Warn(title, message);
    }
}
