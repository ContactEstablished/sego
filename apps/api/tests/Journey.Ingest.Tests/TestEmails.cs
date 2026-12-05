using MimeKit;

namespace Journey.Ingest.Tests;

/// <summary>Builds small .eml files for tests (placeholder content only). Also linked into the API tests.</summary>
internal static class TestEmails
{
    public const string InlineCid = "photo1@test";

    public const string Html = """
        <html><head><style>p { color: red }</style><title>ignored</title></head><body>
        <div dir="ltr"><div>Hola familia!</div><div><br></div>
        <div>It rained so hard we taught standing on chairs * 2.</div>
        <div><img src="cid:photo1@test" alt="The street"></div>
        <div><img src="https://tracker.example/pixel.gif"></div>
        <div>Read <a href="https://example.org/talk">the talk</a>.</div>
        <div>Love,<br>Test Person</div>
        <div class="gmail_quote">On Monday someone wrote:<blockquote>old reply text</blockquote></div>
        </div></body></html>
        """;

    /// <summary>
    /// An HTML letter sent Monday 2026-03-16 19:30 in Denver (MDT, -06:00), with one inline photo,
    /// one attached photo with no date of its own, and a PDF that isn't media.
    /// </summary>
    public static void WriteLetter(string path, string inlinePhoto, string attachedPhoto, string subject = "Re: Rain and tamales")
    {
        var message = new MimeMessage();
        message.From.Add(new MailboxAddress("Sender", "sender@example.org"));
        message.To.Add(new MailboxAddress("Family", "family@example.org"));
        message.Subject = subject;
        message.Date = new DateTimeOffset(2026, 3, 16, 19, 30, 0, TimeSpan.FromHours(-6));

        var builder = new BodyBuilder
        {
            TextBody = "Hola familia! (plain text version)",
            HtmlBody = Html,
        };
        var inline = builder.LinkedResources.Add(inlinePhoto);
        inline.ContentId = InlineCid;
        builder.Attachments.Add("fence.jpg", File.ReadAllBytes(attachedPhoto), ContentType.Parse("image/jpeg"));
        builder.Attachments.Add("program.pdf", "%PDF-1.4 placeholder"u8.ToArray(), ContentType.Parse("application/pdf"));
        message.Body = builder.ToMessageBody();
        message.WriteTo(path);
    }

    public static void WritePlain(string path, string text, bool flowed = false)
    {
        var message = new MimeMessage();
        message.From.Add(new MailboxAddress("Sender", "sender@example.org"));
        message.Subject = "Plain week";
        message.Date = new DateTimeOffset(2026, 3, 23, 10, 0, 0, TimeSpan.FromHours(-6));
        var part = new TextPart("plain") { Text = text };
        if (flowed) part.ContentType.Parameters["format"] = "flowed";
        message.Body = part;
        message.WriteTo(path);
    }
}
