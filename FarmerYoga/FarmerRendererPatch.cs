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
        private static string? cachedSuffix;
        private static int[] cachedPantsDimensions = new int[] { 16, 32 };
        private static int[] cachedShirtDimensions = new int[] { 8, 8 };
        private static string bodyAsset = "";
        private static bool fullPose;
        private static int poseWidth = SpriteOptions.VanillaWidth;
        private static int poseHeight = SpriteOptions.VanillaHeight;

        /// <summary>The clothing hidden by the active sprite swap.</summary>
        public static HiddenClothing Hidden { get; private set; }

        public static void ClearTextureCache()
        {
            cachedBody = null;
            cachedShirt = null;
            cachedPants = null;
            cachedSuffix = null;
        }

        public static void SetFrameDimensions(int[] clothingDimensions)
        {
            clothingDimensions ??= new int[] {16, 32, 8, 8};
            cachedPantsDimensions = new int[] { clothingDimensions[0], clothingDimensions[1] };
            cachedShirtDimensions = new int[] { clothingDimensions[2], clothingDimensions[3] };
        }

        public static void SetPose(string body, bool isFullPose, int width, int height, HiddenClothing hidden)
        {
            bodyAsset = body;
            fullPose = isFullPose;
            poseWidth = width;
            poseHeight = height;
            Hidden = hidden;
        }

        public static void ResetPose()
        {
            SetPose("", false, SpriteOptions.VanillaWidth, SpriteOptions.VanillaHeight, HiddenClothing.None);
        }

        private static bool IsActiveFor(Farmer who) =>
            ModEntry.TextureChanged && ModEntry.ActiveCustomSuffix is not null && who == Game1.player;

        /// <summary>Skips the game's farmer drawing for HD poses, which draw as complete images.</summary>
        [HarmonyPrefix]
        public static bool Prefix(Farmer who) => !(fullPose && IsActiveFor(who));

        [HarmonyPostfix]
        public static void Postfix(SpriteBatch b, FarmerSprite.AnimationFrame animationFrame, int currentFrame, Rectangle sourceRect, Vector2 position, Vector2 origin, float layerDepth, int facingDirection, Color overrideColor, float rotation, float scale, Farmer who)
        {
            if (!IsActiveFor(who))
                return;

            string suffix = ModEntry.ActiveCustomSuffix!;
            if (cachedSuffix != suffix)
            {
                ClearTextureCache();
                cachedSuffix = suffix;
                cachedShirt = TryLoad($"Characters/Farmer/shirts_{suffix}");
                cachedPants = TryLoad($"Characters/Farmer/pants_{suffix}");
                if (fullPose)
                    cachedBody = TryLoad(bodyAsset);
            }

            if (fullPose)
                DrawFullPose(b, animationFrame, currentFrame, position, origin, layerDepth, overrideColor, rotation, scale, who, suffix);
            else
                DrawStandardClothing(b, animationFrame, currentFrame, position, origin, layerDepth, facingDirection, overrideColor, rotation, scale, who, suffix);
        }

        private static void DrawFullPose(SpriteBatch b, FarmerSprite.AnimationFrame animationFrame, int frame, Vector2 position, Vector2 origin, float layerDepth, Color overrideColor, float rotation, float scale, Farmer who, string suffix)
        {
            if (cachedBody is null)
                return;

            // Matches where the game anchors the farmer, so moves and rotation behave the same.
            Vector2 anchor = new Vector2(MathF.Floor(position.X), MathF.Floor(position.Y)) + origin
                + new Vector2(animationFrame.xOffset * 4, animationFrame.positionOffset * 4);
            Vector2 poseOrigin = SpriteOptions.GetFullPoseOrigin(origin, poseWidth, poseHeight);
            float drawScale = scale * Game1.pixelZoom * SpriteOptions.VanillaWidth / poseWidth;
            SpriteEffects effects = animationFrame.flip ? SpriteEffects.FlipHorizontally : SpriteEffects.None;

            Rectangle? bodyCell = SpriteOptions.GetCell(cachedBody.Width, cachedBody.Height, poseWidth, poseHeight, frame);
            if (bodyCell is null)
                return;
            b.Draw(cachedBody, anchor, bodyCell, overrideColor, rotation, poseOrigin, drawScale, effects, FarmerRenderer.GetLayerDepth(layerDepth, FarmerRenderer.FarmerSpriteLayers.Base));

            if (cachedPants != null && SpriteOptions.GetCell(cachedPants.Width, cachedPants.Height, poseWidth, poseHeight, frame) is { } pantsCell)
                DrawClothing(b, cachedPants, $"pants_{suffix}", pantsCell, frame, HiddenClothing.Pants, anchor, poseOrigin, drawScale, effects, FarmerRenderer.GetLayerDepth(layerDepth, FarmerRenderer.FarmerSpriteLayers.Pants), overrideColor, overrideColor, rotation, who);

            if (cachedShirt != null && SpriteOptions.GetCell(cachedShirt.Width, cachedShirt.Height, poseWidth, poseHeight, frame) is { } shirtCell)
                DrawClothing(b, cachedShirt, $"shirts_{suffix}", shirtCell, frame, HiddenClothing.Shirt, anchor, poseOrigin, drawScale, effects, FarmerRenderer.GetLayerDepth(layerDepth, FarmerRenderer.FarmerSpriteLayers.Shirt), overrideColor, overrideColor, rotation, who);
        }

        private static void DrawStandardClothing(SpriteBatch b, FarmerSprite.AnimationFrame animationFrame, int currentFrame, Vector2 position, Vector2 origin, float layerDepth, int facingDirection, Color overrideColor, float rotation, float scale, Farmer who, string suffix)
        {
            SpriteEffects effects = (facingDirection == 3 || animationFrame.flip)
                ? SpriteEffects.FlipHorizontally
                : SpriteEffects.None;
            float renderScale = scale * Game1.pixelZoom;

            if (cachedPants != null && SpriteOptions.GetCell(cachedPants.Width, cachedPants.Height, cachedPantsDimensions[0], cachedPantsDimensions[1], currentFrame) is { } pantsCell)
            {
                Vector2 pantsOrigin = new(origin.X, origin.Y - 8f);
                Color pantsColor = overrideColor == Color.White ? who.pantsColor.Value : overrideColor;
                DrawClothing(b, cachedPants, $"pants_{suffix}", pantsCell, currentFrame, HiddenClothing.Pants, position, pantsOrigin, renderScale, effects, layerDepth + 0.0001f, pantsColor, overrideColor, rotation, who);
            }

            if (cachedShirt != null && SpriteOptions.GetCell(cachedShirt.Width, cachedShirt.Height, cachedShirtDimensions[0], cachedShirtDimensions[1], currentFrame) is { } shirtCell)
            {
                float shirtFactor = 8f / cachedShirtDimensions[0];
                Vector2 shirtOrigin = new Vector2(origin.X - 4f, origin.Y - 24f) / shirtFactor;
                Color shirtColor = overrideColor == Color.White ? who.GetShirtColor() : overrideColor;
                DrawClothing(b, cachedShirt, $"shirts_{suffix}", shirtCell, currentFrame, HiddenClothing.Shirt, position, shirtOrigin, renderScale * shirtFactor, effects, layerDepth + 0.0002f, shirtColor, overrideColor, rotation, who);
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

        private static Texture2D? TryLoad(string assetName)
        {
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
