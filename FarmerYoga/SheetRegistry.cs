using System.Globalization;

namespace FarmerYoga
{
    /// <summary>A sprite sheet declared by a content pack in Mods/ioicaleb.farmeryoga/Sheets.</summary>
    public sealed class SheetData
    {
        /// <summary>The body asset. Also used for female farmers if BodyFemale is missing.</summary>
        public string? Body { get; set; }

        /// <summary>The female body asset. Also used for male farmers if Body is missing.</summary>
        public string? BodyFemale { get; set; }

        public string? Shirt { get; set; }
        public string? Pants { get; set; }

        /// <summary>The pose size, like "64x132". Defaults to 16x32.</summary>
        public string? Size { get; set; }

        /// <summary>The shirt cell size on standard sheets. Defaults to 8x8.</summary>
        public string? ShirtSize { get; set; }

        /// <summary>Clothing to hide: shirt, pants, both, or none.</summary>
        public string? Hide { get; set; }

        /// <summary>Hair and accessory offsets by frame, for standard-size sheets.</summary>
        public Dictionary<int, int[]>? Offsets { get; set; }
    }

    /// <summary>A sheet ready to draw for the current farmer.</summary>
    public sealed record ResolvedSheet(string Id, string Body, string? Shirt, string? Pants, int Width, int Height, int PantsWidth, int PantsHeight, int ShirtWidth, int ShirtHeight, HiddenClothing Hidden, bool IsRegistered)
    {
        public bool IsFullPose => Width != SpriteOptions.VanillaWidth || Height != SpriteOptions.VanillaHeight;
        public int[] ClothingDimensions => new[] { PantsWidth, PantsHeight, ShirtWidth, ShirtHeight };

        /// <summary>Applies a size from an event command. HD clothing always matches the body's cell size.</summary>
        public ResolvedSheet WithPoseSize(int width, int height)
        {
            bool isFullPose = width != SpriteOptions.VanillaWidth || height != SpriteOptions.VanillaHeight;
            return this with
            {
                Width = width,
                Height = height,
                PantsWidth = width,
                PantsHeight = height,
                ShirtWidth = isFullPose ? width : 8,
                ShirtHeight = isFullPose ? height : 8
            };
        }
    }

    /// <summary>The pixel size of a loaded image.</summary>
    public readonly record struct ImageSize(int Width, int Height);

    /// <summary>What fy_check found for one sheet.</summary>
    public sealed record SheetCheckInput(string Id, ResolvedSheet Sheet, ImageSize? Male, ImageSize? Female, ImageSize? Shirt, ImageSize? Pants);

