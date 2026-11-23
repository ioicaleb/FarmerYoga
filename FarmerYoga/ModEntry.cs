using HarmonyLib;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewValley;
using StardewValley.Objects;
using Microsoft.Xna.Framework.Graphics;

namespace FarmerYoga
{
    internal class ModEntry : Mod
    {
        public static ModEntry? Instance { get; private set; }
        private string BaseTexture = string.Empty;
        private bool WasBathing;
        public static string? ActiveCustomSuffix = null;
        public static bool TextureChanged = false;
        private ModConfig Config = new();
        private int[]? BaseOffsetsX;
        private int[]? BaseOffsetsY;
        private const string OffsetsFile = "FY_Offsets.json";
        private static readonly string[] LegacyOffsetsFiles = { "FY_config/FY_Offsets.json", "Fy_config/FY_Offsets.json" };
        private static readonly int[] DefaultDimensions = { 16, 32, 8, 8 };

        public override void Entry(IModHelper helper)
        {
            Instance = this;

            Helper.Events.GameLoop.DayEnding += GameLoop_DayEnding;
            Helper.Events.GameLoop.GameLaunched += GameLoop_GameLaunched;
            Helper.Events.GameLoop.UpdateTicked += GameLoop_UpdateTicked;
            Helper.Events.Content.AssetRequested += OnAssetRequested;
            helper.ConsoleCommands.Add("setFrameOffset", "Sets the x and y offset of the farmer sprite at indicated index.\n \nUsage: setFrameOffset <sheet-name> <frame-index> <x-offset> <y-offset>\n<sheet-name> The label of the sprite sheet file (e.g. farmer_<sheet-name> but without the farmer_)" +
                "<frame-index> The index of the targeted sprite on the farmer's sprite sheet\n<x-offset> The number of pixels to horizontally offset the farmer's hair and clothes (positive right, negative left)\n" +
                "<y-offset> The number of pixels to vertically offset the farmer's hair and clothes (positive down, negative up)", SetFrameOffset);
            helper.ConsoleCommands.Add("getFrameOffset", "Gets the x and y offset of the farmer sprite at indicated index.\n \nUsage: getFrameOffset <sheet-name> <frame-index>\n<sheet-name> The label of the sprite sheet file\n" +
                "<frame-index> The index of the targeted sprite on the farmer's sprite sheet", GetFrameOffset);
            helper.ConsoleCommands.Add("setDimensions", "Sets the width and height of the farmer sprite sheet.\n Usage: setDimensions <sheet-name> <pants cell width> <pants cell height> <shirt cell width> <shirt cell height>\n<sheet-name> The label of the sprite sheet file (e.g. farmer_<sheet-name> but without the farmer_)" +
                "<width> The width of each frame on the sprite sheet\n<height> The height of each frame on the sprite sheet", SetSheetDimensions);

            var harmony = new Harmony(this.ModManifest.UniqueID);
            harmony.PatchAll();

            Config = GetConfig();
        }

        private void GameLoop_DayEnding(object? sender, DayEndingEventArgs e)
        {
            // An event can end the day directly, so make sure no custom state reaches the save.
            RevertFarmer();
        }

        private void GameLoop_GameLaunched(object? sender, GameLaunchedEventArgs e)
        {
            BaseOffsetsX = (int[])FarmerRenderer.featureXOffsetPerFrame.Clone();
            BaseOffsetsY = (int[])FarmerRenderer.featureYOffsetPerFrame.Clone();
            Event.RegisterCommand("changeFarmerSprite", ChangeFarmerSprite);
        }

        private void OnAssetRequested(object? sender, AssetRequestedEventArgs e)
        {
            if (ActiveCustomSuffix is null)
                return;

            if (e.NameWithoutLocale.IsEquivalentTo($"Characters/Farmer/farmer_{ActiveCustomSuffix}"))
                TryLoadFromModFile(e, $"assets/farmer_{ActiveCustomSuffix}.png");
            else if (e.NameWithoutLocale.IsEquivalentTo($"Characters/Farmer/shirts_{ActiveCustomSuffix}"))
                TryLoadFromModFile(e, $"assets/shirts_{ActiveCustomSuffix}.png");
            else if (e.NameWithoutLocale.IsEquivalentTo($"Characters/Farmer/pants_{ActiveCustomSuffix}"))
                TryLoadFromModFile(e, $"assets/pants_{ActiveCustomSuffix}.png");
        }

