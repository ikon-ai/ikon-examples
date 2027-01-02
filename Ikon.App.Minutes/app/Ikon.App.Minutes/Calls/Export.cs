/// <summary>The pieces as files and as text to copy. Nothing here sends anything.</summary>
public static class Export
{
    /// <summary>A table with tabs between the cells, which a spreadsheet or a letter takes as a table.</summary>
    public static string ToCopy(Piece piece) => piece.Kind == Kind.Table ? string.Join("\n", piece.Rows.Select(r => string.Join("\t", r))) : piece.IsSheet ? piece.Body : piece.Title;

    public static (string Name, string MimeType, string Text) ToFile(Piece piece) => piece.Kind == Kind.Table
        ? ($"{FileName(piece.Title)}.csv", "text/csv", string.Join("\r\n", piece.Rows.Select(r => string.Join(",", r.Select(Cell)))))
        : ($"{FileName(piece.Title)}.txt", "text/plain", piece.Body);

    /// <summary>The whole page as one Markdown text.</summary>
    public static string ToPage(Call call)
    {
        var page = new StringBuilder($"# {call.StartedAt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}: {string.Join(", ", call.People.Select(p => p.Name))}\n");
        Section("Decided", Kind.Decision, p => p.Title);
        Section("To do", Kind.Task, p => $"{p.Title} ({(p.Who.Length > 0 ? p.Who : "nobody yet")}{(p.When.Length > 0 ? $", {p.When}" : "")})");
        Section("Answered", Kind.Question, p => p.Body.Length > 0 ? $"{p.Title} {p.Body}" : null);

        if (Rules.Open(call) is { Count: > 0 } open)
        {
            page.Append("\n## Open\n\n").AppendJoin("\n", open.Select(g => $"- {g.Question}")).Append('\n');
        }

        var doubts = call.Pieces.SelectMany(p => Amounts.In(call, p)).Where(m => m.Doubt != null).Select(m => $"- {m.Doubt!.Shown} or {m.Doubt.Other}? ({m.Line.Name}: {m.Line.Text})").Distinct().ToList();

        if (doubts.Count > 0)
        {
            page.Append("\n## Check\n\n").AppendJoin("\n", doubts).Append('\n');
        }

        foreach (var sheet in call.Pieces.Where(p => p.IsSheet))
        {
            page.Append($"\n## {sheet.Title}\n\n");

            if (sheet.Kind == Kind.Text)
            {
                page.Append(sheet.Body).Append('\n');
                continue;
            }

            for (var i = 0; i < sheet.Rows.Count; i++)
            {
                page.Append($"| {string.Join(" | ", sheet.Rows[i].Select(c => c.Replace("|", "\\|")))} |\n");

                if (i == 0)
                {
                    page.Append($"|{string.Concat(sheet.Rows[0].Select(_ => " --- |"))}\n");
                }
            }
        }

        return page.ToString();

        void Section(string title, Kind kind, Func<Piece, string?> line)
        {
            var lines = call.Pieces.Where(p => p.Kind == kind).Select(line).OfType<string>().ToList();

            if (lines.Count > 0)
            {
                page.Append($"\n## {title}\n\n").AppendJoin("\n", lines.Select(l => $"- {l}")).Append('\n');
            }
        }
    }

    /// <summary>A cell that begins like a formula gets an apostrophe, because a spreadsheet would run it.</summary>
    private static string Cell(string text) => $"\"{(text.Length > 0 && text[0] is '=' or '+' or '-' or '@' ? "'" : "")}{text.Replace("\"", "\"\"")}\"";

    private static string FileName(string title) => Regex.Replace(title, @"[^\p{L}\p{N}]+", "-").Trim('-') is { Length: > 0 } name ? name[..Math.Min(60, name.Length)] : "piece";
}
