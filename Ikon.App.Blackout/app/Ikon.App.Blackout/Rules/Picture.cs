/// <summary>Which pictures the server opens at all. A picture's size is read from the start of its file before any of it is decoded.</summary>
public static class Picture
{
    public const int Smallest = 120;

    /// <summary>The page makes a picture at most 1280 across before it sends it. A file of a few bytes can claim to be 20,000 across, and decoding that would take all of the server's memory.</summary>
    public const int Largest = 2560;

    /// <returns>Why a picture of this size is not opened, or null.</returns>
    public static string? WhyNot(int width, int height) => width < Smallest || height < Smallest ? "That picture is very small. Try again."
        : width > Largest || height > Largest ? "That picture is too large. Try again."
        : null;
}
