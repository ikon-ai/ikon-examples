/// <summary>The screen: the hotel and its nights, what is said on the phone, and the person's bookings.</summary>
public partial class FrontDeskApp
{
    private const int NightsShown = 14;
    private const string Round = "rounded-full";

    private readonly ClientReactive<bool> _isAbout = new(false);

    private void Render(IView root) => root.Column(["relative h-dvh w-full bg-background text-foreground lg:flex-row landscape:flex-row"], content: page =>
    {
        RenderAbout(page);
        page.Column(["relative min-h-0 min-w-0 flex-[5] lg:flex-1 landscape:flex-1"], content: RenderHotel);
        page.Column(["min-h-0 flex-[6] gap-3 p-4 lg:w-[27rem] lg:flex-none lg:gap-4 lg:p-8 landscape:w-[24rem] landscape:flex-none landscape:p-4"], content: RenderDesk);
    });

    private void RenderHotel(IView view)
    {
        var night = _night.Value ?? _hotel.Today;
        var extras = _hotelBookings.SelectMany(b => b.Extras).Where(e => e.Date == night).ToList();

        view.Lodge(
            Hotel.Rooms.ToDictionary(r => r.Number, r => Sleeper(r.Number, night)),
            _window.Value,
            answering: _caller.Value != null,
            sauna: extras.Any(e => e.ActivityId == "sauna"),
            aurora: extras.Any(e => e.ActivityId == "aurora"),
            onChoose: async window => _window.Value = _window.Value == window.Room ? null : window.Room,
            style: ["absolute inset-0"]);

        view.Column(["pointer-events-none relative gap-0.5 p-4 lg:p-8"], content: top =>
        {
            top.Row(["items-center justify-between gap-3"], content: row =>
            {
                row.Heading(["min-w-0 text-2xl font-semibold tracking-tight lg:text-4xl"], text: Hotel.Name, level: 1);
                row.Row(["pointer-events-auto shrink-0 items-center gap-1"], content: RenderSettings);
            });
            top.Text(["block text-sm text-muted-foreground lg:text-base"], text: _window.Value is { } room ? About(room, night) : "Call and book a room. An AI answers");
        });

        // The windows are a drawing, so a keyboard, a screen reader and an agent get the rooms as a list
        view.Column(["sr-only focus-within:not-sr-only focus-within:absolute focus-within:left-4 focus-within:top-28 focus-within:z-10 focus-within:max-h-[60%] focus-within:overflow-y-auto focus-within:rounded-2xl focus-within:bg-background focus-within:p-2"], content: list =>
        {
            foreach (var room in Hotel.Rooms)
            {
                list.Button([Button.GhostSm, "justify-start"], key: room.Number, text: About(room.Number, night), onClick: async () => _window.Value = room.Number);
            }
        });

        view.Column(["relative mt-auto w-full"], content: bottom => bottom.Row(["mx-auto mb-3 max-w-[calc(100%-1.5rem)] gap-0.5 overflow-x-auto rounded-2xl bg-background/90 p-1 lg:mb-5"], content: nights =>
        {
            // The bookings may be further away than the first nights
            var first = night.DayNumber - _hotel.Today.DayNumber < NightsShown ? _hotel.Today : night.AddDays(-2);

            for (var i = 0; i < NightsShown; i++)
            {
                var day = first.AddDays(i);
                var mine = _hotelBookings.Any(b => b.Sleeps(day));
                nights.Button(
                    ["relative h-14 w-11 shrink-0 flex-col items-center justify-center gap-0 rounded-xl p-0", day == night ? "bg-card text-card-foreground" : "bg-transparent text-foreground hover:bg-muted"],
                    key: $"{day:yyyy-MM-dd}",
                    ariaLabel: $"{day:dddd d MMMM}{(mine ? ", you stay here" : "")}",
                    onClick: async () => _night.Value = day,
                    content: button =>
                    {
                        button.Text(["block text-xs opacity-70"], text: $"{day:ddd}");
                        button.Text(["block text-base font-semibold leading-tight"], text: $"{day.Day}");
                        button.Box([$"absolute bottom-1 left-1/2 size-1.5 -translate-x-1/2 {Round}", mine ? "bg-destructive" : "bg-transparent"]);
                    });
            }
        }));
    }