        private void TryLoadFromModFile(AssetRequestedEventArgs e, string relativePath)
        {
            string fullPath = Path.Combine(Helper.DirectoryPath, relativePath);
            if (File.Exists(fullPath))
                e.LoadFromModFile<Texture2D>(relativePath, AssetLoadPriority.Medium);
            else
                Monitor.Log($"No local texture at '{relativePath}' for suffix '{ActiveCustomSuffix}' — expecting another mod to supply '{e.NameWithoutLocale}'.", LogLevel.Trace);
        }

        private void RevertFarmer()
        {
            if (!TextureChanged)
                return;

            ActiveCustomSuffix = null;
            TextureChanged = false;
            FarmerRendererPatch.ClearTextureCache();
            FarmerRendererPatch.ResetPose();
            ClothingLayers.Clear();
            FarmerRendererPatch.SetFrameDimensions(DefaultDimensions);
            FarmerRenderer.featureXOffsetPerFrame = BaseOffsetsX;
            FarmerRenderer.featureYOffsetPerFrame = BaseOffsetsY;

            // Returning to the title mid-event leaves no farmer to restore, and nothing was saved.
            if (!Context.IsWorldReady)
                return;

            Helper.GameContent.InvalidateCache(BaseTexture);
            Game1.player.FarmerRenderer.textureName.Set(BaseTexture);
            Game1.player.bathingClothes.Set(WasBathing);
            if (!Game1.eventUp)
                Game1.player.canOnlyWalk = WasBathing;
            Game1.player.FarmerRenderer.MarkSpriteDirty();
        }

        private int[] GetClothingDimensions(string fileName)
        {
            if (fileName == "default" || fileName == null)
            {
                return DefaultDimensions;
            }
            SheetDetails? match = null;
            string? matchedModId = null;

            foreach (var kvp in Config.ModDetails!)
            {
                foreach (SheetDetails offsets in kvp.Value)
                {
                    if (offsets.SheetID != fileName)
                        continue;

                    if (match != null)
                    {
                        Monitor.Log($"Sheet ID '{fileName}' is defined more than once (in '{matchedModId}' and '{kvp.Key}') — using the first one found. Sheet IDs should be unique across all loaded content packs.", LogLevel.Warn);
                        continue;
                    }

                    match = offsets;
                    matchedModId = kvp.Key;
                }
            }

            if (match is null)
                return DefaultDimensions;
            if (!AreValidDimensions(match.ClothingDimensions))
            {
                Monitor.Log($"Sheet '{fileName}' needs 4 positive clothing dimensions. Using the default size.", LogLevel.Warn);
                return DefaultDimensions;
            }
            return match.ClothingDimensions;
        }

        private static bool AreValidDimensions(int[]? dimensions)
        {
            return dimensions is { Length: 4 } && dimensions.All(d => d > 0);
        }

        private int[][] GetAllOffsetPairs(string fileName)
        {
            SheetDetails? match = null;
            string? matchedModId = null;

            foreach (var kvp in Config.ModDetails!)
            {
                foreach (SheetDetails offsets in kvp.Value)
                {
                    if (offsets.SheetID != fileName)
                        continue;

                    if (match != null)
                    {
                        Monitor.Log($"Sheet ID '{fileName}' is defined more than once (in '{matchedModId}' and '{kvp.Key}') — using the first one found. Sheet IDs should be unique across all loaded content packs.", LogLevel.Warn);
                        continue;
                    }

                    match = offsets;
                    matchedModId = kvp.Key;
                }
            }

            return match?.Offsets ?? Array.Empty<int[]>();
        }

        private int[] GetOffsetPair(string fileName, int frameIndex)
        {
            int[] offsetPair = new int[2] { 0, 0 };
            int[][] offsetPairs = GetAllOffsetPairs(fileName);
            try
            {
                if (offsetPairs.Length <= frameIndex)
                {
                    throw new ArgumentOutOfRangeException(nameof(frameIndex), $"Frame index {frameIndex} is not currently added to values. Check input or increase Number of Sprites to Add in config.");
                }
                else
                {
                    return offsetPairs[frameIndex];
                }
            }
            catch (ArgumentOutOfRangeException e)
            {
                Monitor.Log(e.Message);
            }
            return offsetPair;
        }

