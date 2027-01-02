/// <summary>
/// The tree's own rules, which the whole demo rests on: it grows the same way from the same start, a cut
/// takes everything the branch carries, wire carries a load, and a tree that is watered but never cut
/// outgrows its shape and loses a trunk to its own weight.
/// </summary>
public class BonsaiTests
{
    private static Bonsai Untended(int days)
    {
        var tree = new Bonsai();

        for (var day = 0; day < days; day++)
        {
            tree.Grow();
        }

        return tree;
    }

    [Fact]
    public void A_copy_grows_as_the_tree_would_and_leaves_the_tree_as_it_was()
    {
        var tree = Untended(20);
        var before = tree.Survey();
        var copy = tree.Copy();

        copy.Grow();
        var apart = tree.Survey();
        tree.Grow();

        Assert.Equal(before, apart);
        Assert.Equal(tree.Survey(), copy.Survey());
    }

    [Fact]
    public void A_saved_tree_comes_back_as_it_was_and_grows_on_the_same_way()
    {
        var tree = Untended(30);
        tree.Bend("Aiko", tree.Limbs().First(limb => limb.Parent >= 0).Id, up: 10, turn: 5);

        var back = Bonsai.Load(tree.Save());
        var same = back.Survey();
        back.Grow();
        tree.Grow();

        Assert.Equal(tree.Survey(), back.Survey());
        Assert.NotEqual(same, back.Survey());
        Assert.Throws<InvalidOperationException>(() => Bonsai.Load("{}"));
    }

    [Fact]
    public void A_pot_takes_another_tree_whole()
    {
        var mine = new Bonsai();
        var theirs = Untended(60);

        mine.Become(theirs);

        Assert.Equal(theirs.Survey(), mine.Survey());
        Assert.Empty(mine.Marks.Value);
    }

    [Fact]
    public void The_young_tree_stands_in_its_shape_with_every_trunk_held()
    {
        var shape = new Bonsai().Shape();

        Assert.Equal(3, shape.Trunks);
        Assert.Empty(shape.Outside);
        Assert.Empty(shape.Tipping);
        Assert.True(shape.Leaves >= Bonsai.EnoughLeaves);
    }

    [Fact]
    public void A_tree_that_is_only_watered_outgrows_its_shape()
    {
        var young = new Bonsai().Shape();
        var wild = new Bonsai();

        var outgrew = false;
        var worst = young.Score;

        // The tree gets slower to grow as it gets larger, so the days stop once it has shown both
        for (var day = 0; day < 500 && !(outgrew && worst < young.Score - 30); day++)
        {
            wild.Grow();

            // Watered, and nothing else: a tree left dry only withers
            if (wild.Sky.Value.Soil < 0.35)
            {
                wild.Water("Hana");
            }

            outgrew |= wild.Shape().Outside.Count > 5;
            worst = Math.Min(worst, wild.Shape().Score);
        }

        Assert.True(outgrew && worst < young.Score - 30, $"outgrew {outgrew}, worst {worst} from {young.Score}");
    }

    // Wires the crown of the fullest trunk down to one side, and wires everything it carries so that
    // nothing can sag or snap off: the whole load hangs far out from the foot and stays there
    private static (Bonsai Tree, Limb Foot, Limb Crown) Lopsided()
    {
        var tree = new Bonsai();
        var foot = tree.Limbs().Where(limb => limb.Parent < 0).MaxBy(limb => limb.Carries)!;
        var crown = tree.Limbs().Where(limb => limb.Parent == foot.Id).MaxBy(limb => limb.Carries)!;

        for (var bend = 0; bend < 2; bend++)
        {
            tree.Bend("Aiko", crown.Id, up: -Bonsai.MaxBend, turn: 0);
        }

        var carried = new HashSet<int> { crown.Id };

        foreach (var limb in tree.Limbs().Where(limb => carried.Contains(limb.Parent)))
        {
            carried.Add(limb.Id);
            tree.Bend("Aiko", limb.Id, up: 0, turn: 0);
        }

        return (tree, foot, crown);
    }

    private static void Pass(Bonsai tree, int days)
    {
        for (var day = 0; day < days; day++)
        {
            tree.Grow();

            if (tree.Sky.Value.Soil < 0.35)
            {
                tree.Water("Hana");
            }
        }
    }

