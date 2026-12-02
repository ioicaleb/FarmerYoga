using StardewValley;

namespace FarmerYoga
{
    // What other mods can ask FarmerYoga.
    public sealed class FarmerYogaApi
    {
        // Whether an event is showing this farmer with a custom sheet, including HD poses, so the game's frame numbers don't apply.
        public bool IsPosing(Farmer farmer)
        {
            ScreenState s = ScreenState.Current;
            return (s.TextureChanged || s.HoldStandingPose) && s.IsTarget(farmer);
        }
    }
}
