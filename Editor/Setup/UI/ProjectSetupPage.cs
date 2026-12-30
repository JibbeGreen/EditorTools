using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine.UIElements;

namespace Greeny.EditorTools.Setup
{
    /// <summary>Name the game, tick the steps, run them.</summary>
    sealed class ProjectSetupPage : SetupPage
    {
        // Steps switched off by the user. Everything unfinished is on by default.
        readonly HashSet<string> _off = new HashSet<string>();

        public override string Title => "Project Setup";

        public override void Build(VisualElement root, VisualElement actions, Action refresh)
        {
            var context = SetupContext.Current;
            SetupUI.Heading(root, "Game", $"Feature folders go in {context.GameFolder}, assemblies are named {context.Prefix}.<Feature>.");
            var preferences = SetupPreferences.instance;
            AddField(root, "Name", "Letters and digits; used as the folder name.", preferences.GameNameOrDefault, v => preferences.gameName = v, refresh);
            AddField(root, "Assembly prefix", "Empty: the capitals of the name.", context.Prefix, v => preferences.prefix = v, refresh);

            SetupUI.Heading(root, "Steps", "Steps only add what is missing. Existing scenes, prefabs and settings are never overwritten.");
            var states = SetupSteps.All.ToDictionary(s => s, s => s.GetState(context));
            foreach (var step in SetupSteps.All) AddStep(root, step, states[step], refresh);
            if (SetupSteps.All.Count == 1)
                SetupUI.Notice(root, "Install the Full framework preset for the steps that create scenes, managers and dependency injection.", SetupUI.Tone.Neutral);

            var selected = SetupSteps.All.Where(s => states[s] != SetupStepState.Done && !_off.Contains(s.Id)).Select(s => s.Id).ToList();
            actions.Add(SetupUI.Text(selected.Count == 0 ? "Nothing to do." : selected.Count == 1 ? "1 step to run." : $"{selected.Count} steps to run.", "gs-status"));
            var run = SetupUI.Button("Run setup", () => SetupRunner.Start(selected), primary: true);
            run.SetEnabled(selected.Count > 0 && !SetupRunner.IsRunning && !EditorApplication.isPlayingOrWillChangePlaymode);
            actions.Add(run);

            if (SetupRunner.Report.Length > 0) SetupUI.Notice(root, SetupRunner.Report, SetupUI.Tone.Neutral);
        }

        static void AddField(VisualElement root, string title, string description, string value, Action<string> set, Action refresh)
        {
            var field = new TextField { value = value, isDelayed = true };
            field.AddToClassList("gs-field");
            field.SetEnabled(!SetupRunner.IsRunning);
            field.RegisterValueChangedCallback(e =>
            {
                set(SetupContext.ToIdentifier(e.newValue));
                SetupPreferences.instance.Save();
                refresh();
            });
            SetupUI.Row(root, title, description).Add(field);
        }

        void AddStep(VisualElement root, ISetupStep step, SetupStepState state, Action refresh)
        {
            bool done = state == SetupStepState.Done;
            var toggle = new Toggle { text = step.Title, value = done || !_off.Contains(step.Id) };
            toggle.AddToClassList("gs-row-toggle");
            toggle.SetEnabled(!done && !SetupRunner.IsRunning);
            toggle.RegisterValueChangedCallback(e =>
            {
                if (e.newValue) _off.Remove(step.Id);
                else _off.Add(step.Id);
                refresh();
            });

            var row = SetupUI.Row(root, toggle, step.Description);
            if (SetupRunner.CurrentStep == step.Id) row.Add(SetupUI.Badge("Running", SetupUI.Tone.Warning));
            else if (done) row.Add(SetupUI.Badge("Done", SetupUI.Tone.Good));
            else row.Add(SetupUI.Badge(state == SetupStepState.Partial ? "Partly there" : "Missing", SetupUI.Tone.Neutral));
        }
    }
}
