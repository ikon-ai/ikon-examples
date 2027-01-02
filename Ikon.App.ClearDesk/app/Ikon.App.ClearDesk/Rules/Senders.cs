/// <summary>Who the person deals with, as far as the mailbox shows it.</summary>
/// <param name="Domains">Their own domains, those they have written to, and those that several messages come from.</param>
/// <param name="Names">People who write from those domains under a name of their own: the name as it is compared, and the domain it is known at.</param>
public sealed record Familiar(IReadOnlySet<string> Domains, IReadOnlyDictionary<string, string> Names)
{
    /// <summary>Whether mail from a domain is mail from somebody the person deals with. A part of a known domain ("wms.tessaly.example") is.</summary>
    public bool Has(string domain)
    {
        for (var at = 0; at >= 0 && domain.IndexOf('.', at) >= 0; at = domain.IndexOf('.', at) + 1)
        {
            if (Domains.Contains(domain[at..]))
            {
                return true;
            }
        }

        return false;
    }

    public static implicit operator Familiar(HashSet<string> domains) => new(domains, new Dictionary<string, string>());
}

/// <summary>Who a message really comes from. A display name is whatever its sender typed, so the app shows the address beside it, and code flags an address that is made to look like one the person knows.
/// A flag is raised on a strong sign only, it names the sign, and the person can lift it.</summary>
public static class Senders
{
    /// <summary>A domain counts as known when this many messages of the mailbox come from it.</summary>
    public const int KnownFrom = 3;

    // Letters and figures that are drawn alike. Each is folded to one of them before two domains are compared
    private static readonly Dictionary<char, char> Alike = new()
    {
        ['0'] = 'o', ['1'] = 'l', ['i'] = 'l', ['5'] = 's', ['3'] = 'e', ['8'] = 'b',
        ['\u0430'] = 'a', ['\u0435'] = 'e', ['\u043E'] = 'o', ['\u0440'] = 'p', ['\u0441'] = 'c', ['\u0445'] = 'x', ['\u0443'] = 'y', ['\u0456'] = 'l', ['\u0455'] = 's', ['\u0501'] = 'd', ['\u04BB'] = 'h',
        ['\u03BF'] = 'o', ['\u03B1'] = 'a', ['\u03C1'] = 'p', ['\u03BD'] = 'v', ['\u0131'] = 'l',
    };

    // Mail services that everybody knows. Each is a real one, so "mail.com" is no look-alike of "gmail.com"
    private static readonly HashSet<string> MailServices = new(StringComparer.Ordinal)
    {
        "gmail.com", "googlemail.com", "outlook.com", "hotmail.com", "live.com", "msn.com", "yahoo.com", "ymail.com", "mail.com", "icloud.com", "me.com", "mac.com", "gmx.com", "gmx.de", "gmx.net", "web.de", "proton.me",
        "protonmail.com", "pm.me", "aol.com", "zoho.com", "fastmail.com", "hey.com", "yandex.com", "mail.ru", "t-online.de", "orange.fr", "free.fr", "telia.com", "kolumbus.fi", "luukku.com",
    };

    // Names that many senders go by. A second "Customer Service" at another company is no impostor
    private static readonly HashSet<string> Roles = new(StringComparer.Ordinal)
    {
        "customer", "service", "services", "support", "team", "accounts", "account", "sales", "info", "billing", "office", "desk", "help", "admin", "notifications", "news", "newsletter", "department", "group", "finance",
        "payable", "receivable", "people", "hr", "it", "operations", "tracking", "dispatch", "orders", "order", "reception", "mail", "no", "reply", "noreply", "the",
    };

    private static readonly System.Globalization.IdnMapping Idn = new();

    /// <summary>Whether a word of a display name is one that many senders go by ("Support", "Team", "Accounts"), and so names nobody.</summary>
    public static bool IsRole(string word) => Roles.Contains(word.ToLowerInvariant());

