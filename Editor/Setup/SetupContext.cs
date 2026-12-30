using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace Greeny.EditorTools.Setup
{
    /// <summary>What a setup step gets to work with: the project's names and folders.</summary>
    public sealed class SetupContext
    {
        public const string ScenesFolder = "Assets/Scenes";
        public const string DataFolder = "Assets/Data";
        public const string ResourcesFolder = "Assets/Resources";

        /// <summary>Folder-safe game name, e.g. "ProjectParasite".</summary>
        public string GameName { get; }
        /// <summary>Assembly name prefix, e.g. "PP".</summary>
        public string Prefix { get; }
        /// <summary>The game's own folder, with one subfolder per feature.</summary>
        public string GameFolder => "Assets/" + GameName;

        public SetupContext(string gameName, string prefix)
        {
            GameName = ToIdentifier(gameName);
            if (GameName.Length == 0) GameName = "Game";
            Prefix = ToIdentifier(prefix);
            if (Prefix.Length == 0) Prefix = DefaultPrefix(GameName);
        }

        public static SetupContext Current =>
            new SetupContext(SetupPreferences.instance.GameNameOrDefault, SetupPreferences.instance.prefix);

        public void Log(string message) => Debug.Log("[Greeny Setup] " + message);

        /// <summary>Creates the folder and its parents when missing, through the AssetDatabase.</summary>
        public static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            int slash = path.LastIndexOf('/');
            string parent = path.Substring(0, slash);
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, path.Substring(slash + 1));
        }

        public static bool AssetExists(string path) => !string.IsNullOrEmpty(AssetDatabase.AssetPathToGUID(path, AssetPathToGUIDOptions.OnlyExistingAssets));

        /// <summary>"project-parasite" and "Project Parasite" both become "ProjectParasite".</summary>
        public static string ToIdentifier(string text)
        {
            var words = Regex.Matches(text ?? "", "[A-Za-z0-9]+").Cast<Match>().Select(m => char.ToUpperInvariant(m.Value[0]) + m.Value.Substring(1));
            string name = string.Concat(words);
            return name.Length > 0 && char.IsDigit(name[0]) ? "_" + name : name;
        }

        /// <summary>The capitals of the name ("ProjectParasite" is "PP"), or the whole name when it has only one.</summary>
        public static string DefaultPrefix(string gameName)
        {
            string capitals = string.Concat(gameName.Where(char.IsUpper));
            return capitals.Length > 1 ? capitals : gameName;
        }
    }
}