        /// <summary>Starts from the vanilla tables so every frame the game can request has an offset.</summary>
        private void ChangeToCustomOffsets(string fileName, string bodyAsset)
        {
            int[][] offsetPairs = GetAllOffsetPairs(fileName);
            Texture2D body = Helper.GameContent.Load<Texture2D>(bodyAsset);
            int sheetFrames = (body.Width / 16) * (body.Height / 32);
            int length = Math.Max(Math.Max(BaseOffsetsX!.Length, offsetPairs.Length), sheetFrames);

            int[] newXOffsets = new int[length];
            int[] newYOffsets = new int[length];
            Array.Copy(BaseOffsetsX, newXOffsets, BaseOffsetsX.Length);
            Array.Copy(BaseOffsetsY!, newYOffsets, Math.Min(BaseOffsetsY!.Length, length));
            for (int i = 0; i < offsetPairs.Length; i++)
            {
                if (offsetPairs[i] is { Length: >= 2 } pair)
                {
                    newXOffsets[i] = pair[0];
                    newYOffsets[i] = pair[1];
                }
            }
            FarmerRenderer.featureXOffsetPerFrame = newXOffsets;
            FarmerRenderer.featureYOffsetPerFrame = newYOffsets;
        }

        public void ChangeFarmerSprite(Event @event, string[] args, EventContext context)
        {
            if (!ArgUtility.TryGet(args, 1, out string fileName, out string err))
            {
                context.LogErrorAndSkip(err);
                return;
            }

            if (fileName == "base")
            {
                RevertFarmer();
                @event.CurrentCommand++;
                return;
            }

            if (!SpriteOptions.TryParse(args, out SpriteOptions options, out string optionError))
            {
                context.LogErrorAndSkip(optionError);
                return;
            }

            int[] dimensions = GetClothingDimensions(fileName);
            int poseWidth = options.Width ?? dimensions[0];
            int poseHeight = options.Height ?? dimensions[1];
            bool fullPose = poseWidth != SpriteOptions.VanillaWidth || poseHeight != SpriteOptions.VanillaHeight;

            string customBodyPath = $"Characters/Farmer/farmer_{(Game1.player.IsMale ? "" : "girl_")}{fileName}";
            string? previousSuffix = ActiveCustomSuffix;
            ActiveCustomSuffix = fileName;

            // HD sheets stay cached so switching between them mid-event doesn't stutter.
            if (!fullPose)
                Helper.GameContent.InvalidateCache(customBodyPath);
            if (!Game1.content.DoesAssetExist<Texture2D>(customBodyPath))
            {
                ActiveCustomSuffix = previousSuffix;
                context.LogErrorAndSkip($"no sprite sheet found at '{customBodyPath}'");
                return;
            }
            Texture2D bodySheet = Helper.GameContent.Load<Texture2D>(customBodyPath);
            if (bodySheet.Width < poseWidth || bodySheet.Height < poseHeight)
            {
                ActiveCustomSuffix = previousSuffix;
                context.LogErrorAndSkip($"sheet '{customBodyPath}' is smaller than one {poseWidth}x{poseHeight} pose");
                return;
            }

            // Only the first swap sees the farmer's real state. Later swaps must not overwrite it.
            if (!TextureChanged)
            {
                BaseTexture = Game1.player.FarmerRenderer.textureName.Value;
                WasBathing = Game1.player.bathingClothes.Value;
            }

            TextureChanged = true;
            FarmerRendererPatch.ClearTextureCache();
            FarmerRendererPatch.SetFrameDimensions(dimensions);
            FarmerRendererPatch.SetPose(customBodyPath, fullPose, poseWidth, poseHeight, options.Hidden);

            if (fullPose)
            {
                // HD poses bypass the game's renderer, so it keeps the farmer's real texture.
                Game1.player.FarmerRenderer.textureName.Set(BaseTexture);
                Game1.player.bathingClothes.Set(WasBathing);
            }
            else
            {
                Helper.GameContent.InvalidateCache($"Characters/Farmer/shirts_{fileName}");
                Helper.GameContent.InvalidateCache($"Characters/Farmer/pants_{fileName}");
                Game1.player.FarmerRenderer.textureName.Set(customBodyPath);
                Game1.player.bathingClothes.Set(true);
            }

            ChangeToCustomOffsets(fileName, customBodyPath);
            Game1.player.FarmerRenderer.MarkSpriteDirty();

            @event.CurrentCommand++;
        }

        private void GameLoop_UpdateTicked(object? sender, UpdateTickedEventArgs e)
        {
            if (TextureChanged && (!Context.IsWorldReady || !Game1.eventUp))
            {
                RevertFarmer();
            }
        }

