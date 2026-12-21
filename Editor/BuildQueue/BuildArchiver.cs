using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;

namespace Greeny.Editor.BuildQueue
{
    /// <summary>
    /// Zips a build folder. Every entry sits under one root folder named <c>rootName</c>, and top-level folders
    /// matching the exclude patterns (Unity's *_DoNotShip debug folders) are left out.
    /// For Linux/macOS targets the entries carry Unix permissions (0755 executables, 0644 other files) and the
    /// central directory is marked as made on Unix. Without that mark, unzip and Steam ignore the mode bits
    /// and the game can't be launched.
    /// </summary>
    public static class BuildArchiver
    {
        const int UnixFile = 0x8000;      // S_IFREG
        const int UnixDirectory = 0x4000; // S_IFDIR
        const int ModeExecutable = 0x1ED; // 0755
        const int ModeRegular = 0x1A4;    // 0644
        const int MsDosDirectory = 0x10;
        const byte HostUnix = 3;

        public sealed class Result
        {
            public string ArchivePath;
            public int FileCount;
            public long Bytes;
            public List<string> Excluded = new List<string>();
        }

        /// <param name="sourceFolder">The build folder to zip.</param>
        /// <param name="archivePath">The zip to write. An existing file is replaced once the new zip is complete.</param>
        /// <param name="rootName">Folder name inside the zip; usually the zip's own name.</param>
        /// <param name="excludeFolderPatterns">Wildcard patterns for top-level folders to leave out.</param>
        /// <param name="target">Decides whether Unix permissions are written.</param>
        /// <param name="executablePath">The game's executable, given 0755. Optional.</param>
        /// <param name="progress">Called with (0..1, file name); return true to cancel. Optional.</param>
        public static Result CreateArchive(string sourceFolder, string archivePath, string rootName,
            IReadOnlyList<string> excludeFolderPatterns, BuildTarget target, string executablePath = null,
            Func<float, string, bool> progress = null)
        {
            if (!Directory.Exists(sourceFolder))
                throw new DirectoryNotFoundException($"Build folder not found: {sourceFolder}");

            sourceFolder = Path.GetFullPath(sourceFolder).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var unix = BuildProfileInfo.UsesUnixPermissions(target);
            var exeFull = string.IsNullOrEmpty(executablePath) ? null : Path.GetFullPath(executablePath);
            var excludes = (excludeFolderPatterns ?? Array.Empty<string>()).Select(WildcardToRegex).ToArray();
            var result = new Result { ArchivePath = archivePath };

            // Collect what goes in: skip excluded top-level folders entirely.
            var directories = new List<string>();
            var files = new List<string>(Directory.GetFiles(sourceFolder));
            foreach (var dir in Directory.GetDirectories(sourceFolder))
            {
                var name = Path.GetFileName(dir);
                if (excludes.Any(r => r.IsMatch(name)))
                {
                    result.Excluded.Add(name);
                    continue;
                }
                directories.Add(dir);
                directories.AddRange(Directory.GetDirectories(dir, "*", SearchOption.AllDirectories));
                files.AddRange(Directory.GetFiles(dir, "*", SearchOption.AllDirectories));
            }

            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(archivePath)));
            var tempPath = archivePath + ".tmp";
            if (File.Exists(tempPath)) File.Delete(tempPath);

