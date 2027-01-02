/// <summary>What strangers see of a trail.</summary>
public class TrailTests
{
    private readonly Sky _sky = new(Given.World);
    private readonly Pilot _painter;
    private Pilot _other;
    private double _now = 1000;

    public TrailTests()
    {
        _painter = Join(_sky, 1);
        _other = Join(_sky, 2);
    }

    private Pilot Join(Sky sky, int id, string? userId = null) => sky.Join(id, userId ?? $"user {id}", $"Pilot {id}", id, Given.Dawn, _now);

    /// <summary>Lets time pass for everybody, with one step a second.</summary>
    /// <param name="turn">Degrees to the right each second.</param>
    private List<TrailLook> Fly(Sky sky, Pilot pilot, int seconds, float turn)
    {
        List<TrailLook> looks = [];

        for (var i = 0; i < seconds; i++)
        {
            _now++;
            var (x, z) = Geo.Ahead(pilot.Fix.X, pilot.Fix.Z, pilot.Fix.Yaw, 45);
            pilot.Fix = Given.Flying(_now, x, 700, z, pilot.Fix.Yaw + turn);
            pilot.Trail.Watch(pilot.Fix);

            foreach (var other in sky.Pilots.Where(p => p != pilot))
            {
                other.Fix = other.Fix with { At = _now };
            }

            sky.Tick(_now, 600, Given.Dawn);
            looks.AddRange(sky.TrailsToCheck(_now).Where(l => l.Pilot == pilot).Select(l => l.Look));
        }

        return looks;
    }

    private FixFlags Shown(Pilot pilot) => _sky.Shown(_now).Single(p => p.Id == pilot.Id).Fix.Flags;

    private int Dots(Pilot viewer) => _sky.SeenBy(viewer, _painter, _now).Sum(s => s.Count);

    private int Released() => _sky.TrailsReleased(_now).Where(r => r.Pilot == _painter).Sum(r => r.Strokes.Sum(s => s.Count));

    private void Pass(TrailLook look) => _painter.Watch.Answer(look, true, _now);

    [Fact]
    public void A_trail_that_could_be_a_drawing_is_looked_at_and_a_way_is_not()
    {
        Assert.Empty(Fly(_sky, _painter, 120, 1));
        var look = Assert.Single(Fly(_sky, _painter, 20, 20));
        Assert.True(look.Whole.Sum(s => s.Count) > look.Part.Sum(s => s.Count));
    }

    [Fact]
    public void Letters_of_straight_lines_are_a_drawing_too()
    {
        void Line(float x, float z, float toX, float toZ)
        {
            _sky.Tick(++_now, 600, Given.Dawn);
            _painter.Trail.Break();

            for (var i = 0; i <= 10; i++)
            {
                _painter.Fix = Given.Flying(_now, x + (toX - x) * i / 10, 700, z + (toZ - z) * i / 10);
                _painter.Trail.Watch(_painter.Fix);
            }
        }

        _other.Fix = _other.Fix with { At = _now };
        Line(0, 0, 300, 0);
        Line(300, 100, 0, 100);
        Line(0, 0, 0, 300);
        Assert.Single(_sky.TrailsToCheck(_now), l => l.Pilot == _painter);
    }

    [Fact]
    public void Nobody_is_looked_at_alone_or_among_friends()
    {
        var friends = new Sky(Given.World, isForFriends: true);
        var friend = Join(friends, 1);
        Join(friends, 2);
        Assert.Empty(Fly(friends, friend, 60, 20));
        Assert.Equal(friend.Trail.Strokes(_now).Sum(s => s.Count), friends.SeenBy(friends.Find(2)!, friend, _now).Sum(s => s.Count));
        Assert.False(friends.Shown(_now).Single(p => p.Id == 1).Fix.Flags.HasFlag(FixFlags.Held));

        _sky.Leave(2);
        Join(_sky, 3, _painter.UserId);
        Assert.Empty(Fly(_sky, _painter, 60, 20));
    }

