namespace Loupedeck.InstantActionsUnrealPlugin
{
    using System;
    using System.Collections.Concurrent;
    using System.IO;
    using System.Reflection;

    // Draws a Tabler outline icon (embedded in the assembly, MIT licence) in a given colour.
    internal static class IconRenderer
    {
        public const String Normal = "#E8EAED";
        public const String Active = "#3DA9FC";
        public const String Warning = "#FFB020";
        public const String Danger = "#FF5C5C";
        public const String Dim = "#6B7078";

        private static readonly Assembly Assembly = typeof(IconRenderer).Assembly;
        private static readonly ConcurrentDictionary<String, String> Svgs = new ConcurrentDictionary<String, String>();
        private static readonly ConcurrentDictionary<(String, String, PluginImageSize), BitmapImage> Images =
            new ConcurrentDictionary<(String, String, PluginImageSize), BitmapImage>();

        public static BitmapImage Render(String icon, String color, PluginImageSize size) =>
            Images.GetOrAdd((icon, color, size), key => Draw(key.Item1, key.Item2, key.Item3));

        private static BitmapImage Draw(String icon, String color, PluginImageSize size)
        {
            var px = size switch
            {
                PluginImageSize.Width60 => 60,
                PluginImageSize.Width116 => 116,
                PluginImageSize.Width90 => 90,
                _ => 80,
            };
            var glyphPx = (Int32)(px * 0.64);

            var svg = (LoadSvg(icon) ?? LoadSvg("point") ?? "")
                .Replace("stroke=\"currentColor\"", $"stroke=\"{color}\"")
                .Replace("width=\"24\"", $"width=\"{glyphPx}\"")
                .Replace("height=\"24\"", $"height=\"{glyphPx}\"");

            try
            {
                var glyph = BitmapImage.FromSvg(svg);
                using var builder = new BitmapBuilder(size);
                builder.Clear(BitmapColor.Transparent);
                var offset = (builder.Width - glyphPx) / 2;
                builder.DrawImage(glyph, offset, offset);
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
