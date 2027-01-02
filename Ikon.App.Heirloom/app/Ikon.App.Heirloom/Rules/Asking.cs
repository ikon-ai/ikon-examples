/// <summary>What the interviewer may ask. A model proposes a follow-up question, and these rules decide whether it is asked.</summary>
public static class Asking
{
    public const int FewestWords = 3;
    public const int MostWords = 24;

    // Ways of putting an answer, or a feeling, into the teller's mouth
    private static readonly string[] Presumes =
    [
        "you must have", "must have been", "i imagine", "i bet", "i suppose", "surely", "no doubt", "wasn't it", "weren't you", "didn't you", "wasn't that", "isn't it", "don't you think",
        "how wonderful", "how sad", "how lovely", "how terrible", "sounds like", "it seems",
    ];

    // Words that begin with a capital letter in a question without being anybody's name
    private static readonly HashSet<string> Plain = new(StringComparer.Ordinal)
    {
        "i", "i'm", "i'd", "i've", "i'll", "monday", "tuesday", "wednesday", "thursday", "friday", "saturday", "sunday", "january", "february", "march", "april", "may", "june", "july", "august",
        "september", "october", "november", "december", "christmas", "easter", "sundays", "saturdays",
    };

    // Words that begin with a capital letter in a question without being anybody's name: the polite "you" of each language
    private static readonly HashSet<string> Polite = new(StringComparer.Ordinal)
    {
        "sie", "ihr", "ihre", "ihren", "ihrem", "ihrer", "ihres", "ihnen", "te", "teidän", "teitä", "teille", "ni", "er", "ert", "era", "usted", "ustedes", "ud",
    };

    /// <param name="said">The words of the answer that the question follows, in lower case.</param>
    /// <param name="asked">The questions that were asked before, as <see cref="Same"/> gives them.</param>
    /// <param name="tongue">
    /// In English the question may use only words of the answer and plain words of asking, and none of a list of presuming phrases.
    /// Those two checks compare exact English words, so in the other languages they are not made: there a second model reading decides whether the question presumes
    /// (HeirloomApp.Mind.cs), and what stays here is what holds in any language.
    /// </param>
    /// <returns>Why the question is not asked, or null. The reason is for the log and names nothing that anybody said.</returns>
    public static string? WhyNot(string question, IReadOnlySet<string> said, IReadOnlySet<string> asked, Tongue tongue = Tongue.English)
    {
        // Spanish opens a question with its own mark
        var body = tongue == Tongue.Spanish && question.StartsWith('¿') ? question[1..] : question;
        var tokens = Words.Tokens(body);

        if (tokens.Count is < FewestWords or > MostWords)
        {
            return "length";
        }

        if (body.Contains('\n') || !body.EndsWith('?') || body.Count(c => c is '?' or '¿') != 1 || body.IndexOfAny(['.', '!', '¡', ':', ';']) >= 0)
        {
            return "more than one question";
        }

        var lower = body.ToLowerInvariant().Replace('’', '\'');

        if (tongue == Tongue.English)
        {
            // "What did she sing, and what did it smell like?" is two questions with one question mark
            if (Regex.IsMatch(lower, @"\band (what|who|whom|whose|where|when|why|how|which|did|do|does|was|were|is|are|can|could|would|have|had)\b", RegexOptions.CultureInvariant))
            {
                return "more than one question";
            }

            if (Presumes.Any(p => lower.Contains(p, StringComparison.Ordinal)))
            {
                return "presumes";
            }
        }

        for (var i = 0; i < tokens.Count; i++)
        {
            var token = tokens[i];

            // A figure, or a name of a person or place, is only the teller's to bring
            var isFigure = token.Word.Any(char.IsDigit);
            var isName = i > 0 && char.IsUpper(body[token.Start]) && !Plain.Contains(token.Word) && !(tongue != Tongue.English && Polite.Contains(token.Word));

            if (isFigure && !said.Contains(token.Word))
            {
                return "a figure they did not give";
            }

            if (isName && !(tongue == Tongue.English ? said.Contains(token.Word) || said.Contains(Singular(token.Word)) : said.Any(word => IsFormOf(token.Word, word))))
            {
                return "a name they did not give";
            }
        }

        if (tongue == Tongue.English)
        {
            // Everything else in the question is the teller's own word or a plain word of asking, so the question describes nothing they did not
            var theirs = said.Select(Stem).ToHashSet(StringComparer.Ordinal);

            if (tokens.Any(t => !theirs.Contains(Stem(t.Word)) && !AskingStems.Contains(Stem(t.Word))))
            {
                return "a word they did not use";
            }
        }

        return asked.Contains(Same(question)) ? "asked before" : null;
    }

