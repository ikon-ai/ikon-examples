namespace Ikon.App.Reframe.Test;

public class CropTest
{
    private static readonly Shape _tall = Shape.Of("9:16");

    [Theory]
    [InlineData(1920, 1080, "9:16", 608, 1080, true)]
    [InlineData(1080, 1920, "16:9", 1080, 608, false)]
    [InlineData(1080, 1920, "9:16", 1080, 1920, false)]
    [InlineData(1000, 1000, "1:1", 1000, 1000, true)]
    [InlineData(853, 480, "9:16", 270, 480, true)]
    public void The_window_is_the_largest_even_sized_one_that_fits(int width, int height, string shape, int expectedWidth, int expectedHeight, bool slidesX)
    {
        var window = Crop.WindowFor(width, height, Shape.Of(shape), zoom: 1, cross: 0.5);

        Assert.Equal((expectedWidth, expectedHeight, slidesX), (window.Width, window.Height, window.SlidesX));
    }

    [Fact]
    public void A_smaller_window_stays_inside_the_frame_at_both_ends_of_its_free_axis()
    {
        var top = Crop.WindowFor(1920, 1080, _tall, zoom: 0.5, cross: 0);
        var bottom = Crop.WindowFor(1920, 1080, _tall, zoom: 0.5, cross: 1);

        Assert.Equal(0, top.CrossOffset);
        Assert.Equal(1080, bottom.CrossOffset + bottom.Height);
    }

    [Fact]
    public void The_window_glides_to_a_key_and_jumps_to_a_cut()
    {
        CropKey[] keys = [new(0, 0.2, true), new(2, 0.6, false), new(4, 0.9, true)];

        Assert.Equal(0.4, Crop.CentreAt(keys, 1), 6);
        Assert.Equal(0.6, Crop.CentreAt(keys, 3.99), 6);
        Assert.Equal(0.9, Crop.CentreAt(keys, 4), 6);
        Assert.Equal(0.9, Crop.CentreAt(keys, 60), 6);
    }

    // The preview uses CentreAt and the export uses the expression, so they have to agree everywhere
    [Fact]
    public void The_export_follows_the_same_curve_as_the_preview()
    {
        CropKey[] keys = [new(0.5, 0.3, true), new(2, 0.55, false), new(3.2, 0.4, false), new(5, 0.95, true), new(7, 0.7, false)];
        string expression = Crop.OffsetExpression(keys, 1920, 608);

        for (double at = 0; at < 8; at += 0.137)
        {
            double expected = Math.Clamp(Crop.CentreAt(keys, at) * 1920 - 304, 0, 1920 - 608);
            Assert.Equal(expected, Expression.Evaluate(expression, at), 0.5);
        }
    }

    [Fact]
    public void A_key_set_beside_a_scene_change_lands_on_it_as_a_cut()
    {
        var keys = Crop.WithKey([], cuts: [4.0], at: 4.12, centre: 0.7);

        Assert.Equal([new CropKey(4.0, 0.7, true)], keys);
    }

    [Fact]
    public void Moving_the_window_again_at_the_same_moment_moves_the_key_and_keeps_its_cut()
    {
        CropKey[] keys = [new(0, 0.5, true), new(3, 0.2, false)];

        Assert.Equal([new CropKey(0, 0.8, true), new CropKey(3, 0.2, false)], Crop.WithKey(keys, [], 0.1, 0.8));
    }

    [Fact]
    public void A_still_subject_is_held_and_a_moving_one_is_followed_at_one_speed()
    {
        var keys = Crop.FitKeys(
            [(0, 4), (4, 10)],
            [(0, 0.6, 0.30), (0, 2, 0.31), (0, 3.4, 0.30), (1, 5, 0.40), (1, 7, 0.50), (1, 9, 0.60)]);

        Assert.Equal(3, keys.Count);
        Assert.Equal(0.303, keys[0].Centre, 3);
        Assert.Equal((4.0, true), (keys[1].At, keys[1].Cut));
        Assert.Equal(0.35, keys[1].Centre, 3);
        Assert.False(keys[2].Cut);
        Assert.Equal(0.05, (keys[2].Centre - keys[1].Centre) / (keys[2].At - keys[1].At), 3);
    }

    [Fact]
    public void A_flash_shorter_than_half_a_second_is_not_a_scene_of_its_own()
    {
        Assert.Equal([(0.0, 3.2), (3.2, 8.0)], Crop.Scenes([3.0, 3.2], 8));
    }
}
