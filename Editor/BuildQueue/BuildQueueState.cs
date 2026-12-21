using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Greeny.Editor.BuildQueue
{
    public enum BuildQueuePhase { Activate, Build, PostSteps, Next, Finish, Done }

    public enum BuildQueueEntryStatus { Pending, Running, Succeeded, Failed, Cancelled }

    /// <summary>
    /// The queue's progress, saved to Library after every transition so a run survives the domain reloads that
    /// switching build target causes.
    /// </summary>
    [Serializable]
    public sealed class BuildQueueState
    {
        public const string FilePath = "Library/Greeny/BuildQueueState.json";

        [Serializable]
        public sealed class Entry
        {
            public string profileGuid;
            public string profileName;
            public BuildQueueEntryStatus status;
            public string message;
            public long startedTicks;
            public double buildSeconds;
            public double totalSeconds;
            public string buildFolder;
            public string archivePath;
            public long bytes;
        }

        public bool running;
        public bool cancelRequested;
        public string version;
        public List<Entry> entries = new List<Entry>();
        public int currentIndex;
        public BuildQueuePhase phase;
        public string originalProfileGuid;
        public long startedTicks;
        public long finishedTicks;
        /// <summary>The queue waits until this time before running the next phase (lets the Editor settle after a profile switch).</summary>
        public long resumeAtTicks;
        public string logPath;

        public Entry Current => currentIndex >= 0 && currentIndex < entries.Count ? entries[currentIndex] : null;

        public static BuildQueueState Load()
        {
            try
            {
                return File.Exists(FilePath) ? JsonUtility.FromJson<BuildQueueState>(File.ReadAllText(FilePath)) : null;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[BuildQueue] Could not read {FilePath}: {e.Message}");
                return null;
            }
        }

        public void Save()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
            File.WriteAllText(FilePath, JsonUtility.ToJson(this, true));
        }

        public static void Delete()
        {
            if (File.Exists(FilePath)) File.Delete(FilePath);
        }
    }
}