    /// <summary>
    /// Whether a capitalised word of a question can be a form of a word the teller said: "Helmin" of "Helmi", "Pekan" of "Pekka".
    /// The two must begin alike for all but the last two letters of the shorter one, and for three letters at least. It is a test of spelling and knows no grammar,
    /// so it also lets through a different word that begins the same way.
    /// </summary>
    public static bool IsFormOf(string asked, string said)
    {
        var shorter = Math.Min(asked.Length, said.Length);
        var alike = 0;

        while (alike < shorter && asked[alike] == said[alike])
        {
            alike++;
        }

        return alike >= Math.Max(3, shorter - 2) && Math.Abs(asked.Length - said.Length) <= 4;
    }

    /// <summary>A word without its ending, so that "clocks" in an answer covers "clock" in a question. It is only ever compared with another stem.</summary>
    public static string Stem(string word)
    {
        var stem = Singular(word);

        foreach (var (ending, least) in new[] { ("ing", 6), ("ed", 5), ("es", 5), ("s", 4) })
        {
            if (stem.Length >= least && stem.EndsWith(ending, StringComparison.Ordinal))
            {
                return stem[..^ending.Length];
            }
        }

        return stem;
    }

    /// <summary>
    /// The words an interviewer needs to ask about anything in English: they name nothing and describe nothing. "Or" is left out on purpose:
    /// "Was it a house or a flat?" offers the answers.
    /// </summary>
    private static readonly HashSet<string> AskingStems = new(
        ("what who whom whose where when why how which did do does done doing was were is are be been am had have has would could can will there here that this those these it its they them their "
        + "he she his her him you your yours yourself i me my we us our the a an of in on at to from for with without by about as into over under near around through after before during then than and but so not no if while "
        + "like kind sort else more most much many some any one first last next other another same very just still ever again back down up out off away home together alone all each every both also too only "
        + "remember recall tell told say said look looked see saw seen sound sounded hear heard smell smelled taste tasted feel felt touch happen happened go went gone come came get got make made "
        + "wear wore live lived keep kept give gave take took use used know knew think thought call called mean meant spend spent stay stayed begin began start started end ended bring brought "
        + "time day days year years morning evening night week month season people person someone anyone everybody anybody place thing things something anything way name names part moment "
        + "colour color voice face hand hands word words story once often usually always exactly best clearly").Split(' ').Select(Stem),
        StringComparer.Ordinal);

    /// <summary>A question as it is compared with others: its words alone.</summary>
    public static string Same(string question) => string.Join(' ', Words.Of(question));

    // "Arthur's" in a question is the Arthur they named
    private static string Singular(string word) => word.EndsWith("'s", StringComparison.Ordinal) ? word[..^2] : word;
}

