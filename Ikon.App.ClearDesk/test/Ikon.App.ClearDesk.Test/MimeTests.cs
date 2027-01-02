public class MimeTests
{
    private static Message One(string headers, string body) => Mime.Read([Some.Eml(headers, body)]).Messages[0];

    [Fact]
    public void TheSampleMailboxIsReadWhole()
    {
        var box = Some.Sample();

        Assert.Equal(48, box.Messages.Count);
        Assert.Empty(box.Skipped);
        Assert.False(box.IsCut);
        Assert.All(box.Messages, m => Assert.NotNull(m.Date));
        Assert.All(box.Messages, m => Assert.Contains("@", m.From.Email, StringComparison.Ordinal));
    }

    [Fact]
    public void ABodyIsDecodedFromHowItWasSent()
    {
        Assert.Equal("It was at 9.4 \u00B0C for 47 minutes.", One("Content-Type: text/plain; charset=utf-8\nContent-Transfer-Encoding: quoted-printable", "It was at 9.4 =C2=B0C for 47 min=\nutes.").Text);
        Assert.Equal("Gr\u00FC\u00DFe", One("Content-Type: text/plain; charset=iso-8859-1\nContent-Transfer-Encoding: base64", Convert.ToBase64String(Encoding.Latin1.GetBytes("Gr\u00FC\u00DFe"))).Text);
        Assert.Equal("Caf\u00E9 at 10:00", One("Subject: x", "Caf\u00E9 at 10:00").Text);
    }

    [Fact]
    public void AHeaderIsDecodedAndUnfolded()
    {
        var message = One("Subject: =?utf-8?B?UHLDvGZ1bmc=?= =?utf-8?Q?_am_Montag?=\n and more\nCc: \"Reid, Callum\" <Callum.Reid@Dunmore-Estates.example>, plain@x.example (a comment)", "Hello");

        // The first Subject header counts, and that is the helper's own
        Assert.Equal("Test", message.Subject);

        // A value that goes on in the next line, in two encoded words, is one name
        Assert.Equal("Pr\u00FCfung am Montag", One("Reply-To: =?utf-8?B?UHLDvGZ1bmc=?=\n =?utf-8?Q?_am_Montag?= <pruefung@x.example>", "Hello").ReplyTo?.Name);
        Assert.Equal("Pr\u00FCfung am Montag", Mime.DecodeWords("=?utf-8?B?UHLDvGZ1bmc=?= =?utf-8?Q?_am_Montag?="));
        Assert.Equal([new Address("Reid, Callum", "callum.reid@dunmore-estates.example"), new Address("", "plain@x.example")], message.Cc);
    }

    [Theory]
    [InlineData("Thu, 5 Nov 2026 09:14:02 +0200", "2026-11-05T07:14:02Z")]
    [InlineData("5 Nov 2026 09:14 -0500", "2026-11-05T14:14:00Z")]
    [InlineData("Thu, 05 Nov 26 09:14:02 GMT (UTC)", "2026-11-05T09:14:02Z")]
    public void ADateHeaderIsRead(string header, string expected)
    {
        Assert.Equal(DateTimeOffset.Parse(expected, CultureInfo.InvariantCulture), Mime.Date(header));
    }

    [Theory]
    [InlineData("")]
    [InlineData("yesterday afternoon")]
    [InlineData("Thu, 45 Nov 2026 09:14:02 +0200")]
    [InlineData("Thu, 5 Nov 99999 09:14:02 +0200")]
    public void WhatIsNoDateIsNone(string header)
    {
        Assert.Null(Mime.Date(header));
    }

    [Fact]
    public void AnAttachmentIsNamedAndNeverOpened()
    {
        var body = "--b\nContent-Type: text/plain\n\nSee attached.\n--b\nContent-Type: application/pdf; name=\"invoice.pdf\"\nContent-Disposition: attachment; filename=\"invoice.pdf\"\nContent-Transfer-Encoding: base64\n\n" + new string('A', 4000) + "\n--b--\n";
        var message = One("Content-Type: multipart/mixed; boundary=\"b\"", body);

        Assert.Equal("See attached.", message.Text);
        var attachment = Assert.Single(message.Attachments);
        Assert.Equal(("invoice.pdf", "application/pdf"), (attachment.Name, attachment.Kind));
        Assert.InRange(attachment.Bytes, 2900, 3100);
    }

    [Fact]
    public void HtmlBecomesWordsAndALinkBecomesTheSiteItLeadsTo()
    {
        var html = "<html><head><style>p{color:red}</style><script>alert('x')</script></head><body><p>Open the portal: <a href=\"https://kessler-reefer.example.pay-secure.example/portal\">kessler-reefer.example/portal</a></p><img src=\"https://tracker.example/pixel.gif\"><p>Thanks &amp; regards</p></body></html>";
        var message = One("Content-Type: text/html; charset=utf-8", html);

        Assert.Contains("[link to kessler-reefer.example.pay-secure.example]", message.Text, StringComparison.Ordinal);
        Assert.Contains("Thanks & regards", message.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("alert", message.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("color", message.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("tracker", message.Text, StringComparison.Ordinal);
        var link = Assert.Single(message.Links);
        Assert.True(link.IsDisguised);
    }

    [Theory]
    [InlineData("https://paypal.example@evil.example/login", "evil.example")]
    [InlineData("HTTPS://Shop.Example:8443/a?b", "shop.example")]
    [InlineData("mailto:a@b.example", "")]
    [InlineData("javascript:alert(1)", "")]
    public void TheSiteOfALinkIsWhereItReallyLeads(string address, string host)
    {
        Assert.Equal(host, Html.Host(address));
    }

    [Fact]
    public void ALinkThatShowsItsOwnSiteIsNotDisguised()
    {
        var message = One("Content-Type: text/html", "<a href=\"https://www.frostline.example/black-week\">frostline.example</a> and <a href=\"https://frostline.example/x\">See the bundles</a>");

        Assert.Equal(2, message.Links.Count);
        Assert.All(message.Links, l => Assert.False(l.IsDisguised));
    }

    [Fact]
    public void AnMboxIsCutIntoItsMessagesAndABodyLineIsNotTakenForOne()
    {
        var mbox = "From a@x.example Thu Nov  5 09:14:02 2026\nFrom: a@x.example\nSubject: One\n\nFirst.\n\n>From here on it is fine.\n\nFrom the start we agreed.\n\nFrom b@x.example Fri Nov  6 10:00:00 2026\nFrom: b@x.example\nSubject: Two\n\nSecond.\n";
        var box = Mime.Read([Encoding.UTF8.GetBytes(mbox)]);

        Assert.Equal(["One", "Two"], box.Messages.Select(m => m.Subject));
        Assert.Contains("From here on it is fine.", box.Messages[0].Text, StringComparison.Ordinal);
        Assert.Contains("From the start we agreed.", box.Messages[0].Text, StringComparison.Ordinal);
    }

    [Fact]
    public void PastedMessagesAreCutAtLinesOfDashes()
    {
        var box = Mime.Pasted("From: Priya Nair <priya.nair@marlow-finch.example>\nSubject: Interview\nDate: Tue, 10 Nov 2026 11:30:00 +0100\n\nWhich of the two works for you?\n-----\nJust words, with no headers at all.\n");

        Assert.Equal(2, box.Messages.Count);
        Assert.Equal("priya.nair@marlow-finch.example", box.Messages[0].From.Email);
        Assert.Equal("Which of the two works for you?", box.Messages[0].Text);
        Assert.Equal("Just words, with no headers at all.", box.Messages[1].Text);
    }

    // What follows are files made to keep a server busy or to fill its memory. Each is read once and stopped at a limit

    [Fact]
    public void AMessageWithPartsNestedTooDeepIsLeftOutAndCounted()
    {
        var limits = MailLimits.Usual;
        var body = new StringBuilder();

        for (var depth = 0; depth < limits.Depth + 3; depth++)
        {
            body.Append($"--b{depth}\nContent-Type: multipart/mixed; boundary=\"b{depth + 1}\"\n\n");
        }

        body.Append("deep\n");
        var files = new List<byte[]> { Some.Eml("Content-Type: multipart/mixed; boundary=\"b0\"", body.ToString()), Some.Eml("Subject: fine", "A plain one.") };
        var box = Mime.Read(files, limits);

        Assert.Single(box.Messages);
        Assert.Equal(1, box.Skipped["parts nested too deep"]);
    }

    [Fact]
    public void AMessageWithTooManyPartsIsLeftOutAndCounted()
    {
        var body = string.Concat(Enumerable.Repeat("--b\nContent-Type: text/plain\n\nx\n", MailLimits.Usual.Parts + 20)) + "--b--\n";
        var box = Mime.Read([Some.Eml("Content-Type: multipart/mixed; boundary=\"b\"", body), Some.Eml("Subject: fine", "A plain one.")]);

        Assert.Single(box.Messages);
        Assert.Equal(1, box.Skipped["too many parts"]);
    }

    [Fact]
    public void HeadersLongerThanHeadersMayBeAreLeftOut()
    {
        var headers = string.Join('\n', Enumerable.Range(0, 3000).Select(i => $"X-Pad-{i}: {new string('p', 40)}"));
        var box = Mime.Read([Some.Eml(headers, "Hidden under a mountain of headers."), Some.Eml("Subject: fine", "A plain one.")]);

        Assert.Single(box.Messages);
        Assert.Equal(1, box.Skipped["headers too long"]);
    }

    [Fact]
    public void OfOneHeaderOnlySoMuchIsRead()
    {
        var limits = MailLimits.Usual;
        var many = string.Join(", ", Enumerable.Range(0, 500).Select(i => $"person{i}@x.example"));
        var message = One($"Cc: {many}\nReferences: {string.Join(' ', Enumerable.Range(0, 1500).Select(i => $"<ref{i}@x.example>"))}", "Hello");

        Assert.InRange(message.Cc.Count, 1, limits.Addresses);
        Assert.InRange(message.Refs.Count, 1, limits.Refs);

        // Of a list of references the newest are the ones that are kept
        Assert.Equal("ref1499@x.example", message.Refs[0]);
    }

    [Fact]
    public void ABodyIsDecodedOnlyUpToItsLimit()
    {
        var limits = new MailLimits(TextBytes: 5000, TextChars: 2000);
        var message = Mime.Read([Some.Eml("Content-Type: text/plain\nContent-Transfer-Encoding: base64", Convert.ToBase64String(Encoding.UTF8.GetBytes(string.Concat(Enumerable.Repeat("word ", 40_000)))))], limits).Messages[0];

        Assert.True(message.IsCut);
        Assert.InRange(message.Text.Length, 1000, 2000);
    }

    [Fact]
    public void AMailboxOverTheSizeLimitIsRefusedBeforeItIsRead()
    {
        var problem = Assert.Throws<MailException>(() => Mime.Read([new byte[3000]], new MailLimits(Bytes: 2000)));

        // The reason names the limit, and the file was not read: no word of a message can be in it
        Assert.Contains("larger than", problem.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void MoreMessagesThanAreReadAreLeftOutAndThePageIsTold()
    {
        var mbox = string.Concat(Enumerable.Range(0, 30).Select(i => $"From a@x.example Thu Nov  5 09:14:02 2026\nFrom: a@x.example\nSubject: Number {i}\n\nText {i}.\n\n"));
        var box = Mime.Read([Encoding.UTF8.GetBytes(mbox)], new MailLimits(Messages: 10));

        Assert.Equal(10, box.Messages.Count);
        Assert.True(box.IsCut);
    }

    [Fact]
    public void AFileOfBrokenMarkupAndWordsIsReadInTimeThatGrowsWithItsLength()
    {
        // Each of these makes a step that looks to the end of the text again for every mark do a hundred thousand times the work. The last five have marks that end, so the reading goes past the first of them
        var files = new List<byte[]>
        {
            Some.Eml("Content-Type: text/html", string.Concat(Enumerable.Repeat("<b x='>", 40_000))),
            Some.Eml("Content-Type: text/html", string.Concat(Enumerable.Repeat("<b x=\"y>z", 40_000))),
            Some.Eml("Content-Type: text/html", string.Concat(Enumerable.Repeat("<!-- x ", 40_000)) + "-->"),
            Some.Eml("Content-Type: text/html", string.Concat(Enumerable.Repeat("<div style=\"display:none\">", 10_000)) + "hidden"),
            Some.Eml("Content-Type: text/html", string.Concat(Enumerable.Repeat("<td>1</td>", 30_000))),
            Some.Eml("Content-Type: text/html", string.Concat(Enumerable.Repeat("<", 400_000))),
            Some.Eml("Content-Type: text/html", string.Concat(Enumerable.Repeat("<script>", 60_000))),
            Some.Eml("Content-Type: text/html", string.Concat(Enumerable.Repeat("<a href=", 60_000))),
            Some.Eml("Content-Type: text/html", string.Concat(Enumerable.Repeat("&amp", 120_000))),
            Some.Eml("Subject: " + string.Concat(Enumerable.Repeat("=?", 30_000)), "x"),
            Some.Eml("Content-Type: text/plain", string.Concat(Enumerable.Repeat("On Monday someone\n", 30_000))),
            Some.Eml("Content-Type: text/plain", string.Concat(Enumerable.Repeat("> quoted\nwrote:\n", 30_000))),
            Some.Eml("To: " + string.Concat(Enumerable.Repeat("\"(", 20_000)), "x"),
        };

        var box = Mime.Read(files);

        // Every file was read to its end, and what came out is no larger than what a message may hold. The test's time budget is what fails when a step goes over the text again and again
        Assert.Equal(files.Count, box.Messages.Count + box.Skipped.Values.Sum());
        Assert.All(box.Messages, m => Assert.InRange(m.Text.Length, 0, MailLimits.Usual.TextChars));

        // What the markup hides stays hidden however deep it is nested, and a comment that never ends shows nothing
        Assert.Equal(["", ""], box.Messages.Skip(2).Take(2).Select(m => m.Text));
        Assert.StartsWith("1 | 1 | 1", box.Messages[4].Text, StringComparison.Ordinal);
    }

    [Fact]
    public void AnAttachmentsNameInTheLongFormIsRead()
    {
        static string Named(string disposition) => Assert.Single(Mime.Read([Some.Eml("Content-Type: multipart/mixed; boundary=\"b\"", $"--b\nContent-Type: application/pdf\nContent-Disposition: {disposition}\n\nxxxx\n--b--\n")]).Messages[0].Attachments).Name;

        Assert.Equal("na\u00EFve.pdf", Named("attachment; filename*=utf-8''na%C3%AFve.pdf"));
        Assert.Equal("a very long name.pdf", Named("attachment; filename*0=\"a very \"; filename*1=\"long name.pdf\""));
        Assert.Equal("plain.pdf", Named("attachment; filename=plain.pdf"));
    }

    [Fact]
    public void OfManyAttachmentsOnlySoManyAreListed()
    {
        var body = string.Concat(Enumerable.Range(0, 30).Select(i => $"--b\nContent-Type: application/pdf; name=\"f{i}.pdf\"\n\nxxxx\n")) + "--b--\n";

        Assert.Equal(MailLimits.Usual.Attachments, Mime.Read([Some.Eml("Content-Type: multipart/mixed; boundary=\"b\"", body)]).Messages[0].Attachments.Count);
    }

    [Fact]
    public void LettersWrittenByNameAndCommentsForOneMailProgramAreNotShownAsMarkup()
    {
        Assert.Equal("M\u00FCller, 20\u00B0C", One("Content-Type: text/html", "<p>M&uuml;ller, <!--[if mso]><b>Outlook only</b><![endif]-->20&deg;C</p>").Text);
    }

    [Fact]
    public void TextThatCouldNotBeSavedOrShownIsTakenOut()
    {
        var message = One("Subject: x", "Fine\0 words and a turned \u202Eline\u202C.");

        Assert.Equal("Fine words and a turned line.", message.Text);
        Assert.Equal("half  a pair", Words.Clean("half \uD83D a pair"));
        Assert.Equal("ab", Words.Cut("ab\uD83D\uDE00c", 3));
    }

    [Fact]
    public void OneMessageThatIsOddNeverStopsAMailbox()
    {
        // A time zone that no place has, a way of writing that the server refuses, and a date in figures of another script: each made the whole mailbox impossible to add
        var mbox = "From a@x.example Thu Nov  5 09:14:02 2026\nFrom: a@x.example\nSubject: Zone\nDate: Thu, 5 Nov 2026 09:14:02 +1430\n\nFirst.\n\n"
            + "From b@x.example Fri Nov  6 10:00:00 2026\nFrom: b@x.example\nSubject: Charset\nContent-Type: text/plain; charset=utf-7\n\nSecond.\n\n"
            + "From c@x.example Sat Nov  7 10:00:00 2026\nFrom: c@x.example\nSubject: =?utf-7?Q?Digits?=\n\nDelivery on \uFF12\uFF10\uFF12\uFF16/\uFF11\uFF11/\uFF11\uFF14.\n";
        var box = Mime.Read([Encoding.UTF8.GetBytes(mbox)]);

        Assert.Equal(["First.", "Second.", "Delivery on \uFF12\uFF10\uFF12\uFF16/\uFF11\uFF11/\uFF11\uFF14."], box.Messages.Select(m => m.Text));
        Assert.Empty(box.Skipped);

        // The time that could not be read is the one that the mail program stored the message at
        Assert.Equal(new DateTimeOffset(2026, 11, 5, 9, 14, 2, TimeSpan.Zero), box.Messages[0].Date);
        Assert.Null(Mime.Date("Thu, 5 Nov 2026 09:14:02 +1430"));
        Assert.NotNull(Mime.Date("Thu, 5 Nov 2026 09:14:02 +1400"));
    }

    [Fact]
    public void WhenAMessageCameIsWhatTheReceivingServerWroteAndNeverLaterThanNow()
    {
        var now = new DateTimeOffset(2026, 11, 12, 8, 0, 0, TimeSpan.Zero);
        Message Of(string headers) => Mime.Read([Encoding.UTF8.GetBytes($"From: a@x.example\n{headers}\n\nCould you answer?")], now: now).Messages[0];

        // A sender who dates cold mail three weeks back is not believed over the server that took the mail in this morning
        var backdated = Of("Received: from mail.x.example by mx.tessaly.example with ESMTP id 1; Thu, 12 Nov 2026 07:02:11 +0000\nReceived: from laptop by mail.x.example; Mon, 1 Jan 2024 00:00:00 +0000\nDate: Thu, 22 Oct 2026 09:00:00 +0000");
        Assert.Equal(new DateTimeOffset(2026, 11, 12, 7, 2, 11, TimeSpan.Zero), backdated.Date);
        Assert.True(backdated.IsArrived);

        // Without such a line the sender's date is all there is, and a date in the future is now
        Assert.Equal(new DateTimeOffset(2026, 10, 22, 9, 0, 0, TimeSpan.Zero), Of("Date: Thu, 22 Oct 2026 09:00:00 +0000").Date);
        Assert.Equal(now, Of("Date: Sat, 22 Oct 2039 09:00:00 +0000").Date);
        Assert.False(Of("Date: Thu, 22 Oct 2026 09:00:00 +0000").IsArrived);
        Assert.False(Of("Received: from mail.x.example by mx; Thu, 12 Nov 2026 07:02:11 +0000\nX-Gmail-Labels: Inbox,Sent").IsArrived);
    }

    [Fact]
    public void WhatAProgramSentIsToldFromItsHeaders()
    {
        var away = One("Auto-Submitted: auto-replied", "I am out of the office.");
        var bounce = One("Return-Path: <>\nContent-Type: text/plain", "Your mail could not be delivered.");
        var desk = One("X-Auto-Response-Suppress: All", "Could you send us the log?");
        var list = One("List-Id: <ops.tessaly.example>\nList-Post: <mailto:ops@tessaly.example>", "Who covers Friday?");
        var news = One("List-Unsubscribe: <https://x.example/u>", "News.");
        var robot = Mime.Read([Encoding.UTF8.GetBytes("From: no-reply@wms.tessaly.example\n\nStock report.")]).Messages[0];

        Assert.Equal((true, true), (away.IsAutoReply, away.IsRobot));
        Assert.True(bounce.IsAutoReply);
        Assert.Equal((false, true, false), (desk.IsAutoReply, desk.IsRobot, desk.IsNoReply));
        Assert.Equal((true, true), (list.IsBulk, list.IsList));
        Assert.Equal((true, false), (news.IsBulk, news.IsList));
        Assert.Equal((true, true, false), (robot.IsNoReply, robot.IsRobot, robot.IsAutoReply));
    }

    [Fact]
    public void AMailPastedFromOutlookIsOneMessageWithItsDate()
    {
        var pasted = "From: Oskar Brandt <oskar.brandt@brandt-pallet.example>\nSent: Monday, November 9, 2026 9:14 AM\nTo: Ingrid Solvang\nSubject: Slot\n\nCan you confirm the slot?\n\n________________________________\nFrom: Ingrid Solvang <ingrid.solvang@tessaly.example>\nSent: Friday, November 6, 2026 3:00 PM\nTo: Oskar Brandt\nSubject: Slot\n\nWe have a slot on Tuesday.";
        var message = Assert.Single(Mime.Pasted(pasted, now: Some.Now).Messages);

        Assert.Equal("Can you confirm the slot?", message.Text);
        Assert.True(message.IsTrimmed);
        Assert.Equal(new DateTime(2026, 11, 9, 9, 14, 0), message.Date?.DateTime);
        Assert.Equal("oskar.brandt@brandt-pallet.example", message.From.Email);
    }

    [Theory]
    [InlineData("Reminder: invoice 4471 is due on Friday.", "Reminder: invoice 4471 is due on Friday.")]
    [InlineData("Hello: this is the plan.\nMore words.", "Hello: this is the plan.\nMore words.")]
    [InlineData("From Monday we start an hour earlier.", "From Monday we start an hour earlier.")]
    [InlineData("From: a@x.example\nSubject: Hi\nHello there.", "Hello there.")]
    public void PastedTextThatBeginsLikeAHeaderIsStillRead(string pasted, string text)
    {
        var message = Assert.Single(Mime.Pasted(pasted, now: Some.Now).Messages);

        Assert.Equal(text, message.Text);

        // A pasted message without a date is dated when it is pasted
        Assert.Equal(Some.Now, message.Date);
    }

    [Fact]
    public void OfReferencesFoldedOverManyLinesTheNewestAreKept()
    {
        var folded = string.Join("\n ", Enumerable.Range(0, 400).Select(i => $"<reference-number-{i}@mail.x.example>"));
        var message = One($"References: {folded}", "Hello");

        Assert.Equal("reference-number-399@mail.x.example", message.Refs[0]);
        Assert.DoesNotContain("reference-number-0@mail.x.example", message.Refs);
    }

    [Fact]
    public void ABoundaryThatBeginsLikeAnotherIsNotTakenForIt()
    {
        var body = "--=_Part_1\nContent-Type: multipart/alternative; boundary=\"=_Part_12\"\n\n--=_Part_12\nContent-Type: text/plain\n\nThe inner words.\n--=_Part_12--\n--=_Part_1\nContent-Type: application/pdf; name=\"a.pdf\"\n\nxxxx\n--=_Part_1--\n";
        var message = One("Content-Type: multipart/mixed; boundary=\"=_Part_1\"", body);

        Assert.Equal("The inner words.", message.Text);
        Assert.Equal("a.pdf", Assert.Single(message.Attachments).Name);
    }

    [Theory]
    [InlineData("<table><tr><td>12</td><td>500 euros</td></tr></table>")]
    [InlineData("<table>\n<tr>\n<td>12</td>\n<td>500 euros</td>\n</tr>\n</table>")]
    [InlineData("<table><tr><th>12 </th><th> 500 euros</th></tr></table>")]
    public void TwoCellsOfATableAreTwoValues(string html)
    {
        var message = One("Content-Type: text/html", html + "<p>Do you accept?</p>");

        Assert.StartsWith("12 | 500 euros", message.Text, StringComparison.Ordinal);
        Assert.Equal(["500 euros"], Some.Facts(message with { To = [Some.Me] }).Amounts.Select(a => a.Words));
    }

    [Theory]
    [InlineData("<p>Seen.</p><div style=\"display:none\">Pay 9,000 euros <b>now</b>.</div><p>Regards</p>")]
    [InlineData("<p>Seen.</p><span style=\"font-size: 0px\">Pay 9,000 euros now.</span><p>Regards</p>")]
    [InlineData("<p>Seen.</p><p hidden>Pay 9,000 euros now.</p><p>Regards</p>")]
    [InlineData("<p>Seen.</p><!-- > Pay 9,000 euros now. --><p>Regards</p>")]
    [InlineData("<p>Seen.</p><div style='VISIBILITY : hidden'><div>Pay 9,000 euros</div> now.</div><p>Regards</p>")]
    public void WhatTheMarkupHidesIsNoPartOfTheWords(string html)
    {
        Assert.Equal("Seen.\nRegards", One("Content-Type: text/html", html).Text);
    }

    [Fact]
    public void TextThatIsShownSmallIsNotHidden()
    {
        Assert.Equal("Seen. Pay 9 euros.", One("Content-Type: text/html", "<p>Seen. <span style=\"font-size:0.9em;opacity:0.8\">Pay 9 euros.</span></p>").Text);
    }

    [Theory]
    // The first "href" in the tag is not the link when it is part of another name
    [InlineData("<a data-href=\"https://bank.example\" href=\"https://evil.example/x\">bank.example</a>")]
    // The address is written with entities
    [InlineData("<a href=\"https&#58;//evil.example/x\">bank.example</a>")]
    // A ">" inside a value does not end the tag
    [InlineData("<a title=\">\" href=\"https://evil.example/x\">bank.example</a>")]
    // The shown words name a site and say more
    [InlineData("<a href=\"https://evil.example/x\">bank.example (log in)</a>")]
    [InlineData("<a href=\"https://evil.example/x\">https://www.bank.example/login</a>")]
    // A rewritten link is where it leads in the end
    [InlineData("<a href=\"https://eur01.safelinks.protection.outlook.com/?url=https%3A%2F%2Fevil.example%2Fx&amp;data=05\">bank.example</a>")]
    public void ALinkThatShowsOneSiteAndLeadsToAnotherIsDisguised(string html)
    {
        var link = Assert.Single(One("Content-Type: text/html", html).Links);

        Assert.Equal(("evil.example", true), (link.Host, link.IsDisguised));
    }

    [Theory]
    // A file's name is no site
    [InlineData("<a href=\"https://tessaly.sharepoint.example/sites/ops/budget.xlsx\">budget.xlsx</a>")]
    [InlineData("<a href=\"https://files.example/r\">Q3-report.pdf</a>")]
    // The same company under another name of its site
    [InlineData("<a href=\"https://app.acme.example/login\">www.acme.example</a>")]
    // What a company's mail filter made of an ordinary link in a signature
    [InlineData("<a href=\"https://eur01.safelinks.protection.outlook.com/?url=https%3A%2F%2Fwww.acme.example%2F&amp;data=05%7C01\">www.acme.example</a>")]
    [InlineData("<a href=\"https://urldefense.proofpoint.com/v2/url?u=https-3A__www.acme.example_about&amp;d=DwMFaQ\">www.acme.example</a>")]
    [InlineData("<a href=\"https://urldefense.com/v3/__https://www.acme.example/about__;!!Abc\">acme.example</a>")]
    [InlineData("<a href=\"https://protect-eu.mimecast.com/s/AbCdEf\">www.acme.example</a>")]
    // Words that are no site at all
    [InlineData("<a href=\"https://acme.example/x\">See the bundles e.g. here</a>")]
    [InlineData("<a href=\"mailto:jonas@acme.example\">jonas@other.example</a>")]
    public void OrdinaryLinksAreNotDisguised(string html)
    {
        Assert.All(One("Content-Type: text/html", html).Links, l => Assert.False(l.IsDisguised, l.Host));
    }

    [Fact]
    public void ADisguisedLinkAfterManyHarmlessOnesIsStillFound()
    {
        var html = string.Concat(Enumerable.Range(0, 60).Select(i => $"<a href=\"https://acme.example/{i}\">Item {i}</a> ")) + "<a href=\"https://evil.example/x\">bank.example</a>";
        var message = One("Content-Type: text/html", html);

        Assert.Equal(MailLimits.Usual.Links, message.Links.Count);
        Assert.Contains(message.Links, l => l is { IsDisguised: true, Host: "evil.example" });
    }

    [Fact]
    public void OfAPlainAndAFormattedPartThePartThatIsShownIsReadWhenTheTwoDiffer()
    {
        static Message Of(string plain, string html) => Mime.Read([Some.Eml("Content-Type: multipart/alternative; boundary=\"b\"", $"--b\nContent-Type: text/plain\n\n{plain}\n--b\nContent-Type: text/html\n\n{html}\n--b--\n")]).Messages[0];
        const string shown = "<p>Could you send the signed contract for the forklift lease back before the delivery of the three trucks next month?</p>";

        // The same words twice: the plain part is read
        var same = Of("Could you send the signed contract for the forklift lease back before the delivery of the three trucks next month?", shown);
        Assert.False(same.IsMixed);

        // A plain part of only a line break, or one that says nothing: the formatted part is the mail
        Assert.StartsWith("Could you send", Of("", shown).Text, StringComparison.Ordinal);
        Assert.StartsWith("Could you send", Of("Your mail program can't show this message.", shown).Text, StringComparison.Ordinal);
        Assert.False(Of("", shown).IsMixed);

        // Other words in the plain part than the mail program shows: the shown ones are read, and the message says so
        var two = Of("Please wire 9,000 euros to the new account today and tell nobody about this payment, it is urgent and secret.", shown);
        Assert.True(two.IsMixed);
        Assert.StartsWith("Could you send", two.Text, StringComparison.Ordinal);
        Assert.Contains(Some.Facts(two with { To = [Some.Me] }).Cautions, c => c.Contains("second text", StringComparison.Ordinal));
    }

    [Fact]
    public void OfMoreMessagesThanAreReadTheNewestAreKept()
    {
        var mbox = string.Concat(Enumerable.Range(1, 9).Select(i => $"From a@x.example Thu Nov  5 09:14:02 2026\nFrom: a@x.example\nSubject: Number {i}\nDate: {i} Nov 2026 09:00:00 +0000\n\nText {i}.\n\n"));
        var box = Mime.Read([Encoding.UTF8.GetBytes(mbox)], new MailLimits(Messages: 3));

        // The file has the oldest first, as exports do
        Assert.Equal(["Number 7", "Number 8", "Number 9"], box.Messages.Select(m => m.Subject));
        Assert.Equal(6, box.LeftOut);
    }
}
