using System;
using HarmonyLib;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewValley;
using StardewModdingAPI;

namespace FarmerYoga
{
    [HarmonyPatch(typeof(FarmerRenderer), "draw", new Type[] {
        typeof(SpriteBatch),
        typeof(FarmerSprite.AnimationFrame),
        typeof(int),
        typeof(Rectangle),
        typeof(Vector2),
        typeof(Vector2),
        typeof(float),
        typeof(int),
        typeof(Color),
        typeof(float),
        typeof(float),
        typeof(Farmer)
    })]
    public static class FarmerRendererPatch
    {
        private static Texture2D? cachedBody;
        private static Texture2D? cachedShirt;
        private static Texture2D? cachedPants;
        private static string? cachedSheet;
        private static int[] cachedPantsDimensions = new int[] { 16, 32 };
        private static int[] cachedShirtDimensions = new int[] { 8, 8 };
        private static ResolvedSheet? activeSheet;
        private static bool drawsStandardLocally;
        private static int bodyWidth;
        private static int bodyHeight;
        private static int lastValidFrame;
        private static readonly HashSet<(string Sheet, int Frame)> WarnedFrames = new();

        /// <summary>The clothing hidden by the active sprite swap.</summary>
        public static HiddenClothing Hidden => activeSheet?.Hidden ?? HiddenClothing.None;

        /// <summary>Keeps the normal farmer standing still after a sheet fails to load, instead of showing the wrong poses.</summary>
        public static bool HoldStandingPose { get; set; }

        private static bool IsFullPose => activeSheet?.IsFullPose == true;

        public static void ClearTextureCache()
        {
            cachedBody = null;
            cachedShirt = null;
            cachedPants = null;
            cachedSheet = null;
        }

        public static void SetFrameDimensions(int[] clothingDimensions)
        {
            clothingDimensions ??= new int[] {16, 32, 8, 8};
            cachedPantsDimensions = new int[] { clothingDimensions[0], clothingDimensions[1] };
            cachedShirtDimensions = new int[] { clothingDimensions[2], clothingDimensions[3] };
        }

        public static void SetPose(ResolvedSheet sheet, bool standardLocally, int sheetWidth, int sheetHeight)
        {
            activeSheet = sheet;
            drawsStandardLocally = standardLocally;
            bodyWidth = sheetWidth;
            bodyHeight = sheetHeight;
            lastValidFrame = 0;
        }

        public static void ResetPose()
        {
            activeSheet = null;
            drawsStandardLocally = false;
            lastValidFrame = 0;
            WarnedFrames.Clear();
        }

        private static bool IsActiveFor(Farmer who) =>
            ModEntry.TextureChanged && activeSheet is not null && who == Game1.player;

        private static bool IsValidFrame(int frame)
        {
            ResolvedSheet sheet = activeSheet!;
            return sheet.IsFullPose
                ? SpriteOptions.GetCell(bodyWidth, bodyHeight, sheet.Width, sheet.Height, frame, wrap: false) != null
                : SpriteOptions.IsStandardFrameValid(bodyWidth, bodyHeight, frame);
        }

        /// <summary>Protects players from invalid frames, and skips the game's drawing for poses drawn here.</summary>
        [HarmonyPrefix]
        public static bool Prefix(ref FarmerSprite.AnimationFrame animationFrame, ref int currentFrame, ref Rectangle sourceRect, int facingDirection, Farmer who)
        {
            if (who != Game1.player)
                return true;

            if (HoldStandingPose)
            {
                int standing = facingDirection switch { 0 => 12, 1 => 6, 3 => 6, _ => 0 };
                currentFrame = standing;
                sourceRect = SpriteOptions.GetStandardCell(standing);
                animationFrame = new FarmerSprite.AnimationFrame(standing, 100, secondaryArm: false, flip: facingDirection == 3);
                return true;
            }

            if (!IsActiveFor(who))
                return true;

            if (IsValidFrame(currentFrame))
            {
                lastValidFrame = currentFrame;
            }
            else
            {
                if (WarnedFrames.Add((activeSheet!.Id, currentFrame)))
                    ModEntry.Instance!.Monitor.Log($"Sheet '{activeSheet.Id}' has no frame {currentFrame}. Holding frame {lastValidFrame}. Run fy_check for details.", LogLevel.Warn);
                currentFrame = lastValidFrame;
                if (!IsFullPose)
                    sourceRect = SpriteOptions.GetStandardCell(lastValidFrame);
            }

            return !(IsFullPose || drawsStandardLocally);
        }

