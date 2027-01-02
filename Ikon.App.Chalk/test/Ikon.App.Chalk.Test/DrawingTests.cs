public class DrawingTests
{
    private static double Work(string formula, params (string, double)[] names) => Formula.Parse(formula).Value(names.ToDictionary(n => n.Item1, n => n.Item2));

    [Theory]
    [InlineData("2+3*4", 14)]
    [InlineData("-2^2", -4)]
    [InlineData("2^-1", 0.5)]
    [InlineData("2^3^2", 512)]
    [InlineData("10-4-3", 3)]
    [InlineData("12/2/3", 2)]
    [InlineData("(1+2)*-3", -9)]
    [InlineData("1>2?5:2>1?7:9", 7)]
    [InlineData("mod(-1,4)", 3)]
    [InlineData("clamp(9,0,5)", 5)]
    [InlineData("atan2(1,0)-pi/2", 0)]
    public void A_formula_follows_the_rules_of_arithmetic(string formula, double value) => Assert.Equal(value, Work(formula), 9);

    [Theory]
    [InlineData("2+")]
    [InlineData("sin 3")]
    [InlineData("min(1)")]
    [InlineData("a;b")]
    [InlineData("(1")]
    [InlineData("1 2")]
    public void What_is_not_a_formula_is_refused(string text) => Assert.Throws<FormatException>(() => Formula.Parse(text));

    [Fact]
    public void The_minus_after_the_unary_minus_binds_as_in_school() => Assert.Equal(-1, Work("-a+b", ("a", 3), ("b", 2)));

    [Fact]
    public void Every_block_can_be_drawn_with_its_own_numbers()
    {
        foreach (var block in Blocks.All.Where(b => b.Name != "sketch"))
        {
            var text = block.Name switch
            {
                "graph" => "graph y=\"x^2\"",
                "timeline" => "timeline from=1900 to=2000\nevent 1903 \"Flight\"\nevent 1969 \"Moon\"",
                _ => block.Name,
            };
            Assert.All(Scene.Read(text).Work(Scene.Read(text).Start).Values, v => Assert.True(double.IsFinite(v)));
        }
    }

    [Fact]
    public void The_first_line_sets_the_numbers_and_the_names()
    {
        var scene = Scene.Read("balance left=80 left_at=2.5 left_name=\"Big cat\" fixed=left later=distances");
        Assert.Equal(80, scene.Start["left"]);
        Assert.Equal(2.5, scene.Start["left_at"]);
        Assert.Equal("Big cat", scene.Options["left_name"]);
        Assert.DoesNotContain(scene.Free, k => k.Name == "left");
        Assert.Equal(["distances"], scene.Later);
    }

    [Fact]
    public void A_graph_works_out_the_height_and_the_slope_at_its_point()
    {
        var scene = Scene.Read("graph y=\"a*x^2\" from=0 to=10 at=3\nknob a \"Bend\" 0..4 step 1 = 2");
        var all = scene.Work(scene.Start);
        Assert.Equal(18, all["value"], 6);
        Assert.Equal(12, all["slope"], 3);
    }

    [Theory]
    [InlineData("volcano")]
    [InlineData("balance left=1000")]
    [InlineData("fraction top=10 bottom=30")]
    [InlineData("sketch\nknob a \"A\" 0..10 = 12\ncircle c at=50,30 r=a")]
    [InlineData("sketch\nknob a \"A\" 0..10 = 5\npicture c at=50,30 size=10 is=dragon")]
    [InlineData("balance\nlet x2 = 3")]
    [InlineData("balance\nknob cheese \"Cheese\" 0..3 = 1")]
    [InlineData("graph")]
    [InlineData("graph y=\"b*x\"")]
    [InlineData("balance fixed=left,left_at,right,right_at")]
    [InlineData("sketch\nknob a \"A\" 0..10 = 5\ncircle c at=50,30 r=q")]
    [InlineData("sketch\nknob a \"A\" 0..10 = 5\ncircle c at=500,30 r=3")]
    [InlineData("sketch\nknob a \"A\" 0..10 = 5\nline l from=1,1 to=5,5\ndrag b at=5,5")]
    [InlineData("sketch\nknob a \"A\" 0..10 = 0\nline l from=1,1 to=5/a,5")]
    public void A_drawing_that_cannot_be_made_is_refused(string text) => Assert.Throws<FormatException>(() => Scene.Read(text));

    [Fact]
    public void A_sketch_keeps_commas_inside_functions_in_one_place()
    {
        var scene = Scene.Read("sketch\nknob a \"A\" 0..10 = 5\nlet half = a/2\narrow push from=min(a,3),max(1,2) to=50+half,30 color=coral dashed\ndrag a at=50+half,30");
        var item = scene.Items[0];
        Assert.Equal(("push", "coral", true), (item.Name, item.Color, item.IsDashed));
        Assert.Equal(3, item.Numbers["from_x"].Value(scene.Work(scene.Start)));
        Assert.Equal(52.5, item.Numbers["to_x"].Value(scene.Work(scene.Start)));
    }

    [Fact]
    public void A_goal_is_reached_by_any_numbers_that_make_it_true()
    {
        var scene = Scene.Read("balance left=60 left_at=2 right=20 right_at=2 fixed=left,right");
        var goal = Goal.Of("tilt == 0", scene);
        Assert.False(goal.IsReached(scene, scene.Start));
        Assert.True(goal.IsReached(scene, goal.Solution));
        Assert.True(goal.IsReached(scene, new Dictionary<string, double>(scene.Start) { ["left_at"] = 1, ["right_at"] = 3 }));
        Assert.False(goal.IsReached(scene, new Dictionary<string, double>(scene.Start) { ["left_at"] = 1, ["right_at"] = 3.5 }));
    }

    [Theory]
    [InlineData("tilt < 0")]
    [InlineData("tilt > 5000")]
    [InlineData("left == 3")]
    [InlineData("tilt")]
    [InlineData("weight == 3")]
    [InlineData("t > 3")]
    public void A_goal_that_is_no_use_is_refused(string test) => Assert.Throws<FormatException>(() => Goal.Of(test, Scene.Read("balance left=60 right=20 fixed=left,right")));

    [Fact]
    public void Both_halves_of_a_goal_count()
    {
        var scene = Scene.Read("orbit distance=4 speed=1");
        var goal = Goal.Of("distance < 2 and roundness > 0.95 and roundness < 1.05", scene);
        Assert.False(goal.IsReached(scene, new Dictionary<string, double> { ["distance"] = 1.5, ["speed"] = 1 }));
        Assert.True(goal.IsReached(scene, goal.Solution));
    }

    [Fact]
    public void Loose_ways_of_writing_a_drawing_are_understood()
    {
        var sketch = Scene.Read("sketch\nknob far \"Far\" 0..50 step 1\nline ground from=5,8 to=95,8\ncircle ball at=20+far,20 r=5 fill later=ball\ndrag far at=20+far,20");
        Assert.Equal(["ball"], sketch.Later);
        Assert.Equal(0, sketch.Start["far"]);

        var graph = Scene.Read("graph y=\"r*x\"\nknob r \"Rate\" 1..5 step 1 = 2\nfixed=r");
        Assert.Equal(["at"], graph.Free.Select(k => k.Name));
    }

    [Fact]
    public void A_goal_can_be_reached_in_either_of_two_ways()
    {
        var scene = Scene.Read("light sun=45");
        var goal = Goal.Of("sun < 10 or sun > 80", scene);
        Assert.True(goal.IsReached(scene, new Dictionary<string, double> { ["sun"] = 5 }));
        Assert.True(goal.IsReached(scene, new Dictionary<string, double> { ["sun"] = 85 }));
        Assert.False(goal.IsReached(scene, new Dictionary<string, double> { ["sun"] = 45 }));
    }

    [Fact]
    public void The_answer_shown_is_the_smallest_move_from_where_the_drawing_is()
    {
        var goal = Goal.Of("roundness > 0.96 and roundness < 1.04", Scene.Read("orbit distance=2.5 speed=2"));
        Assert.Equal(2.5, goal.Solution["distance"]);
        Assert.Equal(1.3, goal.Solution["speed"], 6);
    }

    [Fact]
    public void An_opening_shows_the_question_with_pictures_that_exist()
    {
        var scene = Scene.Opening("  Why do birds sing? ", ["bird", "dragon", "tree", "sun", "moon"]);
        Assert.Equal("Why do birds sing?", scene.Title);
        Assert.Equal(["bird", "tree", "sun"], scene.Parts);
    }

    [Fact]
    public void A_fraction_alone_has_nothing_to_move_for_a_second_one()
    {
        var alone = Scene.Read("fraction top=0 bottom=4 kind=pie");
        Assert.Equal(["top", "bottom"], alone.Free.Select(k => k.Name));
        Assert.Equal(["whole", "pieces"], alone.Parts);
        Assert.Equal(4, Scene.Read("fraction second=yes").Free.Count());
    }
}