            try
            {
                using (var stream = new FileStream(tempPath, FileMode.CreateNew, FileAccess.ReadWrite))
                using (var zip = new ZipArchive(stream, ZipArchiveMode.Create))
                {
                    var root = zip.CreateEntry(rootName + "/");
                    SetAttributes(root, unix, directory: true, executable: false);
                    foreach (var dir in directories)
                    {
                        var entry = zip.CreateEntry(EntryName(rootName, sourceFolder, dir) + "/");
                        entry.LastWriteTime = Directory.GetLastWriteTime(dir);
                        SetAttributes(entry, unix, directory: true, executable: false);
                    }

                    for (var i = 0; i < files.Count; i++)
                    {
                        var file = files[i];
                        if (progress != null && progress((float)i / files.Count, Path.GetFileName(file)))
                            throw new OperationCanceledException("Archiving cancelled.");

                        var entry = zip.CreateEntry(EntryName(rootName, sourceFolder, file), CompressionLevel.Optimal);
                        entry.LastWriteTime = File.GetLastWriteTime(file);
                        SetAttributes(entry, unix, directory: false, executable: unix && IsExecutable(file, exeFull));
                        using (var input = File.OpenRead(file))
                        using (var output = entry.Open())
                            input.CopyTo(output);
                    }
                    result.FileCount = files.Count;
                }

                if (unix) MarkCentralDirectoryAsUnix(tempPath);

                if (File.Exists(archivePath)) File.Delete(archivePath);
                File.Move(tempPath, archivePath);
                result.Bytes = new FileInfo(archivePath).Length;
                return result;
            }
            catch
            {
                if (File.Exists(tempPath)) File.Delete(tempPath);
                throw;
            }
        }

        static string EntryName(string rootName, string sourceFolder, string path) =>
            rootName + "/" + path.Substring(sourceFolder.Length + 1).Replace('\\', '/');

        static void SetAttributes(ZipArchiveEntry entry, bool unix, bool directory, bool executable)
        {
            if (!unix)
            {
                if (directory) entry.ExternalAttributes = MsDosDirectory;
                return;
            }
            var mode = directory ? UnixDirectory | ModeExecutable : UnixFile | (executable ? ModeExecutable : ModeRegular);
            entry.ExternalAttributes = (mode << 16) | (directory ? MsDosDirectory : 0);
        }

        static bool IsExecutable(string file, string executableFull)
        {
            var full = Path.GetFullPath(file);
            if (executableFull != null)
            {
                if (string.Equals(full, executableFull, StringComparison.OrdinalIgnoreCase)) return true;
                // macOS: the binaries inside the .app bundle.
                if (full.StartsWith(executableFull + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
                    && full.Contains($"{Path.DirectorySeparatorChar}Contents{Path.DirectorySeparatorChar}MacOS{Path.DirectorySeparatorChar}"))
                    return true;
            }
            var ext = Path.GetExtension(file);
            return ext.Equals(".x86_64", StringComparison.OrdinalIgnoreCase)
                || ext.Equals(".so", StringComparison.OrdinalIgnoreCase)
                || ext.Equals(".sh", StringComparison.OrdinalIgnoreCase);
        }

        static Regex WildcardToRegex(string pattern) =>
            new Regex("^" + Regex.Escape(pattern).Replace(@"\*", ".*").Replace(@"\?", ".") + "$", RegexOptions.IgnoreCase);

        /// <summary>
        /// Sets the host byte of every central directory record's "version made by" to Unix (3), so readers use the
        /// Unix mode in the high 16 bits of the external attributes. Handles Zip64 archives.
        /// </summary>
        static void MarkCentralDirectoryAsUnix(string zipPath)
        {
            using var stream = new FileStream(zipPath, FileMode.Open, FileAccess.ReadWrite);
            using var reader = new BinaryReader(stream);

            var eocd = FindSignatureFromEnd(stream, 0x06054b50, 22, 22 + 0xFFFF);
            if (eocd < 0) throw new InvalidDataException("Zip end of central directory not found.");

            stream.Position = eocd + 10;
            long count = reader.ReadUInt16();
            long size = reader.ReadUInt32();
            long offset = reader.ReadUInt32();

            if (count == 0xFFFF || size == 0xFFFFFFFF || offset == 0xFFFFFFFF)
            {
                // Zip64: locator sits right before the EOCD and points at the Zip64 EOCD record.
                stream.Position = eocd - 20;
                if (reader.ReadUInt32() != 0x07064b50) throw new InvalidDataException("Zip64 locator not found.");
                reader.ReadUInt32();
                stream.Position = (long)reader.ReadUInt64();
                if (reader.ReadUInt32() != 0x06064b50) throw new InvalidDataException("Zip64 end of central directory not found.");
                stream.Position += 8 + 2 + 2 + 4 + 4 + 8; // size of record, made by, needed, disk numbers, entries on disk
                count = (long)reader.ReadUInt64();
                size = (long)reader.ReadUInt64();
                offset = (long)reader.ReadUInt64();
            }

            stream.Position = offset;
            var directory = reader.ReadBytes(checked((int)size));
            var position = 0;
            for (long i = 0; i < count; i++)
            {
                if (BitConverter.ToUInt32(directory, position) != 0x02014b50)
                    throw new InvalidDataException($"Bad central directory record {i}.");
                directory[position + 5] = HostUnix;
                var nameLength = BitConverter.ToUInt16(directory, position + 28);
                var extraLength = BitConverter.ToUInt16(directory, position + 30);
                var commentLength = BitConverter.ToUInt16(directory, position + 32);
                position += 46 + nameLength + extraLength + commentLength;
            }

            stream.Position = offset;
            stream.Write(directory, 0, directory.Length);
        }

        static long FindSignatureFromEnd(Stream stream, uint signature, int minFromEnd, int maxFromEnd)
        {
            var length = stream.Length;
            var span = (int)Math.Min(length, maxFromEnd);
            var buffer = new byte[span];
            stream.Position = length - span;
            var read = 0;
            while (read < span) read += stream.Read(buffer, read, span - read);
            for (var i = span - minFromEnd; i >= 0; i--)
                if (BitConverter.ToUInt32(buffer, i) == signature)
                    return length - span + i;
            return -1;
        }
    }
}
