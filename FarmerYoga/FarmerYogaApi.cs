using StardewValley;

namespace FarmerYoga
{
    /// <summary>What other mods can ask FarmerYoga.</summary>
    public sealed class FarmerYogaApi
    {
        /// <summary>Whether an event is showing this farmer with a custom sheet, including HD poses, so the game's frame numbers don't apply.</summary>
        public bool IsPosing(Farmer farmer)
        {
            ScreenState s = ScreenState.Current;
            return (s.TextureChanged || s.HoldStandingPose) && s.IsTarget(farmer);
        }
    }
}
