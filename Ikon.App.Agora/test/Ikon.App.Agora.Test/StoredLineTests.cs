using System.Text.Json;
using Ikon.Agentic.Live;

// A room loads its last lines from agora_lines, where each line is JSON written by an earlier build. A
// line that can no longer be parsed is skipped, so renaming a field or an enum value would silently lose
// the room's history.
public class StoredLineTests
{
    [Theory]
    [InlineData("Noted", ReplyState.Noted)]
    [InlineData("Asked", ReplyState.Asked)]
    [InlineData("Answered", ReplyState.Answered)]
    [InlineData("Steered", ReplyState.Steered)]
    [InlineData("Stopped", ReplyState.Stopped)]
    public void A_line_saved_with_a_receipt_word_loads_with_its_reply_state(string word, ReplyState expected)
    {
        var saved = $$"""
            {"id":"l3","seq":3,"kind":"Person","who":"Ana","text":"What would you charge per seat?","at":"2026-11-05T12:00:00+00:00","receipt":"{{word}}","understood":"Question"}
            """;

        var line = JsonSerializer.Deserialize<RoomLine>(saved, AgoraApp.StoreJson)!;

        line.ReplyState.Should().Be(expected);
        line.Understood.Should().Be(MessageKind.Question);
        JsonSerializer.Serialize(line, AgoraApp.StoreJson).Should().Contain($"\"receipt\":\"{word}\"", "older builds read the same rows back");
    }
}
