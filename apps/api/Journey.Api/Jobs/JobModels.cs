using Journey.Core.Domain;
using Journey.Ingest.Import;

namespace Journey.Api.Jobs;

public enum JobFileStatus { Pending, Imported, Duplicate, Unsupported, Failed }

public sealed class JobFile
{
    public required string Path { get; set; }
    public JobFileStatus Status { get; set; }
    public string? Message { get; set; }
    public Guid? MediaId { get; set; }

    /// <summary>Set when the file was a saved email that became (or already was) a letter.</summary>
    public Guid? LetterId { get; set; }
}

/// <summary>What an import job remembers between restarts (stored in ImportJob.StateJson).</summary>
public sealed class ImportJobState
{
    public MediaSource Source { get; set; }

    /// <summary>Inbox jobs move each file to inbox/.imported/ once it is safely in the library.</summary>
    public bool MoveToImported { get; set; }

    public List<JobFile> Files { get; set; } = [];

    public static JobFileStatus StatusFor(ImportOutcomeKind kind) => kind switch
    {
        ImportOutcomeKind.Imported => JobFileStatus.Imported,
        ImportOutcomeKind.Duplicate => JobFileStatus.Duplicate,
        ImportOutcomeKind.Unsupported => JobFileStatus.Unsupported,
        _ => JobFileStatus.Failed,
    };
}

public sealed record JobProblem(string File, string Message);

/// <summary>A job as the UI sees it (REST and the SSE stream).</summary>
public sealed record JobDto(
    Guid Id,
    ImportJobKind Kind,
    ImportJobStatus Status,
    int Total,
    int Done,
    int Imported,
    int Duplicates,
    int Problems,
    double Progress,
    string? Summary,
    string? Error,
    DateTime? StartedAt,
    DateTime? FinishedAt,
    IReadOnlyList<JobProblem> ProblemFiles,
    IReadOnlyList<Guid> LetterIds)
{
    public static JobDto From(ImportJob job, ImportJobState? state)
    {
        var files = state?.Files ?? [];
        var problems = files.Where(f => f.Status is JobFileStatus.Failed or JobFileStatus.Unsupported).ToList();
        return new JobDto(
            job.Id,
            job.Kind,
            job.Status,
            files.Count,
            files.Count(f => f.Status != JobFileStatus.Pending),
            files.Count(f => f.Status == JobFileStatus.Imported),
            files.Count(f => f.Status == JobFileStatus.Duplicate),
            problems.Count,
            job.Progress,
            job.Summary,
            job.Error,
            job.StartedAt,
            job.FinishedAt,
            problems.Take(50).Select(p => new JobProblem(System.IO.Path.GetFileName(p.Path), p.Message ?? "")).ToList(),
            // Letters made (or found again) from emails, so the Letters screen can open them.
            files.Where(f => f.LetterId is not null).Select(f => f.LetterId!.Value).Distinct().Take(50).ToList());
    }
}
