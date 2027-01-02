using System.Net;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;

namespace Ikon.App.Platform.Patterns.Examples;

// The email guide's sanitiser, apart from the guide's other examples because Ikon.Agentic.Test runs it.
public static class AppEmailHtml
{
    #region example:email-sanitise-html
    // The tags view.RichTextEditor writes. Any other tag is left out together with what is inside it
    private static readonly HashSet<string> KeptTags =
    [
        "p", "div", "span", "br", "h1", "h2", "h3", "h4", "h5", "h6", "ul", "ol", "li", "blockquote", "pre", "code",
        "b", "strong", "i", "em", "u", "s", "strike", "sub", "sup", "a",
    ];

    private static readonly HashSet<string> KeptLinkSchemes = ["https", "http", "mailto", "tel"];

    /// <summary>Writes the HTML again from the tags above. A link keeps its address, and no other attribute is kept.</summary>
    public static string SanitiseHtml(string html)
    {
        // A client can send anything. Tags nested in each other thousands deep take the parser about a second
        // at this length, and about forty seconds at four times this length
        if (html.Length > 50_000)
        {
            throw new UserException("That text is too long");
        }

        using var document = new HtmlParser().ParseDocument(html);
        var clean = new StringBuilder();
        Write(document.Body!, clean, depth: 0);
        return clean.ToString();
    }

    private static void Write(INode parent, StringBuilder clean, int depth)
    {
        // Text nested this deep is left out. Without a limit it could use up the stack, which stops the whole server
        if (depth > 100)
        {
            return;
        }

        foreach (var node in parent.ChildNodes)
        {
            if (node is IText text)
            {
                clean.Append(WebUtility.HtmlEncode(text.Data));
            }
            else if (node is IElement element && KeptTags.Contains(element.LocalName))
            {
                var tag = element.LocalName;
                clean.Append($"<{tag}{(tag == "a" ? LinkAddress(element) : "")}>");

                if (tag != "br")
                {
                    Write(element, clean, depth + 1);
                    clean.Append($"</{tag}>");
                }
            }
        }
    }

    // Keeps only a full address whose scheme is in the list. A link with any other address is written without one
    private static string LinkAddress(IElement link) =>
        Uri.TryCreate(link.GetAttribute("href"), UriKind.Absolute, out var address) && KeptLinkSchemes.Contains(address.Scheme)
            ? $" href=\"{WebUtility.HtmlEncode(address.AbsoluteUri)}\""
            : "";
    #endregion
}
