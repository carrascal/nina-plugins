using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using ImageInsight.Core;
using ImageInsight.UI;
using Microsoft.VisualBasic.FileIO;
using NINA.Core.Utility;

namespace ImageInsight.Nina {

    /// <summary>
    /// Mou i elimina fitxers d'imatge. Tota acció queda al registre
    /// %LOCALAPPDATA%\NINA\ImageInsight\actions.log i al log de N.I.N.A.
    /// </summary>
    public sealed class FrameFileActions : IFrameFileActions {
        /// <summary>Nom de la carpeta de descartats en l'idioma de N.I.N.A. ("_rejected", "_descartats"...).</summary>
        public static string DiscardFolderName => Loc.Get("DiscardFolder");

        private static readonly object logLock = new();

        public static string ActionLogPath { get; } = System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NINA", "ImageInsight", "actions.log");

        public Task<string> MoveToDiscardAsync(FrameRecord frame) => Task.Run(() => {
            string src = frame.FilePath;
            try {
                if (string.IsNullOrEmpty(src) || !File.Exists(src)) {
                    Log($"ERROR move #{frame.Number}: file does not exist: {src}");
                    return null;
                }
                string dir = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(src), DiscardFolderName);
                Directory.CreateDirectory(dir);
                string dest = UniquePath(System.IO.Path.Combine(dir, System.IO.Path.GetFileName(src)));
                Retry(() => File.Move(src, dest));
                Log($"MOVE #{frame.Number} {src} -> {dest}  [{frame.RejectReasons}]");
                return dest;
            } catch (Exception ex) {
                Log($"ERROR move #{frame.Number} {src}: {ex.Message}");
                return null;
            }
        });

        public Task<bool> DeleteAsync(FrameRecord frame) => Task.Run(() => {
            string src = frame.FilePath;
            try {
                if (string.IsNullOrEmpty(src) || !File.Exists(src)) {
                    Log($"ERROR delete #{frame.Number}: file does not exist: {src}");
                    return false;
                }
                // Si un altre programa el té obert, falla aquí i avisa el plugin; si no, Windows mostraria el seu diàleg d'error.
                Retry(() => File.Open(src, FileMode.Open, FileAccess.Read, FileShare.None).Dispose());
                Retry(() => FileSystem.DeleteFile(src, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin));
                Log($"RECYCLE #{frame.Number} {src}  [{frame.RejectReasons}]");
                return true;
            } catch (Exception ex) {
                Log($"ERROR delete #{frame.Number} {src}: {ex.Message}");
                return false;
            }
        });

        public void RevealInExplorer(FrameRecord frame) {
            try {
                if (File.Exists(frame.FilePath)) {
                    Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{frame.FilePath}\"") { UseShellExecute = true });
                }
            } catch (Exception ex) {
                Logger.Error($"ImageInsight: could not open folder: {ex.Message}");
            }
        }

        /// <summary>Just després de desar, altres plugins poden tenir el fitxer obert un moment.</summary>
        private static void Retry(Action action) {
            for (int attempt = 1; ; attempt++) {
                try { action(); return; } catch (IOException) when (attempt < 4) { Thread.Sleep(300 * attempt); }
            }
        }

        private static string UniquePath(string path) {
            if (!File.Exists(path)) return path;
            string dir = System.IO.Path.GetDirectoryName(path);
            string name = System.IO.Path.GetFileNameWithoutExtension(path);
            string ext = System.IO.Path.GetExtension(path);
            for (int i = 1; ; i++) {
                string candidate = System.IO.Path.Combine(dir, $"{name}_{i}{ext}");
                if (!File.Exists(candidate)) return candidate;
            }
        }

        private static void Log(string message) {
            Logger.Info("ImageInsight: " + message);
            try {
                lock (logLock) {
                    Directory.CreateDirectory(System.IO.Path.GetDirectoryName(ActionLogPath));
                    File.AppendAllText(ActionLogPath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {message}{Environment.NewLine}");
                }
            } catch {
                // El registre propi és auxiliar; el de N.I.N.A. ja té la línia.
            }
        }
    }
}
