using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Localization;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;

namespace Greeny.EditorTools.Setup.GameStructure
{
    /// <summary>
    /// Unity's localization settings with an English locale and the table that GameText looks its translations up in.
    /// Pro UI's buttons throw without active settings.
    /// </summary>
    public sealed class LocalizationStep : ISetupStep
    {
        public const string StepId = "localization";
        const string Table = "GameText";
        const string Folder = SetupContext.DataFolder + "/Settings/Localization";

        public string Id => StepId;
        public string Title => "Localization";
        public string Description => "Localization settings with an English locale and a table for the game's text. Add more languages in Project Settings > Localization.";
        public int Order => 120;
        public IReadOnlyList<string> DependsOn => Array.Empty<string>();

        public SetupStepState GetState(SetupContext context)
        {
            if (LocalizationEditorSettings.ActiveLocalizationSettings == null) return SetupStepState.Missing;
            return LocalizationEditorSettings.GetLocales().Count > 0 && HasTable ? SetupStepState.Done : SetupStepState.Partial;
        }

        public void Run(SetupContext context)
        {
            SetupContext.EnsureFolder(Folder);
            if (LocalizationEditorSettings.ActiveLocalizationSettings == null)
            {
                var settings = ScriptableObject.CreateInstance<LocalizationSettings>();
                AssetDatabase.CreateAsset(settings, Folder + "/Localization Settings.asset");
                LocalizationEditorSettings.ActiveLocalizationSettings = settings;
            }
            AddEnglish();
            if (!HasTable) LocalizationEditorSettings.CreateStringTableCollection(Table, Folder);
        }

        static bool HasTable => LocalizationEditorSettings.GetStringTableCollection(Table) != null;

        static void AddEnglish()
        {
            if (LocalizationEditorSettings.GetLocales().Count > 0) return;

            var english = Locale.CreateLocale(SystemLanguage.English);
            AssetDatabase.CreateAsset(english, Folder + "/English (en).asset");
            LocalizationEditorSettings.AddLocale(english);
        }
    }
}