    /// <summary>The same address, whatever follows a plus sign in it.</summary>
    public static bool IsSame(string email, string other)
    {
        static string Bare(string e) => e.IndexOf('+') is > 0 and var plus && e.IndexOf('@') is var at && at > plus ? e[..plus] + e[at..] : e;
        return email.Length > 0 && string.Equals(Bare(email), Bare(other), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Whether a message is the owner's own: it names one of their addresses as its sender, it did not come in from another server, and no program sent it as an automatic reply.
    /// Anybody can write the owner's address into a From header, so that alone makes no message theirs.</summary>
    public static bool IsOwn(Message message, Owner me) => me.Is(message.From.Email) && !message.IsArrived && !message.IsAutoReply;

    /// <summary>Whether a message claims the owner's address as its sender and came in from outside.</summary>
    public static bool IsForged(Message message, Owner me) => me.Is(message.From.Email) && message.IsArrived;

    /// <summary>A display name as names are compared: its letters and figures in small letters, each gap one space, and letters of another width as the plain ones.</summary>
    public static string NameKey(string name) => string.Join(' ', Words.Of(Words.Fold(name)));

    /// <summary>Who the person deals with: their own domains, those they have written to, and those that several messages of the mailbox come from.</summary>
    public static Familiar Known(IReadOnlyList<Message> messages, Owner me)
    {
        var known = new HashSet<string>(StringComparer.Ordinal);
        known.UnionWith(me.Emails.Select(e => new Address("", e).Domain).Where(d => d.Length > 0));

        foreach (var message in messages.Where(m => IsOwn(m, me)))
        {
            known.UnionWith(message.To.Concat(message.Cc).Select(a => a.Domain).Where(d => d.Length > 0));
        }

        // Sending several messages does not make a look-alike known: a domain that is drawn like one the person owns or has written to stays a stranger
        List<string> sure = [.. known];
        var often = messages.Where(m => m.From.Domain.Length > 0 && !IsForged(m, me)).GroupBy(m => m.From.Domain, StringComparer.Ordinal)
            .Where(g => g.Count() >= KnownFrom && !sure.Any(real => IsLike(g.Key, real)))
            .Select(g => (Domain: g.Key, Count: g.Count(), First: g.Min(m => m.Date ?? DateTimeOffset.MaxValue)))
            .OrderByDescending(g => g.Count).ThenBy(g => g.First).ToList();

        // Of two such domains that are drawn alike, the one with more mail, or the earlier one, is the one the person deals with. The other is its look-alike
        foreach (var domain in often.Where(d => !often.TakeWhile(o => o != d).Any(o => known.Contains(o.Domain) && IsLike(d.Domain, o.Domain))))
        {
            known.Add(domain.Domain);
        }

        var familiar = new Familiar(known, new Dictionary<string, string>());
        var names = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var message in messages.Where(m => m.From.Domain.Length > 0 && !me.Is(m.From.Email) && familiar.Has(m.From.Domain)))
        {
            if (PersonKey(message.From) is { } key)
            {
                names.TryAdd(key, message.From.Domain);
            }
        }

        return new Familiar(known, names);
    }

    // The name of a sender when it is a person's own: two or three words, none of them a role, and one of them part of the address ("Jonas Kessler" at jonas.kessler@)
    private static string? PersonKey(Address from)
    {
        var words = NameKey(from.Name).Split(' ', StringSplitOptions.RemoveEmptyEntries);

        if (words.Length is < 2 or > 3 || words.Any(w => Roles.Contains(w) || !w.All(char.IsLetter)))
        {
            return null;
        }

        var local = from.Email.Split('@')[0];
        return words.Any(w => w.Length >= 3 && local.Contains(w, StringComparison.OrdinalIgnoreCase)) ? string.Join(' ', words) : null;
    }

    /// <summary>A domain as it looks: "rn" is "m", "vv" is "w", a zero is an "o", a Cyrillic "а" is a Latin "a", an "ä" is an "a", and hyphens are not seen.</summary>
    public static string Skeleton(string domain)
    {
        var folded = new StringBuilder(domain.Length);

        foreach (var c in Unicode(domain).ToLowerInvariant().Normalize(NormalizationForm.FormD))
        {
            if (c != '-' && char.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark)
            {
                folded.Append(Alike.GetValueOrDefault(c, c));
            }
        }

        return folded.Replace("rn", "m").Replace("vv", "w").Replace("cl", "d").ToString();
    }

    // A domain with its "xn--" parts as the letters they stand for. Null when a part can't be read as letters at all
    private static string? Decoded(string domain)
    {
        if (!domain.Contains("xn--", StringComparison.Ordinal))
        {
            return domain;
        }

        try
        {
            return Idn.GetUnicode(domain);
        }
        catch (ArgumentException)
        {
            // No honest name is written like this
            return null;
        }
    }

    private static string Unicode(string domain) => Decoded(domain) ?? domain;

    // A domain with letters that are drawn like Latin ones and are not, or with two alphabets in one of its parts. A German or Finnish name with an "ä" in it is neither
    private static bool IsOtherAlphabet(string domain)
    {
        if (Decoded(domain) is not { } letters)
        {
            return true;
        }

        foreach (var label in letters.Split('.'))
        {
            var (latin, other) = (false, false);

            foreach (var c in label)
            {
                if (c > 127 && Alike.ContainsKey(c))
                {
                    return true;
                }

                latin |= c is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z') or (>= '\u00C0' and <= '\u024F');
                other |= c > '\u024F' && char.IsLetter(c);
            }

            if (latin && other)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Why a message's sender is not who they seem to be, or null. The reason names only what the headers hold. Every reason here is a strong sign: what is merely unusual is a caution in <see cref="Facts"/>.</summary>
    public static string? Suspicion(Message message, Familiar known)
    {
        var domain = message.From.Domain;

        if (domain.Length == 0)
        {
            return null;
        }

        var isKnown = known.Has(domain);

        if (!isKnown && !MailServices.Contains(domain))
        {
            if (IsOtherAlphabet(domain))
            {
                return "The sender\u2019s address has letters from another alphabet that look like ordinary ones";
            }

            foreach (var real in known.Domains.Where(k => k.Length <= 100).Take(300))
            {
                if (IsLike(domain, real))
                {
                    return $"The sender\u2019s address ends in {domain}, which looks like {real} but is another domain";
                }

                // "kessler-reefer.example.pay-secure.example". A country's ending after the real name ("yahoo.com.br") is the same company
                var after = domain.IndexOf(real + ".", StringComparison.Ordinal) is >= 0 and var begins && (begins == 0 || domain[begins - 1] == '.') ? domain[(begins + real.Length + 1)..] : "";

                if (after.Length > 2)
                {
                    return $"The sender\u2019s address begins like {real} and ends in another domain";
                }
            }
        }

        // A display name that shows an address other than the real one. A wide "\uFF20" is an "@" to the eye
        var name = message.From.Name.Normalize(NormalizationForm.FormKC);

        if (name.IndexOf('@') is > 0 and var at)
        {
            var end = at + 1;

            while (end < name.Length && (char.IsLetterOrDigit(name[end]) || name[end] is '.' or '-'))
            {
                end++;
            }

            var shown = name[(at + 1)..end].TrimEnd('.').ToLowerInvariant();

            if (shown.Contains('.') && shown != domain)
            {
                return $"The sender\u2019s name shows an address at {shown}, and the mail comes from {domain}";
            }
        }

        if (!isKnown && PersonKey(message.From with { Email = string.Join('.', NameKey(message.From.Name).Split(' ')) + "@" }) is { } key && known.Names.TryGetValue(key, out var home) && home != domain)
        {
            return $"The sender\u2019s name is that of somebody at {home}, and this mail comes from {domain}";
        }

        if (!isKnown && message.Links.FirstOrDefault(l => l.IsDisguised) is { } link)
        {
            return $"A link shows {Words.Line(link.Shown, 60)} and leads to {link.Host}";
        }

        return null;
    }

    /// <summary>What is unusual about a message without being a sign of a false sender, as sentences for the person, or nothing. These stop nothing: the page shows them above the conversation.</summary>
    public static IEnumerable<string> Cautions(Message message, Familiar known, Owner me)
    {
        var domain = message.From.Domain;

        if (IsForged(message, me))
        {
            yield return "A message names your own address as its sender and came in from outside, so it is not counted as yours.";
        }
        else if (me.Name.Length > 0 && !me.Is(message.From.Email) && NameKey(message.From.Name) is { Length: > 0 } theirs && theirs == NameKey(me.Name))
        {
            yield return "A sender uses your name, from an address that is not one of yours.";
        }

        if (known.Has(domain) && message.Links.FirstOrDefault(l => l.IsDisguised) is { } link)
        {
            yield return $"A link shows {Words.Line(link.Shown, 60)} and leads to {link.Host}.";
        }

        if (!message.IsBulk && message.ReplyTo is { Domain.Length: > 0 } reply && reply.Domain != domain && !known.Has(reply.Domain))
        {
            yield return $"A reply written in a mail program would go to {reply.Domain}, not to the sender\u2019s {domain}. The draft here goes to the sender.";
        }

        if (message.IsMixed)
        {
            yield return "A message holds a second text that mail programs don\u2019t show. Clear Desk read the one that they show.";
        }
    }

    /// <summary>Whether a domain is another one than the real one and is made to look like it: drawn like it, one letter from it, the same name with another ending, or the real name with a word hung on.
    /// A well-known mail service is itself, and so is the same name in another country ("kone.fr" beside "kone.fi").</summary>
    public static bool IsLike(string domain, string real)
    {
        if (domain == real || MailServices.Contains(domain))
        {
            return false;
        }

        if (Skeleton(domain) == Skeleton(real))
        {
            return true;
        }

        var ((name, ending), (realName, realEnding)) = (Split(domain), Split(real));
        var (drawn, realDrawn) = (Skeleton(name), Skeleton(realName));

        if (drawn == realDrawn)
        {
            // The same name under another ending. Two country endings ("dhl.dk" beside "dhl.de"), and a country's form of the same ending ("yahoo.com.br" beside "yahoo.com"),
            // are two branches of one company more often than a trick. "tessaly.co" beside "tessaly.com" is not: there the country's ending is the trick
            var isCountries = ending.Length == 2 && realEnding.Length == 2;
            var isBranch = (ending.Length == realEnding.Length + 3 && ending.StartsWith(realEnding + ".", StringComparison.Ordinal)) || (realEnding.Length == ending.Length + 3 && realEnding.StartsWith(ending + ".", StringComparison.Ordinal));
            return !(isCountries || isBranch);
        }

        if (Math.Min(name.Length, realName.Length) >= 5 && IsOneEditApart(name, realName))
        {
            return true;
        }

        if (name == realName && Math.Min(ending.Length, realEnding.Length) >= 5 && IsOneEditApart(ending, realEnding))
        {
            return true;
        }

        return realName.Length >= 5 && (name.StartsWith(realName + "-", StringComparison.Ordinal) || name.EndsWith("-" + realName, StringComparison.Ordinal));
    }

    // "shop.acme.co.uk" is the name "acme" with the ending "co.uk"
    private static (string Name, string Ending) Split(string domain)
    {
        var site = Html.Site(domain);
        var dot = site.IndexOf('.');
        return dot < 0 ? (site, "") : (site[..dot], site[(dot + 1)..]);
    }

    // One letter changed, added or left out, or two neighbours that changed places
    private static bool IsOneEditApart(string a, string b)
    {
        if (a == b || Math.Abs(a.Length - b.Length) > 1)
        {
            return false;
        }

        if (a.Length == b.Length)
        {
            var first = 0;

            while (a[first] == b[first])
            {
                first++;
            }

            if (first + 1 < a.Length && a[first] == b[first + 1] && a[first + 1] == b[first] && a.AsSpan(first + 2).SequenceEqual(b.AsSpan(first + 2)))
            {
                return true;
            }
        }

        var (shorter, longer) = a.Length <= b.Length ? (a, b) : (b, a);
        var (i, j, edits) = (0, 0, 0);

        while (i < shorter.Length && j < longer.Length)
        {
            if (shorter[i] == longer[j])
            {
                i++;
                j++;
                continue;
            }

            if (++edits > 1)
            {
                return false;
            }

            if (shorter.Length == longer.Length)
            {
                i++;
            }

            j++;
        }

        return true;
    }
}
