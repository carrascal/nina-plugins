using System.Threading.Tasks;
using ImageInsight.Core;

namespace ImageInsight.UI {

    /// <summary>Operacions sobre els fitxers d'imatge. La interfície permet provar el panell sense tocar el disc.</summary>
    public interface IFrameFileActions {

        /// <summary>Mou el fitxer a la carpeta de descartats. Retorna el camí nou, o null si ha fallat.</summary>
        Task<string> MoveToDiscardAsync(FrameRecord frame);

        /// <summary>Envia el fitxer a la paperera de reciclatge. Retorna true si s'ha fet.</summary>
        Task<bool> DeleteAsync(FrameRecord frame);

        void RevealInExplorer(FrameRecord frame);
    }

    public interface IUserPrompt {

        bool Confirm(string title, string message);

        void Warn(string title, string message);

        void Info(string title, string message);
    }

    public enum RejectAction {
        MoveToDiscard,
        Delete
    }

    public sealed record RejectActionOption(RejectAction Value, string Label);
}
