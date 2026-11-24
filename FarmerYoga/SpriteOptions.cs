using Microsoft.Xna.Framework;

namespace FarmerYoga
{
    /// <summary>The optional settings on a changeFarmerSprite command.</summary>
    public sealed class SpriteOptions
    {
        public const int VanillaWidth = 16;
        public const int VanillaHeight = 32;
        private const int VanillaColumns = 6;

        public int? Width { get; private set; }
        public int? Height { get; private set; }

        /// <summary>The clothing to hide, or null to use the sheet's own setting.</summary>
        public HiddenClothing? Hidden { get; private set; }

        /// <summary>Parses: changeFarmerSprite &lt;sheet&gt; [&lt;width&gt; &lt;height&gt;] [hide shirt|pants|both|none].</summary>
        public static bool TryParse(string[] args, out SpriteOptions options, out string error)
        {
            options = new SpriteOptions();
            error = "";
            int i = 2;
            while (i < args.Length)
            {
                if (args[i].Equals("hide", StringComparison.OrdinalIgnoreCase))
                {
                    if (i + 1 >= args.Length || !TryParseHidden(args[i + 1], out HiddenClothing hidden))
                    {
                        error = "'hide' must be followed by shirt, pants, both, or none";
                        return false;
                    }
                    options.Hidden = hidden;
                    i += 2;
                }
                else if (int.TryParse(args[i], out int width))
                {
                    if (options.Width != null || i + 1 >= args.Length || !int.TryParse(args[i + 1], out int height) || width <= 0 || height <= 0)
                    {
                        error = "the sprite size must be one positive width and height, like '64 132'";
                        return false;
                    }
                    options.Width = width;
                    options.Height = height;
                    i += 2;
                }
                else
                {
                    error = $"unknown option '{args[i]}'";
                    return false;
                }
            }
            return true;
        }

        /// <summary>
        /// Converts a vanilla draw origin to an HD cell. Art scales with its width and stays
        /// anchored at the feet, so any extra height extends above the farmer's head.
        /// </summary>
        public static Vector2 GetFullPoseOrigin(Vector2 origin, int width, int height)
        {
            float pixelsPerVanillaPixel = width / (float)VanillaWidth;
            float extraHeight = height - VanillaHeight * pixelsPerVanillaPixel;
            return new Vector2(origin.X * pixelsPerVanillaPixel, origin.Y * pixelsPerVanillaPixel + extraHeight);
        }

        /// <summary>Gets a frame's cell. With wrapping off, frames past the sheet return null.</summary>
        public static Rectangle? GetCell(int sheetWidth, int sheetHeight, int cellWidth, int cellHeight, int frame, bool wrap = true)
        {
            int columns = sheetWidth / cellWidth;
            int rows = sheetHeight / cellHeight;
            if (columns <= 0 || rows <= 0)
                return null;
            if (!wrap && (frame < 0 || frame >= columns * rows))
                return null;
            int index = Math.Abs(frame) % (columns * rows);
            return new Rectangle(index % columns * cellWidth, index / columns * cellHeight, cellWidth, cellHeight);
        }

        /// <summary>Gets where the game reads a standard-size body pose.</summary>
        public static Rectangle GetStandardCell(int frame) =>
            new(frame % VanillaColumns * VanillaWidth, frame / VanillaColumns * VanillaHeight, VanillaWidth, VanillaHeight);

        /// <summary>Gets whether a standard-size pose exists on a body sheet.</summary>
        public static bool IsStandardFrameValid(int sheetWidth, int sheetHeight, int frame)
        {
            if (frame < 0)
                return false;
            Rectangle cell = GetStandardCell(frame);
            return cell.Right <= sheetWidth && cell.Bottom <= sheetHeight;
        }

        public static bool TryParseHidden(string value, out HiddenClothing hidden)
        {
            switch (value.Trim().ToLowerInvariant())
            {
                case "shirt": hidden = HiddenClothing.Shirt; return true;
                case "pants": hidden = HiddenClothing.Pants; return true;
                case "both": hidden = HiddenClothing.Shirt | HiddenClothing.Pants; return true;
                case "none": hidden = HiddenClothing.None; return true;
                default: hidden = HiddenClothing.None; return false;
            }
        }
    }
}
