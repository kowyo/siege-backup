using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SiegeBackup;

internal sealed record SaveEntry(string Path, long Bytes, string SHA256,
    string? OriginalPath = null, string? OriginalLastWriteTime = null);

internal sealed record GameFolders(string Settings, string Saves)
{
    public static GameFolders Default => new(
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            "My Games", "Rainbow Six - Siege"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            "Ubisoft", "Ubisoft Game Launcher", "savegames"));
}

internal static class Snapshot
{
    private const string Game = "Rainbow Six - Siege";
    private const string SaveFolder = "Launcher Saves";
    private const string SettingsFile = "GameSettings.ini";
    private const string ManifestFile = "manifest.json";
    private const long MaxFileSize = 64 * 1024 * 1024;
    private const long MaxRestoreSize = 512 * 1024 * 1024;
    private static readonly StringComparer IgnoreCase = StringComparer.OrdinalIgnoreCase;
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private static readonly Regex NumberedSave = new(@"^[0-9]+\.save\z", RegexOptions.IgnoreCase);

    public static int BackUp(GameFolders folders, string zipPath)
    {
        ValidateFolders(folders);
        zipPath = Path.GetFullPath(zipPath);
        if (Inside(folders.Settings, zipPath) || Inside(folders.Saves, zipPath))
            throw new IOException("Choose a backup location outside the live game folders.");
        CheckPath(zipPath);
        var files = new List<(string Source, string Relative)>();
        foreach (var account in Accounts(folders.Settings))
        {
            var source = Path.Combine(folders.Settings, account, SettingsFile);
            if (File.Exists(source))
                files.Add((source, Path.Combine(Game, account, SettingsFile)));
        }
        foreach (var account in Accounts(folders.Saves))
        foreach (var gameId in new[] { "1843", "635" })
        {
            var directory = Path.Combine(folders.Saves, account, gameId);
            CheckPath(directory);
            if (!Directory.Exists(directory))
                continue;
            foreach (var path in Directory.EnumerateFiles(directory).Order(IgnoreCase))
                if (NumberedSave.IsMatch(Path.GetFileName(path)))
                    files.Add((path, Path.Combine(Game, SaveFolder, account, gameId, Path.GetFileName(path))));
        }
        if (files.Count == 0)
            throw new IOException("No Siege settings or save files were found. Check Game folders and make sure you have launched Siege once.");

        var pending = zipPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var zip = new ZipArchive(File.Open(pending, FileMode.CreateNew), ZipArchiveMode.Create))
            {
                var entries = new List<SaveEntry>();
                long total = 0;
                foreach (var (source, relative) in files)
                {
                    CheckPath(source);
                    using var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read);
                    total += input.Length;
                    if (input.Length > MaxFileSize || total > MaxRestoreSize)
                        throw new IOException("The game files exceed the supported backup size.");
                    var entry = new SaveEntry(relative, input.Length, Hash(input),
                        OriginalLastWriteTime: File.GetLastWriteTimeUtc(source).ToString("O"));
                    input.Position = 0;
                    using var output = zip.CreateEntry(relative.Replace('\\', '/')).Open();
                    input.CopyTo(output);
                    entries.Add(entry);
                }
                using var manifest = zip.CreateEntry(ManifestFile).Open();
                JsonSerializer.Serialize(manifest, entries, JsonOptions);
            }
            using (var archive = new BackupSource(pending))
                foreach (var entry in archive.Entries)
                {
                    using var input = archive.Open(entry, out var length);
                    CopyAndVerify(input, length, entry, Stream.Null);
                }
            File.Move(pending, zipPath, overwrite: true);
            return files.Count;
        }
        finally
        {
            File.Delete(pending);
        }
    }

    public static string Account(SaveEntry entry)
    {
        var parts = Parts(entry.Path);
        return parts.Length == 3 ? parts[1] : parts[2];
    }

    public static bool IsSettings(SaveEntry entry) => Parts(entry.Path).Length == 3;

    public static string Restore(string source, GameFolders folders, IReadOnlyList<SaveEntry> selected)
    {
        ValidateFolders(folders);
        var recovery = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Siege Backup", "Recovery", $"{DateTime.Now:yyyy-MM-dd_HH-mm-ss}_{Guid.NewGuid():N}");
        CheckPath(recovery);
        using var archive = new BackupSource(source);
        var staged = new List<(string Target, string Pending, string? Previous)>();
        var applied = 0;
        try
        {
            long total = 0;
            foreach (var entry in selected)
            {
                // Reopen the backup after confirmation and require the metadata the user previewed.
                var current = archive.Entries.SingleOrDefault(item =>
                    IgnoreCase.Equals(Normalize(item.Path), Normalize(entry.Path)));
                if (current != entry)
                    throw new IOException("The backup changed after the preview. Open it again.");
                var parts = Parts(entry.Path);
                var target = parts.Length == 3
                    ? Path.Combine(folders.Settings, parts[1], parts[2])
                    : Path.Combine(folders.Saves, parts[2], parts[3], parts[4]);
                if (archive.IsFolder ? Inside(source, target) : IgnoreCase.Equals(source, target))
                    throw new IOException("The backup overlaps the restore destination.");
                CheckPath(target);
                using var input = archive.Open(entry, out var length);
                total += length;
                if (total > MaxRestoreSize)
                    throw new IOException("The selected files exceed the supported restore size.");
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                var pending = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
                var previous = File.Exists(target)
                    ? Path.Combine(recovery, Path.Combine(parts)) : null;
                staged.Add((target, pending, previous));
                using (var output = File.Open(pending, FileMode.CreateNew))
                    CopyAndVerify(input, length, entry, output);
                if (previous is not null)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(previous)!);
                    File.Copy(target, previous);
                }
            }
            foreach (var item in staged)
            {
                CheckPath(item.Target);
                if (item.Previous is null)
                    File.Move(item.Pending, item.Target);
                else
                    File.Replace(item.Pending, item.Target, null);
                applied++;
            }
            return Directory.Exists(recovery) ? recovery : "";
        }
        catch (Exception error)
        {
            var rollback = new List<Exception>();
            foreach (var item in staged.Take(applied).Reverse())
            {
                try
                {
                    if (item.Previous is null)
                        File.Delete(item.Target);
                    else
                        File.Copy(item.Previous, item.Target, overwrite: true);
                }
                catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
                {
                    rollback.Add(failure);
                }
            }
            if (rollback.Count > 0)
                throw new IOException($"Some files could not be rolled back. Previous files are in {recovery}.",
                    new AggregateException(rollback.Prepend(error)));
            throw;
        }
        finally
        {
            foreach (var item in staged)
            {
                try { File.Delete(item.Pending); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
        }
    }

    internal sealed class BackupSource : IDisposable
    {
        private readonly string path;
        private readonly ZipArchive? zip;
        private readonly string prefix = "";
        private readonly Dictionary<string, ZipArchiveEntry> zipped = new(IgnoreCase);
        public bool IsFolder => zip is null;
        public IReadOnlyList<SaveEntry> Entries { get; }

        public BackupSource(string source)
        {
            path = Path.GetFullPath(source);
            CheckPath(path);
            try
            {
                if (!Directory.Exists(path))
                {
                    zip = ZipFile.OpenRead(path);
                    foreach (var entry in zip.Entries.Where(entry => entry.Name.Length > 0))
                        if (!zipped.TryAdd(Normalize(entry.FullName), entry))
                            throw new InvalidDataException("The ZIP contains duplicate file paths.");
                    if (!zipped.ContainsKey(ManifestFile))
                    {
                        var roots = zipped.Keys.Where(name =>
                            name.EndsWith("/" + ManifestFile, StringComparison.OrdinalIgnoreCase) &&
                            name.Count(letter => letter == '/') == 1).ToArray();
                        if (roots.Length != 1)
                            throw new InvalidDataException("The ZIP must contain one backup manifest.");
                        prefix = roots[0][..(roots[0].IndexOf('/') + 1)];
                    }
                }
                using var manifest = OpenPath(ManifestFile, out var length);
                if (length > 8 * 1024 * 1024)
                    throw new InvalidDataException("The backup manifest is too large.");
                // Read through a text reader so Windows PowerShell 5.1 UTF-8 manifests with a BOM work.
                using var reader = new StreamReader(manifest);
                var entries = JsonSerializer.Deserialize<List<SaveEntry>>(reader.ReadToEnd(), JsonOptions)
                    ?? throw new InvalidDataException("The backup manifest is empty.");
                var supported = entries.Where(entry => Supported(entry?.Path)).ToArray();
                if (supported.Length == 0 || supported.Any(entry => entry.Bytes < 0 || entry.Bytes > MaxFileSize ||
                        entry.SHA256 is not { Length: 64 } || !entry.SHA256.All(Uri.IsHexDigit)))
                    throw new InvalidDataException("The manifest contains no readable settings or saves, or contains invalid file metadata.");
                if (supported.Select(entry => Normalize(entry.Path)).Distinct(IgnoreCase).Count() != supported.Length)
                    throw new InvalidDataException("The backup manifest lists the same file more than once.");
                Entries = supported;
            }
            catch
            {
                zip?.Dispose();
                throw;
            }
        }

        public Stream Open(SaveEntry entry, out long length) => OpenPath(entry.Path, out length);

        private Stream OpenPath(string relative, out long length)
        {
            if (zip is not null)
            {
                if (!zipped.TryGetValue(prefix + Normalize(relative), out var entry))
                    throw new FileNotFoundException($"The backup is missing {relative}.");
                length = entry.Length;
                return entry.Open();
            }
            var file = Path.Combine(path, Path.Combine(Parts(relative)));
            CheckPath(file);
            var stream = File.OpenRead(file);
            length = stream.Length;
            return stream;
        }

        public void Dispose() => zip?.Dispose();
    }

    private static void CopyAndVerify(Stream input, long length, SaveEntry entry, Stream output)
    {
        if (length != entry.Bytes || length > MaxFileSize)
            throw new InvalidDataException($"Backup size check failed for {entry.Path}.");
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[81920];
        long copied = 0;
        int read;
        while ((read = input.Read(buffer, 0, buffer.Length)) != 0)
        {
            copied += read;
            if (copied > length)
                break;
            hash.AppendData(buffer, 0, read);
            output.Write(buffer, 0, read);
        }
        if (copied != length || !IgnoreCase.Equals(Convert.ToHexString(hash.GetHashAndReset()), entry.SHA256))
            throw new InvalidDataException($"Backup checksum failed for {entry.Path}.");
    }

    private static string Hash(Stream input) => Convert.ToHexString(SHA256.HashData(input));
    private static string Normalize(string path) => path.Replace('\\', '/');
    private static string[] Parts(string path) => Normalize(path).Split('/');

    private static bool Supported(string? path)
    {
        if (path is null)
            return false;
        var parts = Parts(path);
        return parts.Length >= 3 && IgnoreCase.Equals(parts[0], Game) &&
            (parts.Length == 3 && Guid.TryParseExact(parts[1], "D", out _) &&
                IgnoreCase.Equals(parts[2], SettingsFile) ||
             parts.Length == 5 && IgnoreCase.Equals(parts[1], SaveFolder) &&
                Guid.TryParseExact(parts[2], "D", out _) && parts[3] is "1843" or "635" &&
                NumberedSave.IsMatch(parts[4]));
    }

    private static IEnumerable<string> Accounts(string path)
    {
        if (!Directory.Exists(path))
            yield break;
        foreach (var directory in Directory.EnumerateDirectories(path).Order(IgnoreCase))
        {
            var name = Path.GetFileName(directory);
            if (Guid.TryParseExact(name, "D", out _))
            {
                CheckPath(directory);
                yield return name;
            }
        }
    }

    private static void ValidateFolders(GameFolders folders)
    {
        if (!Path.IsPathFullyQualified(folders.Settings) || !Path.IsPathFullyQualified(folders.Saves))
            throw new IOException("Select two full paths under Game folders.");
        if (Inside(folders.Settings, folders.Saves) || Inside(folders.Saves, folders.Settings))
            throw new IOException("The settings and launcher saves folders must be separate.");
        CheckPath(folders.Settings);
        CheckPath(folders.Saves);
    }

    private static bool Inside(string directory, string path)
    {
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));
        var candidate = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        return IgnoreCase.Equals(root, candidate) ||
            candidate.StartsWith(Path.EndsInDirectorySeparator(root) ? root : root + Path.DirectorySeparatorChar,
                StringComparison.OrdinalIgnoreCase);
    }

    private static void CheckPath(string path)
    {
        for (string? current = Path.GetFullPath(path); current is not null; current = Path.GetDirectoryName(current))
        {
            try
            {
                if (File.GetAttributes(current).HasFlag(FileAttributes.ReparsePoint))
                    throw new IOException($"Choose a path without a symbolic link or junction: {current}");
            }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
        }
    }
}
