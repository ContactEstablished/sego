using System.Globalization;
using System.Security.Cryptography;
using Journey.Core.Domain;
using Journey.Core.Library;
using Journey.Data;
using Journey.Ingest.Metadata;
using Microsoft.EntityFrameworkCore;

namespace Journey.Ingest.Import;

public enum ImportOutcomeKind { Imported, Duplicate, Unsupported, Failed }

/// <summary>What happened to one file. <see cref="Message"/> is plain language, safe to show a user.</summary>
public sealed record ImportOutcome(ImportOutcomeKind Kind, Guid? MediaId, string? Message)
{
    public bool IsInLibrary => Kind is ImportOutcomeKind.Imported or ImportOutcomeKind.Duplicate;
}

/// <summary>
/// The common ingest pipeline (ARCHITECTURE.md §6): hash → dedupe → copy into originals/YYYY/MM/
/// → read metadata → create the MediaItem. The source file is only ever read.
/// Derived images are made afterwards by <see cref="Images.DerivedImages"/>.
/// </summary>
public static class MediaImporter
{
    public static async Task<ImportOutcome> ImportFileAsync(
        JourneyDbContext db,
        string libraryRoot,
        string sourcePath,
        MediaSource source,
        JourneyCalendar calendar,
        CancellationToken ct)
    {
        var name = Path.GetFileName(sourcePath);
        if (!MediaTypes.TryGet(sourcePath, out var kind, out var mime))
        {
            return new(ImportOutcomeKind.Unsupported, null,
                $"\"{name}\" isn't a photo, video or audio file this app can use, so it was skipped.");
        }

        string sha;
        try
        {
            sha = await HashAsync(sourcePath, ct);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new(ImportOutcomeKind.Failed, null,
                $"\"{name}\" couldn't be read. If another program has it open, close that program and try again.");
        }

        var existing = await db.MediaItems.AsNoTracking().Where(m => m.Sha256 == sha).Select(m => (Guid?)m.Id).FirstOrDefaultAsync(ct);
        if (existing is { } dupId)
        {
            return new(ImportOutcomeKind.Duplicate, dupId, $"\"{name}\" is already in your library.");
        }

        var meta = kind == MediaKind.Audio ? null : SafeReadMetadata(sourcePath);
        var (takenUtc, offset) = ResolveCaptureTime(meta, sourcePath, calendar);
        // Folder by the local date the photo was taken (where it was taken, not where we are now).
        var localForFolder = takenUtc.AddMinutes(offset);

        var folder = Path.Combine(libraryRoot, "originals",
            localForFolder.Year.ToString("D4", CultureInfo.InvariantCulture),
            localForFolder.Month.ToString("D2", CultureInfo.InvariantCulture));
        Directory.CreateDirectory(folder);
        var dest = UniquePath(folder, name);

        try
        {
            await CopyAtomicAsync(sourcePath, dest, ct);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new(ImportOutcomeKind.Failed, null,
                $"\"{name}\" couldn't be copied into your library. Check that the library drive has free space and is still connected, then try again.");
        }

        var item = new MediaItem
        {
            Sha256 = sha,
            RelativePath = LibraryLayout.ToRelative(libraryRoot, dest),
            OriginalFileName = name,
            Kind = kind,
            MimeType = mime,
            Width = meta?.Width,
            Height = meta?.Height,
            TakenAtUtc = takenUtc,
            TakenOffsetMinutes = offset,
            Lat = meta?.Latitude,
            Lon = meta?.Longitude,
            LocationSource = meta?.Latitude is not null ? LocationSource.Exif : LocationSource.None,
            Source = source,
        };
        db.MediaItems.Add(item);

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // Same file imported concurrently from somewhere else: the unique Sha256 index caught it.
            db.Entry(item).State = EntityState.Detached;
            TryDelete(dest);
            var winner = await db.MediaItems.AsNoTracking().Where(m => m.Sha256 == sha).Select(m => (Guid?)m.Id).FirstOrDefaultAsync(ct);
            return winner is { } id
                ? new(ImportOutcomeKind.Duplicate, id, $"\"{name}\" is already in your library.")
                : new(ImportOutcomeKind.Failed, null, $"\"{name}\" couldn't be saved to the library database. Try importing it again.");
        }
        catch (OperationCanceledException)
        {
            TryDelete(dest);
            throw;
        }

        return new(ImportOutcomeKind.Imported, item.Id, null);
    }

    /// <summary>
    /// EXIF time with offset → exact. EXIF wall-clock time without offset → journey-local.
    /// No time at all → the file's last-modified time (best guess; the user can fix it later).
    /// </summary>
    public static (DateTime Utc, int OffsetMinutes) ResolveCaptureTime(MediaMetadata? meta, string sourcePath, JourneyCalendar calendar)
    {
        if (meta?.TakenAtUtc is { } utc)
        {
            return (utc, meta.TakenOffsetMinutes ?? calendar.OffsetMinutesAt(utc));
        }

        if (meta?.TakenAtLocal is { } local)
        {
            var (u, off) = calendar.FromLocal(local);
            return (u, off);
        }

        var modified = File.GetLastWriteTimeUtc(sourcePath);
        return (modified, calendar.OffsetMinutesAt(modified));
    }

    public static async Task<string> HashAsync(string path, CancellationToken ct)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, useAsync: true);
        var hash = await SHA256.HashDataAsync(stream, ct);
        return Convert.ToHexStringLower(hash);
    }

    private static MediaMetadata? SafeReadMetadata(string path)
    {
        try
        {
            return MediaMetadataReader.Read(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or MetadataExtractor.MetadataException)
        {
            return null;
        }
    }

    private static string UniquePath(string folder, string fileName)
    {
        var candidate = Path.Combine(folder, fileName);
        var stem = Path.GetFileNameWithoutExtension(fileName);
        var ext = Path.GetExtension(fileName);
        for (var n = 2; File.Exists(candidate); n++)
        {
            candidate = Path.Combine(folder, $"{stem} ({n}){ext}");
        }

        return candidate;
    }

    private static async Task CopyAtomicAsync(string source, string dest, CancellationToken ct)
    {
        var temp = dest + ".partial";
        try
        {
            await using (var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, useAsync: true))
            await using (var output = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16, useAsync: true))
            {
                await input.CopyToAsync(output, ct);
            }

            File.SetLastWriteTimeUtc(temp, File.GetLastWriteTimeUtc(source));
            File.Move(temp, dest);
        }
        catch
        {
            TryDelete(temp);
            throw;
        }
    }

    private static void TryDelete(string path)
    {
        try { File.Delete(path); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
}