/// <summary>
/// The interviewer's own questions, in each language. They are about nobody, so they need no model and no check, and each is made into sound once.
/// English speaks plainly, Finnish and Swedish say "sinä" and "du", German and Spanish say "Sie" and "usted" to an old person.
/// </summary>
public static class Ready
{
    // By chapter, then by language in the order of Tongue
    private static readonly string[][] Openers =
    [
        ["Where were you born, and what do you remember of the first home you lived in?", "Missä synnyit, ja mitä muistat ensimmäisestä kodistasi?", "Var föddes du, och vad minns du av ditt första hem?", "Wo sind Sie geboren, und was wissen Sie noch von Ihrem ersten Zuhause?", "¿Dónde nació, y qué recuerda de la primera casa en la que vivió?"],
        ["Tell me about your mother and father. What were they like?", "Kerro äidistäsi ja isästäsi. Millaisia he olivat?", "Berätta om din mamma och pappa. Hur var de?", "Erzählen Sie von Ihrer Mutter und Ihrem Vater. Wie waren sie?", "Hábleme de su madre y de su padre. ¿Cómo eran?"],
        ["What was school like for you?", "Millaista koulussa oli?", "Hur var det i skolan?", "Wie war die Schule für Sie?", "¿Cómo fue la escuela para usted?"],
        ["What was your first job, and how did you come by it?", "Mikä oli ensimmäinen työpaikkasi, ja miten sait sen?", "Vilket var ditt första arbete, och hur fick du det?", "Was war Ihre erste Arbeit, und wie kamen Sie dazu?", "¿Cuál fue su primer trabajo, y cómo lo consiguió?"],
        ["How did you meet the person you married?", "Miten tapasit puolisosi?", "Hur träffade du den du gifte dig med?", "Wie haben Sie den Menschen kennengelernt, den Sie geheiratet haben?", "¿Cómo conoció a la persona con la que se casó?"],
        ["Tell me about a time you moved to a new home.", "Kerro kerrasta, jolloin muutit uuteen kotiin.", "Berätta om en gång då du flyttade till ett nytt hem.", "Erzählen Sie von einem Umzug in ein neues Zuhause.", "Hábleme de una vez que se mudó a una casa nueva."],
        ["What was the hardest time you came through?", "Mikä oli vaikein aika, josta selvisit?", "Vilken var den svåraste tiden du tog dig igenom?", "Was war die schwerste Zeit, die Sie durchgestanden haben?", "¿Cuál fue la época más difícil que superó?"],
        ["What have the later years been like?", "Millaisia myöhemmät vuodet ovat olleet?", "Hur har de senare åren varit?", "Wie waren die späteren Jahre?", "¿Cómo han sido los últimos años?"],
        ["What else would you like to tell today?", "Mitä muuta haluaisit kertoa tänään?", "Vad mer vill du berätta i dag?", "Was möchten Sie heute noch erzählen?", "¿Qué más le gustaría contar hoy?"],
    ];

    private static readonly string[][] Mores =
    [
        ["Tell me something more about being a child.", "Kerro vielä jotain lapsuudestasi.", "Berätta något mer om din barndom.", "Erzählen Sie noch etwas aus Ihrer Kindheit.", "Cuénteme algo más de su infancia."],
        ["Tell me something more about your family.", "Kerro vielä jotain perheestäsi.", "Berätta något mer om din familj.", "Erzählen Sie noch etwas von Ihrer Familie.", "Cuénteme algo más de su familia."],
        ["Tell me something more about your school days.", "Kerro vielä jotain kouluajoistasi.", "Berätta något mer om din skoltid.", "Erzählen Sie noch etwas aus Ihrer Schulzeit.", "Cuénteme algo más de sus años de escuela."],
        ["Tell me something more about your working life.", "Kerro vielä jotain työelämästäsi.", "Berätta något mer om ditt arbetsliv.", "Erzählen Sie noch etwas aus Ihrem Arbeitsleben.", "Cuénteme algo más de su vida de trabajo."],
        ["Tell me something more about your marriage.", "Kerro vielä jotain avioliitostasi.", "Berätta något mer om ditt äktenskap.", "Erzählen Sie noch etwas aus Ihrer Ehe.", "Cuénteme algo más de su matrimonio."],
        ["Tell me about another journey or another move.", "Kerro jostain toisesta matkasta tai muutosta.", "Berätta om en annan resa eller en annan flytt.", "Erzählen Sie von einer anderen Reise oder einem anderen Umzug.", "Hábleme de otro viaje o de otra mudanza."],
        ["Tell me about another time that was hard.", "Kerro jostain toisesta vaikeasta ajasta.", "Berätta om en annan svår tid.", "Erzählen Sie von einer anderen schweren Zeit.", "Hábleme de otra época difícil."],
        ["Tell me something more about these later years.", "Kerro vielä jotain näistä myöhemmistä vuosista.", "Berätta något mer om de senare åren.", "Erzählen Sie noch etwas aus den späteren Jahren.", "Cuénteme algo más de estos últimos años."],
    ];

