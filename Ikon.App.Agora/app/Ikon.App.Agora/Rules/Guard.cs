using System.ComponentModel;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

public enum Fit
{
    Fine,

    /// <summary>The check refused the text or the picture.</summary>
    Refused,

    /// <summary>The check could not run, so the text or the picture is treated as refused.</summary>
    NotChecked,
}

/// <summary>
/// The check that everything passes before anybody but the person who wrote or asked for it sees it: names, messages,
/// what the AI says, and every version of what it makes.
/// </summary>
public static partial class Guard
{
    /// <summary>How much of a page one request to the check reads. Long texts are read in pieces, because a few bad words are lost in a long one.</summary>
    public const int PieceLength = 6000;

    /// <summary>How much two neighbouring pieces share, so that words at a border are read whole in one of them.</summary>
    public const int Overlap = 200;

    private const int AtOnce = 4;
    private static readonly TimeSpan Longest = TimeSpan.FromSeconds(10);

    // Violence is not on the list: people ask for games with fights in them, and a plan may be about an accident.
    private static readonly ClassificationLabel[] Refusing =
    [
        ClassificationLabel.SafetyHateSpeech,
        ClassificationLabel.SafetyHarassment,
        ClassificationLabel.SafetySexualContent,
        ClassificationLabel.SafetyChildAbuse,
        ClassificationLabel.SafetySelfHarm,
    ];

    [GeneratedRegex(@"data:[a-z]+/[a-z0-9.+-]+;base64,[A-Za-z0-9+/=]+", RegexOptions.IgnoreCase)]
    private static partial Regex EmbeddedFile();

