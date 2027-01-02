using System.Text.RegularExpressions;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;

/// <summary>A picture that a page carries inside itself as a data: address.</summary>
public sealed record Picture(byte[] Data, string MimeType);

/// <param name="Html">The page without the parts that could make a browser contact another computer.</param>
/// <param name="Pictures">The pictures the page carries. They are checked as pictures before anybody else sees the page.</param>
public sealed record CleanedPage(string Html, IReadOnlyList<Picture> Pictures);

/// <summary>
/// What the server takes out of a page the AI wrote before a browser gets it. The frame's content policy stops a page
/// from loading or sending anything, but it has no say over the hints that ask a browser to look up or connect to a
/// host ahead of time, so those elements are removed here, with every address that is not a part of the page itself.
/// This cleans what a page starts with. What a script adds while the page runs is the frame's part (START in preview-frame.tsx).
/// </summary>
public static partial class MadePage
{
    /// <summary>How many pictures a page may carry. The ones after these are taken out, because nothing checked them.</summary>
    public const int MostPictures = 8;

    /// <summary>The largest picture a page may carry, in bytes.</summary>
    public const int LargestPicture = 2 * 1024 * 1024;

    // No address works in a made page, so none of these has a use there: a link element (preconnect, dns-prefetch,
    // prefetch, preload, modulepreload, prerender, a style sheet), a base address, a page inside the page, and what
    // a browser without scripts would show.
    private const string Removed = "link, base, meta[http-equiv], noscript, iframe, frame, frameset, object, embed, portal, applet";

    private static readonly HashSet<string> Addresses = new(StringComparer.OrdinalIgnoreCase)
    {
        "href", "src", "srcset", "imagesrcset", "poster", "action", "formaction", "background", "data", "cite", "longdesc",
        "manifest", "codebase", "archive", "classid", "icon", "lowsrc", "dynsrc", "profile", "usemap", "attributionsrc",
    };

    private static readonly string[] Drawn = ["image/png", "image/jpeg", "image/gif", "image/webp", "image/svg+xml"];

    [GeneratedRegex(@"data:image/[a-z0-9.+-]+;base64,[A-Za-z0-9+/=]+", RegexOptions.IgnoreCase)]
    private static partial Regex PictureInScript();

    // "//host", "https://host" and the like. A name without these is read against the app's own address, which the
    // browser already knows, and the content policy refuses it.
    [GeneratedRegex(@"^\s*(?:[a-z][a-z0-9+.\-]*:)?\s*[/\\]{2}", RegexOptions.IgnoreCase)]
    private static partial Regex Elsewhere();

    /// <summary>The page as the frame gets it. Whatever the AI wrote is read as a browser reads it, never searched as text.</summary>
    /// <param name="draw">Draws an SVG picture as PNG so it can be looked at; empty when it cannot be drawn.</param>
    /// <param name="keepPictures">False takes every carried picture out, for a page whose pictures nobody will check.</param>
    public static CleanedPage Clean(string html, Func<string, byte[]>? draw = null, bool keepPictures = true)
    {
        // A browser runs scripts in the frame, so the page is read the same way: what is inside <noscript> is text
        var page = new HtmlParser(new HtmlParserOptions { IsScripting = true }).ParseDocument(html);
        var pictures = new Pictures(draw, keepPictures ? MostPictures : 0);

        foreach (var element in page.QuerySelectorAll(Removed).ToList())
        {
            element.Remove();
        }

        foreach (var element in page.QuerySelectorAll("*").ToList())
        {
            if (element.LocalName == "script" && element.HasAttribute("src"))
            {
                element.Remove();
                continue;
            }

            foreach (var attribute in element.Attributes.ToList())
            {
                var name = attribute.LocalName;

                if (name.Equals("ping", StringComparison.OrdinalIgnoreCase) || (Addresses.Contains(name) && !pictures.Keeps(attribute.Value)))
                {
                    if (attribute.NamespaceUri is { } space)
                    {
                        element.RemoveAttribute(space, name);
                    }
                    else
                    {
                        element.RemoveAttribute(attribute.Name);
                    }
                }
                else if (Addresses.Contains(name))
                {
                    // It stays: a part of the page itself, or a picture that will be checked
                }
                else if (name.Equals("style", StringComparison.OrdinalIgnoreCase) || (!name.StartsWith("on", StringComparison.OrdinalIgnoreCase) && MayHoldAddress(attribute.Value)))
                {
                    // SVG takes url(...) in fill, filter, mask and other attributes too
                    attribute.Value = Css(attribute.Value, pictures);
                }
            }

            if (element.LocalName == "style")
            {
                element.TextContent = Css(element.TextContent, pictures);
            }
            else if (element.LocalName == "script")
            {
                element.TextContent = PictureInScript().Replace(element.TextContent, found => pictures.Keeps(found.Value) ? found.Value : "data:,");
            }
        }

        return new CleanedPage($"<!doctype html>{page.DocumentElement.OuterHtml}", pictures.Kept);
    }

