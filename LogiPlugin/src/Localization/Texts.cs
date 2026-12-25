namespace Loupedeck.InstantActionsUnrealPlugin
{
    using System;
    using System.Collections.Generic;
    using System.IO;

    // Translations of the texts drawn at run time (button labels, notifications), from translations.tsv:
    // the first column is the English text, the header row holds the language codes.
    // The Options+ action list uses package/localization/*.xliff, generated from the same table.
    internal static class Texts
    {
        private static readonly Dictionary<String, Dictionary<String, String>> Tables = Load();

        // Returns the English text when there is no translation.
        public static String Localize(this Plugin plugin, String text)
        {
            var language = plugin?.Localization?.CurrentLanguage;
            return language is { Length: >= 2 }
                && text != null
                && Tables.TryGetValue(language.Substring(0, 2), out var table)
                && table.TryGetValue(text, out var translated)
                    ? translated
                    : text;
        }

        private static Dictionary<String, Dictionary<String, String>> Load()
        {
            var tables = new Dictionary<String, Dictionary<String, String>>(StringComparer.OrdinalIgnoreCase);
            using var stream = typeof(Texts).Assembly.GetManifestResourceStream("Loupedeck.InstantActionsUnrealPlugin.Localization.translations.tsv");
            if (stream == null)
            {
                return tables;
            }

            using var reader = new StreamReader(stream);
            var languages = (reader.ReadLine() ?? "").Split('\t');
            foreach (var language in languages)
            {
                tables[language] = new Dictionary<String, String>();
            }

            while (reader.ReadLine() is { } line)
            {
                var cells = line.Split('\t');
                for (var i = 1; i < cells.Length && i < languages.Length; i++)
                {
                    tables[languages[i]][cells[0]] = cells[i];
                }
            }

            return tables;
        }
    }
}
