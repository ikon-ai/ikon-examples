/// <summary>What in a sentence its source does not confirm (<see cref="Figures.Unproven"/>). Shortlist checks a model's question to a supplier this way, against the requirement it asks about.</summary>
public enum Why
{
    /// <summary>It has a number that the source does not have, or has it with another unit, or a date whose day or year is another.</summary>
    Number,

    /// <summary>It names a month or a weekday that the source does not name.</summary>
    Date,

    /// <summary>It has a name that is not in the source.</summary>
    Name,
}
