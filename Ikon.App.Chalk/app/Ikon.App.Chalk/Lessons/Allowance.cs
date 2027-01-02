/// <summary>What one person has asked today. Writing and speaking a lesson costs money, so a day has an end. An evening of questions doesn't come near it.</summary>
public sealed record Allowance(DateOnly Day, int Lessons = 0, int Questions = 0)
{
    public const int MostLessons = 20;

    /// <summary>Questions during a lesson, which are answered on its board.</summary>
    public const int MostQuestions = 60;

    public Allowance On(DateOnly today) => Day == today ? this : new Allowance(today);

    public string? WhyNotLesson() => Lessons >= MostLessons ? $"You have had {MostLessons} new lessons today. Come back tomorrow for more, or open one that you have." : null;

    public string? WhyNotQuestion() => Questions >= MostQuestions ? "That's a lot of questions for one day. Ask more tomorrow." : null;
}
