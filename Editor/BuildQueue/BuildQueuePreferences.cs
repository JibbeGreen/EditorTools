using System.Collections.Generic;
using UnityEditor;

namespace Greeny.Editor.BuildQueue
{
    /// <summary>Per-user queue selection: which profiles are queued and in what order.</summary>
    [FilePath("UserSettings/Greeny/BuildQueuePreferences.asset", FilePathAttribute.Location.ProjectFolder)]
    public sealed class BuildQueuePreferences : ScriptableSingleton<BuildQueuePreferences>
    {
        /// <summary>Profile GUIDs in queue order, selected or not.</summary>
        public List<string> order = new List<string>();
        /// <summary>Profile GUIDs that are queued.</summary>
        public List<string> selected = new List<string>();

        public bool IsSelected(string guid) => selected.Contains(guid);

        public void SetSelected(string guid, bool value)
        {
            if (value == IsSelected(guid)) return;
            if (value) selected.Add(guid);
            else selected.Remove(guid);
            Save();
        }

        public void Save() => Save(true);
    }
}