    [Fact]
    public void A_refused_trail_is_gone_for_others_and_the_next_one_shows_after_a_pause_that_grows()
    {
        double Refuse()
        {
            var look = Assert.Single(Fly(_sky, _painter, 30, 20));
            _painter.Watch.Answer(look, false, _now);
            var refusedAt = _now;
            Assert.True(Shown(_painter).HasFlag(FixFlags.Refused));
            Assert.False(Shown(_painter).HasFlag(FixFlags.Trail));
            Assert.Equal(0, Dots(_other));
            Assert.True(Dots(_painter) > 0);

            while (Shown(_painter).HasFlag(FixFlags.Refused))
            {
                Fly(_sky, _painter, 1, 0);
            }

            // Only what was drawn after the pause
            Assert.InRange(Dots(_other), 0, 3);
            Assert.True(Shown(_painter).HasFlag(FixFlags.Trail));
            return _now - refusedAt;
        }

        var first = Refuse();
        Assert.True(first >= 60);
        Assert.True(Refuse() >= first * 1.9);
    }

    [Fact]
    public void Coming_back_does_not_end_the_pause()
    {
        _painter.Watch.Answer(Fly(_sky, _painter, 30, 20)[0], false, _now);
        _sky.Leave(1);
        var again = Join(_sky, 5, _painter.UserId);
        again.Fix = again.Fix with { At = _now };
        Assert.True(Shown(again).HasFlag(FixFlags.Refused));
    }

    // Strangers must not see a drawing that nobody has checked, and a sky where nothing shows until it was checked would not be live
    [Fact]
    public void Strangers_see_a_way_at_once_and_a_drawing_only_once_it_was_checked()
    {
        Assert.Empty(Fly(_sky, _painter, 60, 0));
        Assert.Equal(Dots(_painter), Dots(_other));
        Assert.Equal(FixFlags.Trail, Shown(_painter));

        // A circle. Its beginning could still be a turn on the way
        var look = Assert.Single(Fly(_sky, _painter, 30, 20));
        var before = Dots(_other);
        Assert.Equal(FixFlags.Trail | FixFlags.Held, Shown(_painter));
        Assert.InRange(Dots(_painter) - before, 15, 20);
        Assert.Equal(0, Released());

        Pass(look);
        var released = Released();
        Assert.InRange(released, 5, 12);
        Assert.InRange(Dots(_other) - before, released - 2, released);
        Assert.Equal(0, Released());

        // Off to somewhere else: the way shows at once again, with what was flown of it meanwhile
        var end = Assert.Single(Fly(_sky, _painter, 60, 0));
        Assert.Equal(FixFlags.Trail, Shown(_painter));
        Assert.True(Released() > 20);
        var held = Dots(_painter) - Dots(_other);
        Assert.InRange(held, 5, 25);

        // The end of the circle shows once it was looked at too
        Pass(end);
        Assert.InRange(Released(), held, held + 2);
        Assert.Equal(Dots(_painter), Dots(_other));
    }

    [Fact]
    public void What_cannot_be_checked_stays_held_back_until_a_check_works_again()
    {
        var look = Fly(_sky, _painter, 30, 20)[0];
        var before = Dots(_other);
        _painter.Watch.Answer(look, null, _now);
        Assert.Equal(before, Dots(_other));
        Assert.Equal(0, Released());

        Pass(Assert.Single(Fly(_sky, _painter, 30, 20)));
        Assert.True(Dots(_other) > before + 20);
        Assert.True(Released() > 20);
    }

    [Fact]
    public void Looks_are_seldom_and_without_one_a_drawing_stays_held_back()
    {
        List<double> times = [];

        for (var i = 0; i < 120; i++)
        {
            foreach (var look in Fly(_sky, _painter, 1, 20))
            {
                times.Add(_now);
                Pass(look);
            }
        }

        Assert.InRange(times.Count, 4, 6);
        Assert.All(times.Zip(times.Skip(1)), t => Assert.True(t.Second - t.First >= 20));

        while (_painter.Standing.TakeLook(_now))
        {
        }

        var before = Dots(_other);
        Assert.Empty(Fly(_sky, _painter, 80, 20));
        Assert.True(Shown(_painter).HasFlag(FixFlags.Held));
        Assert.Equal(before, Dots(_other));
    }

    [Fact]
    public void Nobody_is_looked_at_more_than_90_times_an_hour()
    {
        var standing = new Standing();
        Assert.Equal(90, Enumerable.Range(0, 3500).Count(second => standing.TakeLook(second)));
        Assert.True(standing.TakeLook(3601));
    }

