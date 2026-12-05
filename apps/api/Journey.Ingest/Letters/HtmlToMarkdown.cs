using System.Text;
using MimeKit.Text;

namespace Journey.Ingest.Letters;

/// <summary>
/// Converts an email's HTML body to the plain Markdown a letter is stored as. Deliberately small:
/// paragraphs, line breaks, lists, links and inline (<c>cid:</c>) images survive; formatting,
/// remote images, scripts, styles and quoted reply history are dropped. The site renders Markdown
/// with raw HTML off, so nothing from the email can inject markup.
/// </summary>
public static class HtmlToMarkdown
{
    private static readonly HashSet<string> Blocks = new(StringComparer.OrdinalIgnoreCase)
    {
        "p", "h1", "h2", "h3", "h4", "h5", "h6", "ul", "ol", "table", "blockquote", "section",
        "article", "header", "footer", "pre", "hr", "figure",
    };

    private static readonly HashSet<string> LineBreaks = new(StringComparer.OrdinalIgnoreCase) { "div", "tr", "figcaption" };

    private static readonly HashSet<string> SkipAlways = new(StringComparer.OrdinalIgnoreCase) { "head", "style", "script", "title", "noscript", "template" };

    private static readonly HashSet<string> VoidElements = new(StringComparer.OrdinalIgnoreCase)
    {
        "area", "base", "br", "col", "embed", "hr", "img", "input", "link", "meta", "source", "track", "wbr",
    };

    public static string Convert(string html)
    {
        var sb = new StringBuilder();
        string? skipName = null;
        var skipDepth = 0;
        var links = new Stack<(int Start, string? Href)>();

        using var reader = new StringReader(html);
        var tokenizer = new HtmlTokenizer(reader);
        while (tokenizer.ReadNextToken(out var token))
        {
            if (skipName is not null)
            {
                if (token is HtmlTagToken t && string.Equals(t.Name, skipName, StringComparison.OrdinalIgnoreCase) && !VoidElements.Contains(t.Name))
                {
                    if (t.IsEndTag) skipDepth--;
                    else if (!t.IsEmptyElement) skipDepth++;
                    if (skipDepth == 0) skipName = null;
                }

                continue;
            }

            switch (token)
            {
                case HtmlDataToken data when token.Kind == HtmlTokenKind.Data:
                    AppendText(sb, data.Data);
                    break;

                case HtmlTagToken tag:
                    var name = tag.Name;
                    if (!tag.IsEndTag && !tag.IsEmptyElement && !VoidElements.Contains(name) && ShouldSkip(tag))
                    {
                        skipName = name;
                        skipDepth = 1;
                        break;
                    }

                    if (Blocks.Contains(name))
                    {
                        Break(sb, 2);
                    }
                    else if (string.Equals(name, "br", StringComparison.OrdinalIgnoreCase))
                    {
                        // Always a new line, so Gmail's <div><br></div> becomes a blank line (a paragraph break).
                        while (sb.Length > 0 && sb[^1] == ' ') sb.Length--;
                        if (sb.Length > 0) sb.Append('\n');
                    }
                    else if (LineBreaks.Contains(name))
                    {
                        Break(sb, 1);
                    }
                    else if (string.Equals(name, "li", StringComparison.OrdinalIgnoreCase) && !tag.IsEndTag)
                    {
                        Break(sb, 1);
                        sb.Append("- ");
                    }
                    else if (string.Equals(name, "td", StringComparison.OrdinalIgnoreCase) || string.Equals(name, "th", StringComparison.OrdinalIgnoreCase))
                    {
                        if (tag.IsEndTag) sb.Append(' ');
                    }
                    else if (string.Equals(name, "img", StringComparison.OrdinalIgnoreCase))
                    {
                        AppendImage(sb, tag);
                    }
                    else if (string.Equals(name, "a", StringComparison.OrdinalIgnoreCase))
                    {
                        if (!tag.IsEndTag)
                        {
                            links.Push((sb.Length, Attribute(tag, "href")));
                        }
                        else if (links.TryPop(out var link))
                        {
                            CloseLink(sb, link.Start, link.Href);
                        }
                    }

                    break;
            }
        }

        return Normalize(sb.ToString());
    }

    /// <summary>Plain-text bodies are kept as written, except format=flowed soft wraps are joined.</summary>
    public static string FromPlainText(string text, bool flowed, bool deleteSpace)
    {
        if (flowed)
        {
            var converter = new FlowedToText { DeleteSpace = deleteSpace };
            text = converter.Convert(text);
        }

        return Normalize(text);
    }

