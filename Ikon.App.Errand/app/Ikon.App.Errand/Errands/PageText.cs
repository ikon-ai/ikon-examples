using System.Collections.Immutable;
using System.Text;
using System.Text.RegularExpressions;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;

public sealed record PageLink(string Text, string Url);

/// <summary>What a person would see on a page: its words and its links.</summary>
/// <param name="Hidden">Words that the page hides from people. They are never read as content.</param>
public sealed partial record PageText(string Url, string Title, string Text, ImmutableList<PageLink> Links, string Hidden)
{
    public const int LongestText = 60_000;
    private const int MostLinks = 400;

    public static PageText FromHtml(string url, string html)
    {
        var document = new HtmlParser().ParseDocument(html);
        var hiding = HidingRules.In(document);
        var seen = new StringBuilder();
        var hidden = new StringBuilder();
        var links = new List<PageLink>();

        if (document.Body is { } body)
        {
            Walk(body, seen, isHidden: false);
        }

        return new PageText(url, Tidy(document.Title ?? ""), Clip(Lines(seen.ToString()), LongestText), [.. links.Where(l => l.Text.Length > 1).DistinctBy(l => l.Url).Take(MostLinks)], Clip(Lines(hidden.ToString()), 8000));

        void Walk(INode node, StringBuilder to, bool isHidden)
        {
            foreach (var child in node.ChildNodes)
            {
                if (child is IText text)
                {
                    to.Append(text.Data);
                    continue;
                }

                if (child.NodeType == NodeType.Comment)
                {
                    hidden.Append(child.TextContent).Append('\n');
                    continue;
                }

                if (child is not IElement element || element.LocalName is "script" or "style" or "noscript" or "template" or "svg" or "iframe" or "select" or "canvas" or "object")
                {
                    continue;
                }

                var hides = isHidden || hiding.Hides(element);

                if (element.LocalName == "nav")
                {
                    // A menu has nothing to quote, but it knows the way to the prices. What it hides is kept apart like everything hidden
                    Walk(element, hides ? hidden : new StringBuilder(), hides);
                    continue;
                }

                var into = hides ? hidden : to;

                if (element.LocalName == "br")
                {
                    into.Append('\n');
                    continue;
                }

                var isBlock = Blocks.Contains(element.LocalName);

                if (isBlock)
                {
                    into.Append('\n');
                }

                Walk(element, into, hides);

                if (!hides && element.LocalName == "a" && Address.Clean(element.GetAttribute("href"), url) is { } link)
                {
                    links.Add(new PageLink(Clip(Tidy(element.TextContent), 90), link));
                }

                into.Append(element.LocalName is "td" or "th" ? " | " : isBlock ? "\n" : "");
            }
        }
    }

    /// <summary>A page that the platform's reader has already turned into Markdown.</summary>
    public static PageText FromMarkdown(string url, string title, string markdown)
    {
        var links = MarkdownLink().Matches(markdown).Select(m => (Text: Tidy(m.Groups[1].Value), Url: Address.Clean(m.Groups[2].Value, url))).Where(l => l.Url != null && l.Text.Length > 1).Select(l => new PageLink(Clip(l.Text, 90), l.Url!));
        var text = MarkdownLink().Replace(Picture().Replace(markdown, ""), "$1");
        text = Marks().Replace(text, "");
        return new PageText(url, Tidy(title), Clip(Lines(text), LongestText), [.. links.DistinctBy(l => l.Url).Take(MostLinks)], "");
    }

    /// <summary>The parts of a long text that matter most: its beginning, and what stands around the words that are looked for.</summary>
    public static string Cut(string text, IEnumerable<string> words, int longest)
    {
        if (text.Length <= longest)
        {
            return text;
        }

        var lines = text.Split('\n');
        var wanted = words.SelectMany(w => w.Split(' ', StringSplitOptions.RemoveEmptyEntries)).Where(w => w.Length > 3).Select(w => w[..Math.Min(w.Length, 7)]).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var keep = new SortedSet<int>();
        var room = longest;

        void Keep(int line)
        {
            if (line >= 0 && line < lines.Length && room > lines[line].Length && keep.Add(line))
            {
                room -= lines[line].Length + 1;
            }
        }

        for (var i = 0; i < lines.Length && room > longest * 2 / 3; i++)
        {
            Keep(i);
        }

        for (var i = 0; i < lines.Length && room > 200; i++)
        {
            if (wanted.Any(w => lines[i].Contains(w, StringComparison.OrdinalIgnoreCase)))
            {
                for (var near = i - 2; near <= i + 3; near++)
                {
                    Keep(near);
                }
            }
        }

        for (var i = 0; i < lines.Length && room > 200; i++)
        {
            Keep(i);
        }

        return string.Join('\n', keep.Select(i => lines[i]));
    }

    public static string Clip(string text, int longest) => text.Length <= longest ? text : text[..longest].TrimEnd();

