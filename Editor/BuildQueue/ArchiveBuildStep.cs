using System;
using System.IO;
using UnityEditor;

namespace Greeny.Editor.BuildQueue
{
    /// <summary>Built-in step: zips the build when the profile's Build Output asks for it, then drops the raw folder if not kept.</summary>
    public sealed class ArchiveBuildStep : IBuildQueueStep
    {
        public int Order => 100;
        public string Name => "Archive";

        public bool AppliesTo(BuildQueueContext context) => context.Output.CreateArchive;

        public StepResult Run(BuildQueueContext context)
        {
            var output = context.Output;
            try
            {
                var result = BuildArchiver.CreateArchive(output.BuildFolder, output.ArchivePath, output.Name,
                    output.ExcludeFolderPatterns, output.Target, output.ExecutablePath,
                    (t, file) => EditorUtility.DisplayCancelableProgressBar($"Build Queue: zipping {output.Name}", file, t));

                context.ArtifactPath = result.ArchivePath;
                var excluded = result.Excluded.Count > 0 ? $", left out {string.Join(", ", result.Excluded)}" : string.Empty;
                context.Log($"Zipped {result.FileCount} files ({BuildQueueFormat.Size(result.Bytes)}) to {result.ArchivePath}{excluded}");

                if (!output.KeepRawFolder && output.IsInsideOutputRoot(output.BuildFolder))
                {
                    Directory.Delete(output.BuildFolder, true);
                    context.Log("Deleted the raw build folder.");
                }
                return StepResult.Ok();
            }
            catch (Exception e)
            {
                return StepResult.Fail($"Archive failed: {e.Message}");
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
        }
    }

    public static class BuildQueueFormat
    {
        public static string Size(long bytes)
        {
            if (bytes <= 0) return "0 B";
            string[] units = { "B", "KB", "MB", "GB", "TB" };
            var value = (double)bytes;
            var unit = 0;
            while (value >= 1024 && unit < units.Length - 1) { value /= 1024; unit++; }
            return $"{value:0.##} {units[unit]}";
        }

        public static string Duration(double seconds)
        {
            var span = TimeSpan.FromSeconds(Math.Max(0, seconds));
            return span.TotalHours >= 1 ? $"{(int)span.TotalHours}h {span.Minutes:00}m {span.Seconds:00}s"
                : span.TotalMinutes >= 1 ? $"{span.Minutes}m {span.Seconds:00}s"
                : $"{span.Seconds}s";
        }

        public static long FolderSize(string folder)
        {
            if (!Directory.Exists(folder)) return 0;
            long total = 0;
            foreach (var file in Directory.GetFiles(folder, "*", SearchOption.AllDirectories))
                total += new FileInfo(file).Length;
            return total;
        }
    }
}
