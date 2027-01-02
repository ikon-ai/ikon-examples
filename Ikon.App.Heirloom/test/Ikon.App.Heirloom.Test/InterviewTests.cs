public class AskingTests
{
    private static readonly HashSet<string> Said = [.. Words.Of("My brother Tom and I lived in a house in Whitby in 1952 with Arthur, whose laugh filled the kitchen. My mother and father worked every Sunday when I was a boy, mending clocks.")];
    private static readonly HashSet<string> None = [];

    [Theory]
    [InlineData("What did the kitchen smell like?")]
    [InlineData("What was Tom like as a boy?")]
    [InlineData("Where in Whitby was the house?")]
    [InlineData("What happened in 1952?")]
    [InlineData("What did Arthur's laugh sound like?")]
    [InlineData("What did you do on a Sunday?")]
    [InlineData("What did your mother and father do for work?")]
    [InlineData("What did a clock sound like in that kitchen?")]
    public void A_short_open_question_about_what_they_said_is_asked(string question)
    {
        Assert.Null(Asking.WhyNot(question, Said, None));
    }

    // The reason goes back to the model for its second attempt, so each row is held to its own
    [Theory]
    [InlineData("Smell?", "length")]
    [InlineData("What did the kitchen smell like on those mornings when your mother was baking and the whole of the family was still asleep upstairs in bed?", "length")]
    [InlineData("That sounds hard. What happened next?", "more than one question")]
    [InlineData("What did it smell like? And who was there?", "more than one question")]
    [InlineData("What did it smell like", "more than one question")]
    [InlineData("What did your mother sing, and what did the kitchen smell like?", "more than one question")]
    [InlineData("Who was there and how did you get home?", "more than one question")]
    [InlineData("What do you remember about the room, or about the day Tom was born?", "a word they did not use")]
    [InlineData("Was it a house or a flat?", "a word they did not use")]
    [InlineData("Was it Tom or Arthur in the kitchen?", "a word they did not use")]
    [InlineData("What did the clocks look like, with the small gears and springs spread across the table?", "a word they did not use")]
    [InlineData("What was the garden like?", "a word they did not use")]
    [InlineData("You must have been frightened, what did you do?", "presumes")]
    [InlineData("It was cold, wasn't it?", "presumes")]
    [InlineData("What do you remember that sounds like home?", "presumes")]
    [InlineData("What was Margaret like?", "a name they did not give")]
    [InlineData("What happened in 1953?", "a figure they did not give")]
    [InlineData("How did you feel when you left London?", "a name they did not give")]
    public void A_question_that_presumes_adds_a_name_or_a_figure_or_is_more_than_one_is_not_asked(string question, string reason)
    {
        Assert.Equal(reason, Asking.WhyNot(question, Said, None));
    }

    [Fact]
    public void A_question_is_not_asked_twice_whatever_its_punctuation()
    {
        var asked = new HashSet<string> { Asking.Same("What did it smell like there?") };

        Assert.NotNull(Asking.WhyNot("What did it smell like, there?", Said, asked));
    }

    [Theory]
    [InlineData("", "What was Grandad like?")]
    [InlineData("Maya", "Hi")]
    [InlineData("Maya", "What was it like? See www.example.com")]
    [InlineData("Maya", "Write to me at maya@example.com please")]
    [InlineData("Maya", "Is bit.ly/abc your page?")]
    public void A_readers_question_needs_a_name_and_a_question_and_no_address(string from, string text)
    {
        Assert.NotNull(FamilyQuestion.WhyNot(from, text));
    }

    [Fact]
    public void A_readers_ordinary_question_can_be_left()
    {
        Assert.Null(FamilyQuestion.WhyNot("Maya", "What was Grandad like when you first met him?"));
    }

    [Fact]
    public void A_question_that_was_passed_over_goes_to_the_end_and_one_that_is_gone_does_not_come_back()
    {
        var (maya, tom) = (new FamilyQuestion("q1", "Maya", "What was Grandad like?"), new FamilyQuestion("q2", "Tom", "Where was the farm?"));
        var waiting = new List<FamilyQuestion> { maya, tom };

        FamilyQuestion.ToTheEnd(waiting, maya);
        Assert.Equal([tom, maya], waiting);

        // Maya deleted her data while her question was being asked, and a refresh of the list has dropped it
        waiting.Remove(maya);
        FamilyQuestion.ToTheEnd(waiting, maya);
        Assert.Equal([tom], waiting);
    }
}