    [Fact]
    public void Who_arrives_gets_of_a_drawing_only_what_was_checked()
    {
        _sky.Leave(2);
        Fly(_sky, _painter, 150, 20);
        _other = Join(_sky, 3);
        Assert.Equal(0, Dots(_other));

        // The oldest part comes first, and the rest right after it
        Pass(Assert.Single(Fly(_sky, _painter, 1, 20)));
        Assert.InRange(Dots(_other), 85, 95);
        Pass(Assert.Single(Fly(_sky, _painter, 1, 20)));
        Assert.InRange(Dots(_other), 145, 152);
    }

    [Fact]
    public void A_page_that_hides_a_pilot_gets_nothing_of_their_trail_and_their_own_page_draws_it_itself()
    {
        Assert.True(_sky.Follows(_other, _painter));
        Assert.False(_sky.Follows(_painter, _painter));
        _sky.Hide(_other, _painter.Id);
        Assert.False(_sky.Follows(_other, _painter));
    }

    [Fact]
    public void Somebody_hidden_has_no_trail_and_no_name_of_their_own_also_when_they_come_back()
    {
        Fly(_sky, _painter, 10, 0);
        Assert.Null(_sky.Hide(_other, 1));
        Assert.Equal(0, Dots(_other));
        Assert.Equal([1], _sky.HiddenFrom(_other));
        _sky.Leave(1);
        var again = Join(_sky, 7, _painter.UserId);
        Assert.Equal([7], _sky.HiddenFrom(_other));
        Assert.Equal(Callsign.For(again.Color, 7), _sky.NameFor(_other, 7));
        Assert.Empty(_sky.HiddenFrom(again));

        // And also when the one who hid them comes back
        _sky.Leave(2);
        Assert.Equal([7], _sky.HiddenFrom(Join(_sky, 8, _other.UserId)));
    }

    [Fact]
    public void A_drawing_is_kept_with_the_lines_of_those_who_are_here_and_not_hidden()
    {
        Fly(_sky, _painter, 30, 0);
        IReadOnlyList<string> Drawers() => [.. _sky.DrawingOf(_other, _painter.Trail.Strokes(_now), _now).Select(s => s.By).Distinct()];
        Assert.Equal([_other.UserId, _painter.UserId], Drawers());

        // Their page has gone quiet
        _now += 10;
        _sky.Tick(_now, 600, Given.Dawn);
        Assert.Equal([_other.UserId], Drawers());

        _painter.Fix = _painter.Fix with { At = _now };
        Assert.Equal([_other.UserId, _painter.UserId], Drawers());
        _sky.Hide(_other, _painter.Id);
        Assert.Equal([_other.UserId], Drawers());
    }

    [Fact]
    public void Neither_oneself_nor_a_computer_can_be_hidden()
    {
        var myOtherPage = Join(_sky, 9, _other.UserId);
        Assert.NotNull(_sky.Hide(_other, myOtherPage.Id));
        Assert.NotNull(_sky.Hide(_other, -1));
        Assert.Empty(_other.Standing.Hides);
    }

    [Fact]
    public void The_radio_does_not_speak_of_a_wave_from_somebody_hidden()
    {
        IEnumerable<string> Heard(bool isHidden)
        {
            var sky = new Sky(Given.World);
            var (me, them) = (Join(sky, 1), Join(sky, 2));
            me.Fix = Given.Flying(_now, 0, 700, 0);
            them.Fix = Given.Flying(_now, 50, 700, 0);
            them.HasFlown = true;

            if (isHidden)
            {
                sky.Hide(me, 2);
            }

            sky.Tick(_now, 600, Given.Dawn);
            sky.Hear(2, them.Placing, them.Fix with { At = _now + 0.1, Flags = FixFlags.Wave });
            return sky.Tick(_now + 0.2, 600, Given.Dawn).OfType<SkyNews.Say>().Where(s => s.Line.To == 1).Select(s => s.Line.Phrase);
        }

        Assert.Contains("wave", Heard(false));
        Assert.DoesNotContain("wave", Heard(true));
    }
}
