using System.Collections.Generic;

namespace Greeny.EditorTools
{
    /// <summary>What an install would change. Made by <see cref="GreenyPackageInstaller.CreatePlan"/>.</summary>
    public sealed class GreenyInstallPlan
    {
        /// <summary>The packages asked for, with everything they need.</summary>
        public HashSet<string> Names { get; internal set; }
        public bool Local { get; internal set; }
        /// <summary>Missing Greeny packages and the manifest value to add for each.</summary>
        public Dictionary<string, string> Greeny { get; internal set; }
        /// <summary>Missing third-party packages and the manifest value to add for each.</summary>
        public Dictionary<string, string> ThirdParty { get; internal set; }
        /// <summary>ZLinq's DLL comes from NuGet and isn't there yet.</summary>
        public bool NeedsZLinqDll { get; internal set; }
        /// <summary>Folders under Assets that clash with a package and go to the recycle bin.</summary>
        public List<string> Conflicts { get; internal set; }
        /// <summary>Asset Store plugins the packages need and Unity can't install by itself.</summary>
        public List<string> MissingPlugins { get; internal set; }
        /// <summary>Asked for, but not available from the chosen source.</summary>
        public List<string> Unavailable { get; internal set; }

        public bool IsEmpty => Greeny.Count + ThirdParty.Count == 0 && !NeedsZLinqDll;
    }
}