        [HarmonyPostfix]
        public static void Postfix(SpriteBatch b, FarmerSprite.AnimationFrame animationFrame, int currentFrame, Rectangle sourceRect, Vector2 position, Vector2 origin, float layerDepth, int facingDirection, Color overrideColor, float rotation, float scale, Farmer who)
        {
            if (HoldStandingPose || !IsActiveFor(who))
                return;

            ResolvedSheet sheet = activeSheet!;
            if (cachedSheet != sheet.Id)
            {
                ClearTextureCache();
                cachedSheet = sheet.Id;
                cachedShirt = TryLoad(sheet.Shirt);
                cachedPants = TryLoad(sheet.Pants);
                if (sheet.IsFullPose || drawsStandardLocally)
                    cachedBody = TryLoad(sheet.Body);
            }

            if (sheet.IsFullPose)
            {
                DrawFullPose(b, animationFrame, currentFrame, position, origin, layerDepth, overrideColor, rotation, scale, who, sheet);
                return;
            }

            if (drawsStandardLocally && cachedBody != null)
            {
                // Multiplayer draws the body here, so other players never receive this pack's texture name.
                Vector2 anchor = new Vector2(MathF.Floor(position.X), MathF.Floor(position.Y)) + origin
                    + new Vector2(animationFrame.xOffset * 4, animationFrame.positionOffset * 4);
                SpriteEffects bodyEffects = animationFrame.flip ? SpriteEffects.FlipHorizontally : SpriteEffects.None;
                b.Draw(cachedBody, anchor, sourceRect, overrideColor, rotation, origin, scale * Game1.pixelZoom, bodyEffects, FarmerRenderer.GetLayerDepth(layerDepth, FarmerRenderer.FarmerSpriteLayers.Base));
            }
            DrawStandardClothing(b, animationFrame, currentFrame, position, origin, layerDepth, facingDirection, overrideColor, rotation, scale, who, sheet);
        }

        private static void DrawFullPose(SpriteBatch b, FarmerSprite.AnimationFrame animationFrame, int frame, Vector2 position, Vector2 origin, float layerDepth, Color overrideColor, float rotation, float scale, Farmer who, ResolvedSheet sheet)
        {
            if (cachedBody is null)
                return;

            // Matches where the game anchors the farmer, so moves and rotation behave the same.
            Vector2 anchor = new Vector2(MathF.Floor(position.X), MathF.Floor(position.Y)) + origin
                + new Vector2(animationFrame.xOffset * 4, animationFrame.positionOffset * 4);
            Vector2 poseOrigin = SpriteOptions.GetFullPoseOrigin(origin, sheet.Width, sheet.Height);
            float drawScale = scale * Game1.pixelZoom * SpriteOptions.VanillaWidth / sheet.Width;
            SpriteEffects effects = animationFrame.flip ? SpriteEffects.FlipHorizontally : SpriteEffects.None;

            if (SpriteOptions.GetCell(cachedBody.Width, cachedBody.Height, sheet.Width, sheet.Height, frame, wrap: false) is not { } bodyCell)
                return;

            float bodyDepth = FarmerRenderer.GetLayerDepth(layerDepth, FarmerRenderer.FarmerSpriteLayers.Base);
            Texture2D? recoloredBody = ClothingLayers.GetRecolored(cachedBody, sheet.Body, bodyCell, frame, HiddenClothing.None, who, bodyMarkers: true);
            if (recoloredBody != null)
                b.Draw(recoloredBody, anchor, recoloredBody.Bounds, overrideColor, rotation, poseOrigin, drawScale, effects, bodyDepth);
            else
                b.Draw(cachedBody, anchor, bodyCell, overrideColor, rotation, poseOrigin, drawScale, effects, bodyDepth);

            if (cachedPants != null && SpriteOptions.GetCell(cachedPants.Width, cachedPants.Height, sheet.Width, sheet.Height, frame, wrap: false) is { } pantsCell)
                DrawClothing(b, cachedPants, sheet.Pants!, pantsCell, frame, HiddenClothing.Pants, anchor, poseOrigin, drawScale, effects, FarmerRenderer.GetLayerDepth(layerDepth, FarmerRenderer.FarmerSpriteLayers.Pants), overrideColor, overrideColor, rotation, who);

            if (cachedShirt != null && SpriteOptions.GetCell(cachedShirt.Width, cachedShirt.Height, sheet.ShirtWidth, sheet.ShirtHeight, frame, wrap: false) is { } shirtCell)
            {
                float shirtScale = drawScale * sheet.Width / sheet.ShirtWidth;
                Vector2 shirtOrigin = poseOrigin * sheet.ShirtWidth / sheet.Width;
                DrawClothing(b, cachedShirt, sheet.Shirt!, shirtCell, frame, HiddenClothing.Shirt, anchor, shirtOrigin, shirtScale, effects, FarmerRenderer.GetLayerDepth(layerDepth, FarmerRenderer.FarmerSpriteLayers.Shirt), overrideColor, overrideColor, rotation, who);
            }
        }

