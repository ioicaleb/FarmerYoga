using System.Text.Json;
using GenericModConfigMenu;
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
        private ModConfig Config = new();
        private PlayerConfig Settings = new();
        private DevSheetOffsets DevSheets = new();
        private string SheetsAsset = "";
        private int[]? BaseOffsetsX;
        private int[]? BaseOffsetsY;
        private const string OffsetsFile = "FY_Offsets.json";
        private const string DevSheetsKey = "registered-offsets";
        private static readonly string[] LegacyOffsetsFiles = { "FY_config/FY_Offsets.json", "Fy_config/FY_Offsets.json" };
        private static readonly int[] DefaultDimensions = { 16, 32, 8, 8 };

        public override object GetApi() => new FarmerYogaApi();

        public override void Entry(IModHelper helper)
        {
            Instance = this;
            Settings = helper.ReadConfig<PlayerConfig>();
            SheetsAsset = $"Mods/{ModManifest.UniqueID}/Sheets";

            Helper.Events.GameLoop.DayEnding += GameLoop_DayEnding;
            Helper.Events.GameLoop.GameLaunched += GameLoop_GameLaunched;
            Helper.Events.GameLoop.UpdateTicked += GameLoop_UpdateTicked;
            Helper.Events.Content.AssetRequested += OnAssetRequested;
            helper.ConsoleCommands.Add("setFrameOffset", "Sets the x and y offset of the farmer sprite at indicated index.\n \nUsage: setFrameOffset <sheet-name> <frame-index> <x-offset> <y-offset>\n<sheet-name> The sheet's ID or suffix\n" +
                "<frame-index> The index of the targeted sprite on the farmer's sprite sheet\n<x-offset> The number of pixels to horizontally offset the farmer's hair and clothes (positive right, negative left)\n" +
                "<y-offset> The number of pixels to vertically offset the farmer's hair and clothes (positive down, negative up)", SetFrameOffset);
            helper.ConsoleCommands.Add("getFrameOffset", "Gets the x and y offset of the farmer sprite at indicated index.\n \nUsage: getFrameOffset <sheet-name> <frame-index>\n<sheet-name> The sheet's ID or suffix\n" +
                "<frame-index> The index of the targeted sprite on the farmer's sprite sheet", GetFrameOffset);
            helper.ConsoleCommands.Add("setDimensions", "Sets the width and height of the farmer sprite sheet.\n Usage: setDimensions <sheet-name> <pants cell width> <pants cell height> <shirt cell width> <shirt cell height>\n<sheet-name> The label of the sprite sheet file (e.g. farmer_<sheet-name> but without the farmer_)" +
                "<width> The width of each frame on the sprite sheet\n<height> The height of each frame on the sprite sheet", SetSheetDimensions);
            helper.ConsoleCommands.Add("fy_check", "Checks loaded sheets for problems that would affect players.\n\nUsage: fy_check [search]", OnCheck);
            helper.ConsoleCommands.Add("fy_export", "Writes a sheet's offset edits to a file you can ship with your pack.\n\nUsage: fy_export <sheet-name>", OnExport);
            helper.ConsoleCommands.Add("fy_clear", "Discards your unsaved offset edits for a sheet.\n\nUsage: fy_clear <sheet-name>", OnClear);

            var harmony = new Harmony(this.ModManifest.UniqueID);
            harmony.PatchAll();

            DevSheets = Helper.Data.ReadGlobalData<DevSheetOffsets>(DevSheetsKey) ?? new DevSheetOffsets();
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

            var menu = Helper.ModRegistry.GetApi<IGenericModConfigMenuApi>("spacechase0.GenericModConfigMenu");
            if (menu is null)
                return;

            menu.Register(ModManifest, () => Settings = new PlayerConfig(), () => Helper.WriteConfig(Settings));
            menu.AddBoolOption(
                ModManifest,
                () => Settings.AllowHiddenClothing,
                value => Settings.AllowHiddenClothing = value,
                () => "Allow mods to hide clothing",
                () => "When off, events draw the clothing art from their sprite sheets instead of hiding it.");
            menu.AddTextOption(
                ModManifest,
                () => Settings.PoseBody,
                value => Settings.PoseBody = value,
                () => "Body for custom poses",
                () => "Which body art events use for your farmer. Packs without that body use your farmer's usual one.",
                Enum.GetNames<BodyChoice>(),
                value => value switch
                {
                    nameof(BodyChoice.Masculine) => "Masculine",
                    nameof(BodyChoice.Feminine) => "Feminine",
                    nameof(BodyChoice.Neutral) => "Neutral, when provided",
                    _ => "Match my farmer"
                });
        }

        private void OnAssetRequested(object? sender, AssetRequestedEventArgs e)
        {
            if (e.NameWithoutLocale.IsEquivalentTo(SheetsAsset))
            {
                e.LoadFrom(() => new Dictionary<string, SheetData>(), AssetLoadPriority.Exclusive);
                return;
            }

            if (ScreenState.Current.ActiveSheetName is not { } active)
                return;

            if (e.NameWithoutLocale.IsEquivalentTo($"Characters/Farmer/farmer_{active}"))
                TryLoadFromModFile(e, $"assets/farmer_{active}.png");
            else if (e.NameWithoutLocale.IsEquivalentTo($"Characters/Farmer/shirts_{active}"))
                TryLoadFromModFile(e, $"assets/shirts_{active}.png");
            else if (e.NameWithoutLocale.IsEquivalentTo($"Characters/Farmer/pants_{active}"))
                TryLoadFromModFile(e, $"assets/pants_{active}.png");
        }

        private void TryLoadFromModFile(AssetRequestedEventArgs e, string relativePath)
        {
            string fullPath = Path.Combine(Helper.DirectoryPath, relativePath);
            if (File.Exists(fullPath))
                e.LoadFromModFile<Texture2D>(relativePath, AssetLoadPriority.Medium);
            else
                Monitor.Log($"No local texture at '{relativePath}' for sheet '{ScreenState.Current.ActiveSheetName}' — expecting another mod to supply '{e.NameWithoutLocale}'.", LogLevel.Trace);
        }

        private Dictionary<string, SheetData> LoadSheets() =>
            Helper.GameContent.Load<Dictionary<string, SheetData>>(SheetsAsset);

        private void RevertFarmer()
        {
            ScreenState s = ScreenState.Current;
            Farmer? target = s.Target;
            s.HoldStandingPose = false;
            s.Target = null;
            if (!s.TextureChanged)
                return;

            s.ActiveSheetName = null;
            s.TextureChanged = false;
            FarmerRendererPatch.ClearTextureCache();
            FarmerRendererPatch.ResetPose();
            ClothingLayers.Clear();
            FarmerRendererPatch.SetFrameDimensions(DefaultDimensions);
            FarmerRenderer.featureXOffsetPerFrame = BaseOffsetsX;
            FarmerRenderer.featureYOffsetPerFrame = BaseOffsetsY;

            // Returning to the title mid-event leaves no farmer to restore, and nothing was saved.
            if (!Context.IsWorldReady || target is null)
                return;

            Helper.GameContent.InvalidateCache(s.BaseTexture);
            target.FarmerRenderer.textureName.Set(s.BaseTexture);
            target.bathingClothes.Set(s.WasBathing);
            if (!Game1.eventUp && target == Game1.player)
                target.canOnlyWalk = s.WasBathing;
            target.FarmerRenderer.MarkSpriteDirty();
        }

        private int[] GetClothingDimensions(string fileName)
        {
            if (fileName == "default" || fileName == null)
            {
                return DefaultDimensions;
            }
            SheetDetails? match = FindLegacySheet(fileName, out _);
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

        private SheetDetails? FindLegacySheet(string fileName, out string? owner)
        {
            SheetDetails? match = null;
            owner = null;

            foreach (var kvp in Config.ModDetails!)
            {
                foreach (SheetDetails offsets in kvp.Value)
                {
                    if (offsets.SheetID != fileName)
                        continue;

                    if (match != null)
                    {
                        Monitor.Log($"Sheet ID '{fileName}' is defined more than once (in '{owner}' and '{kvp.Key}') — using the first one found. Use a registered sheet with {{{{ModId}}}} in its ID to avoid this.", LogLevel.Warn);
                        continue;
                    }

                    match = offsets;
                    owner = kvp.Key;
                }
            }
            return match;
        }

        private int[][] GetAllOffsetPairs(string fileName) =>
            FindLegacySheet(fileName, out _)?.Offsets ?? Array.Empty<int[]>();

        /// <summary>Gets a registered sheet's offsets, with this creator's edits on top.</summary>
        private Dictionary<int, int[]> GetRegisteredOffsets(string id, SheetData data)
        {
            var offsets = new Dictionary<int, int[]>(data.Offsets ?? new());
            if (DevSheets.Sheets.TryGetValue(id, out Dictionary<int, int[]>? edits))
            {
                foreach ((int frame, int[] pair) in edits)
                    offsets[frame] = pair;
            }
            return offsets;
        }

        private int[] GetOffsetPair(string fileName, int frameIndex)
        {
            if (LoadSheets().TryGetValue(fileName, out SheetData? data))
                return GetRegisteredOffsets(fileName, data).TryGetValue(frameIndex, out int[]? registered) && registered.Length >= 2 ? registered : new[] { 0, 0 };

            int[][] offsetPairs = GetAllOffsetPairs(fileName);
            if (frameIndex >= 0 && frameIndex < offsetPairs.Length)
                return offsetPairs[frameIndex];

            Monitor.Log($"Frame index {frameIndex} is not currently added to values.");
            return new[] { 0, 0 };
        }

        /// <summary>Starts from the vanilla tables so every frame the game can request has an offset.</summary>
        private void ChangeToCustomOffsets(string bodyAsset, int[][] offsetPairs)
        {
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

        /// <summary>Builds the offsets to use for a sheet. Multiplayer leaves them alone so other farmers aren't affected.</summary>
        private int[][] GetOffsetsToApply(ResolvedSheet sheet, Texture2D body)
        {
            if (Context.IsMultiplayer)
                return Array.Empty<int[]>();
            if (!sheet.IsRegistered)
                return GetAllOffsetPairs(sheet.Id);

            int frames = SheetRules.CountBodyPoses(new ImageSize(body.Width, body.Height), SpriteOptions.VanillaWidth, SpriteOptions.VanillaHeight);
            int[][] pairs = Enumerable.Range(0, frames).Select(_ => new[] { 0, 0 }).ToArray();
            foreach ((int frame, int[] pair) in GetRegisteredOffsets(sheet.Id, LoadSheets()[sheet.Id]))
            {
                if (frame >= 0 && frame < pairs.Length && pair.Length >= 2)
                    pairs[frame] = pair;
            }
            return pairs;
        }

        private BodyChoice GetBodyChoice() =>
            Enum.TryParse(Settings.PoseBody, ignoreCase: true, out BodyChoice choice) ? choice : BodyChoice.Auto;

        /// <summary>Finds a registered sheet by exact ID, then a sheet using the older file naming.</summary>
        private bool TryBuildSheet(string name, SpriteOptions options, Farmer target, out ResolvedSheet? sheet, out string error)
        {
            bool isFemale = !target.IsMale;
            if (LoadSheets().TryGetValue(name, out SheetData? data))
            {
                if (!SheetRules.TryResolve(name, data, isFemale, out sheet, out error, GetBodyChoice()))
                    return false;
            }
            else
            {
                string? Existing(string prefix) =>
                    Game1.content.DoesAssetExist<Texture2D>($"Characters/Farmer/{prefix}{name}") ? $"Characters/Farmer/{prefix}{name}" : null;
                string? body = SheetRules.PickBody(GetBodyChoice(), isFemale, Existing("farmer_"), Existing("farmer_girl_"), Existing("farmer_neutral_"));
                if (body == null)
                {
                    sheet = null;
                    error = $"no sprite sheet named '{name}' was found";
                    return false;
                }

                int[] dimensions = GetClothingDimensions(name);
                sheet = new ResolvedSheet(name, body, $"Characters/Farmer/shirts_{name}", $"Characters/Farmer/pants_{name}",
                    SpriteOptions.VanillaWidth, SpriteOptions.VanillaHeight, dimensions[0], dimensions[1], dimensions[2], dimensions[3], HiddenClothing.None, false)
                {
                    MasculineHair = SheetRules.PickHairPlacement(GetBodyChoice(), isFemale, Existing("farmer_"), Existing("farmer_girl_"), Existing("farmer_neutral_"))
                };
            }

            if (options.Width is int width && options.Height is int height)
                sheet = sheet!.WithPoseSize(width, height);
            if (options.Hidden is HiddenClothing hidden)
                sheet = sheet! with { Hidden = hidden };
            if (!Settings.AllowHiddenClothing)
                sheet = sheet! with { Hidden = HiddenClothing.None };

            error = "";
            return true;
        }

        /// <summary>Returns to the normal farmer and holds still, so later commands can't show the wrong art.</summary>
        private void FailSwap(Event @event, EventContext context, string error)
        {
            RevertFarmer();
            ScreenState.Current.Target = @event.farmer;
            ScreenState.Current.HoldStandingPose = true;
            context.LogErrorAndSkip(error);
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
                FailSwap(@event, context, optionError);
                return;
            }
            Farmer target = @event.farmer;
            ScreenState state = ScreenState.Current;
            if (state.TextureChanged && !state.IsTarget(target))
                RevertFarmer();
            if (!TryBuildSheet(fileName, options, target, out ResolvedSheet? resolved, out string sheetError))
            {
                FailSwap(@event, context, sheetError);
                return;
            }

            ResolvedSheet sheet = resolved!;
            bool fullPose = sheet.IsFullPose;
            bool drawLocally = !fullPose && Context.IsMultiplayer;

            // HD sheets stay cached so switching between them mid-event doesn't stutter.
            if (!fullPose && !sheet.IsRegistered)
                Helper.GameContent.InvalidateCache(sheet.Body);
            if (!Game1.content.DoesAssetExist<Texture2D>(sheet.Body))
            {
                FailSwap(@event, context, $"no sprite sheet found at '{sheet.Body}'");
                return;
            }
            Texture2D bodySheet = Helper.GameContent.Load<Texture2D>(sheet.Body);
            if (bodySheet.Width < sheet.Width || bodySheet.Height < sheet.Height)
            {
                FailSwap(@event, context, $"sheet '{sheet.Body}' is smaller than one {sheet.Width}x{sheet.Height} pose");
                return;
            }

            // Only the first swap sees the farmer's real state. Later swaps must not overwrite it.
            if (!state.TextureChanged)
            {
                state.BaseTexture = target.FarmerRenderer.textureName.Value;
                state.WasBathing = target.bathingClothes.Value;
            }

            state.Target = target;
            state.ActiveSheetName = fileName;
            state.TextureChanged = true;
            state.HoldStandingPose = false;
            FarmerRendererPatch.ClearTextureCache();
            FarmerRendererPatch.SetFrameDimensions(sheet.ClothingDimensions);
            FarmerRendererPatch.SetPose(sheet, drawLocally, bodySheet.Width, bodySheet.Height);

            if (fullPose || drawLocally)
            {
                // These poses are drawn here, so the synced farmer keeps their real texture and clothes.
                target.FarmerRenderer.textureName.Set(state.BaseTexture);
                target.bathingClothes.Set(state.WasBathing);
            }
            else
            {
                if (sheet.Shirt != null)
                    Helper.GameContent.InvalidateCache(sheet.Shirt);
                if (sheet.Pants != null)
                    Helper.GameContent.InvalidateCache(sheet.Pants);
                target.FarmerRenderer.textureName.Set(sheet.Body);
                target.bathingClothes.Set(true);
            }

            ChangeToCustomOffsets(sheet.Body, GetOffsetsToApply(sheet, bodySheet));
            target.FarmerRenderer.MarkSpriteDirty();

            @event.CurrentCommand++;
        }

        private void GameLoop_UpdateTicked(object? sender, UpdateTickedEventArgs e)
        {
            ScreenState s = ScreenState.Current;
            if ((s.TextureChanged || s.HoldStandingPose) && (!Context.IsWorldReady || !Game1.eventUp))
            {
                RevertFarmer();
            }
        }

        private void SetFrameOffset(string command, string[] args)
        {
            if (args.Length != 4 || !int.TryParse(args[1], out int frameIndex) || !int.TryParse(args[2], out int xOffset) || !int.TryParse(args[3], out int yOffset))
            {
                Monitor.Log("Usage: setFrameOffset <sheet-name> <frame-index> <x-offset> <y-offset>", LogLevel.Error);
                return;
            }

            string fileName = args[0];
            if (frameIndex < 0)
            {
                Monitor.Log("The frame index can't be negative.", LogLevel.Error);
                return;
            }

            if (LoadSheets().ContainsKey(fileName))
            {
                if (!DevSheets.Sheets.TryGetValue(fileName, out Dictionary<int, int[]>? edits))
                    DevSheets.Sheets[fileName] = edits = new();
                edits[frameIndex] = new[] { xOffset, yOffset };
                Helper.Data.WriteGlobalData(DevSheetsKey, DevSheets);
                Monitor.Log($"Sprite at index {frameIndex} has been set to offset [{xOffset}, {yOffset}]. Run fy_export {fileName} when you're ready to ship it.", LogLevel.Info);
                return;
            }

            SheetDetails? details = FindLegacySheet(fileName, out string? owner);
            if (details is null)
            {
                Monitor.Log($"No sheet named '{fileName}' found in any loaded FarmerYoga content pack.", LogLevel.Error);
                return;
            }
            if (frameIndex >= details.Offsets.Length)
            {
                Monitor.Log($"Frame index {frameIndex} doesn't exist for sheet '{fileName}' ({details.Offsets.Length} frames available).", LogLevel.Error);
                return;
            }

            details.Offsets[frameIndex] = new[] { xOffset, yOffset };
            WriteDevOffsets(owner!);
            Monitor.Log($"Sprite at index {frameIndex} has been set to offset [{xOffset}, {yOffset}]. Run fy_export {fileName} when you're ready to ship it.", LogLevel.Info);
        }

        private void SetSheetDimensions(string command, string[] args)
        {
            if (args.Length != 5 || !int.TryParse(args[1], out int pantsWidth) || !int.TryParse(args[2], out int pantsHeight) || !int.TryParse(args[3], out int shirtWidth) || !int.TryParse(args[4], out int shirtHeight))
            {
                Monitor.Log("Usage: setDimensions <sheet-name> <pants cell width> <pants cell height> <shirt cell width> <shirt cell height>", LogLevel.Error);
                return;
            }
            if (!AreValidDimensions(new[] { pantsWidth, pantsHeight, shirtWidth, shirtHeight }))
            {
                Monitor.Log("All 4 dimensions must be greater than 0.", LogLevel.Error);
                return;
            }

            string fileName = args[0];
            if (LoadSheets().ContainsKey(fileName))
            {
                Monitor.Log($"'{fileName}' is a registered sheet. Set Size and ShirtSize in its entry instead.", LogLevel.Error);
                return;
            }

            SheetDetails? details = FindLegacySheet(fileName, out string? owner);
            if (details is null)
            {
                Monitor.Log($"No sheet named '{fileName}' found in any loaded FarmerYoga content pack.", LogLevel.Error);
                return;
            }

            details.ClothingDimensions = new[] { pantsWidth, pantsHeight, shirtWidth, shirtHeight };
            WriteDevOffsets(owner!);
            Monitor.Log($"Sheet '{fileName}' clothing dimensions have been updated. Run fy_export {fileName} when you're ready to ship it.", LogLevel.Info);
        }

        private void GetFrameOffset(string command, string[] args)
        {
            if (args.Length == 2 && int.TryParse(args[1], out int frameIndex))
            {
                int[] offsetPair = GetOffsetPair(args[0], frameIndex);
                Monitor.Log($"Current offset for frame {frameIndex}:\nx = {offsetPair[0]}\ny = {offsetPair[1]}", LogLevel.Info);
            }
            else
            {
                Monitor.Log("Usage: getFrameOffset <sheet-name> <frame-index>", LogLevel.Error);
            }
        }

        private void OnCheck(string command, string[] args)
        {
            string search = args.Length > 0 ? string.Join(" ", args) : "";
            var inputs = new List<SheetCheckInput>();

            foreach ((string id, SheetData data) in LoadSheets())
            {
                if (!SheetRules.TryResolve(id, data, false, out ResolvedSheet? sheet, out string error))
                {
                    if (search.Length == 0 || id.Contains(search, StringComparison.OrdinalIgnoreCase))
                        Monitor.Log($"{id}: ERROR, {error}", LogLevel.Error);
                    continue;
                }
                inputs.Add(new SheetCheckInput(id, sheet!, ReadSize(data.Body), ReadSize(data.BodyFemale), ReadSize(data.Shirt), ReadSize(data.Pants)) { Neutral = ReadSize(data.BodyNeutral) });
            }

            IEnumerable<string> legacyIds = Config.ModDetails.Values.SelectMany(v => v).Select(s => s.SheetID).Distinct();
            HashSet<string> registeredBodies = LoadSheets().Values.SelectMany(d => new[] { d.Body, d.BodyFemale, d.BodyNeutral }).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (string id in legacyIds.Where(id => !inputs.Any(i => i.Id == id)))
            {
                // A registered sheet's body image can look like an older sheet that's missing its clothing.
                if (registeredBodies.Contains($"Characters/Farmer/farmer_{id}") && ReadSize($"Characters/Farmer/shirts_{id}") == null && ReadSize($"Characters/Farmer/pants_{id}") == null)
                    continue;

                int[] d = GetClothingDimensions(id);
                var sheet = new ResolvedSheet(id, $"Characters/Farmer/farmer_{id}", $"Characters/Farmer/shirts_{id}", $"Characters/Farmer/pants_{id}", SpriteOptions.VanillaWidth, SpriteOptions.VanillaHeight, d[0], d[1], d[2], d[3], HiddenClothing.None, false);
                inputs.Add(new SheetCheckInput(id, sheet, ReadSize($"Characters/Farmer/farmer_{id}"), ReadSize($"Characters/Farmer/farmer_girl_{id}"), ReadSize(sheet.Shirt), ReadSize(sheet.Pants)) { Neutral = ReadSize($"Characters/Farmer/farmer_neutral_{id}") });
            }

            int checkedCount = 0, problems = 0;
            foreach (SheetCheckInput input in inputs.OrderBy(i => i.Id, StringComparer.OrdinalIgnoreCase))
            {
                if (search.Length > 0 && !input.Id.Contains(search, StringComparison.OrdinalIgnoreCase))
                    continue;

                checkedCount++;
                (List<string> errors, List<string> warnings, List<string> notes) = SheetRules.Check(input);
                problems += errors.Count + warnings.Count;
                foreach (string error in errors)
                    Monitor.Log($"{input.Id}: ERROR, {error}", LogLevel.Error);
                foreach (string warning in warnings)
                    Monitor.Log($"{input.Id}: {warning}", LogLevel.Warn);
                foreach (string note in notes)
                    Monitor.Log($"{input.Id}: Note, {note}.", LogLevel.Info);
                if (errors.Count == 0 && warnings.Count == 0 && notes.Count == 0)
                    Monitor.Log($"{input.Id}: OK", LogLevel.Info);
            }
            Monitor.Log(checkedCount == 0 ? "No sheets found." : $"Checked {checkedCount} sheet(s), found {problems} problem(s).", LogLevel.Info);
        }

        private ImageSize? ReadSize(string? asset)
        {
            if (string.IsNullOrWhiteSpace(asset) || !Game1.content.DoesAssetExist<Texture2D>(asset))
                return null;
            Texture2D texture = Helper.GameContent.Load<Texture2D>(asset);
            return new ImageSize(texture.Width, texture.Height);
        }

        private void OnExport(string command, string[] args)
        {
            if (args.Length != 1)
            {
                Monitor.Log("Usage: fy_export <sheet-name>", LogLevel.Error);
                return;
            }

            string name = args[0];
            string folder = Path.Combine(Constants.DataPath, "FarmerYoga", "exports");
            Directory.CreateDirectory(folder);
            var json = new JsonSerializerOptions { WriteIndented = true };

            if (LoadSheets().TryGetValue(name, out SheetData? data))
            {
                string path = Path.Combine(folder, $"{GetSafeFileName(name)}.json");
                File.WriteAllText(path, JsonSerializer.Serialize(new { Offsets = GetRegisteredOffsets(name, data) }, json));
                Monitor.Log($"Exported to {path}\nCopy its Offsets value into this sheet's entry, then run fy_clear {name}.", LogLevel.Info);
                return;
            }

            if (FindLegacySheet(name, out string? owner) is null)
            {
                Monitor.Log($"No sheet named '{name}' found.", LogLevel.Error);
                return;
            }

            string packFolder = Path.Combine(folder, GetSafeFileName(owner!));
            Directory.CreateDirectory(packFolder);
            string file = Path.Combine(packFolder, OffsetsFile);
            File.WriteAllText(file, JsonSerializer.Serialize(new Dictionary<string, SheetDetails[]> { [owner!] = Config.ModDetails[owner!] }, json));
            Monitor.Log($"Exported to {file}\nCopy it to your pack's root folder, then run fy_clear {name}.", LogLevel.Info);
        }

        private void OnClear(string command, string[] args)
        {
            if (args.Length != 1)
            {
                Monitor.Log("Usage: fy_clear <sheet-name>", LogLevel.Error);
                return;
            }

            string name = args[0];
            if (DevSheets.Sheets.Remove(name))
            {
                Helper.Data.WriteGlobalData(DevSheetsKey, DevSheets);
                Monitor.Log($"Discarded offset edits for '{name}'.", LogLevel.Info);
                return;
            }

            if (FindLegacySheet(name, out string? owner) is null)
            {
                Monitor.Log($"No offset edits found for '{name}'.", LogLevel.Warn);
                return;
            }

            Helper.Data.WriteGlobalData<DevOffsets>(GetDevKey(owner!), null);
            Config = GetConfig();
            Monitor.Log($"Discarded offset edits for pack '{owner}'.", LogLevel.Info);
        }

        private static string GetSafeFileName(string name) =>
            string.Concat(name.Select(c => char.IsLetterOrDigit(c) || c is '.' or '_' or '-' ? c : '_'));

        private static string GetDevKey(string packId) =>
            "offsets-" + string.Concat(packId.Select(c => char.IsLetterOrDigit(c) ? c : '-'));

        private void WriteDevOffsets(string packId)
        {
            Helper.Data.WriteGlobalData(GetDevKey(packId), new DevOffsets
            {
                SavedUtc = DateTime.UtcNow,
                Details = new Dictionary<string, SheetDetails[]> { [packId] = Config.ModDetails[packId] }
            });
        }

        /// <summary>Reads each pack's offsets without ever writing to a pack's folder.</summary>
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
                DevOffsets? dev = Helper.Data.ReadGlobalData<DevOffsets>(GetDevKey(mod.Manifest.UniqueID));
                bool useDev = dev != null && (offsetsFile == null || dev.SavedUtc >= File.GetLastWriteTimeUtc(Path.Combine(target.DirectoryPath, offsetsFile)));

                if (useDev)
                {
                    modDetails = dev!.Details;
                }
                else if (offsetsFile != null)
                {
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
                }

                foreach (var kvp in modDetails)
                    newConfig.ModDetails![kvp.Key] = kvp.Value;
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
                string prefix = new[] { "farmer_girl_", "farmer_neutral_", "farmer_" }.First(nameWithoutExtension.StartsWith);
                string suffix = nameWithoutExtension[prefix.Length..];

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

        /// <summary>Reads the size from the PNG header, so large sheets don't slow down game launch.</summary>
        private static int GetFrameCount(string pngPath, int[] clothingDimensions)
        {
            Span<byte> header = stackalloc byte[24];
            using FileStream stream = File.OpenRead(pngPath);
            if (stream.Read(header) < header.Length)
                return 1;

            int width = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(header[16..20]);
            int height = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(header[20..24]);
            int rows = Math.Max(1, height / clothingDimensions[1]);
            int columns = Math.Max(1, width / clothingDimensions[0]);
            return columns * rows;
        }
    }
}