    // By language. Most ask for a person, a place, a year, or what something was like to the senses
    private static readonly string[][] Follows =
    [
        ["What did it smell like there?", "Who else was there with you?", "What year was that, as near as you can say?", "What could you hear?", "Where exactly was that?", "What did it look like?", "What happened next?", "What did people say at the time?", "What were you wearing?", "What do you remember most clearly about it?", "How did you get there?", "What was the weather like?"],
        ["Miltä siellä tuoksui?", "Keitä muita siellä oli kanssasi?", "Mikä vuosi se oli, suunnilleen?", "Mitä siellä kuului?", "Missä se tarkalleen oli?", "Miltä se näytti?", "Mitä sitten tapahtui?", "Mitä ihmiset silloin sanoivat?", "Mitä sinulla oli ylläsi?", "Mitä muistat siitä kaikkein selvimmin?", "Miten pääsit sinne?", "Millainen sää oli?"],
        ["Hur luktade det där?", "Vilka fler var där med dig?", "Vilket år var det, ungefär?", "Vad kunde du höra?", "Var exakt var det?", "Hur såg det ut?", "Vad hände sedan?", "Vad sa folk då?", "Vad hade du på dig?", "Vad minns du tydligast av det?", "Hur tog du dig dit?", "Hur var vädret?"],
        ["Wie hat es dort gerochen?", "Wer war noch dabei?", "In welchem Jahr war das, ungefähr?", "Was konnten Sie hören?", "Wo genau war das?", "Wie sah es aus?", "Was geschah dann?", "Was haben die Leute damals gesagt?", "Was hatten Sie an?", "Woran erinnern Sie sich am deutlichsten?", "Wie sind Sie dorthin gekommen?", "Wie war das Wetter?"],
        ["¿A qué olía allí?", "¿Quién más estaba con usted?", "¿En qué año fue, más o menos?", "¿Qué se oía?", "¿Dónde fue exactamente?", "¿Cómo era?", "¿Qué pasó después?", "¿Qué decía la gente entonces?", "¿Qué llevaba puesto?", "¿Qué es lo que recuerda con más claridad?", "¿Cómo llegó hasta allí?", "¿Qué tiempo hacía?"],
    ];

    private static readonly string[] Welcomes =
    [
        "Hello. I'm here to listen. Tap the button when you want to talk, and tap it again when you've finished.",
        "Hei. Minä kuuntelen. Napauta nappia, kun haluat puhua, ja napauta uudelleen, kun olet valmis.",
        "Hej. Jag är här för att lyssna. Tryck på knappen när du vill prata, och tryck igen när du är klar.",
        "Guten Tag. Ich höre Ihnen zu. Tippen Sie auf den Knopf, wenn Sie sprechen möchten, und noch einmal, wenn Sie fertig sind.",
        "Hola. Estoy aquí para escuchar. Toque el botón cuando quiera hablar, y tóquelo otra vez cuando termine.",
    ];

    private static readonly string[] Goodbyes = ["Thank you. That's in your book now.", "Kiitos. Se on nyt kirjassasi.", "Tack. Det finns i din bok nu.", "Danke. Das steht jetzt in Ihrem Buch.", "Gracias. Ya está en su libro."];

    /// <summary>The question that opens a chapter.</summary>
    public static string Opener(Chapter chapter, Tongue tongue = Tongue.English) => Openers[(int)chapter][(int)tongue];

    /// <summary>The question that comes back to a chapter once every chapter has been opened.</summary>
    public static string More(Chapter chapter, Tongue tongue = Tongue.English) => chapter == Chapter.Other ? Opener(chapter, tongue) : Mores[(int)chapter][(int)tongue];

    /// <summary>Questions that fit after any answer.</summary>
    public static IReadOnlyList<string> FollowUps(Tongue tongue = Tongue.English) => Follows[(int)tongue];

    public static string Welcome(Tongue tongue) => Welcomes[(int)tongue];

    public static string Goodbye(Tongue tongue) => Goodbyes[(int)tongue];
}

/// <summary>A question that a reader of the book left for the teller.</summary>
public sealed record FamilyQuestion(string Id, string From, string Text)
{
    public const int LongestName = 24;
    public const int LongestText = 200;

    /// <summary>
    /// A question that the teller passed over goes to the end of the line. One that is no longer in the line, because its writer deleted it or the teller removed it
    /// while it was being asked, is not put back.
    /// </summary>
    public static void ToTheEnd(List<FamilyQuestion> waiting, FamilyQuestion passed)
    {
        if (waiting.RemoveAll(q => q.Id == passed.Id) > 0)
        {
            waiting.Add(passed);
        }
    }

