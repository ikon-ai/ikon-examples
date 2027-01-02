namespace Ikon.App.Platform.Patterns.Patterns;

// Pattern: composer-input-bar — see docs/patterns/composer-input-bar.md.
// The example region below is the canonical body the doc extracts.
internal sealed class ComposerInputBar : IPatternDemo
{
    public string Slug => "composer-input-bar";
    public string Title => "Composer input bar";
    public string Category => "Conversational AI";
    // Composer embeds a FileUploadZone, which registers upload callbacks against a live app — so
    // the gallery shows a note rather than the component. The region below still compiles and is
    // still the code the doc extracts.
    public void RenderDemo(IView view) => PatternDemoNote.RenderInfo(view, Title,
        "Input bar whose demo needs app context to render: attach, drag-and-drop, paste, "
        + "auto-growing text and send, with the draft and chips stored by the app. See the source "
        + "and docs/patterns/composer-input-bar.md.");

    private Task SendAsync(string text, IReadOnlyList<string> files) => throw new NotImplementedException();

    #region example:pattern-composer-input-bar
    // The draft and the chips are USER-scoped, not client-scoped: a reload mints a new client
    // session, so a half-typed message in a ClientReactive vanishes with it. Give both the same
    // scope, or a reload keeps the text and drops the chip.
    private readonly UserReactive<string> _draft = new("");
    private readonly UserReactiveList<Attached> _attachments = new();
    private readonly ClientReactive<bool> _busy = new(false);

    // The chip and the file behind it, in ONE list: the upload hook adds while a UI click removes,
    // and two index-aligned lists can interleave into pairing a chip with the wrong file.
    private sealed record Attached(ComposerAttachment Chip, string Path);

    /// <summary>
    /// Composer is STATELESS: it renders the draft and chips it is handed and reports what
    /// changed. Storing both is the app's job; onAttachmentRemoved hands back an index into the
    /// chips the app passed.
    /// </summary>
    private void Render(IView view)
    {
        view.Composer(
            value: _draft.Value,
            placeholder: "Message",
            busy: _busy.Value,
            attachments: [.. _attachments.Select(a => a.Chip)],
            accept: ["image/*", ".pdf"],
            maxRows: 6,
            onValueChange: async text => _draft.Value = text,

            // Send the SUBMITTED text as given rather than re-reading the draft: a surface switch
            // can clear the draft between the keystroke and the handler. busy: holds back Send and
            // Enter, but a send from a render made before _busy was set still arrives, so the
            // handler checks it too.
            onSubmit: async text =>
            {
                if (_busy.Value)
                {
                    return;
                }

                using var busy = _busy.AsToken();
                var sent = _attachments.ToList();
                // Cleared before the send, not after: what the person types or says while it runs is the next message
                _draft.Value = "";
                await SendAsync(text, [.. sent.Select(a => a.Path)]);
                _attachments.RemoveAll(a => sent.Contains(a));
            },

            onAttachmentAdded: async args =>
            {
                if (args.LocalTempFilePath is { } path)
                {
                    _attachments.Add(new Attached(new ComposerAttachment(args.FileName, args.MimeType, args.Size), path));
                }
            },

            onAttachmentRemoved: async index => _attachments.RemoveAt(index),

        // The mic, held to talk. The platform recognises what is said during each press and the bar
        // says when a press was not heard, so the app only takes the words, like typed text. busy:
        // does not disable the mic, so this handler adds words said during a send to the draft, for
        // the person to send next.
        onTalk: async said =>
        {
            if (_busy.Value)
            {
                _draft.Value = string.IsNullOrWhiteSpace(_draft.Value) ? said : $"{_draft.Value} {said}";
                return;
            }

            using var busy = _busy.AsToken();
            await SendAsync(said, []);
        },

            // A failed upload never reaches onAttachmentAdded, so it leaves no chip -- say so.
            onAttachmentError: async args =>
                Log.Instance.Warning($"Attachment {args.FileName} failed: {args.ErrorMessage}"));
    }
    #endregion
}
