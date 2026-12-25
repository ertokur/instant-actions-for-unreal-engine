namespace Loupedeck.InstantActionsUnrealPlugin
{
    using System;
    using System.Collections.Concurrent;
    using System.IO;
    using System.Reflection;

    // Draws a Tabler outline icon (embedded in the assembly, MIT licence) in a given colour.
    internal static class IconRenderer
    {
        // The colour of the standard Logi Options+ symbols. Such icons stay vector images, so that
        // Options+ can recolour them for its light and dark themes.
        public const String Normal = "#E2E2E2";
        public const String Active = "#3DA9FC";
        public const String Warning = "#FFB020";
        public const String Danger = "#FF5C5C";
        public const String Dim = "#8A9099";

        private static readonly Assembly Assembly = typeof(IconRenderer).Assembly;
        private static readonly ConcurrentDictionary<String, String> Svgs = new ConcurrentDictionary<String, String>();
        private static readonly ConcurrentDictionary<(String, String, PluginImageSize), BitmapImage> Images =
            new ConcurrentDictionary<(String, String, PluginImageSize), BitmapImage>();

        public static BitmapImage Render(String icon, String color, PluginImageSize size) =>
            Images.GetOrAdd((icon, color, size), key => Draw(key.Item1, key.Item2, key.Item3));

        private static BitmapImage Draw(String icon, String color, PluginImageSize size)
        {
            try
            {
                if (color == Normal)
                {
                    var symbol = LoadSvg(icon) ?? LoadSvg("point") ?? "";
                    return BitmapImage.FromSvg(symbol.Replace("stroke=\"currentColor\"", $"stroke=\"{Normal}\""));
                }

                using var builder = new BitmapBuilder(size);
                builder.Clear(BitmapColor.Transparent);

                var glyphPx = (Int32)(builder.Width * 0.64);
                var svg = (LoadSvg(icon) ?? LoadSvg("point") ?? "")
                    .Replace("stroke=\"currentColor\"", $"stroke=\"{color}\"")
                    .Replace("width=\"24\"", $"width=\"{glyphPx}\"")
                    .Replace("height=\"24\"", $"height=\"{glyphPx}\"");

                // FromSvg returns a vector image, which BitmapBuilder cannot draw: rasterize it first.
                using var vector = BitmapImage.FromSvg(svg);
                using var glyph = BitmapImage.FromBase64String(vector.ToBitmapBase64String(glyphPx));
                builder.DrawImage(glyph, (builder.Width - glyph.Width) / 2, (builder.Height - glyph.Height) / 2);
                return builder.ToImage();
            }
            catch (Exception ex)
            {
                PluginLog.Warning(ex, $"Cannot draw icon '{icon}'");
                return null;
            }
        }

        private static String LoadSvg(String icon) => Svgs.GetOrAdd(icon, name =>
        {
            var resource = $"Loupedeck.InstantActionsUnrealPlugin.Icons.{name}.svg";
            using var stream = Assembly.GetManifestResourceStream(resource);
            if (stream == null)
            {
                return null;
            }

            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        });
    }
}