    /// <summary>How the interviewer puts it, in the book's language.</summary>
    public string Spoken(Tongue tongue = Tongue.English) => Texts.Of(tongue, "asks.spoken", From, Text);

    /// <returns>The key in <see cref="Texts"/> of why it can't be left, or null.</returns>
    public static string? WhyNot(string from, string text)
    {
        if (!from.Any(char.IsLetter) || from.Length > LongestName)
        {
            return "note.name";
        }

        if (Words.Count(text) < 2 || text.Length > LongestText)
        {
            return "note.one";
        }

        // A link or an address is not a question for a grandparent, and it would be read aloud
        return Regex.IsMatch($"{from} {text}", @"https?:|www\.|@|\w\.\w{2,}(/|\b)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant) ? "note.links" : null;
    }
}

/// <summary>What the interviewer asks next.</summary>
/// <param name="Kind">Where the question comes from.</param>
/// <param name="About">The chapter that the sentences of an answer belong to unless the model names another for them.</param>
/// <param name="Family">The reader's question, when it is one.</param>
/// <param name="Follows">For a follow-up that a model wrote, the id of the passage it was written from.</param>
public sealed record Put(PutKind Kind, string Text, Chapter About, FamilyQuestion? Family = null, string? Follows = null);

public enum PutKind
{
    /// <summary>A question that opens a chapter, or comes back to one, from <see cref="Ready"/>.</summary>
    Opener,

    /// <summary>A follow-up from <see cref="Ready"/>.</summary>
    FollowUp,

    /// <summary>A follow-up that a model wrote and the rules passed.</summary>
    Written,

    /// <summary>A question that a reader of the book left.</summary>
    Family,
}

/// <summary>
/// The order of an interview. It decides what kind of question comes next: a model only ever fills in a follow-up, and only where this asks for one.
/// Whoever uses it from several threads holds a lock.
/// </summary>
/// <param name="tongue">The language the interviewer's own questions are in.</param>
public sealed class Interview(Tongue tongue = Tongue.English)
{
    /// <summary>After this many answers on one subject, the interviewer opens another chapter, so that the book does not stay in one place.</summary>
    public const int AnswersOnOneSubject = 4;

    /// <summary>A reader's question waits until the subject in hand has had this many answers.</summary>
    public const int AnswersBeforeFamily = 2;

    private readonly HashSet<string> _asked = new(StringComparer.Ordinal);
    private readonly HashSet<string> _typed = new(StringComparer.Ordinal);
    private int _answers;

    /// <summary>One more for every question that is put. A page sends it with what it presses, so that a press meant for an earlier question is known.</summary>
    public int Number { get; private set; }

    public Put? Now { get; private set; }

    public IReadOnlySet<string> Asked => _asked;

    /// <summary>Counts these questions as asked. They are the ones that were answered in earlier sittings.</summary>
    public void Remember(IEnumerable<string> questions)
    {
        foreach (var question in questions)
        {
            _asked.Add(Asking.Same(question));
        }
    }

    /// <summary>The first question of a sitting.</summary>
    /// <param name="family">A reader's question that waits, or null.</param>
    /// <param name="filled">How many sentences each chapter has.</param>
    public Put Begin(FamilyQuestion? family, IReadOnlyDictionary<Chapter, int> filled) => Set(family != null ? new Put(PutKind.Family, family.Spoken(tongue), Now?.About ?? Chapter.Other, family) : Open(filled, null));

    /// <summary>The teller asked for another question: the interviewer opens a chapter other than the one in hand.</summary>
    public Put Skip(IReadOnlyDictionary<Chapter, int> filled) => Set(Open(filled, Now?.About));

    /// <summary>Whether the next question, after an answer, is a follow-up that a model may write.</summary>
    public bool WantsFollowUp(bool isFamilyWaiting) => !(isFamilyWaiting && _answers + 1 >= AnswersBeforeFamily) && _answers + 1 < AnswersOnOneSubject;

    /// <summary>
    /// Takes a typed answer to the question on the page, once: the same words sent again under the same question are not an answer but a second press.
    /// </summary>
    /// <returns>False when these words have been taken under this question already.</returns>
    public bool Takes(string typed) => _typed.Add(Asking.Same(typed));