        private void SetFrameOffset(string command, string[] args)
        {
            try
            {
                if (args.Length == 4)
                {
                    if (int.TryParse(args[1], out int frameIndex) && int.TryParse(args[2], out int xOffset) && int.TryParse(args[3], out int yOffset))
                    {
                        string fileName = args[0];
                        foreach (SheetDetails[] modOffset in Config.ModDetails!.Values)
                        {
                            foreach (SheetDetails offsets in modOffset)
                            {
                                if (offsets.SheetID == fileName)
                                {
                                    if (offsets.Offsets is null || frameIndex < 0 || frameIndex >= offsets.Offsets.Length)
                                    {
                                        Monitor.Log($"Frame index {frameIndex} doesn't exist for sheet '{fileName}' ({offsets.Offsets?.Length ?? 0} frames available). Make sure the sheet's FY_Offsets.json has been generated.", LogLevel.Error);
                                        return;
                                    }

                                    offsets.Offsets[frameIndex][0] = xOffset;
                                    offsets.Offsets[frameIndex][1] = yOffset;
                                    Monitor.Log($"Sprite at index {frameIndex} has been set to offset [{xOffset}, {yOffset}].", LogLevel.Info);
                                    WriteConfig();
                                    return;
                                }
                            }
                        }
                        Monitor.Log($"No sheet named '{fileName}' found in any loaded FarmerYoga content pack.", LogLevel.Error);
                    }
                    else
                    {
                        throw new FormatException($"Arguments 2, 3, and 4 must be integers.");
                    }
                }
                else
                {
                    throw new ArgumentOutOfRangeException(nameof(args), $"Arguments require 4 indexes. {args.Length} indexes found.");
                }
            }
            catch (Exception e)
            {
                Monitor.Log(e.Message, LogLevel.Error);
            }
        }

        private void SetSheetDimensions(string command, string[] args)
        {
            try
            {
                if (args.Length == 5)
                {
                    if (int.TryParse(args[1], out int pantsWidth) && int.TryParse(args[2], out int pantsHeight) && int.TryParse(args[3], out int shirtWidth) && int.TryParse(args[4], out int shirtHeight))
                    {
                        if (!AreValidDimensions(new[] { pantsWidth, pantsHeight, shirtWidth, shirtHeight }))
                        {
                            Monitor.Log("All 4 dimensions must be greater than 0.", LogLevel.Error);
                            return;
                        }
                        string fileName = args[0];
                        foreach (SheetDetails[] detailsList in Config.ModDetails!.Values)
                        {
                            foreach (SheetDetails details in detailsList)
                            {
                                if (details.SheetID == fileName)
                                {
                                    details.ClothingDimensions = new int[] { pantsWidth, pantsHeight, shirtWidth, shirtHeight };
                                    Monitor.Log($"Sheet '{fileName}' clothing dimensions have been updated.", LogLevel.Info);
                                    WriteConfig();
                                    return;
                                }
                            }
                        }
                        Monitor.Log($"No sheet named '{fileName}' found in any loaded FarmerYoga content pack.", LogLevel.Error);
                    }
                    else
                    {
                        throw new FormatException($"Arguments 2, 3, 4, and 5 must be integers.");
                    }
                }
                else
                {
                    throw new ArgumentOutOfRangeException(nameof(args), $"Arguments require 5 indexes. {args.Length} indexes found.");
                }
            }
            catch (Exception e)
            {
                Monitor.Log(e.Message, LogLevel.Error);
            }
        }

        private void GetFrameOffset(string command, string[] args)
        {
            if (args.Length == 2 && int.TryParse(args[1], out int frameIndex))
            {
                string fileName = args[0];
                int[] offsetPair = GetOffsetPair(fileName, frameIndex);
                if (offsetPair != null)
                {
                    Monitor.Log($"Current offset for frame {frameIndex}:\nx = {offsetPair[0]}\ny = {offsetPair[1]}", LogLevel.Debug);
                }
                else
                {
                    Monitor.Log($"No frame at index {frameIndex}.", LogLevel.Warn);
                }
            }
            else
            {
                Monitor.Log("Invalid input.", LogLevel.Error);
            }
        }

