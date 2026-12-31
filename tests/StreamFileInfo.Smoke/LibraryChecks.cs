using System.Text.Json;
using YMusic.WinUI.Services;

internal static class LibraryChecks
{
    public static void Run(Action<bool, string> check)
    {
        check(!LibraryRules.MatchesPosition(7, 8, 1, "B", ["X", "A", "B"]), "Reject a changed playlist revision");
        check(!LibraryRules.MatchesPosition(7, 7, 1, "B", ["A", "", "B"]), "Do not remove an unresolved position");
        check(LibraryRules.MatchesPosition(7, 7, 2, "B", ["B", "", "B"]), "Resolve an exact duplicate occurrence");
        check(!LibraryRules.MatchesPosition(7, 7, 3, "B", ["B"]), "Reject an invalid playlist index");

        check(LibraryRules.MatchesRecording("Ветер!", "Артист, Гость", 180000, "ветер", "АРТИСТ", 181200),
            "Allow punctuation and small duration differences");
        check(!LibraryRules.MatchesRecording("A", "Artist", 180000, "B", "Artist", 180000), "Reject a different song");
        check(!LibraryRules.MatchesRecording("A", "Artist", 180000, "A", "Other", 180000), "Reject a cover by another artist");
        check(!LibraryRules.MatchesRecording("A", "Artist", 180000, "A", "Artist", 210000), "Reject a different duration");
        check(!LibraryRules.MatchesRecording("A", "Artist", 0, "A", "Artist", 0), "Reject missing duration");
        check(LibraryRules.CountConfirmed(["A", "A", "B:10"], ["A", "B", "X"]) == 2, "Count actual copies after a partial import");

        using var missing = JsonDocument.Parse("""{"result":{}}""");
        using var empty = JsonDocument.Parse("""{"result":{"library":{"tracks":[]}}}""");
        using var loaded = JsonDocument.Parse("""{"result":[{"id":123},{"id":"456:7"}]}""");
        check(!LibraryRules.TryReadTrackIds(missing.RootElement, out _), "Do not cache a malformed library response");
        check(LibraryRules.TryReadTrackIds(empty.RootElement, out var ids) && ids.Count == 0, "Accept a truly empty library");
        check(LibraryRules.TryReadTrackIds(loaded.RootElement, out ids) && ids.SequenceEqual(["123", "456:7"]), "Read direct arrays and mixed ID types");
    }
}
