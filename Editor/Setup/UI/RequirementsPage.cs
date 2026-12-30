using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Greeny.EditorTools.Setup
{
    /// <summary>The plugins Unity can't install by itself, and whether they are there.</summary>
    sealed class RequirementsPage : SetupPage
    {
        const string OdinUrl = "https://assetstore.unity.com/packages/tools/utilities/odin-inspector-and-serializer-89041";
        const string DOTweenUrl = "https://assetstore.unity.com/packages/tools/animation/dotween-hotween-v2-27676";
        const string DOTweenPanel = "Tools/Demigiant/DOTween Utility Panel";

        public override string Title => "Requirements";

        public override void Build(VisualElement root, VisualElement actions, Action refresh)
        {
            SetupUI.Heading(root, "Requirements", "Import the Asset Store plugins before the packages: Unity can't reload while code is missing them.");

            Add(root, "DOTween", "Used by Utils and Pro UI. Needed for every preset.", GreenyPackageInstaller.HasDOTween,
                "Asset Store", () => Application.OpenURL(DOTweenUrl));
            Add(root, "DOTween ASMDEF", "Click Create ASMDEF in DOTween's utility panel, so packages can reference its modules. Needed for the full framework.",
                GreenyPackageInstaller.HasDOTweenModules, "Open panel", OpenDOTweenPanel, GreenyPackageInstaller.HasDOTween);
            Add(root, "Odin Inspector", "Paid asset. Needed for the full framework.", GreenyPackageInstaller.HasOdin,
                "Asset Store", () => Application.OpenURL(OdinUrl));
            Add(root, "ZLinq", "Fetched from NuGet when you install the packages.", GreenyPackageInstaller.HasZLinq, null, null);

            actions.Add(SetupUI.Text("", "gs-status"));
            actions.Add(SetupUI.Button("Check again", refresh));
        }

        static void Add(VisualElement root, string title, string description, bool ready, string fixText, Action fix, bool canFix = true)
        {
            var row = SetupUI.Row(root, title, description);
            if (!ready && fix != null)
            {
                var button = SetupUI.Button(fixText, fix);
                button.SetEnabled(canFix);
                row.Add(button);
            }
            row.Add(SetupUI.Badge(ready ? "Ready" : "Missing", ready ? SetupUI.Tone.Good : SetupUI.Tone.Warning));
        }

        static void OpenDOTweenPanel()
        {
            if (!EditorApplication.ExecuteMenuItem(DOTweenPanel))
                Debug.LogWarning($"[Greeny Setup] Couldn't open {DOTweenPanel}. Wait for DOTween to finish importing.");
        }
    }
}