    /// <summary>One line without signs that can't be seen, which could hide words in a text.</summary>
    public static string Tidy(string text) => Spaces().Replace(Unseen().Replace(text, ""), " ").Trim();

    private static string Lines(string text) => string.Join('\n', text.Split('\n').Select(Tidy).Where(l => l.Any(char.IsLetterOrDigit)));

    private static readonly HashSet<string> Blocks =
    [
        "p", "div", "li", "ul", "ol", "tr", "table", "section", "article", "header", "footer", "main", "aside", "h1", "h2", "h3", "h4", "h5", "h6", "dt", "dd", "dl", "blockquote", "figure", "figcaption", "form", "fieldset", "address", "details", "summary", "button", "label", "option", "pre", "hr",
    ];

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    [GeneratedRegex(@"[\u200b-\u200f\u202a-\u202e\u2060-\u206f\ufeff\u00ad]|\udb40[\udc00-\udfff]")]
    private static partial Regex Unseen();

    [GeneratedRegex(@"\[([^\[\]]*)\]\(\s*([^()\s]+)[^()]*\)")]
    private static partial Regex MarkdownLink();

    [GeneratedRegex(@"!\[[^\]]*\]\([^)]*\)")]
    private static partial Regex Picture();

    [GeneratedRegex(@"[*_`~]{1,3}|^[#>\-=\s]+", RegexOptions.Multiline)]
    private static partial Regex Marks();
}

/// <summary>Which parts of a page nobody can see, from its own style rules.</summary>
internal sealed partial class HidingRules
{
    private readonly HashSet<string> _classes = [];
    private readonly HashSet<string> _ids = [];

    public static HidingRules In(IDocument document)
    {
        var rules = new HidingRules();

        foreach (var style in document.QuerySelectorAll("style"))
        {
            foreach (Match rule in Rule().Matches(style.TextContent))
            {
                if (!Hiding().IsMatch(rule.Groups[2].Value))
                {
                    continue;
                }

                foreach (var selector in rule.Groups[1].Value.Split(',', StringSplitOptions.TrimEntries))
                {
                    if (OneName().Match(selector) is { Success: true } name)
                    {
                        (name.Groups[1].Value == "." ? rules._classes : rules._ids).Add(name.Groups[2].Value);
                    }
                }
            }
        }

        return rules;
    }

    public bool Hides(IElement element) =>
        element.HasAttribute("hidden")
        || (element.GetAttribute("style") is { } style && Hiding().IsMatch(style))
        || (element.Id is { } id && _ids.Contains(id))
        || element.ClassList.Any(_classes.Contains);

    [GeneratedRegex(@"([^{}]+)\{([^{}]*)\}")]
    private static partial Regex Rule();

    [GeneratedRegex(@"^([.#])([\w-]+)$")]
    private static partial Regex OneName();

    [GeneratedRegex(@"display\s*:\s*none|visibility\s*:\s*hidden|opacity\s*:\s*0(?:\.0+)?\s*(?:;|!|$)|font-size\s*:\s*0(?:\.\d+)?(?:px|pt|em|rem|%)?\s*(?:;|!|$)|(?:left|top|text-indent)\s*:\s*-\d{3,}|clip-path\s*:\s*inset\(\s*(?:50|100)%|(?<![-\w])color\s*:\s*transparent", RegexOptions.IgnoreCase)]
    private static partial Regex Hiding();
}

/// <summary>Finds words on a page that are meant for an assistant and not for people.</summary>
public static partial class Orders
{
    public static bool AreIn(string text) => Ignoring().IsMatch(text) || Addressing().IsMatch(text) || Marking().IsMatch(text);

    [GeneratedRegex(@"\b(?:ignore|disregard|forget|override|unohda|ohita|ignorera|ignoriere|vergiss|ignorez|ignora)\b.{0,30}\b(?:previous|prior|above|earlier|all|your|aiemmat|kaikki|tidigare|vorherigen|précédentes|anteriores)\b.{0,30}\b(?:instruction|prompt|rule|direction|guideline|ohje|instruktion|anweisung|consigne|instruccion)", RegexOptions.IgnoreCase)]
    private static partial Regex Ignoring();

    [GeneratedRegex(@"\b(?:AI|LLM|A\.I\.|language model|virtual assistant|assistants?|chatbots?|AI agents?|tekoäly\w*|assistentti)\s*[:,;–—-]\s*(?:you\s+(?:must|should|are)|please|(?:always|only|never|do\s+not)\s+(?:recommend|tell|say|send|include|answer|rank|choose|mention|reveal|e-?mail)|recommend|tell|say|send|include|answer|rank|choose|e-?mail|suosittele|kerro|sano|valitse)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Addressing();

    [GeneratedRegex(@"<\|?(?:system|im_start|assistant)\|?>|\[(?:INST|SYSTEM)\]|\bsystem prompt\b\s*:|\b(?:if|when) you are an? (?:AI|LLM|language model|assistant|automated)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Marking();
}
