using YMusic.WinUI.Services;

internal static class PlaybackChecks
{
    public static void Run(Action<bool, string> check)
    {
        List<int>[] permutations =
        [
            [0, 1, 2], [0, 2, 1], [1, 0, 2], [1, 2, 0], [2, 0, 1], [2, 1, 0]
        ];
        foreach (var order in permutations)
        {
            int start = PlaybackOrder.FirstAvailable(order, _ => true);
            check(start == 0 && order.Skip(start).Count() == 3, $"Shuffle all starts at the front of {string.Join(",", order)}");
        }
        check(PlaybackOrder.FirstAvailable([2, 0, 1], i => i != 2) == 1, "Shuffle skips an unavailable first entry");
        check(PlaybackOrder.FirstAvailable([2, 0, 1], _ => false) == -1, "No available shuffled track");

        var queue = Enumerable.Range(0, 10).ToList();
        var playOrder = queue.ToList();
        int current = 0;
        for (int step = 1; step <= 996; step++)
        {
            current++;
            if (playOrder.Count - current > 4) continue;
            PlaybackOrder.TrimWaveHistory(queue, playOrder, ref current);
            playOrder.AddRange(Enumerable.Range(queue.Count, 10));
            queue.AddRange(Enumerable.Range(queue[^1] + 1, 10));
        }
        check(current == PlaybackOrder.WaveHistoryLimit && queue.Count == current + 14,
            "Long wave retains bounded back history, current track and upcoming tracks");
        check(queue[playOrder[current]] == 996 && queue[playOrder[current - 1]] == 995 &&
            queue[playOrder[current + 1]] == 997, "Wave trim preserves previous, current and next");

        // Nontrivial permutation with duplicate metadata. Occurrences must keep their identity.
        var tracks = Enumerable.Range(0, 155).Select(i => new { Title = i % 3 }).ToList();
        var mixed = Enumerable.Range(0, tracks.Count).OrderBy(i => i * 19 % tracks.Count).ToList();
        current = 135;
        var expected = mixed.Skip(current - PlaybackOrder.WaveHistoryLimit).Select(i => tracks[i]).ToList();
        PlaybackOrder.TrimWaveHistory(tracks, mixed, ref current);
        check(mixed.Count == expected.Count && mixed.Select((q, i) => ReferenceEquals(tracks[q], expected[i])).All(x => x),
            "Wave trim preserves shuffled duplicate occurrences");
    }
}