    /// <summary>The typed answer was not put in the book after all, so the same words may be sent again.</summary>
    public void GivesBack(string typed) => _typed.Remove(Asking.Same(typed));

    /// <summary>
    /// The question after an answer that began under the question with this number. Tidying an answer and writing its follow-up take seconds,
    /// and the teller may have asked for another question meanwhile: then the answer brings no question, and the one on the page stays.
    /// </summary>
    /// <param name="question">The number of the question that was on the page when the answer began.</param>
    /// <returns>The next question, or null when another question has been put since the answer began.</returns>
    public Put? AnsweredAt(int question, Chapter about, FamilyQuestion? family, string? written, IReadOnlyDictionary<Chapter, int> filled, string? follows = null) =>
        question == Number ? Answered(about, family, written, filled, follows) : null;

    /// <summary>The question after an answer.</summary>
    /// <param name="about">The chapter most of the answer went to.</param>
    /// <param name="written">A follow-up that a model wrote and <see cref="Asking.WhyNot"/> passed, or null.</param>
    /// <param name="follows">The id of the passage that <paramref name="written"/> was written from.</param>
    public Put Answered(Chapter about, FamilyQuestion? family, string? written, IReadOnlyDictionary<Chapter, int> filled, string? follows = null)
    {
        _answers++;

        if (family != null && _answers >= AnswersBeforeFamily)
        {
            return Set(new Put(PutKind.Family, family.Spoken(tongue), about, family));
        }

        if (_answers >= AnswersOnOneSubject)
        {
            return Set(Open(filled, about));
        }

        if (written != null && !_asked.Contains(Asking.Same(written)))
        {
            return Set(new Put(PutKind.Written, written, about, Follows: follows), isSameSubject: true);
        }

        // The follow-ups come round again once all have been asked
        var own = Ready.FollowUps(tongue);
        var ready = own.FirstOrDefault(q => !_asked.Contains(Asking.Same(q)));

        if (ready == null)
        {
            foreach (var question in own)
            {
                _asked.Remove(Asking.Same(question));
            }

            ready = own[0];
        }

        return Set(new Put(PutKind.FollowUp, ready, about), isSameSubject: true);
    }

    /// <summary>
    /// The chapter with the fewest sentences whose opener has not been asked, in the order of a life. When every chapter has been opened,
    /// the interviewer asks for more of each in the same way, and then goes round those again.
    /// </summary>
    private Put Open(IReadOnlyDictionary<Chapter, int> filled, Chapter? notThis)
    {
        Chapter? Pick(Func<Chapter, string> question, bool withOther) => Chapters.All
            .Where(c => (withOther || c != Chapter.Other) && c != notThis && !_asked.Contains(Asking.Same(question(c))))
            .OrderBy(c => filled.GetValueOrDefault(c))
            .ThenBy(c => (int)c)
            .Cast<Chapter?>()
            .FirstOrDefault();

        if (Pick(c => Ready.Opener(c, tongue), withOther: false) is { } fresh)
        {
            return new Put(PutKind.Opener, Ready.Opener(fresh, tongue), fresh);
        }

        if (Pick(c => Ready.More(c, tongue), withOther: true) is not { } again)
        {
            foreach (var chapter in Chapters.All)
            {
                _asked.Remove(Asking.Same(Ready.More(chapter, tongue)));
            }

            again = Pick(c => Ready.More(c, tongue), withOther: true) ?? Chapter.Other;
        }

        return new Put(PutKind.Opener, Ready.More(again, tongue), again);
    }

    private Put Set(Put put, bool isSameSubject = false)
    {
        if (!isSameSubject)
        {
            _answers = 0;
        }

        _asked.Add(Asking.Same(put.Text));
        _typed.Clear();
        Number++;
        Now = put;
        return put;
    }
}

/// <summary>What a press was made for. A press that arrives when the page it was made on shows something else is not acted on.</summary>
/// <param name="Book">Changes when the person's data is deleted.</param>
/// <param name="Sitting">The id of the sitting, or nothing between sittings.</param>
public readonly record struct Moment(int Book, string Sitting)
{
    public bool IsStill(Moment now) => Book == now.Book && string.Equals(Sitting, now.Sitting, StringComparison.Ordinal);
}
