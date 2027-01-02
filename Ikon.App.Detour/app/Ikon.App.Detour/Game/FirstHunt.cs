/// <summary>The hunt that is ready when the page opens. No AI is needed for it.</summary>
public static class FirstHunt
{
    // Where Sofiankatu begins, a narrow street that opens in front of the white cathedral
    public static readonly Spot Start = new(1445, 1562);

    public static readonly Hunt Hunt = new("first", "Five places to begin with", Start, 0,
    [
        new Clue("helsinki-cathedral", "I wear white all year and five green hats, and I make everybody climb my stairs. Start with me.", "Look up. The biggest green dome in the city is just ahead."),
        new Clue("central-railway-station", "Four stone giants hold my lamps. They have never caught a train, and thousands of people do it behind their backs.", "Look for a tall clock tower and a round arch."),
        new Clue("kamppi-chapel", "I am a wooden bowl in the middle of the noise. There are no windows in my wall, and inside it is quiet.", "It is round, it is made of wood, and it stands on an open square."),
        new Clue("havis-amanda", "I stand in the water with nothing on, and I look back over my shoulder. Sea lions keep me company.", "A fountain, where the long park meets the harbour."),
        new Clue("the-ferris-wheel", "I go round all day and never get anywhere, but I have the best view of the ships.", "Big, white and round. You can see it from across the harbour."),
    ]) { IsChecked = true };
}