        private static void DrawStandardClothing(SpriteBatch b, FarmerSprite.AnimationFrame animationFrame, int currentFrame, Vector2 position, Vector2 origin, float layerDepth, int facingDirection, Color overrideColor, float rotation, float scale, Farmer who, ResolvedSheet sheet)
        {
            SpriteEffects effects = (facingDirection == 3 || animationFrame.flip)
                ? SpriteEffects.FlipHorizontally
                : SpriteEffects.None;
            float renderScale = scale * Game1.pixelZoom;
            bool wrap = !sheet.IsRegistered;

            if (cachedPants != null && SpriteOptions.GetCell(cachedPants.Width, cachedPants.Height, cachedPantsDimensions[0], cachedPantsDimensions[1], currentFrame, wrap) is { } pantsCell)
            {
                Vector2 pantsOrigin = new(origin.X, origin.Y - 8f);
                Color pantsColor = overrideColor == Color.White ? who.pantsColor.Value : overrideColor;
                DrawClothing(b, cachedPants, sheet.Pants!, pantsCell, currentFrame, HiddenClothing.Pants, position, pantsOrigin, renderScale, effects, layerDepth + 0.0001f, pantsColor, overrideColor, rotation, who);
            }

            if (cachedShirt != null && SpriteOptions.GetCell(cachedShirt.Width, cachedShirt.Height, cachedShirtDimensions[0], cachedShirtDimensions[1], currentFrame, wrap) is { } shirtCell)
            {
                float shirtFactor = 8f / cachedShirtDimensions[0];
                Vector2 shirtOrigin = new Vector2(origin.X - 4f, origin.Y - 24f) / shirtFactor;
                Color shirtColor = overrideColor == Color.White ? who.GetShirtColor() : overrideColor;
                DrawClothing(b, cachedShirt, sheet.Shirt!, shirtCell, currentFrame, HiddenClothing.Shirt, position, shirtOrigin, renderScale * shirtFactor, effects, layerDepth + 0.0002f, shirtColor, overrideColor, rotation, who);
            }
        }

        /// <summary>Draws marker art in the player's colors, or plain art with its original tint.</summary>
        private static void DrawClothing(SpriteBatch b, Texture2D sheet, string asset, Rectangle cell, int frame, HiddenClothing layer, Vector2 position, Vector2 origin, float drawScale, SpriteEffects effects, float depth, Color plainColor, Color markerColor, float rotation, Farmer who)
        {
            Texture2D? recolored = ClothingLayers.GetRecolored(sheet, asset, cell, frame, Hidden, who);
            if (recolored != null)
                b.Draw(recolored, position, recolored.Bounds, markerColor, rotation, origin, drawScale, effects, depth);
            else if (!Hidden.HasFlag(layer))
                b.Draw(sheet, position, cell, plainColor, rotation, origin, drawScale, effects, depth);
        }

        private static Texture2D? TryLoad(string? assetName)
        {
            if (string.IsNullOrWhiteSpace(assetName) || !Game1.content.DoesAssetExist<Texture2D>(assetName))
                return null;
            try { return ModEntry.Instance!.Helper.GameContent.Load<Texture2D>(assetName); }
            catch { return null; }
        }
    }

    /// <summary>Hides the equipped pants during a custom sprite without unequipping them.</summary>
    [HarmonyPatch(typeof(Farmer), nameof(Farmer.GetDisplayPants))]
    public static class Farmer_HidePants_Patch
    {
        private static Texture2D? blankPantsTexture;

        [HarmonyPostfix]
        public static void Postfix(Farmer __instance, ref Texture2D texture)
        {
            if (ClothingLayers.ReadingRealClothes || !ModEntry.TextureChanged || ModEntry.ActiveCustomSuffix is null || __instance != Game1.player)
                return;

            if (blankPantsTexture is null || blankPantsTexture.IsDisposed)
            {
                blankPantsTexture = new Texture2D(Game1.graphics.GraphicsDevice, 1, 1);
                blankPantsTexture.SetData(new[] { Color.Transparent });
            }
            texture = blankPantsTexture;
        }
    }

    /// <summary>Makes arms use skin colors when the shirt is hidden, without changing the equipped shirt.</summary>
    [HarmonyPatch(typeof(Farmer), nameof(Farmer.ShirtHasSleeves))]
    public static class Farmer_HideSleeves_Patch
    {
        [HarmonyPostfix]
        public static void Postfix(Farmer __instance, ref bool __result)
        {
            if (!ClothingLayers.ReadingRealClothes && ModEntry.TextureChanged && __instance == Game1.player
                && FarmerRendererPatch.Hidden.HasFlag(HiddenClothing.Shirt))
            {
                __result = false;
            }
        }
    }
}
