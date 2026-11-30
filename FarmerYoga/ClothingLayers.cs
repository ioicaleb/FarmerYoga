using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewValley;

namespace FarmerYoga
{
    /// <summary>Builds and caches recolored clothing poses for the current event.</summary>
    public static class ClothingLayers
    {
        /// <summary>While true, clothing patches report the player's real gear.</summary>
        public static bool ReadingRealClothes { get; private set; }

        /// <summary>Gets a recolored pose, or null if this cell has no marker colors.</summary>
        public static Texture2D? GetRecolored(Texture2D sheet, string asset, Rectangle cell, int frame, HiddenClothing hidden, Farmer who, HiddenClothing layer = HiddenClothing.None, bool bodyMarkers = false)
        {
            ScreenState s = ScreenState.Current;
            var key = (asset, cell, frame, hidden, layer);
            if (s.RecoloredCells.TryGetValue(key, out Texture2D? cached))
                return cached;

            Color[] pixels = new Color[cell.Width * cell.Height];
            sheet.GetData(0, cell, pixels, 0, pixels.Length);
            s.Palette ??= BuildPalette(who);

            Texture2D? result = null;
            if (ClothingMarkers.Apply(pixels, s.Palette, hidden, layer, bodyMarkers))
            {
                result = new Texture2D(Game1.graphics.GraphicsDevice, cell.Width, cell.Height);
                result.SetData(pixels);
            }
            s.RecoloredCells[key] = result;
            return result;
        }

        /// <summary>Releases cached poses. Call only outside drawing.</summary>
        public static void Clear()
        {
            ScreenState s = ScreenState.Current;
            foreach (Texture2D? texture in s.RecoloredCells.Values)
                texture?.Dispose();
            s.RecoloredCells.Clear();
            s.Palette = null;
        }

        private static ClothingPalette BuildPalette(Farmer who)
        {
            ReadingRealClothes = true;
            try
            {
                Color hair = Utility.MakeCompletelyOpaque(who.prismaticHair.Value ? Utility.GetPrismaticColor() : who.hairstyleColor.Value);
                return new ClothingPalette(GetShirtTones(who), GetSleeveTones(who), GetPantsTones(who), GetSkinTones(who), ClothingMarkers.ExtractTones(Array.Empty<Color>(), hair));
            }
            finally
            {
                ReadingRealClothes = false;
            }
        }

        private static Color[] GetShirtTones(Farmer who)
        {
            who.GetDisplayShirt(out Texture2D texture, out int index);
            Color tint = Utility.MakeCompletelyOpaque(who.GetShirtColor());
            Rectangle tile = GetShirtTile(index);
            Rectangle dyeTile = new(tile.X + 128, tile.Y, 8, 8);
            if (!texture.Bounds.Contains(tile) || !texture.Bounds.Contains(dyeTile))
                return ClothingMarkers.ExtractTones(Array.Empty<Color>(), tint);

            Color[] basePixels = Read(texture, tile);
            Color[] dyePixels = Read(texture, dyeTile);
            var combined = new Color[basePixels.Length];
            for (int i = 0; i < combined.Length; i++)
                combined[i] = dyePixels[i].A > 0 ? Utility.MakeCompletelyOpaque(Utility.MultiplyColor(dyePixels[i], tint)) : basePixels[i];
            return ClothingMarkers.ExtractTones(combined, tint);
        }

        /// <summary>Reads the same three sleeve pixels the game uses to color the farmer's arms.</summary>
        private static Color[] GetSleeveTones(Farmer who)
        {
            who.GetDisplayShirt(out Texture2D texture, out int index);
            Rectangle tile = GetShirtTile(index);
            Rectangle dyeTile = new(tile.X + 128, tile.Y, 8, 8);
            if (!who.ShirtHasSleeves() || !texture.Bounds.Contains(tile) || !texture.Bounds.Contains(dyeTile))
                return GetSkinTones(who);

            Color tint = Utility.MakeCompletelyOpaque(who.GetShirtColor());
            Color[] basePixels = Read(texture, tile);
            Color[] dyePixels = Read(texture, dyeTile);
            var tones = new Color[3];
            for (int shade = 0; shade < 3; shade++)
            {
                int pixel = (shade + 2) * 8;
                tones[shade] = dyePixels[pixel].A == 255 ? Utility.MakeCompletelyOpaque(Utility.MultiplyColor(dyePixels[pixel], tint)) : basePixels[pixel];
            }
            return tones;
        }

        private static Color[] GetSkinTones(Farmer who)
        {
            Texture2D skin = Game1.content.Load<Texture2D>("Characters\\Farmer\\skinColors");
            int row = who.FarmerRenderer.skin.Value;
            if (row < 0 || row >= skin.Height)
                row = 0;
            Color[] pixels = Read(skin, new Rectangle(0, row, 3, 1));
            return new[] { pixels[2], pixels[1], pixels[0] };
        }

        private static Color[] GetPantsTones(Farmer who)
        {
            who.GetDisplayPants(out Texture2D texture, out int index);
            Color tint = Utility.MakeCompletelyOpaque(who.GetPantsColor());
            Rectangle frame = new(index % 10 * 192 + (who.IsMale ? 0 : 96), index / 10 * 688, 16, 32);
            if (!texture.Bounds.Contains(frame))
                return ClothingMarkers.ExtractTones(Array.Empty<Color>(), tint);
            return ClothingMarkers.ExtractTones(Read(texture, frame).Where(p => p.A == 255).Select(p => Utility.MakeCompletelyOpaque(Utility.MultiplyColor(p, tint))), tint);
        }

        private static Rectangle GetShirtTile(int index) => new(index * 8 % 128, index * 8 / 128 * 32, 8, 8);

        private static Color[] Read(Texture2D texture, Rectangle area)
        {
            Color[] pixels = new Color[area.Width * area.Height];
            texture.GetData(0, area, pixels, 0, pixels.Length);
            return pixels;
        }
    }
}
