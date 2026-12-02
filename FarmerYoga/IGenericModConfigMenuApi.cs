#nullable disable
using StardewModdingAPI;

namespace GenericModConfigMenu
{
    // The parts of Generic Mod Config Menu's API this mod uses. SMAPI matches them by name, so the rest can be left out.
    public interface IGenericModConfigMenuApi
    {
        // Registers the mod's config. Must be called first.
        void Register(IManifest mod, Action reset, Action save, bool titleScreenOnly = false);

        void AddBoolOption(IManifest mod, Func<bool> getValue, Action<bool> setValue, Func<string> name, Func<string> tooltip = null, string fieldId = null);

        // allowedValues: The values that can be selected, or null to allow any.
        void AddTextOption(IManifest mod, Func<string> getValue, Action<string> setValue, Func<string> name, Func<string> tooltip = null, string[] allowedValues = null, Func<string, string> formatAllowedValue = null, string fieldId = null);
    }
}
