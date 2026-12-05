using System.Text.RegularExpressions;
using Journey.Core.Domain;
using MimeKit;

namespace Journey.Ingest.Letters;

/// <summary>A photo, video or audio file carried by an email.</summary>
public sealed record EmailAttachment(string FileName, string? ContentId, MimePart Part);

/// <summary>
/// What a saved email (.eml) contributes to a letter. <see cref="BodyMarkdown"/> may reference
/// inline images as <c>![alt](cid:…)</c>; <see cref="LetterImporter"/> swaps those for media ids.
/// </summary>
public sealed partial record EmailLetter(
    string? Subject,
    DateTimeOffset? Sent,
    string BodyMarkdown,
    IReadOnlyList<EmailAttachment> Attachments,
    int SkippedAttachments)
{
    /// <summary>Reads the parts of the message a letter needs. Throws <see cref="FormatException"/> for a file that isn't an email.</summary>
    public static EmailLetter From(MimeMessage message)
    {
        var body = BodyOf(message);

        var attachments = new List<EmailAttachment>();
        var skipped = 0;
        var n = 0;
        foreach (var part in message.BodyParts.OfType<MimePart>())
        {
            if (part is TextPart && !part.IsAttachment)
            {
                continue; // the body itself
            }

            n++;
            var name = SafeFileName(part.FileName);
            var ext = name is not null && MediaTypes.IsSupported(name) ? null : MediaTypes.ExtensionFor(part.ContentType.MimeType);
            if (name is null || !MediaTypes.IsSupported(name))
            {
                if (ext is null)
                {
                    skipped++;
                    continue; // a PDF, a calendar invite, a signature file…
                }

                name = (name is null ? $"attachment-{n}" : Path.GetFileNameWithoutExtension(name)) + ext;
            }

            attachments.Add(new EmailAttachment(name, NormalizeCid(part.ContentId), part));
        }

        var sent = message.Date == DateTimeOffset.MinValue ? (DateTimeOffset?)null : message.Date;
        var subject = string.IsNullOrWhiteSpace(message.Subject) ? null : StripReplyPrefix().Replace(message.Subject.Trim(), "");
        return new EmailLetter(subject, sent, body, attachments, skipped);
    }

    private static string BodyOf(MimeMessage message)
    {
        // HTML keeps paragraphs and where inline photos sit; plain text is the fallback.
        if (message.HtmlBody is { } html && !string.IsNullOrWhiteSpace(html))
        {
            var md = HtmlToMarkdown.Convert(html);
            if (md.Length > 0)
            {
                return md;
            }
        }

        var textPart = message.BodyParts.OfType<TextPart>().FirstOrDefault(p => p.IsPlain && !p.IsAttachment);
        if (textPart is null)
        {
            return "";
        }

        var format = textPart.ContentType.Parameters["format"];
        var delsp = textPart.ContentType.Parameters["delsp"];
        return HtmlToMarkdown.FromPlainText(
            textPart.Text,
            flowed: string.Equals(format, "flowed", StringComparison.OrdinalIgnoreCase),
            deleteSpace: string.Equals(delsp, "yes", StringComparison.OrdinalIgnoreCase));
    }

    public static string? NormalizeCid(string? cid) =>
        string.IsNullOrWhiteSpace(cid) ? null : cid.Trim().TrimStart('<').TrimEnd('>');

    /// <summary>Just the file name: no folders, nothing the OS would refuse.</summary>
    private static string? SafeFileName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        name = name.Replace('\\', '/');
        name = name[(name.LastIndexOf('/') + 1)..];
        var invalid = Path.GetInvalidFileNameChars().Concat([':', '*', '?', '"', '<', '>', '|']).ToHashSet();
        var clean = new string(name.Select(c => invalid.Contains(c) || char.IsControl(c) ? '_' : c).ToArray()).Trim().TrimStart('.');
        return clean.Length == 0 ? null : clean;
    }

    [GeneratedRegex(@"^((re|fw|fwd)\s*:\s*)+", RegexOptions.IgnoreCase)]
    private static partial Regex StripReplyPrefix();
}
