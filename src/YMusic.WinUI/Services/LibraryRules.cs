#nullable enable

using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace YMusic.WinUI.Services;

internal static class LibraryRules
{
    // Both endpoints return either result.library.tracks, result.tracks or a result array.
    // Never cache a malformed payload as a successfully loaded empty library.
    internal static bool TryReadTrackIds(JsonElement root, out List<string> ids)
    {
        ids = new();
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("result", out var tracks))
            return false;
        if (tracks.ValueKind == JsonValueKind.Object && tracks.TryGetProperty("library", out var library))
            tracks = library;
        if (tracks.ValueKind == JsonValueKind.Object && tracks.TryGetProperty("tracks", out var nested))
            tracks = nested;
        if (tracks.ValueKind != JsonValueKind.Array) return false;

        foreach (var item in tracks.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object || !item.TryGetProperty("id", out var id))
                return false;
            string? value = id.ValueKind switch
            {
                JsonValueKind.String => id.GetString(),
                JsonValueKind.Number => id.GetRawText(),
                _ => null
            };
            if (string.IsNullOrWhiteSpace(value)) return false;
            ids.Add(value);
        }
        return true;
    }

    internal static bool MatchesPosition(int expectedRevision, int revision, int index,
        string expectedId, IReadOnlyList<string> trackIds)
        => expectedRevision > 0 && expectedRevision == revision &&
           index >= 0 && index < trackIds.Count && !string.IsNullOrWhiteSpace(expectedId) &&
           string.Equals(trackIds[index], expectedId, StringComparison.Ordinal);

    internal static bool MatchesRecording(string title, string artists, long duration,
        string candidateTitle, string candidateArtist, long candidateDuration)
    {
        if (duration <= 0 || candidateDuration <= 0 || Math.Abs(duration - candidateDuration) > 3000)
            return false;

        string normalizedTitle = Normalize(title);
        string normalizedArtist = Normalize(candidateArtist);
        return normalizedTitle.Length > 0 && normalizedTitle == Normalize(candidateTitle) &&
               normalizedArtist.Length > 0 &&
               (normalizedArtist == Normalize(artists) || normalizedArtist == Normalize(artists.Split(',')[0]));
    }

    private static string Normalize(string value) =>
        Regex.Replace(value.Normalize(NormalizationForm.FormKC).ToLowerInvariant(), @"[^\p{L}\p{M}\p{N}]", "");

    // Count occurrences, not just unique IDs. One returned entry cannot confirm two inserts.
    internal static int CountConfirmed(IEnumerable<string> requestedIds, IEnumerable<string> actualIds)
    {
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var id in requestedIds)
        {
            var key = id.Split(':')[0];
            if (key.Length > 0) counts[key] = counts.GetValueOrDefault(key) + 1;
        }
        int confirmed = 0;
        foreach (var id in actualIds)
        {
            var key = id.Split(':')[0];
            if (counts.GetValueOrDefault(key) <= 0) continue;
            counts[key]--;
            confirmed++;
        }
        return confirmed;
    }
}
