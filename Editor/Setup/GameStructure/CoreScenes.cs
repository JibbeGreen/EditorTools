using System.Collections.Generic;

namespace Greeny.EditorTools.Setup.GameStructure
{
    /// <summary>The scenes every game starts with, in build order.</summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    static class CoreScenes
    {
        /// <summary>First build scene. Lives forever and loads the main menu group.</summary>
        public const string Bootstrapper = "Bootstrapper";
        public const string MainMenu = "MainMenu";
        /// <summary>Gameplay managers and the camera. Stays loaded while levels stream in and out.</summary>
        public const string Gameplay = "Gameplay";
        /// <summary>HUD and in-game menus.</summary>
        public const string UI = "UI";
        public const string Level01 = "Level01";

        public static readonly IReadOnlyList<string> All = new[] { Bootstrapper, MainMenu, Gameplay, UI, Level01 };

        public static string PathOf(string scene) => $"{SetupContext.ScenesFolder}/{scene}.unity";
    }
}