        private ModConfig GetConfig()
        {
            ModConfig newConfig = new ModConfig();
            foreach (IModInfo mod in Helper.ModRegistry.GetAll())
            {
                if (!mod.IsContentPack || !mod.Manifest.Dependencies.Any(d => d.UniqueID == "ioicaleb.farmeryoga") || !Helper.ModRegistry.IsLoaded(mod.Manifest.UniqueID))
                    continue;

                IContentPack? target = (IContentPack?)mod.GetType().GetProperty("ContentPack")!.GetValue(mod);
                if (target is null)
                    continue;

                Dictionary<string, SheetDetails[]>? modDetails;
                string? offsetsFile = FindOffsetsFile(target);
                if (offsetsFile != null)
                {
                    // Never replace a creator's existing file, even if it can't be read.
                    try
                    {
                        modDetails = target.ReadJsonFile<Dictionary<string, SheetDetails[]>>(offsetsFile);
                    }
                    catch (Exception e)
                    {
                        Monitor.Log($"Couldn't read '{offsetsFile}' in '{mod.Manifest.UniqueID}': {e.Message}", LogLevel.Error);
                        continue;
                    }
                    if (modDetails is null)
                    {
                        Monitor.Log($"'{offsetsFile}' in '{mod.Manifest.UniqueID}' is empty.", LogLevel.Error);
                        continue;
                    }
                }
                else
                {
                    modDetails = BuildDefaultOffsets(target);
                    if (modDetails.Count > 0)
                    {
                        target.WriteJsonFile(OffsetsFile, modDetails);
                        Monitor.Log($"Generated default FY_Offsets.json for '{mod.Manifest.UniqueID}' with {modDetails.Values.Sum(v => v.Length)} sheet(s).", LogLevel.Info);
                    }
                }

                try
                {
                    foreach (var kvp in modDetails)
                        newConfig.ModDetails![kvp.Key] = kvp.Value;
                }
                catch (Exception e)
                {
                    Monitor.Log(e.Message, LogLevel.Error);
                }
            }
            return newConfig;
        }

        /// <summary>Finds the newest offsets file, including the folders used by earlier versions.</summary>
        private static string? FindOffsetsFile(IContentPack pack)
        {
            return LegacyOffsetsFiles
                .Prepend(OffsetsFile)
                .Where(path => File.Exists(Path.Combine(pack.DirectoryPath, path)))
                .OrderByDescending(path => File.GetLastWriteTimeUtc(Path.Combine(pack.DirectoryPath, path)))
                .FirstOrDefault();
        }

        private Dictionary<string, SheetDetails[]> BuildDefaultOffsets(IContentPack pack)
        {
            var result = new Dictionary<string, SheetDetails[]>();

            var sheets = new List<SheetDetails>();
            var suffixesSeen = new HashSet<string>();

            foreach (string filePath in Directory.GetFiles(pack.DirectoryPath, "farmer_*.png", SearchOption.AllDirectories))
            {
                string nameWithoutExtension = Path.GetFileNameWithoutExtension(filePath);
                string suffix = nameWithoutExtension.StartsWith("farmer_girl_")
                    ? nameWithoutExtension["farmer_girl_".Length..]
                    : nameWithoutExtension["farmer_".Length..];

                    if (!suffixesSeen.Add(suffix))
                    continue;

                int frameCount = GetFrameCount(filePath, GetClothingDimensions(suffix));
                int[][] offsets = new int[frameCount][];
                for (int i = 0; i < frameCount; i++)
                    offsets[i] = new int[] { 0, 0 };

                sheets.Add(new SheetDetails { SheetID = suffix, Offsets = offsets });
            }

            if (sheets.Count > 0)
                result[pack.Manifest.UniqueID] = sheets.ToArray();

            return result;
        }

        private int GetFrameCount(string pngPath, int[] clothingDimensions)
        {
            using FileStream stream = File.OpenRead(pngPath);
            using Texture2D probe = Texture2D.FromStream(Game1.graphics.GraphicsDevice, stream);
            int frameWidth = clothingDimensions[0];
            int frameHeight = clothingDimensions[1];
            int rows = Math.Max(1, probe.Height / frameHeight);
            int columns = Math.Max(1, probe.Width / frameWidth);
            return columns * rows;
        }

        private void WriteConfig()
        {
            foreach (IModInfo mod in Helper.ModRegistry.GetAll())
            {
                if (!mod.IsContentPack || !mod.Manifest.Dependencies.Any(d => d.UniqueID == "ioicaleb.farmeryoga") || !Helper.ModRegistry.IsLoaded(mod.Manifest.UniqueID))
                    continue;

                IContentPack? target = (IContentPack?)mod.GetType().GetProperty("ContentPack")!.GetValue(mod);
                if (target is null)
                    continue;

                if (!Config.ModDetails!.TryGetValue(mod.Manifest.UniqueID, out SheetDetails[]? details))
                    continue;

                try
                {
                    Dictionary<string, SheetDetails[]> modDetails = new()
                    {
                        { mod.Manifest.UniqueID, details }
                    };
                    target.WriteJsonFile(OffsetsFile, modDetails);
                }
                catch (Exception e)
                {
                    Monitor.Log(e.Message, LogLevel.Error);
                }
            }
        }
    }
}