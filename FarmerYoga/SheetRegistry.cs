using System.Globalization;

namespace FarmerYoga
{
    /// <summary>A sprite sheet declared by a content pack in Mods/ioicaleb.farmeryoga/Sheets.</summary>
    public sealed class SheetData
    {
        /// <summary>The masculine body asset. Also used for other farmers if their body is missing.</summary>
        public string? Body { get; set; }

        /// <summary>The feminine body asset. Also used for other farmers if their body is missing.</summary>
        public string? BodyFemale { get; set; }

        /// <summary>An optional neutral body asset, used when the player chooses it.</summary>
        public string? BodyNeutral { get; set; }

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

        /// <summary>How hair and accessories draw on each frame: hide, up, down, left, or right.</summary>
        public Dictionary<int, string>? Hair { get; set; }
    }

    /// <summary>Which body a player wants custom poses to use.</summary>
    public enum BodyChoice
    {
        Auto,
        Masculine,
        Feminine,
        Neutral
    }

    /// <summary>A frame's hair rule: hidden, or drawn as if facing a direction (0 up, 1 right, 2 down, 3 left).</summary>
    public readonly record struct HairRule(bool Hide, int Facing);

    /// <summary>A sheet ready to draw for the current farmer.</summary>
    public sealed record ResolvedSheet(string Id, string Body, string? Shirt, string? Pants, int Width, int Height, int PantsWidth, int PantsHeight, int ShirtWidth, int ShirtHeight, HiddenClothing Hidden, bool IsRegistered)
    {
        /// <summary>Per-frame hair rules. Only standard-size poses drawn by the game use them.</summary>
        public IReadOnlyDictionary<int, HairRule>? Hair { get; init; }

        /// <summary>Whether hair is placed for a masculine body, or null to follow the farmer.</summary>
        public bool? MasculineHair { get; init; }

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
    public sealed record SheetCheckInput(string Id, ResolvedSheet Sheet, ImageSize? Male, ImageSize? Female, ImageSize? Shirt, ImageSize? Pants)
    {
        public ImageSize? Neutral { get; init; }
    }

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

        /// <summary>Picks the body for a farmer. A missing body falls back to the farmer's own, then any body provided.</summary>
        public static string? PickBody(BodyChoice choice, bool isFemale, string? male, string? female, string? neutral)
        {
            (male, female, neutral) = (Blank(male), Blank(female), Blank(neutral));
            string? own = isFemale ? female ?? male : male ?? female;
            string? picked = choice switch
            {
                BodyChoice.Masculine => male,
                BodyChoice.Feminine => female,
                BodyChoice.Neutral => neutral,
                _ => null
            };
            return picked ?? own ?? neutral;
        }

        /// <summary>
        /// Gets how to place hair when the player's choice changed the body, or null to follow the farmer. Packs with
        /// one body for everyone, and neutral bodies, keep the farmer's own placement.
        /// </summary>
        public static bool? PickHairPlacement(BodyChoice choice, bool isFemale, string? male, string? female, string? neutral)
        {
            if (PickBody(choice, isFemale, male, female, neutral) == PickBody(BodyChoice.Auto, isFemale, male, female, neutral))
                return null;
            return choice switch
            {
                BodyChoice.Masculine => true,
                BodyChoice.Feminine => false,
                _ => null
            };
        }

        private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;

        public static bool TryParseHairRule(string? value, out HairRule rule)
        {
            rule = value?.Trim().ToLowerInvariant() switch
            {
                "hide" => new HairRule(true, 2),
                "up" => new HairRule(false, 0),
                "right" => new HairRule(false, 1),
                "down" => new HairRule(false, 2),
                "left" => new HairRule(false, 3),
                _ => new HairRule(false, -1)
            };
            return rule.Hide || rule.Facing >= 0;
        }

