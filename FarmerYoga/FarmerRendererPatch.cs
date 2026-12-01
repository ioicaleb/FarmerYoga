using System;
using System.Reflection;
using System.Reflection.Emit;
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
        public static void ClearTextureCache()
        {
            ScreenState s = ScreenState.Current;
            s.Body = null;
            s.Shirt = null;
            s.Pants = null;
            s.CachedSheet = null;
        }

        public static void SetFrameDimensions(int[] clothingDimensions)
        {
            clothingDimensions ??= new int[] { 16, 32, 8, 8 };
            ScreenState s = ScreenState.Current;
            s.PantsDimensions = new int[] { clothingDimensions[0], clothingDimensions[1] };
            s.ShirtDimensions = new int[] { clothingDimensions[2], clothingDimensions[3] };
        }

        public static void SetPose(ResolvedSheet sheet, bool standardLocally, int sheetWidth, int sheetHeight)
        {
            ScreenState s = ScreenState.Current;
            s.Sheet = sheet;
            s.DrawsStandardLocally = standardLocally;
            s.BodyWidth = sheetWidth;
            s.BodyHeight = sheetHeight;
            s.LastValidFrame = 0;
        }

        public static void ResetPose()
        {
            ScreenState s = ScreenState.Current;
            s.Sheet = null;
            s.DrawsStandardLocally = false;
            s.LastValidFrame = 0;
            s.WarnedFrames.Clear();
        }

        private static bool IsValidFrame(ScreenState s, int frame)
        {
            ResolvedSheet sheet = s.Sheet!;
            return sheet.IsFullPose
                ? SpriteOptions.GetCell(s.BodyWidth, s.BodyHeight, sheet.Width, sheet.Height, frame, wrap: false) != null
                : SpriteOptions.IsStandardFrameValid(s.BodyWidth, s.BodyHeight, frame);
        }

        /// <summary>Protects players from invalid frames, and skips the game's drawing for poses drawn here.</summary>
        [HarmonyPrefix]
        public static bool Prefix(ref FarmerSprite.AnimationFrame animationFrame, ref int currentFrame, ref Rectangle sourceRect, int facingDirection, Farmer who)
        {
            ScreenState s = ScreenState.Current;
            if (!s.IsTarget(who))
                return true;

            if (s.HoldStandingPose)
            {
                int standing = facingDirection switch { 0 => 12, 1 => 6, 3 => 6, _ => 0 };
                currentFrame = standing;
                sourceRect = SpriteOptions.GetStandardCell(standing);
                animationFrame = new FarmerSprite.AnimationFrame(standing, 100, secondaryArm: false, flip: facingDirection == 3);
                return true;
            }

            if (!s.IsActiveFor(who))
                return true;

            if (IsValidFrame(s, currentFrame))
            {
                s.LastValidFrame = currentFrame;
            }
            else
            {
                if (s.WarnedFrames.Add((s.Sheet!.Id, currentFrame)))
                    ModEntry.Instance!.Monitor.Log($"Sheet '{s.Sheet.Id}' has no frame {currentFrame}. Holding frame {s.LastValidFrame}. Run fy_check for details.", LogLevel.Warn);
                currentFrame = s.LastValidFrame;
                if (!s.Sheet.IsFullPose)
                    sourceRect = SpriteOptions.GetStandardCell(s.LastValidFrame);
            }

            return !(s.Sheet!.IsFullPose || s.DrawsStandardLocally);
        }

        [HarmonyPostfix]
        public static void Postfix(SpriteBatch b, FarmerSprite.AnimationFrame animationFrame, int currentFrame, Rectangle sourceRect, Vector2 position, Vector2 origin, float layerDepth, int facingDirection, Color overrideColor, float rotation, float scale, Farmer who)
        {
            ScreenState s = ScreenState.Current;
            if (s.HoldStandingPose || !s.IsActiveFor(who))
                return;

            ResolvedSheet sheet = s.Sheet!;
            if (s.CachedSheet != sheet.Id)
            {
                ClearTextureCache();
                s.CachedSheet = sheet.Id;
                s.Shirt = TryLoad(sheet.Shirt);
                s.Pants = TryLoad(sheet.Pants);
                if (sheet.IsFullPose || s.DrawsStandardLocally)
                    s.Body = TryLoad(sheet.Body);
            }

            if (sheet.IsFullPose)
            {
                DrawFullPose(s, b, animationFrame, currentFrame, position, origin, layerDepth, overrideColor, rotation, scale, who, sheet);
                return;
            }

            if (s.DrawsStandardLocally && s.Body != null)
            {
                // Multiplayer draws the body here, so other players never receive this pack's texture name.
                Vector2 anchor = new Vector2(MathF.Floor(position.X), MathF.Floor(position.Y)) + origin
                    + new Vector2(animationFrame.xOffset * 4, animationFrame.positionOffset * 4);
                SpriteEffects bodyEffects = animationFrame.flip ? SpriteEffects.FlipHorizontally : SpriteEffects.None;
                b.Draw(s.Body, anchor, sourceRect, overrideColor, rotation, origin, scale * Game1.pixelZoom, bodyEffects, FarmerRenderer.GetLayerDepth(layerDepth, FarmerRenderer.FarmerSpriteLayers.Base));
            }
            DrawStandardClothing(s, b, animationFrame, currentFrame, position, origin, layerDepth, facingDirection, overrideColor, rotation, scale, who, sheet);
        }

        private static void DrawFullPose(ScreenState s, SpriteBatch b, FarmerSprite.AnimationFrame animationFrame, int frame, Vector2 position, Vector2 origin, float layerDepth, Color overrideColor, float rotation, float scale, Farmer who, ResolvedSheet sheet)
        {
            if (s.Body is not { } body)
                return;

            // Matches where the game anchors the farmer, so moves and rotation behave the same.
            Vector2 anchor = new Vector2(MathF.Floor(position.X), MathF.Floor(position.Y)) + origin
                + new Vector2(animationFrame.xOffset * 4, animationFrame.positionOffset * 4);
            Vector2 poseOrigin = SpriteOptions.GetFullPoseOrigin(origin, sheet.Width, sheet.Height);
            float drawScale = scale * Game1.pixelZoom * SpriteOptions.VanillaWidth / sheet.Width;
            SpriteEffects effects = animationFrame.flip ? SpriteEffects.FlipHorizontally : SpriteEffects.None;

            if (SpriteOptions.GetCell(body.Width, body.Height, sheet.Width, sheet.Height, frame, wrap: false) is not { } bodyCell)
                return;

            float bodyDepth = FarmerRenderer.GetLayerDepth(layerDepth, FarmerRenderer.FarmerSpriteLayers.Base);
            Texture2D? recoloredBody = ClothingLayers.GetRecolored(body, sheet.Body, bodyCell, frame, HiddenClothing.None, who, bodyMarkers: true);
            if (recoloredBody != null)
                b.Draw(recoloredBody, anchor, recoloredBody.Bounds, overrideColor, rotation, poseOrigin, drawScale, effects, bodyDepth);
            else
                b.Draw(body, anchor, bodyCell, overrideColor, rotation, poseOrigin, drawScale, effects, bodyDepth);

            if (s.Pants is { } pants && SpriteOptions.GetCell(pants.Width, pants.Height, sheet.Width, sheet.Height, frame, wrap: false) is { } pantsCell)
                DrawClothing(s, b, pants, sheet.Pants!, pantsCell, frame, HiddenClothing.Pants, anchor, poseOrigin, drawScale, effects, FarmerRenderer.GetLayerDepth(layerDepth, FarmerRenderer.FarmerSpriteLayers.Pants), overrideColor, overrideColor, rotation, who);

            if (s.Shirt is { } shirt && SpriteOptions.GetCell(shirt.Width, shirt.Height, sheet.ShirtWidth, sheet.ShirtHeight, frame, wrap: false) is { } shirtCell)
            {
                float shirtScale = drawScale * sheet.Width / sheet.ShirtWidth;
                Vector2 shirtOrigin = poseOrigin * sheet.ShirtWidth / sheet.Width;
                DrawClothing(s, b, shirt, sheet.Shirt!, shirtCell, frame, HiddenClothing.Shirt, anchor, shirtOrigin, shirtScale, effects, FarmerRenderer.GetLayerDepth(layerDepth, FarmerRenderer.FarmerSpriteLayers.Shirt), overrideColor, overrideColor, rotation, who);
            }
        }

        private static void DrawStandardClothing(ScreenState s, SpriteBatch b, FarmerSprite.AnimationFrame animationFrame, int currentFrame, Vector2 position, Vector2 origin, float layerDepth, int facingDirection, Color overrideColor, float rotation, float scale, Farmer who, ResolvedSheet sheet)
        {
            SpriteEffects effects = (facingDirection == 3 || animationFrame.flip)
                ? SpriteEffects.FlipHorizontally
                : SpriteEffects.None;
            float renderScale = scale * Game1.pixelZoom;
            bool wrap = !sheet.IsRegistered;

            if (s.Pants is { } pants && SpriteOptions.GetCell(pants.Width, pants.Height, s.PantsDimensions[0], s.PantsDimensions[1], currentFrame, wrap) is { } pantsCell)
            {
                Vector2 pantsOrigin = new(origin.X, origin.Y - 8f);
                Color pantsColor = overrideColor == Color.White ? who.pantsColor.Value : overrideColor;
                DrawClothing(s, b, pants, sheet.Pants!, pantsCell, currentFrame, HiddenClothing.Pants, position, pantsOrigin, renderScale, effects, layerDepth + 0.0001f, pantsColor, overrideColor, rotation, who);
            }

            if (s.Shirt is { } shirt && SpriteOptions.GetCell(shirt.Width, shirt.Height, s.ShirtDimensions[0], s.ShirtDimensions[1], currentFrame, wrap) is { } shirtCell)
            {
                float shirtFactor = 8f / s.ShirtDimensions[0];
                Vector2 shirtOrigin = new Vector2(origin.X - 4f, origin.Y - 24f) / shirtFactor;
                Color shirtColor = overrideColor == Color.White ? who.GetShirtColor() : overrideColor;
                DrawClothing(s, b, shirt, sheet.Shirt!, shirtCell, currentFrame, HiddenClothing.Shirt, position, shirtOrigin, renderScale * shirtFactor, effects, layerDepth + 0.0002f, shirtColor, overrideColor, rotation, who);
            }
        }

        /// <summary>Draws marker art in the player's colors, or plain art with its original tint.</summary>
        private static void DrawClothing(ScreenState s, SpriteBatch b, Texture2D sheet, string asset, Rectangle cell, int frame, HiddenClothing layer, Vector2 position, Vector2 origin, float drawScale, SpriteEffects effects, float depth, Color plainColor, Color markerColor, float rotation, Farmer who)
        {
            Texture2D? recolored = ClothingLayers.GetRecolored(sheet, asset, cell, frame, s.Hidden, who, layer);
            if (recolored != null)
                b.Draw(recolored, position, recolored.Bounds, markerColor, rotation, origin, drawScale, effects, depth);
            else if (!s.Hidden.HasFlag(layer))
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

    /// <summary>Applies a registered sheet's per-frame hair rules, which also cover accessories.</summary>
    [HarmonyPatch(typeof(FarmerRenderer), nameof(FarmerRenderer.drawHairAndAccesories))]
    public static class FarmerRenderer_Hair_Patch
    {
        [HarmonyPrefix]
        public static bool Prefix(ref int facingDirection, Farmer who, int currentFrame)
        {
            ScreenState s = ScreenState.Current;
            if (!s.IsActiveFor(who) || s.Sheet!.Hair is not { } rules || !rules.TryGetValue(currentFrame, out HairRule rule))
                return true;
            if (rule.Hide)
                return false;
            facingDirection = rule.Facing;
            return true;
        }
    }

    /// <summary>Places hair for the body being drawn. In this method, the game only checks the farmer's gender to place hair.</summary>
    [HarmonyPatch(typeof(FarmerRenderer), nameof(FarmerRenderer.drawHairAndAccesories))]
    public static class FarmerRenderer_HairPlacement_Patch
    {
        [HarmonyTranspiler]
        public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo isMale = AccessTools.PropertyGetter(typeof(Farmer), nameof(Farmer.IsMale));
            MethodInfo replacement = AccessTools.Method(typeof(FarmerRenderer_HairPlacement_Patch), nameof(UsesMasculineHair));
            int replaced = 0;
            foreach (CodeInstruction instruction in instructions)
            {
                if (instruction.Calls(isMale))
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = replacement;
                    replaced++;
                }
                yield return instruction;
            }
            if (replaced == 0)
                ModEntry.Instance?.Monitor.Log("Couldn't find the game's hair placement, so hair may be one pixel off on a body that differs from the farmer's.", LogLevel.Warn);
            else
                ModEntry.Instance?.Monitor.Log($"Patched {replaced} hair placement checks.", LogLevel.Trace);
        }

        public static bool UsesMasculineHair(Farmer who)
        {
            ScreenState s = ScreenState.Current;
            return s.IsActiveFor(who) && s.Sheet!.MasculineHair is bool masculine ? masculine : who.IsMale;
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
            ScreenState s = ScreenState.Current;
            if (ClothingLayers.ReadingRealClothes || !s.TextureChanged || s.ActiveSheetName is null || !s.IsTarget(__instance))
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
            ScreenState s = ScreenState.Current;
            if (!ClothingLayers.ReadingRealClothes && s.TextureChanged && s.IsTarget(__instance)
                && s.Hidden.HasFlag(HiddenClothing.Shirt))
            {
                __result = false;
            }
        }
    }
}