    [Fact]
    public void A_trunk_whose_crown_is_wired_out_to_one_side_is_pulled_over_and_falls()
    {
        var (tree, foot, _) = Lopsided();
        var strain = tree.Limbs().First(limb => limb.Id == foot.Id).Strain;

        Pass(tree, Bonsai.WireDays);

        Assert.True(strain > 1 && tree.Fallen.Value > 0, $"strain {strain}, {tree.Fallen.Value} fell, now {tree.Limbs().First(limb => limb.Id == foot.Id).Strain} carrying {tree.Limbs().First(limb => limb.Id == foot.Id).Carries} of {foot.Carries}, marks {string.Join(' ', tree.Marks.Value.Select(mark => mark.What))}");
    }

    [Fact]
    public void The_same_trunk_stands_when_its_load_is_taken_off_in_time()
    {
        var (tree, foot, crown) = Lopsided();

        tree.Cut("Kenji", crown.Id);
        var strain = tree.Limbs().First(limb => limb.Id == foot.Id).Strain;
        Pass(tree, Bonsai.WireDays);

        Assert.True(strain < 1 && tree.Fallen.Value == 0, $"strain {strain}, {tree.Fallen.Value} fell");
    }

    [Fact]
    public void A_cut_takes_the_branch_and_all_it_carries_and_the_foot_of_a_trunk_cannot_be_cut()
    {
        var tree = new Bonsai();
        var limb = tree.Limbs().First(limb => limb.Parent >= 0 && limb.Carries is > 0 and < 8);
        var segments = tree.Limbs().Count;

        tree.Cut("Kenji", limb.Id);

        Assert.Equal(segments - limb.Carries - 1, tree.Limbs().Count);
        Assert.DoesNotContain(tree.Limbs(), left => left.Id == limb.Id || left.Parent == limb.Id);
        Assert.Equal(limb.Carries + 1, tree.Marks.Value[^1].Fallen.Count);
        Assert.Throws<InvalidOperationException>(() => tree.Cut("Kenji", tree.Limbs().First(foot => foot.Parent < 0).Id));
    }

    [Fact]
    public void A_wire_carries_the_branch_so_it_no_longer_sags_and_a_bend_too_far_is_refused()
    {
        var tree = new Bonsai();
        var limb = tree.Limbs().Where(limb => limb.Parent >= 0).MaxBy(limb => limb.Sag)!;

        tree.Bend("Aiko", limb.Id, up: 15, turn: 0);

        var wired = tree.Limbs().First(other => other.Id == limb.Id);
        Assert.True(limb.Sag > 5);
        Assert.Equal(0, wired.Sag);
        Assert.True(wired.Wired);
        Assert.True(wired.Tip.Y > limb.Tip.Y);
        Assert.Throws<InvalidOperationException>(() => tree.Bend("Aiko", limb.Id, Bonsai.MaxBend + 1, 0));
    }

    [Fact]
    public void A_pinched_tip_grows_no_longer()
    {
        var tree = new Bonsai();
        var tip = tree.Limbs().First(limb => limb.IsTip && limb.Parent >= 0);

        tree.Pinch("Kenji", tip.Id);

        for (var day = 0; day < 5; day++)
        {
            tree.Grow();
        }

        var later = tree.Limbs().FirstOrDefault(limb => limb.Id == tip.Id);
        Assert.True(later is null || (later.IsTip && Vector3.Distance(later.Base, later.Tip) <= Vector3.Distance(tip.Base, tip.Tip) + 0.001f));
    }

    [Fact]
    public void Taking_load_off_a_trunk_eases_the_pull_on_its_foot()
    {
        var tree = new Bonsai();
        var foot = tree.Limbs().Where(limb => limb.Parent < 0).MaxBy(limb => limb.Strain)!;
        var heaviest = tree.Limbs().Where(limb => limb.Trunk == foot.Trunk && limb.Parent == foot.Id).MaxBy(limb => limb.Load)!;

        tree.Cut("Kenji", heaviest.Id);

        Assert.True(tree.Limbs().First(limb => limb.Id == foot.Id).Strain < foot.Strain);
    }
}
