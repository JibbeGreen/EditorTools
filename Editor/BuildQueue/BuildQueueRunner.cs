using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Build.Profile;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Greeny.Editor.BuildQueue
{
    /// <summary>
    /// Builds a list of build profiles one after another: activate the profile, build it, run the post-build
    /// steps (<see cref="IBuildQueueStep"/>), then the next profile. A failed entry doesn't stop the queue.
    /// The state is saved after every phase and the runner picks it up again after a domain reload, so switching
    /// to a profile with another build target is safe. At the end the original profile is reactivated and a
    /// report is written next to the builds.
    /// </summary>
    [InitializeOnLoad, Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class BuildQueueRunner
    {
        const string SessionKey = "Greeny.BuildQueue.Session";
        const double SettleSeconds = 3;

        static readonly Dictionary<BuildQueuePhase, IQueuePhase> Phases = new Dictionary<BuildQueuePhase, IQueuePhase>
        {
            { BuildQueuePhase.Activate, new ActivatePhase() },
            { BuildQueuePhase.Build, new BuildPhase() },
            { BuildQueuePhase.PostSteps, new PostStepsPhase() },
            { BuildQueuePhase.Next, new NextPhase() },
            { BuildQueuePhase.Finish, new FinishPhase() },
        };

        static BuildQueueState s_state;
        static bool s_loaded;
        static bool s_busy;
        static BuildReport s_lastReport;

        /// <summary>Raised after every phase and whenever the queue starts, is cancelled or cleared.</summary>
        public static event Action StateChanged;

        /// <summary>The current or last run, or null when there is none.</summary>
        public static BuildQueueState State
        {
            get
            {
                if (!s_loaded) { s_state = BuildQueueState.Load(); s_loaded = true; }
                return s_state;
            }
        }

        public static bool IsRunning => State != null && State.running;

        static BuildQueueRunner()
        {
            if (!SessionState.GetBool(SessionKey, false))
            {
                // First load after the Editor started: a run still marked running was cut off by a closed Editor.
                SessionState.SetBool(SessionKey, true);
                MarkInterrupted();
            }
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
        }

        /// <summary>
        /// Starts building <paramref name="profiles"/> in order at <paramref name="version"/> (default: the global
        /// Player Settings version). Returns false and logs why when it can't start. Usable from scripts and the CLI.
        /// </summary>
        public static bool Start(IList<BuildProfile> profiles, string version = null)
        {
            string error = null;
            if (IsRunning) error = "a queue is already running";
            else if (EditorApplication.isPlayingOrWillChangePlaymode) error = "the Editor is in play mode";
            else if (EditorApplication.isCompiling || EditorApplication.isUpdating) error = "the Editor is compiling or importing";
            else if (BuildPipeline.isBuildingPlayer) error = "a build is already in progress";
            else if (profiles == null || profiles.Count == 0 || profiles.Any(p => !p)) error = "no (valid) build profiles given";
            if (error != null)
            {
                Debug.LogError($"[BuildQueue] Can't start: {error}.");
                return false;
            }

            // Ask about unsaved scenes now, so no dialog can block the queue halfway.
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                Debug.LogWarning("[BuildQueue] Start cancelled.");
                return false;
            }
            AssetDatabase.SaveAssets();

            version = string.IsNullOrWhiteSpace(version) ? BuildProfileInfo.GlobalVersion() : version.Trim();
            var now = DateTime.Now;
            var first = BuildOutputSettings.Resolve(profiles[0], version);

            s_state = new BuildQueueState
            {
                running = true,
                version = version,
                phase = BuildQueuePhase.Activate,
                originalProfileGuid = BuildProfileInfo.Guid(BuildProfile.GetActiveBuildProfile()),
                startedTicks = now.ToUniversalTime().Ticks,
                logPath = Path.Combine(first.OutputRoot, $"BuildQueue_{now:yyyyMMdd_HHmmss}.log"),
                entries = profiles.Select(p => new BuildQueueState.Entry
                {
                    profileGuid = BuildProfileInfo.Guid(p),
                    profileName = p.name,
                    status = BuildQueueEntryStatus.Pending,
                }).ToList(),
            };
            s_loaded = true;
            s_state.Save();

            Debug.Log($"[BuildQueue] Started: v{version}, {string.Join(" → ", profiles.Select(p => p.name))}.");
            StateChanged?.Invoke();
            return true;
        }

        /// <summary>Stops the queue once the current build and its steps finish. The remaining entries are cancelled.</summary>
        public static void Cancel()
        {
            if (!IsRunning || State.cancelRequested) return;
            State.cancelRequested = true;
            State.Save();
            Debug.Log("[BuildQueue] Cancel requested: stopping after the current build.");
            StateChanged?.Invoke();
        }

        /// <summary>Forgets the last run's results. Does nothing while a queue runs.</summary>
        public static void Clear()
        {
            if (IsRunning) return;
            BuildQueueState.Delete();
            s_state = null;
            StateChanged?.Invoke();
        }

        static void Tick()
        {
            if (s_busy) return;
            var state = State;
            if (state == null || !state.running) return;
            if (EditorApplication.isCompiling || EditorApplication.isUpdating || BuildPipeline.isBuildingPlayer) return;
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (DateTime.UtcNow.Ticks < state.resumeAtTicks) return;

            s_busy = true;
            try
            {
                state.phase = Phases.TryGetValue(state.phase, out var phase) ? phase.Run(state) : BuildQueuePhase.Done;
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                Fail(state.Current, $"{e.GetType().Name}: {e.Message}");
                state.phase = state.phase == BuildQueuePhase.Finish ? BuildQueuePhase.Done : BuildQueuePhase.Next;
                if (state.phase == BuildQueuePhase.Done) state.running = false;
            }
            finally
            {
                s_busy = false;
            }
            state.Save();
            StateChanged?.Invoke();
        }

        static void MarkInterrupted()
        {
            var state = State;
            if (state == null || !state.running) return;
            foreach (var entry in state.entries)
            {
                if (entry.status == BuildQueueEntryStatus.Running) Fail(entry, "The Editor closed during this build.");
                else if (entry.status == BuildQueueEntryStatus.Pending) entry.status = BuildQueueEntryStatus.Cancelled;
            }
            state.running = false;
            state.phase = BuildQueuePhase.Done;
            state.finishedTicks = DateTime.UtcNow.Ticks;
            state.Save();
            Debug.LogWarning("[BuildQueue] The last build queue was interrupted when the Editor closed.");
        }

        static void Fail(BuildQueueState.Entry entry, string message)
        {
            if (entry == null) return;
            entry.status = BuildQueueEntryStatus.Failed;
            entry.message = message;
            if (entry.startedTicks > 0) entry.totalSeconds = Seconds(entry.startedTicks);
            Debug.LogError($"[BuildQueue] {entry.profileName} failed: {message}");
        }

        static double Seconds(long sinceUtcTicks) => TimeSpan.FromTicks(DateTime.UtcNow.Ticks - sinceUtcTicks).TotalSeconds;

        static BuildProfile CurrentProfile(BuildQueueState state)
        {
            var profile = BuildProfileInfo.Load(state.Current?.profileGuid);
            if (!profile) throw new InvalidOperationException($"Build profile '{state.Current?.profileName}' no longer exists.");
            return profile;
        }

        // ----- Phases (state pattern) -----

        interface IQueuePhase
        {
            BuildQueuePhase Run(BuildQueueState state);
        }

        sealed class ActivatePhase : IQueuePhase
        {
            public BuildQueuePhase Run(BuildQueueState state)
            {
                var entry = state.Current;
                entry.status = BuildQueueEntryStatus.Running;
                entry.startedTicks = DateTime.UtcNow.Ticks;
                var profile = CurrentProfile(state);

                // Save before switching: a target switch reloads the domain and the queue resumes at Build.
                state.phase = BuildQueuePhase.Build;
                state.resumeAtTicks = DateTime.UtcNow.AddSeconds(SettleSeconds).Ticks;
                state.Save();

                if (BuildProfile.GetActiveBuildProfile() != profile)
                {
                    Debug.Log($"[BuildQueue] Activating {profile.name} ({BuildProfileInfo.Target(profile)}).");
                    BuildProfile.SetActiveBuildProfile(profile);
                }
                return BuildQueuePhase.Build;
            }
        }

        sealed class BuildPhase : IQueuePhase
        {
            public BuildQueuePhase Run(BuildQueueState state)
            {
                var entry = state.Current;
                var profile = CurrentProfile(state);
                if (BuildProfile.GetActiveBuildProfile() != profile)
                    throw new InvalidOperationException($"{profile.name} could not be made the active build profile.");

                // With the profile active, PlayerSettings reads and writes its override if it has one.
                if (PlayerSettings.bundleVersion != state.version)
                {
                    Debug.Log($"[BuildQueue] {profile.name}: version {PlayerSettings.bundleVersion} → {state.version}.");
                    PlayerSettings.bundleVersion = state.version;
                    AssetDatabase.SaveAssets();
                }

                var output = BuildOutputSettings.Resolve(profile, state.version);
                entry.buildFolder = output.BuildFolder;
                if (Directory.Exists(output.BuildFolder))
                {
                    if (!output.IsInsideOutputRoot(output.BuildFolder))
                        throw new InvalidOperationException($"Refusing to delete {output.BuildFolder}: it isn't inside {output.OutputRoot}.");
                    Directory.Delete(output.BuildFolder, true);
                }
                Directory.CreateDirectory(output.BuildFolder);
                state.Save();

                Debug.Log($"[BuildQueue] Building {profile.name} → {output.ExecutablePath}");
                var buildStart = DateTime.UtcNow.Ticks;
                s_lastReport = BuildPipeline.BuildPlayer(new BuildPlayerWithProfileOptions
                {
                    buildProfile = profile,
                    locationPathName = output.ExecutablePath,
                    options = BuildOptions.None,
                });
                entry.buildSeconds = Seconds(buildStart);

                var summary = s_lastReport.summary;
                if (summary.result == BuildResult.Succeeded) return BuildQueuePhase.PostSteps;

                var firstError = s_lastReport.steps
                    .SelectMany(s => s.messages)
                    .FirstOrDefault(m => m.type == LogType.Error || m.type == LogType.Exception).content;
                Fail(entry, $"Build {summary.result}, {summary.totalErrors} error(s)" +
                            (string.IsNullOrEmpty(firstError) ? "." : $": {firstError.Split('\n')[0]}"));
                return BuildQueuePhase.Next;
            }
        }

        sealed class PostStepsPhase : IQueuePhase
        {
            public BuildQueuePhase Run(BuildQueueState state)
            {
                var entry = state.Current;
                var profile = CurrentProfile(state);
                var context = new BuildQueueContext(profile, state.version,
                    BuildOutputSettings.Resolve(profile, state.version), s_lastReport);
                s_lastReport = null;

                foreach (var step in BuildQueueSteps.All())
                {
                    if (!step.AppliesTo(context)) continue;
                    StepResult result;
                    try { result = step.Run(context); }
                    catch (Exception e) { result = StepResult.Fail($"{step.Name} threw {e.GetType().Name}: {e.Message}"); }

                    if (!result.Success)
                    {
                        Fail(entry, result.Message ?? $"{step.Name} failed.");
                        return BuildQueuePhase.Next;
                    }
                    if (!string.IsNullOrEmpty(result.Message)) context.Log(result.Message);
                }

                entry.status = BuildQueueEntryStatus.Succeeded;
                entry.archivePath = context.ArtifactPath;
                entry.bytes = !string.IsNullOrEmpty(context.ArtifactPath) && File.Exists(context.ArtifactPath)
                    ? new FileInfo(context.ArtifactPath).Length
                    : BuildQueueFormat.FolderSize(context.Output.BuildFolder);
                entry.totalSeconds = Seconds(entry.startedTicks);
                entry.message = string.Join(" ", context.Notes);
                Debug.Log($"[BuildQueue] {entry.profileName} done in {BuildQueueFormat.Duration(entry.totalSeconds)}.");
                return BuildQueuePhase.Next;
            }
        }

        sealed class NextPhase : IQueuePhase
        {
            public BuildQueuePhase Run(BuildQueueState state)
            {
                state.currentIndex++;
                if (state.cancelRequested)
                {
                    for (var i = state.currentIndex; i < state.entries.Count; i++)
                        if (state.entries[i].status == BuildQueueEntryStatus.Pending)
                        {
                            state.entries[i].status = BuildQueueEntryStatus.Cancelled;
                            state.entries[i].message = "Cancelled.";
                        }
                    return BuildQueuePhase.Finish;
                }
                return state.currentIndex < state.entries.Count ? BuildQueuePhase.Activate : BuildQueuePhase.Finish;
            }
        }

        sealed class FinishPhase : IQueuePhase
        {
            public BuildQueuePhase Run(BuildQueueState state)
            {
                state.finishedTicks = DateTime.UtcNow.Ticks;
                state.running = false;
                state.phase = BuildQueuePhase.Done;

                var report = Report(state);
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(state.logPath));
                    File.WriteAllText(state.logPath, report);
                }
                catch (Exception e)
                {
                    Debug.LogWarning($"[BuildQueue] Could not write {state.logPath}: {e.Message}");
                }

                var failed = state.entries.Count(e => e.status != BuildQueueEntryStatus.Succeeded);
                var message = $"[BuildQueue] Finished: {state.entries.Count - failed}/{state.entries.Count} succeeded. Report: {state.logPath}\n{report}";
                if (failed > 0) Debug.LogWarning(message);
                else Debug.Log(message);

                // Save before switching back: restoring the original target may reload the domain.
                state.Save();
                var original = BuildProfileInfo.Load(state.originalProfileGuid);
                if (original && BuildProfile.GetActiveBuildProfile() != original)
                    BuildProfile.SetActiveBuildProfile(original);
                return BuildQueuePhase.Done;
            }

            static string Report(BuildQueueState state)
            {
                var started = new DateTime(state.startedTicks, DateTimeKind.Utc).ToLocalTime();
                var sb = new StringBuilder();
                sb.AppendLine($"Build Queue  {PlayerSettings.productName} v{state.version}");
                sb.AppendLine($"Started {started:yyyy-MM-dd HH:mm:ss}, took {BuildQueueFormat.Duration(TimeSpan.FromTicks(state.finishedTicks - state.startedTicks).TotalSeconds)}");
                sb.AppendLine();
                foreach (var e in state.entries)
                {
                    sb.AppendLine($"{e.profileName}: {e.status}");
                    if (e.totalSeconds > 0) sb.AppendLine($"  time:    {BuildQueueFormat.Duration(e.totalSeconds)} (build {BuildQueueFormat.Duration(e.buildSeconds)})");
                    if (e.bytes > 0) sb.AppendLine($"  size:    {BuildQueueFormat.Size(e.bytes)}");
                    if (!string.IsNullOrEmpty(e.archivePath)) sb.AppendLine($"  archive: {e.archivePath}");
                    else if (!string.IsNullOrEmpty(e.buildFolder) && e.status == BuildQueueEntryStatus.Succeeded) sb.AppendLine($"  folder:  {e.buildFolder}");
                    if (!string.IsNullOrEmpty(e.message)) sb.AppendLine($"  note:    {e.message}");
                }
                return sb.ToString();
            }
        }
    }
}