    private void RenderAbout(IView view) =>
        view.Dialog(contentStyle: ["default", "max-w-lg rounded-3xl"], title: "About", open: _isAbout.Value, onOpenChange: async open => _isAbout.Value = open, content: view =>
            view.Column(["gap-3 text-sm"], content: view =>
            {
                view.Text(["block"], text: "The receptionist is an AI. What you say and type goes to the services that answer you: Anthropic's language models, Microsoft's speech recognition and Google's voice. After a call, a model of OpenAI writes the desk's notes. None of them trains its models on it.");
                view.Text(["block"], text: $"The app saves no sound and no conversation. It keeps your bookings until the stay is over, and your name and up to {Limits.MostNotes} short notes, so that the desk knows you at the next call. All of it is deleted when you have not come for {Limits.DaysKept} days.");

                if (Me.Memory is { } memory)
                {
                    view.Column(["gap-1 rounded-2xl bg-black/5 p-4"], key: "memory", content: notes =>
                    {
                        notes.Text(["block font-semibold"], text: memory.Name.Length > 0 ? $"What the desk remembers of you, {memory.Name}" : "What the desk remembers of you");

                        for (var i = 0; i < memory.Notes.Count; i++)
                        {
                            notes.Text(["block"], key: $"note-{i}", text: memory.Notes[i]);
                        }
                    });
                }

                view.Text(["block"], text: $"Each person can call for {Limits.CallMinutesPerDay} minutes a day.");
                view.OnlyHumansCan(what: "delete data", content: view =>
                    view.Button([Button.OutlineErrorSm, "h-11 self-start rounded-full px-5"], text: "Delete my data", key: "forget", onClick: DeleteMineAsync));
                view.Text(["block opacity-70"], text: "Deleting removes your bookings, your name and the notes, as \"Start over\" does. The language of the call stays, and what you have used today stays until tomorrow.");
            }));

    private void RenderSettings(IView view)
    {
        var onCall = _caller.Value != null;

        if (!onCall && (Me.Bookings.Count > 0 || Me.Memory != null))
        {
            view.OnlyHumansCan(what: "delete data", content: view => view.Button([Button.GhostSm, Round], text: "Start over", onClick: DeleteMineAsync));
        }

        view.Button([Button.GhostSm, Round, "size-9 p-0"], icon: "info", ariaLabel: "About", key: "about", onClick: async () => _isAbout.Value = true);

        view.Select(
            ariaLabel: "Language of the call",
            options: [.. Languages.Select(l => new SelectOption(l.Tag, l.Name == "Finnish" ? "Suomi" : l.Name == "German" ? "Deutsch" : l.Name))],
            value: Me.Language,
            disabled: onCall,
            onValueChange: async tag => Keep(guest => guest with { Language = tag }));
    }

    private void RenderDesk(IView view)
    {
        var onCall = _caller.Value != null;

        view.ScrollArea(["min-h-0 flex-1"], autoScroll: true, content: scroll => scroll.Column(["min-h-full justify-end gap-3 pr-2"], content: RenderCaptions));

        if (_hotelBookings.Count > 0)
        {
            view.Column(["max-h-[38%] shrink-0 flex-row gap-2 overflow-x-auto lg:flex-col lg:overflow-y-auto"], content: list =>
            {
                foreach (var booking in _hotelBookings)
                {
                    RenderBooking(list, booking);
                }
            });
        }

        if (_problem.Value is { } problem)
        {
            view.Alert(problem, tone: SemanticTone.Error, onDismiss: async () => _problem.Value = null);
        }

        RenderCallBar(view, onCall);
    }

    private void RenderCaptions(IView view)
    {
        var captions = _captions.Value;

        if (captions.Count == 0)
        {
            view.Text(["block text-2xl leading-snug text-muted-foreground lg:text-3xl"], text: _caller.Value != null ? "Ringing" : Example(Me.Language));
            return;
        }

        for (var i = 0; i < captions.Count; i++)
        {
            var (kind, text) = captions[i];

            if (kind == CaptionKind.Done)
            {
                view.Row(["items-center gap-1.5 text-sm text-brand-secondary motion-[0:opacity-0,100:opacity-100] motion-duration-500ms"], key: $"caption-{i}", content: row =>
                {
                    row.Icon(["size-4"], name: "check");
                    row.Text(text: text);
                });
                continue;
            }

            view.Text(
                ["block leading-snug", kind == CaptionKind.Desk ? "text-lg font-medium lg:text-xl" : "text-base text-muted-foreground"],
                text: text,
                key: $"caption-{i}");
        }
    }