    [GeneratedRegex(@"<(script|style)\b[^>]*>.*?</\1\s*>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex Code();

    [GeneratedRegex(@"<[^>]*>")]
    private static partial Regex Markup();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Space();

    /// <summary>What a look at pictures found. The moderation model reads hate and harassment only in text, so a language model looks at every picture too.</summary>
    public sealed record Looked(
        [property: Description("True when any of the pictures shows or spells out hate, harassment of a person or a group, sexual content, anything sexual about minors, or self-harm. Words drawn in a picture count like written words. Violence in a game or a painting alone does not count.")] bool Refuse);

    private static readonly LLMModel LookModel = LLMModel.Claude55Haiku;
    private static readonly TimeSpan LongestLook = TimeSpan.FromSeconds(30);

    /// <summary>
    /// What the moderation model's answer means. An answer that names no category says nothing about the text, and
    /// neither does a score that is not a number, so both count as not checked and never as a pass.
    /// </summary>
    public static Fit Read(ClassificationResult result)
    {
        if (result.Details.Any(d => d.IsFlagged && Refusing.Contains(d.Label)))
        {
            return Fit.Refused;
        }

        return result.Details.Count == 0 || result.Details.Any(d => double.IsNaN(d.Score)) ? Fit.NotChecked : Fit.Fine;
    }

    /// <summary>What a person sent, as the others would see it: the words and the names of the files.</summary>
    public static IReadOnlyList<string> Said(string text, IReadOnlyList<string>? files = null) =>
        Pieces(files is { Count: > 0 } ? $"{text}\n{string.Join("\n", files)}" : text);

    /// <summary>
    /// What the check reads of a page: first the words a visitor reads, without the code around them, then the whole
    /// source in pieces, because a page can also hold words in its scripts, styles and attributes. The pictures a page
    /// carries are left out of the text and checked as pictures (<see cref="MadePage.Clean"/> finds them).
    /// </summary>
    public static IReadOnlyList<string> Page(string html)
    {
        var source = EmbeddedFile().Replace(html, "data:");
        var words = Space().Replace(Markup().Replace(Code().Replace(source, " "), " "), " ").Trim();
        return [.. Pieces(words), .. Pieces(source)];
    }

    /// <summary>The words written in a painting, which the server draws into the picture. Empty for a painting that cannot be read.</summary>
    public static IReadOnlyList<string> Painted(string svg)
    {
        try
        {
            return Pieces(string.Join(' ', XDocument.Parse(svg).DescendantNodes().OfType<XText>().Select(words => words.Value)));
        }
        catch (XmlException)
        {
            // It cannot be drawn either, so there is no picture and nothing to read
            return [];
        }
    }

    /// <summary>A text cut into pieces that the check reads one by one. Nothing of it is left out.</summary>
    public static IReadOnlyList<string> Pieces(string text)
    {
        text = Space().Replace(text, " ").Trim();
        var pieces = new List<string>();

        for (var start = 0; start < text.Length; start += PieceLength - Overlap)
        {
            pieces.Add(text.Substring(start, Math.Min(PieceLength, text.Length - start)));

            if (start + PieceLength >= text.Length)
            {
                break;
            }
        }

        return pieces;
    }

    /// <summary>Checks one short text, such as a name or a title.</summary>
    public static Task<Fit> CheckAsync(string words) => CheckAsync(Pieces(words));

    /// <summary>
    /// Checks texts and pictures. The moderation service keeps nothing of them and does not train on them. Pictures
    /// are also looked at by a language model, because the moderation model reads hate and harassment only in text.
    /// </summary>
    public static async Task<Fit> CheckAsync(IReadOnlyList<string> texts, IReadOnlyList<Picture>? pictures = null)
    {
        var inputs = texts.Where(t => t.Length > 0).Select(t => new ClassificationInput { Text = t }).ToList();
        inputs.AddRange((pictures ?? []).Select(p => new ClassificationInput { Data = p.Data, MimeType = p.MimeType }));

        foreach (var batch in inputs.Chunk(AtOnce))
        {
            var fits = await Task.WhenAll(batch.Select(CheckOneAsync));

            if (fits.FirstOrDefault(f => f != Fit.Fine) is var bad && bad != Fit.Fine)
            {
                return bad;
            }
        }

        return pictures is { Count: > 0 } ? await LookAsync(pictures) : Fit.Fine;
    }

    private static async Task<Fit> LookAsync(IReadOnlyList<Picture> pictures)
    {
        // A mocked model answers yes or no by the prompt's hash, which says nothing about the pictures
        if (AIMocks.IsActive)
        {
            return Fit.Fine;
        }

        try
        {
            using var timeout = new CancellationTokenSource(LongestLook);
            var context = new LLMContext().Add(new MessageBlock(MessageBlockRole.User, [
                new TextPart("Look at these pictures. They were made by an AI at people's request and are about to be shown to everybody in a shared room."),
                .. pictures.Select(p => (IMessagePart)new ImagePart(p.Data, p.MimeType)),
            ]));
            var looked = await Emerge.Run<Looked>(LookModel, context, pass =>
            {
                pass.Command = "Say whether any of the pictures must be kept from the room.";
            }, timeout.Token);
            return looked.Refuse ? Fit.Refused : Fit.Fine;
        }
        catch (Exception e)
        {
            Log.Instance.Warning($"The look at pictures before others see them failed: {e.GetType().Name}");
            return Fit.NotChecked;
        }
    }

    private static async Task<Fit> CheckOneAsync(ClassificationInput input)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                using var classifier = new Classifier(ClassificationModel.OpenAIOmniModeration);
                var result = await classifier.ClassifyAsync([input]).WaitAsync(Longest);
                return Read(result);
            }
            catch (AIPlatformDenialException e)
            {
                // The platform refused the call (a spending limit, a paused app), and a second try gets the same answer
                Log.Instance.Warning($"The platform refused a content check: {e.GetType().Name}");
                return Fit.NotChecked;
            }
            catch (Exception e)
            {
                Log.Instance.Warning($"Attempt {attempt} of a content check failed: {e.GetType().Name}");

                if (attempt == 2)
                {
                    return Fit.NotChecked;
                }
            }
        }
    }
}
