/// <summary>
/// Everyday English words. A word with a capital at the start of a sentence is taken for a name unless it is in the passages or here,
/// so a host can open with "Meanwhile" and can't open with "Goldman". A name that is also an everyday word ("Young", "Price") passes there.
/// Whoever finds good openings refused adds the word here.
/// </summary>
public static class Ordinary
{
    private const string List = """
        a about above across act action active actual actually add again against age ago agree ahead aim all allow almost alone along already also although always am among amount an and angle
        another answer any anybody anyone anything anyway apart apparently area argue around as aside ask assume at average away back bad balance base basic be bear because become before begin
        behind being believe below beside besides best better between beyond big bigger biggest bit board both bottom break brief briefly bring broad broadly build burden business but buy by
        call can care careful carefully carry case catch cause caution central certain certainly chance change charge cheap check choice choose claim clear clearly close closely come common
        company compare compared comparison complete completely concern condition consider contrast control cost costs could count couple course cover credit crucial crucially curious current
        currently cut data date day deal debt decide decision deep demand depend describe despite detail did difference different difficult direct directly do document does doing done doubt
        down draw drive drop due during each earlier early earn easy effect either else elsewhere end enough entire entirely equal equally especially essentially even evenly eventually ever
        every everybody everyone everything evidence exactly example except expect expensive explain extra fact fail fair fairly fall far fast faster few fewer figure final finally find fine
        finish first five fix flat focus follow for forget form former fortunately forward four frankly free from front full fully fund further future gain gap general generally get give given
        go goal goes going gone good got great group grow growth guess had half hand hang happen hard hardly has have having he hear heavy held help hence her here hers herself high higher
        highest him himself his history hmm hold honestly hope how however huge idea if imagine importantly impossible improve in include increase indeed instead interesting interestingly into
        is issue it item its itself job join just keep key kind know known lack large largely larger largest last late lately later latest lead learn least leave left less let level life like
        likely limit line list listen little live long longer look lose loss lot low lower lowest luckily main mainly major make making man management many margin market matter maybe me mean
        meaning meanwhile measure meet mention mere merely middle might mind minor miss model moment money month more moreover most mostly move much must my myself name namely naturally near
        nearly necessarily need neither net never nevertheless new next nice no nobody none nor normal normally not notably note nothing notice now nowhere number numbers obvious obviously odd
        oddly of off offer often oh okay old on once one only onto open opposite or order ordinary other others otherwise ought our ours ourselves out outside over overall own page paper part
        partly past pause pay people per perhaps period person picture piece place plain plainly plan plus point policy possible possibly practice precisely present press pressure pretty
        previously price probably problem process profit promise proof proper properly prove provide pull pure purely push put question quick quickly quite raise range rate rather reach read
        ready real really reason reasonable recent recently record reduce regardless remain remember remind repeat reply report require rest result return revenue review right rise risk role
        room rough roughly round rule run sadly safe sale sales same save say scale second section see seem seen sell send sense separate serious seriously service set seven several shall
        share sharp she short shortly should show side sign significant similar similarly simple simply since single six size slight slightly slow slowly small smaller smallest so some somebody
        somehow someone something sometimes somewhat somewhere soon sorry sort sound speak specific specifically spend staff stand start state stay step still stop story straight strange
        strangely strictly strong stronger structure subject such sudden suddenly suggest sum summary support suppose sure surely surprise surprisingly system take talk target tell ten term
        text than thank thanks that the their theirs them themselves then there therefore these they thing think third this those though thought three through throughout thus tight time
        to today together told tomorrow too top total touch toward towards track trade true truly trust truth try turn twice two type typical typically ultimately under underneath understand
        understood unfortunately unless unlike unlikely until unusual unusually up upon us use used useful usual usually value various version very view volume wait want warn was watch way we
        weak week well were what whatever when whenever where whereas wherever whether which whichever while who whoever whole whom whose why wide widely will willing win wish with within
        without wonder word work world worse worst worth would write wrong yeah year yes yesterday yet you young your yours yourself yourselves zero
        able absolutely accept borrow lend owe are been hello hi goodbye bye please alright anyhow admittedly arguably basically broadly clearly conversely crucially evidently incidentally instead likewise nonetheless presumably put simply secondly thirdly firstly lastly additionally consequently accordingly alternatively afterwards beforehand nowadays everywhere anywhere access accord account achieve address admit adopt advance advantage affect afford agreement air alternative analysis announce annual appear apply approach
        approve argument arrive article aspect assess asset attempt attention available avoid aware basis bearing benefit bigger blame bold bottom bound budget capacity capital catch
        category centre challenge chapter choice circumstance clause client closing collect combine comment commit competition complex component conclusion confirm connect consequence
        contain content context continue contract contribute copy core correct create critical customer damage danger decline decrease define degree deliver delay delivery department design
        detail develop development difficulty discuss discussion distribute divide double draft driver earning economy edge effort element emerge employ employee enable encourage ending
        ensure enter environment equivalent error establish estimate event evolve exact examine exceed exception exchange exclude exist expand expense experience expert express extend extent
        external factor failure familiar feature fee feel field fill finance financial finding firm fit flow force forecast formal frame function gather generate guide handle happy headline
        heading health helpful highlight honest hour human identify ignore impact imply important impose impressive incident income indicate individual industry inform information initial
        input insist instance intend interest internal introduce invest investment involve judge justify knowledge label language launch law layer legal length lesson letter light link local
        logic maintain manage manner material maximum medium member memory message method minimum mix modest monitor natural nature necessary negative network notable notion object objective
        obligation observe obtain occur operate operation opinion opportunity option origin original outcome outline output owner pace package pain parallel particular partner pattern percent
        perform performance permit phase physical positive potential power practical prefer prepare prevent previous primary principle prior private procedure produce product production
        programme progress project proportion proposal propose prospect protect public publish purchase purpose quality quantity quarter quote rare reaction reader reading reality realise
        realize receive recognise recognize recommend recover refer reflect refuse regard region regular reject relate relation relative release relevant rely remove replace represent request
        research resource respect respond response responsibility restrict retain reveal reverse reward schedule scope score search secure seek select sensible sentence sequence series
        settle shape shift signal situation skill solution solve source space special spot spread stable stage standard statement status stock strategy strength stress strict study style
        succeed success sufficient supply surface survey switch table task team technical technology tend test theory threat title tone tool topic tough trend trouble unclear unit update
        upper urgent user valid vary vast warning weight welcome wider worry writer writing
        """;

