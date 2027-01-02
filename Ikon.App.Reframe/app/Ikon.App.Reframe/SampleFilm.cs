/// <summary>The video a new person sees first, already cropped, so the app shows what it does at once.</summary>
internal static class SampleFilm
{
    public const string Id = "sample";

    public static readonly Film Film = new(Id, "Big Buck Bunny", "sample.mp4", VideoState.Ready,
        Width: 1280, Height: 720, Duration: 23.667, HasAudio: true, Keys:
        [
            new(0, 0.35, true), new(1.662, 0.523, true), new(4.412, 0.329, true), new(9.67, 0.466, false),
            new(9.87, 0.283, true), new(13.245, 0.52, true), new(16.078, 0.3, true), new(18.578, 0.55, true),
            new(19.62, 0.5, true), new(20.828, 0.55, true),
        ],
        Cuts: [1.662, 4.412, 9.87, 13.245, 16.078, 18.578, 19.62, 20.828]);
}
