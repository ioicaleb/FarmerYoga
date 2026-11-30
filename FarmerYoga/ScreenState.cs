using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI.Utilities;
using StardewValley;

namespace FarmerYoga
{
    /// <summary>The sprite swap for one split-screen player, so each screen's event only changes its own farmer.</summary>
    public sealed class ScreenState
    {
        private static readonly PerScreen<ScreenState> Screens = new(() => new ScreenState());

        public static ScreenState Current => Screens.Value;

        /// <summary>The farmer the event is changing. Usually the local player, or a copy of another player in a shared event.</summary>
        public Farmer? Target { get; set; }

        public string BaseTexture { get; set; } = "";
        public bool WasBathing { get; set; }
        public string? ActiveSheetName { get; set; }
        public bool TextureChanged { get; set; }

        /// <summary>Keeps the normal farmer standing still after a sheet fails to load, instead of showing the wrong poses.</summary>
        public bool HoldStandingPose { get; set; }

        public ResolvedSheet? Sheet { get; set; }
        public bool DrawsStandardLocally { get; set; }
        public int BodyWidth { get; set; }
        public int BodyHeight { get; set; }
        public int LastValidFrame { get; set; }
        public HashSet<(string Sheet, int Frame)> WarnedFrames { get; } = new();

        public string? CachedSheet { get; set; }
        public Texture2D? Body { get; set; }
        public Texture2D? Shirt { get; set; }
        public Texture2D? Pants { get; set; }
        public int[] PantsDimensions { get; set; } = { 16, 32 };
        public int[] ShirtDimensions { get; set; } = { 8, 8 };

        public Dictionary<(string Asset, Microsoft.Xna.Framework.Rectangle Cell, int Frame, HiddenClothing Hidden, HiddenClothing Layer), Texture2D?> RecoloredCells { get; } = new();
        public ClothingPalette? Palette { get; set; }

        public bool IsTarget(Farmer who) => Target != null && who == Target;

        public bool IsActiveFor(Farmer who) => TextureChanged && Sheet != null && IsTarget(who);

        /// <summary>The clothing hidden by the active sprite swap.</summary>
        public HiddenClothing Hidden => Sheet?.Hidden ?? HiddenClothing.None;
    }
}
