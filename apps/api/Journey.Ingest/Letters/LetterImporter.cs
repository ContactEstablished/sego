using System.Globalization;
using System.Text.RegularExpressions;
using Journey.Core.Domain;
using Journey.Core.Library;
using Journey.Data;
using Journey.Ingest.Import;
using Microsoft.EntityFrameworkCore;
using MimeKit;

namespace Journey.Ingest.Letters;

/// <summary>What happened to one .eml. <see cref="Message"/> is plain language, safe to show a user.</summary>
public sealed record LetterImportOutcome(
    ImportOutcomeKind Kind,
    Guid? LetterId,
    IReadOnlyList<Guid> NewMediaIds,
    string? Message)
{
    public bool IsInLibrary => Kind is ImportOutcomeKind.Imported or ImportOutcomeKind.Duplicate;
}

/// <summary>
/// Turns a saved email into a letter (ARCHITECTURE.md §6): photos through the common pipeline,
/// the P-day date from when it was sent (journey-local), the week and chapter from that date,
/// and the raw .eml kept unchanged under letters/YYYY/. Derived images are the caller's job.
/// </summary>
public static partial class LetterImporter
{
    public static async Task<LetterImportOutcome> ImportEmlAsync(
        JourneyDbContext db,
        string libraryRoot,
        string emlPath,
        JourneyCalendar calendar,
        CancellationToken ct)
    {
        var name = Path.GetFileName(emlPath);
        string sha;
        try
        {
            sha = await MediaImporter.HashAsync(emlPath, ct);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Failed($"\"{name}\" couldn't be read. If another program has it open, close that program and try again.");
        }

        if (await ExistingAsync(db, sha, ct) is { } existing)
        {
            return new(ImportOutcomeKind.Duplicate, existing, [], $"\"{name}\" was already added.");
        }

        MimeMessage message;
        try
        {
            message = await MimeMessage.LoadAsync(emlPath, ct);
        }
        catch (Exception ex) when (ex is FormatException or IOException)
        {
            return Failed($"\"{name}\" couldn't be read as an email. Save the email again from your mail program (as .eml) and try once more.");
        }

        EmailLetter email;
        using (message)
        {
            email = EmailLetter.From(message);
            var sentUtc = email.Sent?.UtcDateTime ?? File.GetLastWriteTimeUtc(emlPath);
            var pDay = DateOnly.FromDateTime(calendar.ToLocal(sentUtc));

            // Attachments go through the same pipeline as everything else (dedupe included).
            var mediaByCid = new Dictionary<string, Guid>(StringComparer.OrdinalIgnoreCase);
            var attached = new List<Guid>();
            var newMedia = new List<Guid>();
            var problems = email.SkippedAttachments;
            var temp = Directory.CreateTempSubdirectory("journey-letter-");
            try
            {
                foreach (var att in email.Attachments)
                {
                    ct.ThrowIfCancellationRequested();
                    if (att.Part.Content is null)
                    {
                        problems++;
                        continue;
                    }

                    var path = UniqueTempPath(temp.FullName, att.FileName);
                    await using (var file = File.Create(path))
                    {
                        await att.Part.Content.DecodeToAsync(file, ct);
                    }

                    // Photos with no date of their own take the email's date, not "now".
                    File.SetLastWriteTimeUtc(path, sentUtc);

                    var outcome = await MediaImporter.ImportFileAsync(db, libraryRoot, path, MediaSource.Letter, calendar, ct);
                    db.ChangeTracker.Clear();
                    if (outcome.MediaId is not { } id)
                    {
                        problems++;
                        continue;
                    }

                    if (outcome.Kind == ImportOutcomeKind.Imported) newMedia.Add(id);
                    if (!attached.Contains(id)) attached.Add(id);
                    if (att.ContentId is { } cid) mediaByCid[cid] = id;
                }
            }
            finally
            {
                try { temp.Delete(recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }

            var inline = new List<Guid>();
            var body = CidImage().Replace(email.BodyMarkdown, m =>
            {
                var cid = EmailLetter.NormalizeCid(Uri.UnescapeDataString(m.Groups["cid"].Value["cid:".Length..]));
                if (cid is null || !mediaByCid.TryGetValue(cid, out var id) || inline.Contains(id))
                {
                    return "";
                }

                inline.Add(id);
                return MediaReferences.Token(id, m.Groups["alt"].Value);
            });
            body = Letters.HtmlToMarkdown.Normalize(body);

            // Keep the raw email, byte for byte.
            var folder = Path.Combine(libraryRoot, "letters", pDay.Year.ToString("D4", CultureInfo.InvariantCulture));
            Directory.CreateDirectory(folder);
            var dest = UniqueTempPath(folder, name);
            try
            {
                File.Copy(emlPath, dest);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return Failed($"\"{name}\" couldn't be copied into your library. Check that the library drive has free space and is still connected, then try again.");
            }

            var chapters = await db.Chapters.AsNoTracking().ToListAsync(ct);
            var week = calendar.WeekNumber(pDay);
            var letter = new Letter
            {
                WeekNumber = week,
                PDayDate = pDay,
                Title = email.Subject ?? $"Week {week.ToString(CultureInfo.InvariantCulture)}",
                BodyMarkdown = body,
                ChapterId = ChapterLookup.Covering(chapters, pDay)?.Id,
                SourceRelativePath = LibraryLayout.ToRelative(libraryRoot, dest),
                SourceSha256 = sha,
            };
            var order = 0;
            foreach (var id in inline)
            {
                letter.Media.Add(new LetterMedia { MediaItemId = id, SortOrder = order++, Role = LetterMediaRole.Inline });
            }

            foreach (var id in attached.Where(a => !inline.Contains(a)))
            {
                letter.Media.Add(new LetterMedia { MediaItemId = id, SortOrder = order++, Role = LetterMediaRole.Gallery });
            }

            db.Letters.Add(letter);
            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException)
            {
                db.ChangeTracker.Clear();
                TryDelete(dest);
                return await ExistingAsync(db, sha, ct) is { } winner
                    ? new(ImportOutcomeKind.Duplicate, winner, newMedia, $"\"{name}\" was already added.")
                    : Failed($"\"{name}\" couldn't be saved to the library database. Try adding it again.");
            }
            finally
            {
                db.ChangeTracker.Clear();
            }

            var note = problems switch
            {
                0 => null,
                1 => "1 attachment wasn't a photo, video or audio file, or couldn't be read, so it was left out.",
                _ => $"{problems} attachments weren't photos, videos or audio files, or couldn't be read, so they were left out.",
            };
            return new(ImportOutcomeKind.Imported, letter.Id, newMedia, note);
        }
    }

    private static async Task<Guid?> ExistingAsync(JourneyDbContext db, string sha, CancellationToken ct) =>
        await db.Letters.AsNoTracking().Where(l => l.SourceSha256 == sha).Select(l => (Guid?)l.Id).FirstOrDefaultAsync(ct);

    private static LetterImportOutcome Failed(string message) => new(ImportOutcomeKind.Failed, null, [], message);

    private static string UniqueTempPath(string folder, string fileName)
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

    private static void TryDelete(string path)
    {
        try { File.Delete(path); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    [GeneratedRegex(@"!\[(?<alt>[^\]\r\n]*)\]\((?<cid>cid:[^)\s]+)\)", RegexOptions.IgnoreCase)]
    private static partial Regex CidImage();
}