public class InterviewTests
{
    private static readonly Dictionary<Chapter, int> Empty = [];
    private static readonly FamilyQuestion FromMaya = new("q1", "Maya", "What was Grandad like?");

    [Fact]
    public void An_answer_to_a_question_that_has_been_replaced_brings_no_question_and_the_new_one_stays()
    {
        var interview = new Interview();
        interview.Begin(null, Empty);
        var answered = interview.Number;

        // The answer is still being written down when the teller asks for another question
        var asked = interview.Skip(Empty);
        var late = interview.AnsweredAt(answered, Chapter.Childhood, null, "What did the street sound like?", Empty, "said1");

        Assert.Null(late);
        Assert.Same(asked, interview.Now);
        Assert.Equal(answered + 1, interview.Number);

        // An answer to the question on the page is followed as ever, and the follow-up remembers the passage it was written from
        var next = interview.AnsweredAt(interview.Number, asked.About, null, "What did the street sound like?", Empty, "said2");
        Assert.Equal(PutKind.Written, next!.Kind);
        Assert.Equal("said2", next.Follows);
    }

    [Fact]
    public void The_same_typed_words_are_an_answer_to_a_question_once()
    {
        var interview = new Interview();
        interview.Begin(null, Empty);

        Assert.True(interview.Takes("We lived in Whitby."));
        Assert.False(interview.Takes("we lived in Whitby"));
        Assert.True(interview.Takes("We lived in Leeds."));

        // What was not put in the book after all can be sent again
        interview.GivesBack("We lived in Whitby.");
        Assert.True(interview.Takes("We lived in Whitby."));

        // Under another question the same words are another answer
        interview.Skip(Empty);
        Assert.True(interview.Takes("We lived in Whitby."));
    }

    [Fact]
    public void A_first_sitting_begins_with_childhood()
    {
        var interview = new Interview();

        var put = interview.Begin(null, Empty);

        Assert.Equal(PutKind.Opener, put.Kind);
        Assert.Equal(Chapter.Childhood, put.About);
        Assert.Equal(1, interview.Number);
    }

    [Fact]
    public void A_later_sitting_opens_the_chapter_with_the_least_in_it()
    {
        var interview = new Interview();
        interview.Remember([Ready.Opener(Chapter.Childhood)]);

        var put = interview.Begin(null, new Dictionary<Chapter, int> { [Chapter.Childhood] = 9, [Chapter.Family] = 4, [Chapter.School] = 1, [Chapter.Work] = 0 });

        Assert.Equal(Chapter.Work, put.About);
    }

