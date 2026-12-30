using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace Greeny.EditorTools.Setup
{
    /// <summary>Pick a preset and extras, see what will change, install.</summary>
    [Serializable]
    sealed class PackagesPage : SetupPage
    {
        [SerializeField] bool _framework = true;
        [SerializeField] List<string> _extras = new List<string>();
        [SerializeField] bool _sourceChosen;
        [SerializeField] bool _local;

        public override string Title => "Packages";

        bool Local => GreenyPackageInstaller.HasLocalFolder && (_sourceChosen ? _local : GreenyPackageInstaller.PrefersLocal);

        // The chosen preset, with the extras, before adding what they need.
        IEnumerable<string> Selection => (_framework
                ? GreenyPackageCatalog.NamesIn(GreenyPackageGroup.Tools, GreenyPackageGroup.Framework)
                : GreenyPackageCatalog.NamesIn(GreenyPackageGroup.Tools))
            .Concat(_extras);

        public override void Build(VisualElement root, VisualElement actions, Action refresh)
        {
            if (GreenyPackageInstaller.IsInstalling)
                SetupUI.Notice(root, "Installing. NuGetForUnity goes first to fetch ZLinq; the other packages follow after Unity reloads.", SetupUI.Tone.Neutral);

            SetupUI.Heading(root, "Preset", "The framework packages reference each other, so they are installed as one set.");
            var presets = SetupUI.Box("gs-presets");
            presets.Add(Preset("Full framework", "Everything for a game: actors, AI, combat, UI, saving, scenes and dependency injection.", true, refresh));
            presets.Add(Preset("Tools only", "Editor tools, utilities, programming patterns and stats.", false, refresh));
            root.Add(presets);

            bool local = Local;
            var offered = new HashSet<string>(GreenyPackageInstaller.AvailableNames(local));
            SetupUI.Heading(root, "Extras");
            foreach (var extra in Extras(offered)) AddExtra(root, extra.name, extra.title, extra.description, offered.Contains(extra.name), refresh);

            var names = GreenyPackageCatalog.WithRequired(Selection);
            SetupUI.Heading(root, "Included");
            var included = SetupUI.Box("gs-chips");
            foreach (var package in GreenyPackageCatalog.Packages.Where(p => names.Contains(p.Name)))
            {
                bool installed = GreenyPackageInstaller.IsInstalled(package.Name);
                var chip = SetupUI.Badge((installed ? "\u2713 " : "") + package.DisplayName, installed ? SetupUI.Tone.Good : SetupUI.Tone.Neutral);
                chip.tooltip = package.Description + (installed ? "\nInstalled." : "\nWill be installed.");
                included.Add(chip);
            }
            root.Add(included);

            AddSource(root, local, refresh);
            AddSummary(root, actions, GreenyPackageInstaller.CreatePlan(Selection, local));
        }

        VisualElement Preset(string title, string description, bool framework, Action refresh)
        {
            var card = new Button(() => { _framework = framework; refresh(); });
            card.AddToClassList("gs-preset");
            card.EnableInClassList("gs-preset-active", _framework == framework);
            card.Add(SetupUI.Text(title, "gs-row-title"));
            card.Add(SetupUI.Text(description, "gs-row-description"));
            return card;
        }

        // Catalog extras, plus packages in the local folder the catalog doesn't know yet.
        static IEnumerable<(string name, string title, string description)> Extras(HashSet<string> offered)
        {
            foreach (var p in GreenyPackageCatalog.Packages.Where(p => p.Group == GreenyPackageGroup.Extra))
                yield return (p.Name, p.DisplayName, p.Description);
            foreach (string name in offered.Where(n => GreenyPackageCatalog.Find(n) == null).OrderBy(n => n))
                yield return (name, name, "Found in the package source.");
        }

        void AddExtra(VisualElement root, string name, string title, string description, bool offered, Action refresh)
        {
            bool installed = GreenyPackageInstaller.IsInstalled(name);
            if (!offered && !installed) _extras.Remove(name);

            var toggle = new Toggle { text = title, value = installed || _extras.Contains(name) };
            toggle.AddToClassList("gs-row-toggle");
            toggle.SetEnabled(!installed && offered);
            toggle.RegisterValueChangedCallback(e =>
            {
                _extras.Remove(name);
                if (e.newValue) _extras.Add(name);
                refresh();
            });
            var row = SetupUI.Row(root, toggle, description);
            if (installed) row.Add(SetupUI.Badge("Installed", SetupUI.Tone.Good));
            else if (!offered) row.Add(SetupUI.Badge("Local folder only", SetupUI.Tone.Neutral));
        }

        void AddSource(VisualElement root, bool local, Action refresh)
        {
            SetupUI.Heading(root, "Source");
            var source = new DropdownField(new List<string> { "Git", "Local folder" }, local ? 1 : 0);
            source.SetEnabled(GreenyPackageInstaller.HasLocalFolder);
            source.RegisterValueChangedCallback(_ =>
            {
                _sourceChosen = true;
                _local = source.index == 1;
                refresh();
            });
            SetupUI.Row(root, "Install from", local ? GreenyPackageInstaller.LocalFolder : "github.com/JibbeGreen").Add(source);
        }

        static void AddSummary(VisualElement root, VisualElement actions, GreenyInstallPlan plan)
        {
            if (plan.MissingPlugins.Count > 0)
                SetupUI.Notice(root, $"Import {string.Join(", ", plan.MissingPlugins)} first (see Requirements), or the packages won't compile.", SetupUI.Tone.Warning);
            if (plan.Conflicts.Count > 0)
                SetupUI.Notice(root, "These copies clash with the packages and will be moved to the recycle bin:\n" + string.Join("\n", plan.Conflicts), SetupUI.Tone.Warning);
            if (plan.Unavailable.Count > 0)
                SetupUI.Notice(root, "Not available from this source: " + string.Join(", ", plan.Unavailable), SetupUI.Tone.Warning);

            string status = plan.IsEmpty
                ? "Everything selected is installed."
                : $"{plan.Greeny.Count} Greeny and {plan.ThirdParty.Count} third-party packages to install.";
            actions.Add(SetupUI.Text(status, "gs-status"));
            var install = SetupUI.Button("Install", () => GreenyPackageInstaller.InstallWithDialog(plan), primary: true);
            install.SetEnabled(!plan.IsEmpty && !GreenyPackageInstaller.IsInstalling);
            actions.Add(install);
        }
    }
}