        /// <summary>Builds a sheet for this farmer, using another body if theirs isn't provided.</summary>
        public static bool TryResolve(string id, SheetData data, bool isFemale, out ResolvedSheet? sheet, out string error, BodyChoice choice = BodyChoice.Auto)
        {
            sheet = null;
            error = "";

            string? body = PickBody(choice, isFemale, data.Body, data.BodyFemale, data.BodyNeutral);
            if (body == null)
            {
                error = $"sheet '{id}' needs a Body, BodyFemale, or BodyNeutral";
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

            Dictionary<int, HairRule>? hair = null;
            if (data.Hair != null)
            {
                hair = new();
                foreach ((int frame, string value) in data.Hair)
                {
                    if (!TryParseHairRule(value, out HairRule rule))
                    {
                        error = $"sheet '{id}' has an invalid Hair value '{value}' for frame {frame}. Use hide, up, down, left, or right";
                        return false;
                    }
                    hair[frame] = rule;
                }
            }

            sheet = new ResolvedSheet(id, body, data.Shirt, data.Pants, width, height, width, height, shirtWidth, shirtHeight, hidden, true) { Hair = hair, MasculineHair = PickHairPlacement(choice, isFemale, data.Body, data.BodyFemale, data.BodyNeutral) };
            return true;
        }

        public static int CountBodyPoses(ImageSize image, int width, int height)
        {
            if (width == SpriteOptions.VanillaWidth && height == SpriteOptions.VanillaHeight)
                return Math.Min(image.Width / width, 6) * (image.Height / height);
            return image.Width / width * (image.Height / height);
        }

        /// <summary>Returns the problems in a sheet. Errors affect players, and warnings are worth reviewing.</summary>
        public static (List<string> Errors, List<string> Warnings, List<string> Notes) Check(SheetCheckInput input)
        {
            var errors = new List<string>();
            var warnings = new List<string>();
            var notes = new List<string>();
            ResolvedSheet sheet = input.Sheet;

            if (input.Male == null && input.Female == null && input.Neutral == null)
            {
                errors.Add("no body image was found");
                return (errors, warnings, notes);
            }
            if (input.Male == null || input.Female == null)
            {
                string fallback = input.Male != null ? "male" : input.Female != null ? "female" : "neutral";
                warnings.Add($"there's no {(input.Male == null ? "male" : "female")} body, so those farmers will use the {fallback} body");
            }

            // Older HD sheets only give their size in the event command, so their poses can't be counted here.
            if (!sheet.IsRegistered && new[] { input.Male, input.Female, input.Neutral }.Any(i => i is { } s && (s.Width % sheet.Width != 0 || s.Height % sheet.Height != 0)))
            {
                notes.Add($"the body doesn't divide into {sheet.Width}x{sheet.Height} poses, so poses weren't checked. That's fine for an HD sheet sized in the event command. Register it to check them");
                CheckClothing("shirt", input.Shirt, sheet.Shirt, sheet.ShirtWidth, sheet.ShirtHeight, null, HiddenClothing.Shirt, sheet, errors, warnings);
                CheckClothing("pants", input.Pants, sheet.Pants, sheet.PantsWidth, sheet.PantsHeight, null, HiddenClothing.Pants, sheet, errors, warnings);
                return (errors, warnings, notes);
            }

            int? poses = null;
            foreach ((string label, ImageSize? image) in new[] { ("male body", input.Male), ("female body", input.Female), ("neutral body", input.Neutral) })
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
                    errors.Add($"the bodies have different pose counts ({poses} and {count})");
                poses = poses == null ? count : Math.Min(poses.Value, count);
            }

            CheckClothing("shirt", input.Shirt, sheet.Shirt, sheet.ShirtWidth, sheet.ShirtHeight, poses, HiddenClothing.Shirt, sheet, errors, warnings);
            CheckClothing("pants", input.Pants, sheet.Pants, sheet.PantsWidth, sheet.PantsHeight, poses, HiddenClothing.Pants, sheet, errors, warnings);

            if (sheet.Hair is { Count: > 0 } hair)
            {
                if (sheet.IsFullPose)
                    warnings.Add("Hair rules have no effect on HD poses, because the game's hair isn't drawn on them");
                else if (poses is int count && hair.Keys.Where(f => f < 0 || f >= count).ToList() is { Count: > 0 } extra)
                    warnings.Add($"Hair has rules for frames the body doesn't have ({string.Join(", ", extra.OrderBy(f => f))})");
            }
            return (errors, warnings, notes);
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