    private void RenderBooking(IView view, Booking booking) => view.Column(["min-w-[88%] flex-1 shrink-0 gap-1 rounded-2xl bg-card p-5 lg:min-w-0 lg:flex-none text-card-foreground motion-[0:opacity-0_translate-y-[16px],100:opacity-100_translate-y-0] motion-duration-500ms"], key: booking.Code, content: card =>
    {
        var type = Hotel.RoomTypes.First(t => t.Id == booking.RoomTypeId);
        card.Row(["items-baseline justify-between gap-3"], content: row =>
        {
            row.Text(["text-lg font-semibold"], text: $"{type.Name} {booking.Room}");
            row.Text(["text-lg font-semibold tabular-nums"], text: Euros(booking.Total));
        });
        card.Text(["block text-sm opacity-75"], text: $"{booking.Guest}, {booking.People} {(booking.People == 1 ? "guest" : "guests")}. {booking.Arrives:ddd d MMM} to {booking.Leaves:ddd d MMM}");

        foreach (var extra in booking.Extras.OrderBy(e => e.Date).ThenBy(e => e.Start))
        {
            card.Row(["items-baseline justify-between gap-3 border-t border-black/10 pt-1 text-sm"], key: $"{extra.ActivityId}-{extra.Date:MMdd}-{extra.Start}", content: row =>
            {
                row.Text(text: $"{Hotel.ActivityOf(extra.ActivityId).Name}, {extra.Date:ddd} {extra.Start}:00");
                row.Text(["tabular-nums opacity-75"], text: Euros(extra.Price));
            });
        }
    });

    // The key keeps the button where it is when a booking appears above it. Without it the page makes a new button, and the microphone stops
    private void RenderCallBar(IView view, bool onCall) => view.Column(["shrink-0 gap-2"], key: "call-bar", content: bar =>
    {
        var mine = _caller.Value == ReactiveScope.ClientId;
        var closed = onCall ? null : _used.Value.On(UtcToday).WhyNotCall;

        if (closed != null)
        {
            bar.Text(["block rounded-2xl bg-muted px-4 py-3 text-base text-muted-foreground"], key: "closed", text: closed);
        }

        bar.Row(["gap-2"], content: row =>
        {
            // In a call that was started by typing, this button turns the microphone on. In a spoken call it hangs up.
            // It stays on the page for the whole call, because the microphone closes when it goes
            var talking = _talking.Value;
            var label = !onCall ? "Call the hotel" : talking ? "Hang up" : "Talk";
            row.MicToggleButton(
                [$"flex h-14 min-w-0 flex-1 cursor-pointer items-center justify-center gap-2 {Round} px-5 text-lg font-semibold transition-colors focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-foreground disabled:cursor-default disabled:opacity-50", talking ? "bg-destructive text-white hover:bg-destructive/90" : "bg-brand-solid text-card-foreground hover:bg-brand-solid/90"],
                key: $"call-{_callNumber.Value}",
                text: label,
                permissionText: "Allow the microphone",
                permissionDeniedText: "The microphone is blocked",
                disabled: closed != null || (onCall && !mine),
                onCaptureStart: async capture =>
                {
                    if (await CallAsync(capture.ClientSessionId!.Value) != null)
                    {
                        _talking.Value = true;
                    }
                },
                onCaptureStop: async capture => HangUp(capture.ClientSessionId!.Value),
                content: button =>
                {
                    button.Icon(["size-5"], name: !onCall ? "phone" : talking ? "phone-off" : "mic");
                    button.Text(text: label);
                });

            if (onCall && !talking)
            {
                row.Button(
                    ["default", $"h-14 shrink-0 gap-2 {Round} bg-destructive px-6 text-lg font-semibold text-white hover:bg-destructive/90"],
                    text: "Hang up",
                    disabled: !mine,
                    onClick: async () => HangUp(ReactiveScope.ClientId));
            }
        });

        bar.TextField(
            ["default", $"h-12 w-full {Round} border-border bg-muted px-5"],
            placeholder: "Type to the reception",
            ariaLabel: "Type to the reception",
            clearOnSubmit: true,
            disabled: closed != null || (onCall && !mine),
            onSubmit: async text =>
            {
                if (Typed.Cut(text) is { Length: > 0 } typed)
                {
                    (await CallAsync(ReactiveScope.ClientId))?.Line.Type(typed);
                }
            });
    });

    // Read from the saved state, so that the screen follows every change
    private IReadOnlyList<Booking> _hotelBookings => [.. Me.Bookings.Where(b => b.Leaves >= _hotel.Today).OrderBy(b => b.Arrives)];

    private string Sleeper(string room, DateOnly night) =>
        _hotelBookings.Any(b => b.Room == room && b.Sleeps(night)) ? "you" : Hotel.TakenByOthers(room, night) ? "others" : "nobody";

    private string About(string number, DateOnly night)
    {
        var type = Hotel.Rooms.First(r => r.Number == number).Type;
        return $"{type.Name} {number}, " + Sleeper(number, night) switch
        {
            "you" => "yours that night",
            "others" => "taken that night",
            _ => $"free, {Euros(type.Price)}",
        };
    }

    private static string Euros(decimal amount) => $"€{amount:0}";

    private static string Example(string language) => language[..2] switch
    {
        "fi" => "”Huone kahdelle viikonlopuksi, ja sauna lauantaina.”",
        "de" => "„Ein Zimmer für zwei am Wochenende, und am Samstag die Sauna.“",
        _ => "“A room for two this weekend, and the sauna on Saturday.”",
    };
}
