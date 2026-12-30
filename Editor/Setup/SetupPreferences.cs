using UnityEditor;

namespace Greeny.EditorTools.Setup
{
    /// <summary>Per-user state of the setup window in this project.</summary>
    [FilePath("UserSettings/Greeny/SetupPreferences.asset", FilePathAttribute.Location.ProjectFolder)]
    public sealed class SetupPreferences : ScriptableSingleton<SetupPreferences>
    {
        /// <summary>Open the window when a Greeny package is added.</summary>
        public bool showWhenAdded = true;
        /// <summary>The first-load check ran, so the window doesn't open by itself again on the next start.</summary>
        public bool introduced;
        public string gameName = "";
        public string prefix = "";

        public string GameNameOrDefault =>
            SetupContext.ToIdentifier(string.IsNullOrWhiteSpace(gameName) ? PlayerSettings.productName : gameName);

        public void Save() => Save(true);
    }
}
