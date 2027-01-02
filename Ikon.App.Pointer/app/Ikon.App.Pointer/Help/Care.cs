/// <summary>Knows presses that can't be taken back. The model says so too, and either of them is enough for a warning.</summary>
public static partial class Care
{
    // The words on buttons in some large languages. What they miss is left to the model
    [GeneratedRegex(@"\b(delete|erase|wipe|remove for good|empty (the )?(bin|trash)|pay|buy|purchase|place (the )?order|order now|subscribe|transfer|send|publish|submit|post now|sign and send|"
        + @"poista|tyhjennä|maksa|osta|tilaa|lähetä|julkaise|löschen|bezahlen|kaufen|senden|veröffentlichen|supprimer|payer|acheter|envoyer|publier|eliminar|borrar|pagar|comprar|enviar|publicar|radera|betala|köp|skicka)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Final();

    // A "Publish" menu or a "Transfer" tab only opens something
    [GeneratedRegex("""["'”’»]\s*(menu|tab|folder|field|box|column|page|settings)\b""", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Opens();

    [GeneratedRegex(@"\b(undo|don't|cancel|unsubscribe|kumoa|peruuta)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Harmless();

    // When only the words on the control say it, or when the model names a danger and leaves out what happens
    private const string PlainWarning = "This can't be taken back.";

    /// <param name="danger">What the model says that a press does for good. It leaves this empty for a harmless one, or writes a word for nothing.</param>
    /// <param name="warning">What the model says will happen.</param>
    /// <returns>What to tell the person first, or empty when the press can be taken back.</returns>
    public static string WarningOf(string danger, string warning, string control) =>
        IsDanger(danger) ? warning.Trim() is { Length: > 0 } words ? words : PlainWarning : IsFinal(control) ? PlainWarning : "";

    private static bool IsDanger(string danger) => danger.Trim().TrimEnd('.').ToLowerInvariant() is not ("" or "-" or "none" or "no" or "nothing" or "empty" or "null" or "n/a");

    /// <param name="control">The control in the model's words. When some of them are quoted, only those stand on it.</param>
    public static bool IsFinal(string control)
    {
        var words = Quoted().Matches(control).Select(m => m.Value).DefaultIfEmpty(control);
        return !Opens().IsMatch(control) && words.Any(w => Final().IsMatch(w) && !Harmless().IsMatch(w));
    }

    [GeneratedRegex("""["'“‘«][^"'”’»]+["'”’»]""")]
    private static partial Regex Quoted();
}
