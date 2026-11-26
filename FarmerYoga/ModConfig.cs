namespace FarmerYoga
{
    /// <summary>Settings for players.</summary>
    public sealed class PlayerConfig
    {
        /// <summary>Whether content packs can hide the farmer's clothing during events.</summary>
        public bool AllowHiddenClothing { get; set; } = true;

        /// <summary>Which body custom poses use: Auto, Masculine, Feminine, or Neutral.</summary>
        public string PoseBody { get; set; } = nameof(BodyChoice.Auto);
    }

    public sealed class ModConfig
    {
        private Dictionary<string, SheetDetails[]> _modDetails = new();
        public Dictionary<string, SheetDetails[]> ModDetails {get => _modDetails; set => _modDetails = value ?? new();}
    }

    public sealed class SheetDetails
    {
        private string _sheetID = "";
        private int[][] _offsets = Array.Empty<int[]>();
        private int[] _clothingDimensions = {16, 32, 8, 8};
        public string SheetID {get => _sheetID; set => _sheetID = value ?? "";}
        public int[][] Offsets { get => _offsets; set => _offsets = value ?? Array.Empty<int[]>();}
        public int[] ClothingDimensions {get => _clothingDimensions; set => _clothingDimensions = value ?? new int[] {16, 32, 8, 8};}
    }

    /// <summary>A creator's in-progress edits, stored outside every mod folder.</summary>
    public sealed class DevOffsets
    {
        public DateTime SavedUtc { get; set; }
        public Dictionary<string, SheetDetails[]> Details { get; set; } = new();
    }

    /// <summary>A creator's in-progress offsets for registered sheets.</summary>
    public sealed class DevSheetOffsets
    {
        public Dictionary<string, Dictionary<int, int[]>> Sheets { get; set; } = new();
    }
}
