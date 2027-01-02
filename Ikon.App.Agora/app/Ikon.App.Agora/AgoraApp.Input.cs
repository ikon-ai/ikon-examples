using Ikon.Agentic;

// Besides typing, the composer takes speech and files. A dropped, pasted or attached file goes with the
// person's next message, so the AI sees it.
public partial class AgoraApp
{
    private const int LargestFile = 20 * 1024 * 1024;
    private static readonly string[] Accepted = ["image/*", "application/pdf", "text/*"];

    private readonly ClientReactive<IReadOnlyList<(ComposerAttachment Shown, Content Part)>> _pending = new([]);

    private async Task SendFromComposerAsync(string text)
    {
        var files = _pending.Value;
        var client = ReactiveScope.ClientId;
        text = text.Trim();

        if (text.Length == 0 && files.Count == 0 || ReactiveScope.UserIdOrNull is not { } user)
        {
            return;
        }

        _pending.Value = [];
        var isTaken = false;

        try
        {
            isTaken = await SayAsync(user, text.Length == 0 ? "(see the attached files)" : text, files, OpenOne());
        }
        finally
        {
            // A message that was not taken (the day is used up, or counting failed) goes back into the box with its files
            if (!isTaken)
            {
                _pending.SetFor(client, files);

                if (text.Length > 0)
                {
                    _draft.SetFor(client, text);
                }
            }
        }
    }

    private async Task AttachAsync(FileUploadCompleteArgs args)
    {
        if (args.LocalTempFilePath is not { } path)
        {
            return;
        }

        var bytes = await File.ReadAllBytesAsync(path);
        Content part = args.MimeType.StartsWith("image/", StringComparison.OrdinalIgnoreCase)
            ? new Content.Image(bytes, args.MimeType)
            : new Content.Binary(bytes, args.MimeType);
        _pending.Value = [.. _pending.Value, (new ComposerAttachment(args.FileName, args.MimeType, args.Size), part)];
    }
}
