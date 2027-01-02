/// <summary>The shop page behind a public link: real text, for anybody, with nothing to buy.</summary>
public partial class ShopfrontApp
{
    private void RenderShopPage(UIView view)
    {
        if (_page.Value is not { } page)
        {
            view.Column(["min-h-dvh items-center justify-center gap-4 p-6 text-center"], content: gone => gone.Heading([Title, "text-3xl"], text: "This page isn't online any more", level: 1));
            return;
        }

        var copy = page.CopyIn(_language.Value);
        var palette = page.Look.Palette;
        var face = $"font-['{FaceOf(page.Look.Typeface)}']";
        view.Column([$"h-dvh w-full overflow-y-auto bg-[{palette.Paper}] text-[{palette.Ink}]"], content: body =>
        {
            body.Row([$"w-full shrink-0 items-center justify-between gap-3 bg-[{palette.Ink}] px-4 py-2 text-sm text-[{palette.Paper}] md:px-8"], key: "bar", content: bar =>
            {
                bar.Text(["font-semibold"], "Preview page. Nothing can be bought here.");

                if (page.Copies.Count > 1)
                {
                    bar.Select(ariaLabel: "Language", triggerStyle: ["default", "h-8 w-auto shrink-0 rounded-full"], value: copy.Language, options: [.. page.Copies.Select(c => new SelectOption(c.Language, Languages.Find(c.Language).Own))], onValueChange: async code => _language.Value = code);
                }
            });
            body.Box(["mx-auto grid w-full max-w-6xl shrink-0 items-center gap-8 p-5 md:grid-cols-2 md:gap-14 md:p-12"], key: "top", content: top =>
            {
                top.Box([$"relative flex aspect-square items-end justify-center overflow-hidden rounded-[2rem] bg-[{palette.Accent}] p-[8%]"], content: stage =>
                {
                    stage.Box([$"absolute inset-x-[14%] bottom-0 top-[12%] rounded-t-full bg-[{palette.Pop}]"]);
                    stage.Image(["relative max-h-full w-full object-contain drop-shadow-2xl"], src: page.Cutout, alt: copy[Slot.Name]);
                });
                top.Column(["gap-5"], content: words =>
                {
                    words.Heading([$"{face} text-5xl leading-[1.02] text-balance md:text-6xl"], text: copy[Slot.Name], level: 1);

                    if (page.Price.Length > 0)
                    {
                        words.Text(["text-2xl font-semibold"], page.Price);
                    }

                    words.Text(["max-w-prose text-lg leading-relaxed"], copy[Slot.About]);
                    words.Column(["gap-2"], content: list =>
                    {
                        foreach (var slot in new[] { Slot.PointOne, Slot.PointTwo, Slot.PointThree }.Where(s => copy[s].Length > 0))
                        {
                            list.Row(["items-start gap-3"], key: $"{slot}", content: row =>
                            {
                                row.Box([$"mt-2 size-2.5 shrink-0 rounded-full bg-[{palette.Accent}]"]);
                                row.Text(["text-lg"], copy[slot]);
                            });
                        }
                    });
                });
            });

            if (page.Place.Length > 0)
            {
                body.Column(["relative w-full shrink-0 justify-center overflow-hidden min-h-[60dvh]"], key: "place", content: band =>
                {
                    band.Image(["absolute inset-0 size-full object-cover"], src: page.Place, alt: "");
                    band.Box([$"absolute inset-0 bg-[{palette.Ink}] opacity-45"]);
                    band.Heading([$"{face} relative mx-auto max-w-4xl p-8 text-center text-5xl leading-[1.02] text-balance text-[{palette.Paper}] md:text-7xl"], text: copy[Slot.Headline], level: 2);
                });
            }

            body.Text(["w-full shrink-0 px-5 py-6 text-center text-sm opacity-80"], key: "foot", text: $"{(page.IsCleaned ? "The product is cut out of a photo, and AI cleaned its glass" : "The product is cut out of a photo")}. AI made the place behind the headline and helped to write the words. Made with Shopfront.");
        });
    }

    /// <summary>The name of a typeface in frontend-node/src/lib/wall/fonts.css.</summary>
    private static string FaceOf(Typeface typeface) => $"campaign-{typeface.ToString().ToLowerInvariant()}";
}
