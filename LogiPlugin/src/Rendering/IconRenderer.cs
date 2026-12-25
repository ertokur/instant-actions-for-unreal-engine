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

        // The plugin cannot know the theme, so every state colour has a contrast of at least 3:1
        // on both the white and the dark ring.
        public const String Active = "#1C9A55";
        public const String Success = Active;
        public const String Warning = "#D07000";
        public const String Danger = "#E5484D";
        public const String Dim = "#8A9099";

        private static readonly Assembly Assembly = typeof(IconRenderer).Assembly;
        private static readonly ConcurrentDictionary<String, String> Svgs = new ConcurrentDictionary<String, String>();
        private static readonly ConcurrentDictionary<(String, String, PluginImageSize, Int32), BitmapImage> Images =
            new ConcurrentDictionary<(String, String, PluginImageSize, Int32), BitmapImage>();

        // badge: a number drawn in the corner (0 = none, more than 99 is shown as "99+").
        public static BitmapImage Render(String icon, String color, PluginImageSize size, Int32 badge = 0) =>
            Images.GetOrAdd((icon, color, size, Math.Clamp(badge, 0, 100)), key => Draw(key.Item1, key.Item2, key.Item3, key.Item4));

        private static BitmapImage Draw(String icon, String color, PluginImageSize size, Int32 badge)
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
                    .Replace("stroke=\"currentColor\"", "stroke=\"url(#state)\"")
                    .Replace("fill=\"none\"", "fill=\"none\" fill-opacity=\"0\"")
                    .Replace("</svg>", Gradient("state", color) + "</svg>")
                    .Replace("stroke-width=\"2\"", "stroke-width=\"2.4\"")
                    .Replace("width=\"24\"", $"width=\"{glyphPx}\"")
                    .Replace("height=\"24\"", $"height=\"{glyphPx}\"");

                // FromSvg returns a vector image, which BitmapBuilder cannot draw: rasterize it first.
                using var vector = BitmapImage.FromSvg(svg);
                using var glyph = BitmapImage.FromBase64String(vector.ToBitmapBase64String(glyphPx));
                builder.DrawImage(glyph, (builder.Width - glyph.Width) / 2, (builder.Height - glyph.Height) / 2);

                // A mark under the symbol, so that "on" does not depend on the colour alone.
                if (color != Dim && badge == 0)
                {
                    var mark = new BitmapColor(
                        Convert.ToByte(color.Substring(1, 2), 16), Convert.ToByte(color.Substring(3, 2), 16), Convert.ToByte(color.Substring(5, 2), 16));
                    builder.FillCircle(builder.Width / 2f, builder.Height * 0.93f, builder.Width * 0.045f, mark);
                }

                if (badge > 0)
                {
                    var radius = builder.Width * 0.2f;
                    builder.FillCircle(builder.Width - radius, radius, radius, new BitmapColor(0xD9, 0x2D, 0x2D));
                    builder.DrawText(
                        badge > 99 ? "99+" : badge.ToString(),
                        (Int32)(builder.Width - (2 * radius)), 0, (Int32)(2 * radius), (Int32)(2 * radius),
                        BitmapColor.White, (Int32)(radius * (badge > 99 ? 0.85f : 1.1f)));
                }

                return builder.ToImage();
            }
            catch (Exception ex)
            {
                PluginLog.Warning(ex, $"Cannot draw icon '{icon}'");
                return null;
            }
        }

        // The rasterizer paints every plain SVG colour white, even fill="none" of a shape with a gradient
        // stroke (hence fill-opacity). Gradients keep their colours, so a colour is written as a gradient of one colour. User space units: with the default ones
        // straight lines, whose bounding box is empty, are not drawn.
        private static String Gradient(String id, String color)
        {
            var stop = $"stop-color=\"{color}\"";
            return $"<defs><linearGradient id=\"{id}\" gradientUnits=\"userSpaceOnUse\" x1=\"0\" y1=\"0\" x2=\"24\" y2=\"0\">"
                + $"<stop offset=\"0\" {stop}/><stop offset=\"1\" {stop}/></linearGradient></defs>";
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