    private static readonly HashSet<string> Words = new(List.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries), StringComparer.Ordinal);

    /// <param name="word">In lower case, without "'s".</param>
    public static bool Is(string word)
    {
        if (word.Contains('-'))
        {
            return word.Split('-', StringSplitOptions.RemoveEmptyEntries).All(Is);
        }

        var plain = word;
        var apostrophe = plain.IndexOf('\'');

        if (apostrophe > 0)
        {
            // "don't", "they're", "we've", "let's"
            plain = plain.EndsWith("n't", StringComparison.Ordinal) ? plain[..^3] : plain[..apostrophe];

            if (plain is "ca" or "wo" or "sha")
            {
                return true;
            }
        }

        return plain.Length == 0 || Words.Contains(plain) || Stems(plain).Any(s => s.Length >= 3 && Words.Contains(s));
    }

    /// <summary>What a word may be a form of: "costs" of "cost", "rising" of "rise", "stopped" of "stop", "happily" of "happy".</summary>
    private static IEnumerable<string> Stems(string word)
    {
        foreach (var (ending, instead) in Endings)
        {
            if (word.Length > ending.Length + 1 && word.EndsWith(ending, StringComparison.Ordinal))
            {
                var stem = word[..^ending.Length];
                yield return stem + instead;

                // "stopped", "running", "bigger"
                if (instead.Length == 0 && stem.Length >= 3 && stem[^1] == stem[^2])
                {
                    yield return stem[..^1];
                }
            }
        }
    }

    private static readonly (string Ending, string Instead)[] Endings =
    [
        ("ies", "y"), ("es", ""), ("s", ""), ("ied", "y"), ("ed", ""), ("ed", "e"), ("ing", ""), ("ing", "e"), ("ily", "y"), ("ally", ""), ("ly", ""),
        ("ier", "y"), ("iest", "y"), ("er", ""), ("er", "e"), ("est", ""), ("est", "e"), ("ness", ""), ("ment", ""), ("ful", ""), ("less", ""),
    ];
}
