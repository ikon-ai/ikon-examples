/// <summary>Frames as bytes, as they travel and are kept.</summary>
public class TrackTests
{
    [Fact]
    public void Frames_come_back_to_the_millimetre()
    {
        var frames = Figure.Set(Movement.Lunge, [new RepPlan()]);
        var back = Track.Decode(Track.Encode(frames))!;

        Assert.Equal(frames.Count, back.Count);

        for (var i = 0; i < frames.Count; i += 7)
        {
            Assert.InRange(back[i].T - (frames[i].T - frames[0].T), -0.002 * (i + 1), 0.002 * (i + 1));

            for (var j = 0; j < Frame.Count; j++)
            {
                Assert.InRange((back[i].Joints[j] - frames[i].Joints[j]).Length, 0, 0.001);
                Assert.Equal(frames[i].Seen[j], back[i].Seen[j], 2);
            }
        }
    }

    [Fact]
    public void Bytes_that_are_not_whole_frames_are_refused()
    {
        Assert.Null(Track.Decode(new byte[Track.FrameBytes + 1]));
        Assert.Null(Track.ReadPoints(0, new byte[Track.PointBytes - 1]));
        Assert.NotNull(Track.ReadPoints(0, new byte[Track.PointBytes]));
    }

    [Fact]
    public void A_replay_of_a_rep_begins_before_it_and_ends_with_it()
    {
        var done = Sets.Play(Movement.Squat, new RepPlan(), new RepPlan()).Events.OfType<RepDone>().Last();

        Assert.True(done.Clip[0].T < done.Rep.Start);
        Assert.Equal(done.Rep.End, done.Clip[^1].T, 3);
        Assert.InRange(done.Clip.Count, 45, 110);
    }

    [Fact]
    public void A_sample_is_the_same_every_time()
    {
        var sample = Samples.Find("pushup-tiring")!;

        Assert.Equal(Track.Encode(Samples.Frames(sample)), Track.Encode(Samples.Frames(sample)));
    }
}
