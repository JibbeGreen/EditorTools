using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Greeny.EditorTools.Setup
{
    /// <summary>
    /// Runs setup steps one by one, waiting for imports and compiles in between. The queue is kept in
    /// <see cref="SessionState"/>, so it carries on after a domain reload.
    /// </summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class SetupRunner
    {
        const string QueueKey = "GreenySetup.Queue";
        const string StartedKey = "GreenySetup.Started";
        const string ScenesKey = "GreenySetup.Scenes";
        const string ReportKey = "GreenySetup.Report";
        const double Timeout = 180;
        const double PollInterval = 0.5;

        static double s_startedAt;
        static double s_nextPoll;

        /// <summary>Raised when the current step or the report changes.</summary>
        public static event Action Changed;

        public static bool IsRunning => Queue.Count > 0;
        /// <summary>Id of the step being run, or null.</summary>
        public static string CurrentStep => Queue.FirstOrDefault();
        /// <summary>What the last run did, one line per step.</summary>
        public static string Report => SessionState.GetString(ReportKey, "");

        static List<string> Queue
        {
            get => SessionState.GetString(QueueKey, "").Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries).ToList();
            set => SessionState.SetString(QueueKey, string.Join("|", value));
        }

        [Serializable] class OpenScenes { public List<string> paths = new List<string>(); public List<bool> loaded = new List<bool>(); public string active; }

        /// <summary>Runs the steps and whatever they depend on. Returns false when nothing was started.</summary>
        /// <param name="askToSave">Offer to save modified scenes first. Without it, modified scenes make the run refuse.</param>
        public static bool Start(IEnumerable<string> ids, bool askToSave = true)
        {
            if (IsRunning) return false;
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("[Greeny Setup] Can't set up the project in Play mode.");
                return false;
            }

            var steps = SetupSteps.WithDependencies(ids, SetupContext.Current);
            if (steps.Count == 0) return false;

            // Steps open other scenes, which would drop unsaved work.
            if (askToSave)
            {
                if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return false;
            }
            else if (Enumerable.Range(0, EditorSceneManager.sceneCount).Any(i => EditorSceneManager.GetSceneAt(i).isDirty))
            {
                Debug.LogError("[Greeny Setup] Save the open scenes first.");
                return false;
            }

            RememberScenes();
            SessionState.EraseString(ReportKey);
            SessionState.EraseBool(StartedKey);
            Queue = steps.Select(s => s.Id).ToList();
            Hook();
            Changed?.Invoke();
            return true;
        }

        [InitializeOnLoadMethod]
        static void ResumeAfterReload()
        {
            if (AssetDatabase.IsAssetImportWorkerProcess() || !IsRunning) return;
            Hook();
        }

        static void Hook()
        {
            s_startedAt = EditorApplication.timeSinceStartup;
            s_nextPoll = 0;
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
        }

        static void Tick()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;
            if (EditorApplication.timeSinceStartup < s_nextPoll) return;
            s_nextPoll = EditorApplication.timeSinceStartup + PollInterval;

            var queue = Queue;
            if (queue.Count == 0)
            {
                Finish();
                return;
            }

            var step = SetupSteps.Find(queue[0]);
            if (step == null)
            {
                Fail(queue[0], "the step no longer exists");
                return;
            }

            try
            {
                var context = SetupContext.Current;
                bool started = SessionState.GetBool(StartedKey, false);
                if (step.GetState(context) == SetupStepState.Done)
                {
                    AddReport($"{step.Title}: {(started ? "done" : "already there, skipped")}");
                    Next(queue);
                }
                else if (!started)
                {
                    SessionState.SetBool(StartedKey, true);
                    s_startedAt = EditorApplication.timeSinceStartup;
                    step.Run(context);
                }
                else if (EditorApplication.timeSinceStartup - s_startedAt > Timeout)
                {
                    Fail(step.Title, "it ran, but parts of it are still missing");
                }
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                Fail(step.Title, e.Message);
            }
        }

        static void Next(List<string> queue)
        {
            queue.RemoveAt(0);
            Queue = queue;
            SessionState.EraseBool(StartedKey);
            if (queue.Count == 0) Finish();
            else Changed?.Invoke();
        }

        // Later steps build on earlier ones, so the first failure ends the run.
        static void Fail(string step, string reason)
        {
            AddReport($"{step}: FAILED, {reason}");
            Debug.LogError($"[Greeny Setup] {step} failed: {reason}. The steps after it were not run.");
            Queue = new List<string>();
            Finish();
        }

        static void Finish()
        {
            EditorApplication.update -= Tick;
            SessionState.EraseBool(StartedKey);
            AssetDatabase.SaveAssets();
            RestoreScenes();
            Debug.Log("[Greeny Setup] Finished.\n" + Report);
            Changed?.Invoke();
        }

        static void AddReport(string line) => SessionState.SetString(ReportKey, Report.Length == 0 ? line : Report + "\n" + line);

        static void RememberScenes()
        {
            var open = new OpenScenes { active = EditorSceneManager.GetActiveScene().path };
            for (int i = 0; i < EditorSceneManager.sceneCount; i++)
            {
                var scene = EditorSceneManager.GetSceneAt(i);
                if (string.IsNullOrEmpty(scene.path)) continue;
                open.paths.Add(scene.path);
                open.loaded.Add(scene.isLoaded);
            }
            SessionState.SetString(ScenesKey, JsonUtility.ToJson(open));
        }

        static void RestoreScenes()
        {
            var open = JsonUtility.FromJson<OpenScenes>(SessionState.GetString(ScenesKey, "{}"));
            SessionState.EraseString(ScenesKey);
            if (open == null || !open.loaded.Contains(true) || !open.paths.All(SetupContext.AssetExists)) return;

            var current = EditorSceneManager.GetSceneManagerSetup();
            if (current.Select(s => s.path).SequenceEqual(open.paths)) return;

            EditorSceneManager.RestoreSceneManagerSetup(open.paths.Select((path, i) => new SceneSetup
            {
                path = path,
                isLoaded = open.loaded[i],
                isActive = path == open.active
            }).ToArray());
        }
    }
}
