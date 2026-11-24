using Microsoft.Xna.Framework;

namespace FarmerYoga
{
    /// <summary>Clothing a sprite swap should leave undrawn.</summary>
    [Flags]
    public enum HiddenClothing
    {
        None = 0,
        Shirt = 1,
        Pants = 2
    }

    /// <summary>The player's clothing colors. Each array is ordered light, mid, dark.</summary>
    public sealed record ClothingPalette(Color[] Shirt, Color[] Sleeve, Color[] Pants, Color[] Skin, Color[] Hair);

    /// <summary>Replaces reserved marker colors in clothing art with the player's real clothing colors.</summary>
    public static class ClothingMarkers
    {
        private const int Tolerance = 2;
        private const int SkinGroup = 3;
        private const int HairGroup = 4;

        private static readonly (Color Marker, int Group, int Shade)[] Markers =
        {
            (new Color(255, 0, 255), 0, 0),
            (new Color(204, 0, 204), 0, 1),
            (new Color(153, 0, 153), 0, 2),
            (new Color(0, 255, 255), 1, 0),
            (new Color(0, 204, 204), 1, 1),
            (new Color(0, 153, 153), 1, 2),
            (new Color(0, 255, 0), 2, 0),
            (new Color(0, 204, 0), 2, 1),
            (new Color(0, 153, 0), 2, 2),
            (new Color(255, 255, 0), SkinGroup, 0),
            (new Color(204, 204, 0), SkinGroup, 1),
            (new Color(153, 153, 0), SkinGroup, 2),
            (new Color(255, 128, 0), HairGroup, 0),
            (new Color(204, 102, 0), HairGroup, 1),
            (new Color(153, 77, 0), HairGroup, 2)
        };

        /// <summary>
        /// Recolors marker pixels in place. Returns whether the art contained any markers.
        /// Body art uses only skin and hair markers, and clothing art uses only clothing markers.
        /// </summary>
        public static bool Apply(Color[] pixels, ClothingPalette palette, HiddenClothing hidden, bool bodyMarkers = false)
        {
            bool found = false;
            for (int i = 0; i < pixels.Length; i++)
            {
                Color pixel = pixels[i];
                if (pixel.A == 0 || !TryFindMarker(pixel, out int group, out int shade) || group >= SkinGroup != bodyMarkers)
                    continue;

                found = true;
                if (bodyMarkers)
                {
                    pixels[i] = Premultiply((group == SkinGroup ? palette.Skin : palette.Hair)[shade], pixel.A);
                    continue;
                }

                bool isHidden = group == 2 ? hidden.HasFlag(HiddenClothing.Pants) : hidden.HasFlag(HiddenClothing.Shirt);
                if (isHidden)
                {
                    pixels[i] = Color.Transparent;
                    continue;
                }
                Color[] tones = group == 0 ? palette.Shirt : group == 1 ? palette.Sleeve : palette.Pants;
                pixels[i] = Premultiply(tones[shade], pixel.A);
            }
            return found;
        }

        /// <summary>Picks a garment's three most common colors, ordered light to dark.</summary>
        public static Color[] ExtractTones(IEnumerable<Color> pixels, Color fallback)
        {
            List<Color> common = pixels
                .Where(p => p.A == 255)
                .GroupBy(p => p.PackedValue)
                .OrderByDescending(g => g.Count())
                .ThenBy(g => g.Key)
                .Take(3)
                .Select(g => g.First())
                .OrderByDescending(Luminance)
                .ToList();

            if (common.Count == 0)
                common.Add(fallback);
            if (common.Count == 1)
                return new[] { common[0], Shade(common[0], 0.85f), Shade(common[0], 0.7f) };
            if (common.Count == 2)
                return new[] { common[0], Color.Lerp(common[0], common[1], 0.5f), common[1] };
            return common.ToArray();
        }

        private static bool TryFindMarker(Color pixel, out int group, out int shade)
        {
            // Game textures use premultiplied alpha, so soft edges must be converted before comparing.
            int r = pixel.R * 255 / pixel.A;
            int g = pixel.G * 255 / pixel.A;
            int b = pixel.B * 255 / pixel.A;
            foreach ((Color marker, int markerGroup, int markerShade) in Markers)
            {
                if (Math.Abs(r - marker.R) <= Tolerance && Math.Abs(g - marker.G) <= Tolerance && Math.Abs(b - marker.B) <= Tolerance)
                {
                    group = markerGroup;
                    shade = markerShade;
                    return true;
                }
            }
            group = shade = -1;
            return false;
        }

        private static Color Premultiply(Color color, byte alpha) =>
            new((byte)(color.R * alpha / 255), (byte)(color.G * alpha / 255), (byte)(color.B * alpha / 255), alpha);

        private static Color Shade(Color color, float amount) =>
            new((byte)(color.R * amount), (byte)(color.G * amount), (byte)(color.B * amount), color.A);

        private static float Luminance(Color color) => 0.299f * color.R + 0.587f * color.G + 0.114f * color.B;
    }
}
