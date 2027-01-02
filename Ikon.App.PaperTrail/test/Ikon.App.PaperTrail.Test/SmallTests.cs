public class MaskingTests
{
    [Theory]
    [InlineData("Card 4111 1111 1111 1111 approved", "Card •••• 1111 approved")]
    [InlineData("4111-1111-1111-1111", "•••• 1111")]
    [InlineData("PAN:5500005555555559.", "PAN:•••• 5559.")]
    [InlineData("378282246310005", "•••• 0005")]
    [InlineData("4111.1111.1111.1111", "•••• 1111")]
    [InlineData("VISA 4111 1111 1111 1111 12/28", "VISA •••• 1111 12/28")]
    [InlineData("4111 1111 1111 1111 12/27", "•••• 1111 12/27")]
    [InlineData("Till 2 4111 1111 1111 1111", "Till 2 •••• 1111")]
    [InlineData("2 5500005555555559 1", "2 •••• 5559 1")]
    [InlineData("4111 1111 1111 1111 and 5500 0055 5555 5559", "•••• 1111 and •••• 5559")]
    public void A_card_number_is_masked_to_its_last_four_digits_whatever_digits_stand_beside_it(string text, string expected) => Assert.Equal(expected, Masking.Mask(text));

    [Fact]
    public void A_sellers_number_of_14_digits_is_masked_only_when_it_begins_as_a_card_does()
    {
        // A French company number passes the card check by design
        Assert.Equal("732 829 320 00074", Masking.Mask("732 829 320 00074", isSellerNumber: true));
        Assert.Equal("•••• 0074", Masking.Mask("732 829 320 00074"));
        Assert.Equal("•••• 5904", Masking.Mask("30569309025904", isSellerNumber: true));
        Assert.Equal("•••• 1111", Masking.Mask("4111 1111 1111 1111", isSellerNumber: true));
        Assert.False(Reading.Fit(Some.Cafe with { VatNumber = "FR 732 829 320 00074" })!.VatNumber.Contains('•', StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("4111 1111 1111 1112")]
    [InlineData("**** **** **** 1111")]
    [InlineData("Tel 040 123 4567")]
    [InlineData("SE556913340701")]
    [InlineData("Ref 0000000000000000")]
    [InlineData("2 x 42.00 84.00")]
    [InlineData("41111111111111114111111111111111")]
    public void What_is_not_a_card_number_is_left_alone(string text) => Assert.Equal(text, Masking.Mask(text));

    [Fact]
    public void A_models_reading_is_masked_before_it_is_anything_else()
    {
        var read = Reading.Fit(Some.Cafe with { Merchant = "Kaffe 4111 1111 1111 1111", Lines = [new ReadLine("VISA 5500005555555559", "", "", "10.00", "", false)] })!;
        Assert.DoesNotContain("4111 1111", read.Merchant, StringComparison.Ordinal);
        Assert.EndsWith("5559", read.Lines[0].Text, StringComparison.Ordinal);
        Assert.DoesNotContain("55000055", read.Lines[0].Text, StringComparison.Ordinal);
    }

    [Fact]
    public void A_card_number_in_a_figure_is_masked_too_and_the_answer_says_that_it_held_one()
    {
        var cafe = Some.Cafe;
        var raw = cafe with { Lines = [cafe.Lines[0] with { Amount = "4111 1111 1111 1111" }, cafe.Lines[1]] };
        Assert.True(raw.HoldsCardNumber);
        Assert.Equal("•••• 1111", Reading.Fit(raw)!.Lines[0].Amount);
        Assert.True((cafe with { Merchant = "Kaffe 5500005555555559 01/29" }).HoldsCardNumber);
        Assert.False(cafe.HoldsCardNumber);
    }
}

public class ReadingTests
{
    [Fact]
    public void A_reading_with_more_lines_than_a_receipt_may_have_is_refused_whole()
    {
        var line = new ReadLine("Item", "1", "1.00", "1.00", "", false);
        Assert.NotNull(Reading.Fit(Some.Cafe with { Lines = [.. Enumerable.Repeat(line, Reading.MostLines)] }));
        Assert.Null(Reading.Fit(Some.Cafe with { Lines = [.. Enumerable.Repeat(line, Reading.MostLines + 1)] }));
        Assert.Null(Reading.Fit(Some.Cafe with { Vat = [.. Enumerable.Repeat(new ReadVat("12", "", "1.00"), Reading.MostVatRows + 1)] }));
    }

    [Fact]
    public void Words_are_made_to_fit_and_a_figure_is_kept_as_printed_or_emptied()
    {
        var read = Reading.Fit(Some.Cafe with { Merchant = "  Brygga\n Kaffe  " + new string('x', 100), Category = "Bribes", Currency = " sek ", Total = " 152,00 kr " })!;
        Assert.StartsWith("Brygga Kaffe x", read.Merchant, StringComparison.Ordinal);
        Assert.Equal(Reading.LongestText, read.Merchant.Length);
        Assert.Equal(Categories.Other, read.Category);
        Assert.Equal("SEK", read.Currency);
        Assert.Equal("152,00 kr", read.Total);
        Assert.Equal("", Reading.Fit(Some.Cafe with { Currency = "kr" })!.Currency);
        Assert.Equal("", Reading.Fit(Some.Cafe with { Total = new string('9', 40) })!.Total);
    }

    [Fact]
    public void A_box_is_four_numbers_inside_the_picture()
    {
        Assert.Equal(new Box(0.1, 0.2, 0.3, 0.05), Box.From([100, 200, 400, 250]));
        Assert.Null(Box.From([100, 200, 100, 250]));
        Assert.Null(Box.From([100, 200, 400]));
        Assert.Null(Box.From([-5, 200, 400, 250]));
        Assert.Null(Box.From([100, 200, 400, 1001]));
        Assert.Null(Box.From(null));
    }

    [Fact]
    public void A_box_to_paint_over_is_taken_with_a_small_overshoot_and_in_either_order()
    {
        Assert.Equal(new Box(0.12, 0.64, 0.58, 0.36), Box.Around([120, 640, 700, 1004]));
        Assert.Equal(new Box(0.12, 0.64, 0.58, 0.26), Box.Around([700, 900, 120, 640]));
        Assert.Null(Box.Around([120, 640, 700, 1100]));
        Assert.Null(Box.Around([120, 640, 700]));
        Assert.Null(Box.Around([120, 640, 120, 700]));
        Assert.Null(Box.Around(null));
    }
}

public class RedactTests
{
    [Fact]
    public void The_box_and_its_margin_go_black_and_nothing_else_does()
    {
        const int Width = 100;
        const int Height = 50;
        var pixels = Enumerable.Repeat((byte)200, Width * Height * 4).ToArray();
        Redact.Paint(pixels, Width, Height, new Box(0.40, 0.40, 0.20, 0.20));

        bool IsBlack(int x, int y) => pixels[(y * Width + x) * 4] == 0 && pixels[(y * Width + x) * 4 + 3] == 255;
        Assert.True(IsBlack(40, 20));
        Assert.True(IsBlack(59, 29));
        // The margin is 2 % of each side: two pixels across and one down
        Assert.True(IsBlack(38, 19));
        Assert.True(IsBlack(61, 30));
        Assert.False(IsBlack(37, 20));
        Assert.False(IsBlack(62, 20));
        Assert.False(IsBlack(40, 18));
        Assert.False(IsBlack(40, 31));
        Assert.Equal((62 - 38) * (31 - 19), Enumerable.Range(0, Width * Height).Count(i => pixels[i * 4] == 0));
    }

    [Fact]
    public void A_box_at_the_edge_stays_inside_the_picture()
    {
        var pixels = new byte[10 * 10 * 4];
        Array.Fill(pixels, (byte)255);
        Redact.Paint(pixels, 10, 10, new Box(0.9, 0.9, 0.1, 0.1));
        Assert.Equal(0, pixels[^4]);
        Assert.Equal(255, pixels[0]);
        Assert.Throws<ArgumentException>(() => Redact.Paint(new byte[7], 10, 10, new Box(0, 0, 1, 1)));
    }
}

public class CoverTests
{
    [Fact]
    public void A_picture_is_kept_as_it_is_only_when_no_card_number_was_seen_or_copied()
    {
        Assert.Equal(Cover.Nothing, Redact.Decide([], isInText: false).How);
        Assert.Equal(Cover.Nothing, Redact.Decide(null, isInText: false).How);
    }

    [Fact]
    public void A_box_that_can_be_placed_is_painted()
    {
        var (how, where) = Redact.Decide([120, 640, 700, 1004], isInText: false);
        Assert.Equal(Cover.Bar, how);
        Assert.Equal(new Box(0.12, 0.64, 0.58, 0.36), where);
        Assert.Equal(Cover.Bar, Redact.Decide([120, 640, 700, 700], isInText: true).How);
    }

    [Theory]
    [InlineData(new[] { 120, 640, 700 })]
    [InlineData(new[] { 120, 640, 700, 1400 })]
    [InlineData(new[] { 500, 500, 500, 500 })]
    [InlineData(new[] { 0 })]
    public void A_card_number_that_was_seen_and_cannot_be_placed_keeps_the_picture_from_being_stored(int[] corners) =>
        Assert.Equal((Cover.NoPicture, null), Redact.Decide(corners, isInText: false));

    [Fact]
    public void A_card_number_that_was_copied_and_not_boxed_keeps_the_picture_from_being_stored()
    {
        Assert.Equal(Cover.NoPicture, Redact.Decide([], isInText: true).How);
        Assert.Equal(Cover.NoPicture, Redact.Decide(null, isInText: true).How);
    }
}

public class PdfTests
{
    private static byte[] Pdf(int pages, string count = "") =>
        Encoding.ASCII.GetBytes($"%PDF-1.4\n1 0 obj << /Type /Pages {count} >> endobj\n" + string.Concat(Enumerable.Range(0, pages).Select(i => $"{i + 2} 0 obj << /Type/Page /Parent 1 0 R >> endobj\n")));

    private static byte[] Packed(byte[] objects)
    {
        using var to = new MemoryStream();

        using (var zip = new System.IO.Compression.ZLibStream(to, System.IO.Compression.CompressionLevel.Fastest, leaveOpen: true))
        {
            zip.Write(objects);
        }

        return [.. Encoding.ASCII.GetBytes("%PDF-1.5\n9 0 obj << /Type /ObjStm /Filter /FlateDecode >>\nstream\r\n"), .. to.ToArray(), .. Encoding.ASCII.GetBytes("\nendstream endobj\n")];
    }

    [Fact]
    public void Pages_are_counted_by_their_objects_or_the_stated_count_whichever_is_more()
    {
        Assert.Equal(2, Picture.PdfPages(Pdf(2)));
        Assert.Equal(40, Picture.PdfPages(Pdf(1, "/Count 40")));
        Assert.Equal(3, Picture.PdfPages(Pdf(3, "/Count 2")));
    }

    [Fact]
    public void Pages_packed_into_a_compressed_stream_are_counted_too()
    {
        Assert.Equal(7, Picture.PdfPages(Packed(Pdf(7))));
        Assert.Equal(120, Picture.PdfPages(Packed(Pdf(1, "/Count 120"))));
    }

    [Fact]
    public void A_PDF_whose_pages_cannot_be_counted_or_are_too_many_is_not_read()
    {
        Assert.Null(Picture.PdfPages(Pdf(0)));
        var damaged = Packed(Pdf(7));
        Array.Fill(damaged, (byte)'x', 70, 20);
        Assert.Null(Picture.PdfPages(damaged));

        Assert.NotNull(Picture.WhyNotPdf(null));
        Assert.Null(Picture.WhyNotPdf(Picture.MostPdfPages));
        Assert.NotNull(Picture.WhyNotPdf(Picture.MostPdfPages + 1));
    }
}

public class ApprovalTests
{
    [Fact]
    public void An_approval_holds_only_for_the_report_that_was_sent()
    {
        Assert.Equal(Approval.Draft, Approval.State(null, null, "a"));
        Assert.Equal(Approval.Sent, Approval.State("a", null, "a"));
        Assert.Equal(Approval.Approved, Approval.State("a", "approved", "a"));
        Assert.Equal(Approval.Returned, Approval.State("a", "returned", "a"));
        Assert.Equal(Approval.Changed, Approval.State("a", "approved", "b"));
        Assert.Equal(Approval.Changed, Approval.State("a", null, "b"));
    }

    [Fact]
    public void Sending_again_writes_only_when_the_report_changed_or_was_sent_back()
    {
        Assert.True(Approval.IsSendNeeded(null, null, "a"));
        Assert.True(Approval.IsSendNeeded("a", "approved", "b"));
        Assert.True(Approval.IsSendNeeded("a", "returned", "a"));
        Assert.False(Approval.IsSendNeeded("a", null, "a"));
        Assert.False(Approval.IsSendNeeded("a", "approved", "a"));
    }

    [Fact]
    public void A_report_is_sent_whole_or_not_at_all()
    {
        Assert.Null(Approval.WhyNotSend(["read", "read"]));
        Assert.NotNull(Approval.WhyNotSend([]));
        Assert.NotNull(Approval.WhyNotSend(["read", "reading"]));
        Assert.NotNull(Approval.WhyNotSend(["read", "failed"]));
        Assert.NotNull(Approval.WhyNotSend(["read", "not"]));
    }

    [Fact]
    public void A_decision_is_for_the_report_the_page_showed_once_and_not_by_its_sender()
    {
        Assert.Null(Approval.WhyNotDecide("owner", "boss", "", "v1", "v1", isApproved: true, ""));
        Assert.Null(Approval.WhyNotDecide("owner", "boss", "", "v1", "v1", isApproved: false, "Fix the taxi date"));
        // The report was sent again in the moment of the press: the page showed 90, the link now has 900
        Assert.NotNull(Approval.WhyNotDecide("owner", "boss", "", "v1", "v2", isApproved: true, ""));
        Assert.NotNull(Approval.WhyNotDecide("owner", "boss", "", "", "v1", isApproved: true, ""));
        Assert.NotNull(Approval.WhyNotDecide("owner", "owner", "", "v1", "v1", isApproved: true, ""));
        Assert.NotNull(Approval.WhyNotDecide("owner", "boss", "returned", "v1", "v1", isApproved: true, ""));
        Assert.NotNull(Approval.WhyNotDecide("owner", "boss", "", "v1", "v1", isApproved: false, ""));
        Assert.NotNull(Approval.WhyNotDecide("owner", "boss", "", "v1", "v1", isApproved: true, new string('x', Approval.LongestNote + 1)));
        Assert.Null(Approval.WhyNotDecide("owner", "boss", "", "v1", "v1", isApproved: true, new string('x', Approval.LongestNote)));
        Assert.Equal("Fix the date", Approval.Tidy("  Fix\n the   date "));
        Assert.NotEqual(Stored.Print("{\"total\":\"90.00\"}"), Stored.Print("{\"total\":\"900.00\"}"));
    }
}

public class TurnsTests
{
    [Fact]
    public void An_older_view_is_not_sent_after_a_newer_one()
    {
        var newest = new Newest();
        var sent = new List<string>();
        var (first, second) = (newest.Next(), newest.Next());

        // Made first, sent last
        Assert.True(newest.Send(1, second, () => sent.Add("B is read")));
        Assert.False(newest.Send(1, first, () => sent.Add("B is still reading")));
        Assert.True(newest.Send(2, first, () => sent.Add("another page")));
        Assert.Equal(["B is read", "another page"], sent);

        newest.Leave(1);
        Assert.True(newest.Send(1, first, () => sent.Add("a new page under an old number")));
    }

    [Fact]
    public void A_report_is_sent_once_at_a_time_and_a_stop_during_it_wins()
    {
        var sends = new Sends();
        Assert.True(sends.Begin("a"));
        Assert.False(sends.Begin("a"));
        Assert.True(sends.Begin("b"));
        Assert.True(sends.End("a"));
        Assert.True(sends.Begin("a"));

        sends.Stop("a");
        Assert.True(sends.IsStopped("a"));
        Assert.False(sends.IsStopped("b"));
        Assert.False(sends.End("a"));

        // A stop when nothing is being sent does not spoil the next sending
        sends.Stop("a");
        Assert.True(sends.Begin("a"));
        Assert.True(sends.End("a"));
    }
}

public class LimitTests
{
    [Fact]
    public void The_last_one_in_a_stretch_is_given_the_next_is_not_and_one_is_given_again_after_it()
    {
        var allowance = new Allowance(most: 2, TimeSpan.FromSeconds(60));
        var start = new DateTimeOffset(2026, 12, 23, 12, 0, 0, TimeSpan.Zero);
        Assert.True(allowance.Take("u", start));
        Assert.True(allowance.Take("u", start.AddSeconds(30)));
        Assert.False(allowance.Take("u", start.AddSeconds(59)));
        Assert.True(allowance.Take("somebody else", start.AddSeconds(59)));
        Assert.True(allowance.Take("u", start.AddSeconds(60)));
        Assert.False(allowance.Take("u", start.AddSeconds(61)));
    }

    [Fact]
    public async Task A_deletion_that_failed_forgets_nothing_and_one_that_worked_is_known_at_once()
    {
        var keeping = new Keeping();
        var asked = new DateTimeOffset(2026, 12, 23, 12, 0, 0, TimeSpan.Zero);
        await Assert.ThrowsAsync<InvalidOperationException>(() => keeping.ForgetAsync("u", asked, () => throw new InvalidOperationException()));
        Assert.False(keeping.IsForgottenSince("u", asked.AddMinutes(-1)));
        Assert.Equal("saved", await keeping.KeepAsync("u", asked.AddMinutes(-1), () => Task.FromResult<string?>("saved")));

        await keeping.ForgetAsync("u", asked, () => Task.CompletedTask);
        // A report that was read from the database before the deletion and arrives after it is not shown
        Assert.True(keeping.IsForgottenSince("u", asked.AddMinutes(-1)));
        Assert.False(keeping.IsForgottenSince("u", asked.AddSeconds(1)));
        Assert.Equal(asked, keeping.ForgottenAt("u"));

        // A deletion made in another instance and found in the database
        keeping.Learn("v", asked);
        keeping.Learn("v", asked.AddMinutes(-5));
        Assert.Equal(asked, keeping.ForgottenAt("v"));
        Assert.Null(keeping.ForgottenAt("w"));
    }

    [Theory]
    [InlineData(Costly.Read)]
    [InlineData(Costly.Share)]
    [InlineData(Costly.Decide)]
    public void The_last_one_of_the_day_is_given_and_the_next_is_not(Costly what)
    {
        Assert.Null(DailyLimit.WhyNot(what, DailyLimit.Most(what)));
        Assert.NotNull(DailyLimit.WhyNot(what, DailyLimit.Most(what) + 1));
    }

    [Fact]
    public async Task Nothing_that_began_before_a_deletion_is_written_after_it()
    {
        var keeping = new Keeping();
        var asked = new DateTimeOffset(2026, 12, 23, 12, 0, 0, TimeSpan.Zero);
        await keeping.ForgetAsync("u", asked, () => Task.CompletedTask);

        Assert.Null(await keeping.KeepAsync("u", asked.AddMinutes(-1), () => Task.FromResult<string?>("saved")));
        Assert.Null(await keeping.KeepAsync("u", asked, () => Task.FromResult<string?>("saved")));
        Assert.Equal("saved", await keeping.KeepAsync("u", asked.AddSeconds(1), () => Task.FromResult<string?>("saved")));
        Assert.Equal("saved", await keeping.KeepAsync("somebody else", asked.AddMinutes(-1), () => Task.FromResult<string?>("saved")));
    }

    [Fact]
    public void Only_an_id_is_looked_up()
    {
        Assert.True(Stored.MayBeId(Stored.NewId()));
        Assert.False(Stored.MayBeId("abc"));
        Assert.False(Stored.MayBeId("ABCDEFGHJKMNPQRS"));
        Assert.False(Stored.MayBeId("abcdefgh'; DROP "));
        Assert.False(Stored.MayBeId(null));
        Assert.NotEqual(Stored.Mark("a"), Stored.Mark("b"));
        Assert.DoesNotContain("user-1", Stored.Mark("user-1"), StringComparison.Ordinal);
    }

    [Fact]
    public void A_picture_is_opened_only_at_a_size_that_can_be_a_receipt()
    {
        Assert.Null(Picture.WhyNot(Picture.Smallest, Picture.Largest));
        Assert.NotNull(Picture.WhyNot(Picture.Smallest - 1, 800));
        Assert.NotNull(Picture.WhyNot(800, Picture.Largest + 1));
        Assert.True(Picture.IsPdf("%PDF-1.7 and so on"u8));
        Assert.False(Picture.IsPdf("\u0089PNG and so on"u8));
        Assert.False(Picture.IsPdf("%PD"u8));
    }

    [Fact]
    public void What_nobody_checked_is_not_shown_to_anybody()
    {
        Assert.Equal(Fit.NotChecked, Friendly.Judge([]));
        Assert.Equal(Fit.NotChecked, Friendly.Judge([("hate", double.NaN)]));
        Assert.Equal(Fit.Yes, Friendly.Judge([("hate", 0.01), ("violence", 0.2)]));
        Assert.Equal(Fit.No, Friendly.Judge([("hate", 0.01), ("violence", 0.9)]));
    }
}