    [Fact]
    public void A_readers_question_is_the_first_of_a_sitting()
    {
        var put = new Interview().Begin(FromMaya, Empty);

        Assert.Equal(PutKind.Family, put.Kind);
        Assert.Same(FromMaya, put.Family);
        Assert.Contains("Maya", put.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void A_readers_question_that_comes_in_waits_until_the_subject_has_had_its_answers()
    {
        var interview = new Interview();
        interview.Begin(null, Empty);

        Assert.True(interview.WantsFollowUp(isFamilyWaiting: true));
        var first = interview.Answered(Chapter.Childhood, FromMaya, "What did the street sound like?", Empty);
        Assert.False(interview.WantsFollowUp(isFamilyWaiting: true));
        var second = interview.Answered(Chapter.Childhood, FromMaya, "What did the house look like?", Empty);

        Assert.Equal(PutKind.Written, first.Kind);
        Assert.Equal(PutKind.Family, second.Kind);
    }

    [Fact]
    public void After_enough_follow_ups_the_interviewer_opens_another_chapter()
    {
        var interview = new Interview();
        interview.Begin(null, Empty);
        var kinds = new List<PutKind>();
        Put? last = null;

        for (var i = 0; i < Interview.AnswersOnOneSubject; i++)
        {
            Assert.Equal(i + 1 < Interview.AnswersOnOneSubject, interview.WantsFollowUp(isFamilyWaiting: false));
            last = interview.Answered(Chapter.Childhood, null, null, new Dictionary<Chapter, int> { [Chapter.Childhood] = i + 1 });
            kinds.Add(last.Kind);
        }

        Assert.All(kinds.Take(Interview.AnswersOnOneSubject - 1), k => Assert.Equal(PutKind.FollowUp, k));
        Assert.Equal(PutKind.Opener, last!.Kind);
        Assert.NotEqual(Chapter.Childhood, last.About);
    }

    [Fact]
    public void The_chapter_that_the_answers_went_to_is_not_the_one_opened_next()
    {
        var interview = new Interview();
        interview.Begin(null, Empty);
        Put? last = null;

        // Asked about childhood, the teller talked about their family: family is the chapter in hand, though its opener was never asked
        for (var i = 0; i < Interview.AnswersOnOneSubject; i++)
        {
            last = interview.Answered(Chapter.Family, null, null, new Dictionary<Chapter, int> { [Chapter.Childhood] = 50, [Chapter.School] = 50 });
        }

        Assert.Equal(PutKind.Opener, last!.Kind);
        Assert.NotEqual(Chapter.Family, last.About);
    }

    [Fact]
    public void Another_question_opens_a_different_chapter()
    {
        var interview = new Interview();
        var first = interview.Begin(null, Empty);

        var next = interview.Skip(Empty);

        Assert.Equal(PutKind.Opener, next.Kind);
        Assert.NotEqual(first.About, next.About);
        Assert.Equal(2, interview.Number);
    }

    [Fact]
    public void A_written_follow_up_that_was_asked_before_is_replaced_by_one_of_the_interviewers_own()
    {
        var interview = new Interview();
        interview.Begin(null, Empty);
        interview.Answered(Chapter.Childhood, null, "What did the street sound like?", Empty);

        var put = interview.Answered(Chapter.Childhood, null, "What did the street sound like?", Empty);

        Assert.Equal(PutKind.FollowUp, put.Kind);
    }

    [Fact]
    public void Over_a_long_interview_no_two_questions_in_a_row_are_the_same_and_every_chapter_is_opened()
    {
        var random = new Random(7);
        var interview = new Interview();
        var filled = new Dictionary<Chapter, int>();
        var put = interview.Begin(null, filled);
        var opened = new HashSet<Chapter> { put.About };

        for (var i = 0; i < 400; i++)
        {
            var before = put.Text;
            put = random.Next(10) == 0 ? interview.Skip(filled) : interview.Answered(put.About, null, null, filled);
            filled[put.About] = filled.GetValueOrDefault(put.About) + random.Next(4);

            Assert.NotEqual(before, put.Text);
            Assert.Equal(i + 2, interview.Number);

            if (put.Kind == PutKind.Opener)
            {
                opened.Add(put.About);
            }
        }

        Assert.Equal(Chapters.All.Count, opened.Count);
    }

    [Fact]
    public void A_press_made_for_another_sitting_or_before_a_deletion_is_stale()
    {
        var made = new Moment(3, "sitting-a");

        Assert.True(made.IsStill(new Moment(3, "sitting-a")));
        Assert.False(made.IsStill(new Moment(3, "sitting-b")));
        Assert.False(made.IsStill(new Moment(4, "sitting-a")));
        Assert.False(made.IsStill(new Moment(3, "")));
    }
}