    private static bool ShouldSkip(HtmlTagToken tag)
    {
        if (SkipAlways.Contains(tag.Name))
        {
            return true;
        }

        // Quoted history under a reply: Gmail (class="gmail_quote"), Apple Mail (<blockquote type="cite">),
        // Outlook (id="divRplyFwdMsg" / "appendonsend").
        var cls = Attribute(tag, "class") ?? "";
        var id = Attribute(tag, "id") ?? "";
        return cls.Contains("gmail_quote", StringComparison.OrdinalIgnoreCase)
            || (string.Equals(tag.Name, "blockquote", StringComparison.OrdinalIgnoreCase) && string.Equals(Attribute(tag, "type"), "cite", StringComparison.OrdinalIgnoreCase))
            || id.Equals("divRplyFwdMsg", StringComparison.OrdinalIgnoreCase)
            || id.Equals("appendonsend", StringComparison.OrdinalIgnoreCase);
    }

    private static void AppendText(StringBuilder sb, string data)
    {
        foreach (var c in data)
        {
            if (char.IsWhiteSpace(c) && c != ' ')
            {
                if (sb.Length > 0 && sb[^1] != ' ' && sb[^1] != '\n') sb.Append(' ');
                continue;
            }

            if (c == ' ')
            {
                if (sb.Length > 0 && sb[^1] != ' ' && sb[^1] != '\n') sb.Append(' ');
                continue;
            }

            if (c is '\\' or '*' or '_' or '[' or ']' or '`')
            {
                sb.Append('\\');
            }

            sb.Append(c);
        }
    }

    private static void AppendImage(StringBuilder sb, HtmlTagToken tag)
    {
        var src = Attribute(tag, "src");
        if (src is null || !src.StartsWith("cid:", StringComparison.OrdinalIgnoreCase))
        {
            return; // remote and data: images are not fetched (no network, no tracking pixels)
        }

        var alt = (Attribute(tag, "alt") ?? "").Replace('[', '(').Replace(']', ')').ReplaceLineEndings(" ").Trim();
        Break(sb, 2);
        sb.Append("![").Append(alt).Append("](").Append(src.Trim()).Append(')');
        Break(sb, 2);
    }

    private static void CloseLink(StringBuilder sb, int start, string? href)
    {
        if (href is null || !(href.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || href.StartsWith("https://", StringComparison.OrdinalIgnoreCase)))
        {
            return;
        }

        var raw = sb.ToString(start, sb.Length - start);
        var text = raw.Trim();
        start += raw.Length - raw.TrimStart().Length; // keep the space before the link
        if (text.Length == 0 || text.Contains("](", StringComparison.Ordinal))
        {
            return;
        }

        var unescaped = text.Replace("\\", "", StringComparison.Ordinal);
        if (string.Equals(unescaped.TrimEnd('/'), href.TrimEnd('/'), StringComparison.OrdinalIgnoreCase)
            || string.Equals("https://" + unescaped.TrimEnd('/'), href.TrimEnd('/'), StringComparison.OrdinalIgnoreCase))
        {
            return; // the text already is the link
        }

        sb.Length = start;
        sb.Append('[').Append(text).Append("](").Append(href.Replace(" ", "%20", StringComparison.Ordinal).Replace(")", "%29", StringComparison.Ordinal)).Append(')');
    }

    private static string? Attribute(HtmlTagToken tag, string name) =>
        tag.Attributes.FirstOrDefault(a => string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase))?.Value;

    private static void Break(StringBuilder sb, int newlines)
    {
        while (sb.Length > 0 && sb[^1] == ' ') sb.Length--;
        if (sb.Length == 0) return;
        var have = 0;
        for (var i = sb.Length - 1; i >= 0 && sb[i] == '\n'; i--) have++;
        for (; have < newlines; have++) sb.Append('\n');
    }

    /// <summary>Unix line endings, no trailing spaces, at most one blank line in a row.</summary>
    public static string Normalize(string text)
    {
        var lines = text.ReplaceLineEndings("\n").Split('\n').Select(l => l.TrimEnd().TrimStart(' '));
        var sb = new StringBuilder();
        var blank = 0;
        foreach (var line in lines)
        {
            if (line.Length == 0)
            {
                blank++;
                continue;
            }

            if (sb.Length > 0) sb.Append(blank > 0 ? "\n\n" : "\n");
            blank = 0;
            sb.Append(line);
        }

        return sb.ToString();
    }
}