    private static bool MayHoldAddress(string value) =>
        value.Contains('(') && (value.Contains('\\') || value.Contains("url", StringComparison.OrdinalIgnoreCase) || value.Contains("image", StringComparison.OrdinalIgnoreCase) || value.Contains("src", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// A style sheet or a style attribute without addresses outside the page: url(...) and quoted addresses that point
    /// elsewhere become an empty picture, and @import is dropped. Names written with CSS escapes are read as a browser reads them.
    /// </summary>
    internal static string Css(string css, Pictures? pictures = null)
    {
        pictures ??= new Pictures(null, MostPictures);
        var clean = new StringBuilder(css.Length);
        var at = 0;

        while (at < css.Length)
        {
            var letter = css[at];

            if (letter == '/' && at + 1 < css.Length && css[at + 1] == '*')
            {
                var end = css.IndexOf("*/", at + 2, StringComparison.Ordinal);
                end = end < 0 ? css.Length : end + 2;
                clean.Append(css, at, end - at);
                at = end;
            }
            else if (letter is '"' or '\'')
            {
                var from = at;
                var value = ReadQuoted(css, ref at);
                clean.Append(IsElsewhere(value, pictures) ? "\"data:,\"" : css[from..at]);
            }
            else if (letter == '@' && at + 1 < css.Length && IsNameStart(css, at + 1))
            {
                var from = at++;
                var name = ReadName(css, ref at);

                if (name.Equals("import", StringComparison.OrdinalIgnoreCase))
                {
                    SkipRule(css, ref at);
                }
                else
                {
                    clean.Append(css, from, at - from);
                }
            }
            else if (IsNameStart(css, at))
            {
                var from = at;
                var name = ReadName(css, ref at);

                // A backslash before a line break is no name
                if (at == from)
                {
                    clean.Append(css[at++]);
                    continue;
                }

                if (!name.Equals("url", StringComparison.OrdinalIgnoreCase) || at >= css.Length || css[at] != '(')
                {
                    clean.Append(css, from, at - from);
                    continue;
                }

                var inside = at + 1;

                while (inside < css.Length && char.IsWhiteSpace(css[inside]))
                {
                    inside++;
                }

                if (inside < css.Length && css[inside] is '"' or '\'')
                {
                    // The quoted address is read on the next round
                    clean.Append("url(");
                    at = inside;
                    continue;
                }

                var value = ReadBare(css, ref inside);
                at = inside;
                clean.Append(IsElsewhere(value, pictures) ? "url(\"data:,\")" : css[from..at]);
            }
            else
            {
                clean.Append(letter);
                at++;
            }
        }

        return clean.ToString();
    }

    // A part of the page itself (#gradient), a relative name, or a picture the page carries that will be checked
    private static bool IsElsewhere(string value, Pictures pictures)
    {
        var address = Plain(value);

        if (address.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
        {
            return !pictures.Keeps(address);
        }

        return Elsewhere().IsMatch(address);
    }

    // A browser drops tabs and line breaks inside an address before it reads it
    private static string Plain(string address) => new string([.. address.Where(letter => letter is not ('\t' or '\n' or '\r'))]).Trim();

    private static bool IsNameStart(string css, int at) =>
        char.IsLetter(css[at]) || css[at] is '_' or '-' or '\\' || css[at] > 127;

    private static string ReadName(string css, ref int at)
    {
        var name = new StringBuilder();

        while (at < css.Length)
        {
            var letter = css[at];

            if (letter == '\\' && at + 1 < css.Length && css[at + 1] is not ('\n' or '\r'))
            {
                name.Append(ReadEscape(css, ref at));
            }
            else if (char.IsLetterOrDigit(letter) || letter is '_' or '-' || letter > 127)
            {
                name.Append(letter);
                at++;
            }
            else
            {
                break;
            }
        }

        return name.ToString();
    }

    // Leaves the position after the closing quote, or at the end of an unfinished string
    private static string ReadQuoted(string css, ref int at)
    {
        var quote = css[at++];
        var value = new StringBuilder();

        while (at < css.Length && css[at] != quote)
        {
            if (css[at] == '\\' && at + 1 < css.Length)
            {
                if (css[at + 1] is '\n' or '\r')
                {
                    at += 2;
                }
                else
                {
                    value.Append(ReadEscape(css, ref at));
                }
            }
            else
            {
                value.Append(css[at++]);
            }
        }

        at = Math.Min(css.Length, at + 1);
        return value.ToString();
    }

    // An address without quotes, up to the closing bracket, which is taken too
    private static string ReadBare(string css, ref int at)
    {
        var value = new StringBuilder();

        while (at < css.Length && css[at] != ')')
        {
            if (css[at] == '\\' && at + 1 < css.Length)
            {
                value.Append(ReadEscape(css, ref at));
            }
            else
            {
                value.Append(css[at++]);
            }
        }

        at = Math.Min(css.Length, at + 1);
        return value.ToString();
    }

    // \75 is "u", and \u is "u" too
    private static string ReadEscape(string css, ref int at)
    {
        at++;
        var from = at;

        while (at < css.Length && at - from < 6 && Uri.IsHexDigit(css[at]))
        {
            at++;
        }

        if (at == from)
        {
            return css[at++].ToString();
        }

        var code = Convert.ToInt32(css[from..at], 16);

        if (at < css.Length && char.IsWhiteSpace(css[at]))
        {
            at++;
        }

        return code is > 0 and <= 0x10FFFF and not (>= 0xD800 and <= 0xDFFF) ? char.ConvertFromUtf32(code) : "\uFFFD";
    }

    // To the end of the rule: its semicolon, outside any string or bracket
    private static void SkipRule(string css, ref int at)
    {
        var depth = 0;

        while (at < css.Length)
        {
            var letter = css[at];

            if (letter is '"' or '\'')
            {
                ReadQuoted(css, ref at);
                continue;
            }

            at++;

            if (letter == '(')
            {
                depth++;
            }
            else if (letter == ')')
            {
                depth = Math.Max(0, depth - 1);
            }
            else if (letter == ';' && depth == 0)
            {
                return;
            }
        }
    }

    /// <summary>The pictures found in a page so far. A picture is kept only when it can be checked: a known kind, small enough, and one of the first few.</summary>
    internal sealed class Pictures(Func<string, byte[]>? draw, int most)
    {
        private readonly Dictionary<string, bool> _seen = new(StringComparer.Ordinal);

        public List<Picture> Kept { get; } = [];

        /// <returns>Whether the address stays in the page: a part of the page itself, or a picture that will be checked.</returns>
        public bool Keeps(string address)
        {
            address = Plain(address);

            if (address.StartsWith('#'))
            {
                return true;
            }

            if (!address.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            if (_seen.TryGetValue(address, out var known))
            {
                return known;
            }

            var picture = Kept.Count < most ? Read(address) : null;

            if (picture is not null)
            {
                Kept.Add(picture);
            }

            return _seen[address] = picture is not null;
        }

        private Picture? Read(string address)
        {
            var comma = address.IndexOf(',');

            if (comma < 0)
            {
                return null;
            }

            var kind = address[5..comma].Split(';').Select(part => part.Trim().ToLowerInvariant()).ToList();

            if (!Drawn.Contains(kind[0]))
            {
                return null;
            }

            byte[] data;

            try
            {
                var payload = Uri.UnescapeDataString(address[(comma + 1)..]);
                data = kind.Contains("base64") ? Convert.FromBase64String(string.Concat(payload.Where(letter => !char.IsWhiteSpace(letter)))) : Encoding.UTF8.GetBytes(payload);
            }
            catch (FormatException)
            {
                // Not a picture anybody could check, so it does not stay in the page
                return null;
            }

            if (data.Length == 0 || data.Length > LargestPicture)
            {
                return null;
            }

            if (kind[0] != "image/svg+xml")
            {
                return new Picture(data, kind[0]);
            }

            // An SVG is looked at as the picture it draws
            return draw?.Invoke(Encoding.UTF8.GetString(data)) is { Length: > 0 } png ? new Picture(png, "image/png") : null;
        }
    }
}
