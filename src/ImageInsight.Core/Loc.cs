using System.Collections.Generic;
using System.Globalization;

namespace ImageInsight.Core {

    /// <summary>
    /// Traduccions del plugin. Segueix l'idioma configurat a N.I.N.A. (Options > General > Language);
    /// si no hi ha traducció per a aquest idioma, s'usa l'anglès.
    /// Les taules són en codi (sense assemblies satèl·lit) perquè N.I.N.A. carrega els plugins en
    /// AssemblyLoadContexts propis.
    /// </summary>
    public sealed class Loc {

        public static Loc Instance { get; } = new();

        private static readonly Dictionary<string, IReadOnlyDictionary<string, string>> Tables = new() {
            ["en"] = Strings.En,
            ["ca"] = Strings.Ca,
            ["es"] = Strings.Es,
        };

        public static string Language { get; private set; } = "en";

        /// <summary>Tria l'idioma a partir d'un nom de cultura ("en-GB", "ca-ES", "es"...).</summary>
        public static void SetLanguage(string cultureName) {
            string lang = "en";
            if (!string.IsNullOrWhiteSpace(cultureName)) {
                try {
                    lang = CultureInfo.GetCultureInfo(cultureName).TwoLetterISOLanguageName;
                } catch (CultureNotFoundException) {
                    lang = cultureName.Split('-')[0].ToLowerInvariant();
                }
            }
            Language = Tables.ContainsKey(lang) ? lang : "en";
        }

        /// <summary>Accés des de XAML: <c>{Binding [Key], Source={x:Static core:Loc.Instance}}</c>.</summary>
        public string this[string key] => Get(key);

        public static string Get(string key) {
            if (Tables[Language].TryGetValue(key, out var text)) return text;
            if (Strings.En.TryGetValue(key, out text)) return text;
            return key;
        }

        public static string Format(string key, params object[] args) =>
            string.Format(CultureInfo.CurrentCulture, Get(key), args);
    }
}