    public static class SheetRules
    {
        public static bool TryParseSize(string? text, int defaultWidth, int defaultHeight, out int width, out int height)
        {
            width = defaultWidth;
            height = defaultHeight;
            if (string.IsNullOrWhiteSpace(text))
                return true;

            string[] parts = text.Trim().Split('x', 'X');
            return parts.Length == 2
                && int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out width) && width > 0
                && int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out height) && height > 0;
        }

        /// <summary>Builds a sheet for this farmer, using the other body if theirs isn't provided.</summary>
        public static bool TryResolve(string id, SheetData data, bool isFemale, out ResolvedSheet? sheet, out string error)
        {
            sheet = null;
            error = "";

            string? body = isFemale ? data.BodyFemale ?? data.Body : data.Body ?? data.BodyFemale;
            if (string.IsNullOrWhiteSpace(body))
            {
                error = $"sheet '{id}' needs a Body or BodyFemale";
                return false;
            }
            if (!TryParseSize(data.Size, SpriteOptions.VanillaWidth, SpriteOptions.VanillaHeight, out int width, out int height))
            {
                error = $"sheet '{id}' has an invalid Size '{data.Size}'. Use a size like 64x132";
                return false;
            }

            bool isFullPose = width != SpriteOptions.VanillaWidth || height != SpriteOptions.VanillaHeight;
            if (!TryParseSize(data.ShirtSize, isFullPose ? width : 8, isFullPose ? height : 8, out int shirtWidth, out int shirtHeight))
            {
                error = $"sheet '{id}' has an invalid ShirtSize '{data.ShirtSize}'. Use a size like 8x8";
                return false;
            }

            HiddenClothing hidden = HiddenClothing.None;
            if (!string.IsNullOrWhiteSpace(data.Hide) && !SpriteOptions.TryParseHidden(data.Hide, out hidden))
            {
                error = $"sheet '{id}' has an invalid Hide '{data.Hide}'. Use shirt, pants, both, or none";
                return false;
            }

            sheet = new ResolvedSheet(id, body, data.Shirt, data.Pants, width, height, width, height, shirtWidth, shirtHeight, hidden, true);
            return true;
        }

        public static int CountBodyPoses(ImageSize image, int width, int height)
        {
            if (width == SpriteOptions.VanillaWidth && height == SpriteOptions.VanillaHeight)
                return Math.Min(image.Width / width, 6) * (image.Height / height);
            return image.Width / width * (image.Height / height);
        }

        /// <summary>Returns the problems in a sheet. Errors affect players, and warnings are worth reviewing.</summary>
        public static (List<string> Errors, List<string> Warnings) Check(SheetCheckInput input)
        {
            var errors = new List<string>();
            var warnings = new List<string>();
            ResolvedSheet sheet = input.Sheet;

            if (input.Male == null && input.Female == null)
            {
                errors.Add("no body image was found");
                return (errors, warnings);
            }
            if (input.Male == null || input.Female == null)
                warnings.Add($"only a {(input.Male == null ? "female" : "male")} body exists, so all farmers will use it");

            int? poses = null;
            foreach ((string label, ImageSize? image) in new[] { ("male body", input.Male), ("female body", input.Female) })
            {
                if (image is not { } size)
                    continue;
                if (size.Width < sheet.Width || size.Height < sheet.Height)
                {
                    errors.Add($"{label} is smaller than one {sheet.Width}x{sheet.Height} pose");
                    continue;
                }
                if (size.Width % sheet.Width != 0 || size.Height % sheet.Height != 0)
                    warnings.Add($"{label} ({size.Width}x{size.Height}) doesn't divide evenly into {sheet.Width}x{sheet.Height} poses");

                int count = CountBodyPoses(size, sheet.Width, sheet.Height);
                if (poses != null && poses != count)
                    errors.Add($"male and female bodies have different pose counts ({poses} and {count})");
                poses = poses == null ? count : Math.Min(poses.Value, count);
            }

            CheckClothing("shirt", input.Shirt, sheet.Shirt, sheet.ShirtWidth, sheet.ShirtHeight, poses, HiddenClothing.Shirt, sheet, errors, warnings);
            CheckClothing("pants", input.Pants, sheet.Pants, sheet.PantsWidth, sheet.PantsHeight, poses, HiddenClothing.Pants, sheet, errors, warnings);
            return (errors, warnings);
        }

        private static void CheckClothing(string label, ImageSize? image, string? asset, int width, int height, int? poses, HiddenClothing layer, ResolvedSheet sheet, List<string> errors, List<string> warnings)
        {
            if (image is not { } size)
            {
                if (sheet.Hidden.HasFlag(layer))
                    warnings.Add($"it hides the {label} but has no {label} art, so players who turn off hidden clothing will see the body art");
                else if (!string.IsNullOrWhiteSpace(asset))
                    errors.Add($"{label} asset '{asset}' wasn't found");
                return;
            }

            int count = size.Width / width * (size.Height / height);
            if (poses is int needed && count < needed)
            {
                string message = $"{label} has {count} poses but the body has {needed}";
                if (sheet.IsRegistered || sheet.IsFullPose)
                    errors.Add(message + ", so the missing poses will have no " + label);
                else
                    warnings.Add(message + ", so later poses will reuse earlier art");
            }
        }
    }
}
