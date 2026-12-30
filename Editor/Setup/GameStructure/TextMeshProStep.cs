using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;

namespace Greeny.EditorTools.Setup.GameStructure
{
    /// <summary>TextMesh Pro's essential resources: without them every text in the sample UI has no font.</summary>
    public sealed class TextMeshProStep : ISetupStep
    {
        public const string StepId = "textmeshpro";
        const string EssentialResources = "Packages/com.unity.ugui/Package Resources/TMP Essential Resources.unitypackage";

        public string Id => StepId;
        public string Title => "TextMesh Pro resources";
        public string Description => "The default font, shaders and settings that the sample menus use.";
        public int Order => 50;
        public IReadOnlyList<string> DependsOn => Array.Empty<string>();

        public SetupStepState GetState(SetupContext context) =>
            AssetDatabase.FindAssets("t:TMP_Settings", new[] { "Assets" }).Length > 0 ? SetupStepState.Done : SetupStepState.Missing;

        // Finishes a few frames later; the runner waits for GetState.
        public void Run(SetupContext context)
        {
            string package = Path.GetFullPath(EssentialResources);
#if UNITY_6000_7_OR_NEWER
            UnityEditor.AssetPackage.Package.Import(package, false);
#else
            AssetDatabase.ImportPackage(package, false);
#endif
        }
    }
}
