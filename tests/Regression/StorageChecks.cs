using System.Net;
using System.Text.Json;
using YMusic.WinUI.Models;
using YMusic.WinUI.Services.Implementations;

internal static class StorageChecks
{
    private sealed class LocalAudio : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(new byte[2048]) });
    }

    private static void CheckPlaybackStorage(string root, Action<bool, string> check)
    {
        var storage = new PlaybackStateStorageService(root);
        var track = new Track { Id = "123" };
        var snapshot = new PlaybackSessionState
        {
            Queue = [track, track], PlayOrder = [0, 1], OrderIndex = 0, CurrentTrack = track, PositionSeconds = 12
        };
        storage.SavePlaybackState(snapshot);
        var queue = Path.Combine(root, "playback_state.json");
        var position = Path.Combine(root, "playback_position.json");
        using (File.Open(queue, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            storage.SavePlaybackPosition(track.Id, 0, 23.5);
            check(storage.LoadPlaybackState()?.PositionSeconds == 23.5, "Position can be saved with a read-only queue");
        }
        storage.SavePlaybackPosition(track.Id, 1, 25);
        check(storage.LoadPlaybackState()?.PositionSeconds == 12, "Checkpoint for a different occurrence is ignored");
        File.WriteAllText(position, "bad data");
        check(storage.LoadPlaybackState()?.Queue.Count == 2, "A malformed checkpoint preserves the queue");
        storage.SavePlaybackPosition(track.Id, 0, 30);
        storage.SavePlaybackState(snapshot);
        check(storage.LoadPlaybackState()?.PositionSeconds == 12, "Full save supersedes a previous checkpoint");
        storage.SavePlaybackPosition(track.Id, 0, 31);
        storage.ClearPlaybackState();
        check(!File.Exists(position) && !File.Exists(queue), "Logout clears both playback files");
    }

    public static async Task RunAsync(Action<bool, string> check)
    {
        var fixture = Directory.CreateTempSubdirectory("WinYandex-Storage-");
        try
        {
            string root = fixture.FullName;
            CheckPlaybackStorage(root, check);
            using var http = new HttpClient(new LocalAudio());
            using var api = new YandexMusicService(httpClient: http);
            var settings = new SettingsService(api, root);
            var destination = Path.Combine(root, "settings.json");
            Directory.CreateDirectory(destination);
            settings.PreferredQuality = AudioQualityPreference.Mp3Preferred;
            check(!settings.TryFlush() && settings.HasSaveError, "Settings reports a blocked destination");
            Directory.Delete(destination);
            settings.Flush();
            check(!settings.HasSaveError && JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(destination))?.PreferredQuality ==
                AudioQualityPreference.Mp3Preferred, "Flush retries the original unsaved settings");

            var legacy = Directory.CreateDirectory(Path.Combine(root, "legacy")).FullName;
            var personal = Path.Combine(root, "personal.mp3");
            var files = new[]
            {
                personal, Path.Combine(legacy, "notes.txt"), Path.Combine(legacy, "Audio", "notes.mp3"),
                Path.Combine(legacy, "Audio", "temp_backup.part"), Path.Combine(legacy, "TempDecrypted", "dec_notes.mp3")
            };
            foreach (var file in files)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                File.WriteAllText(file, "private");
            }
            const string index = "audio_cache_index.json";
            var metadata = new AudioCacheMetadata();
            foreach (var (id, path) in new[] { ("1", personal), ("2", "../personal.mp3"), ("3", "Audio/notes.mp3") })
                metadata.Entries[id + "|mp3"] = new AudioCacheEntry
                {
                    TrackId = id, QualityKey = "mp3", Codec = "mp3", BitrateInKbps = 320,
                    FileSizeBytes = 7, RelativePath = path
                };
            File.WriteAllText(Path.Combine(legacy, index), JsonSerializer.Serialize(metadata));
            settings.AudioCacheLocation = legacy;
            settings.Flush();
            var isolatedDefault = Path.Combine(root, "default");
            using var cache = new AudioCacheService(settings, http, isolatedDefault);
            var quality = new StreamAudioQuality { Codec = "mp3", BitrateInKbps = 320 };
            const string url = "https://test.invalid/audio";
            var original = await cache.CacheTrackAsync("123", url, quality);
            check(original != null && File.Exists(original) && cache.GetCachedTrackCount() == 1,
                "Only real entries are indexed after legacy cache startup");
            await cache.ClearCacheAsync();
            check(!File.Exists(original) && files.All(path => File.ReadAllText(path) == "private"),
                "Clear removes owned tracks but leaves unrelated files and unsafe index paths alone");

            var collision = Path.Combine(cache.AudioDirectory, "789_mp3_mp3_320.mp3");
            File.WriteAllText(collision, "keep");
            await cache.CacheTrackAsync("789", url, quality);
            await cache.ClearCacheAsync();
            check(File.ReadAllText(collision) == "keep", "Downloads cannot replace unrelated files with cache-like names");

            original = await cache.CacheTrackAsync("456", url, quality) ?? throw new Exception("Test download failed");
            var chosen = Directory.CreateDirectory(Path.Combine(root, "target")).FullName;
            var managed = Path.Combine(chosen, "WinYandex.Cache");
            var audio = Directory.CreateDirectory(Path.Combine(managed, "Audio")).FullName;
            var conflict = Path.Combine(audio, Path.GetFileName(original));
            File.WriteAllText(conflict, "different");
            bool refused = false;
            try { await cache.ChangeCacheLocationAsync(chosen); }
            catch (IOException) { refused = true; }
            check(refused && File.Exists(original) && File.ReadAllText(conflict) == "different" && cache.CacheDirectory == legacy,
                "File collision leaves both copies intact and keeps the original location");
            File.Move(conflict, conflict + ".saved");
            var foreignIndex = Path.Combine(managed, index);
            File.WriteAllText(foreignIndex, "{}");
            refused = false;
            try { await cache.ChangeCacheLocationAsync(chosen); }
            catch (JsonException) { refused = true; }
            catch (IOException) { refused = true; }
            check(refused && File.Exists(original) && File.ReadAllText(foreignIndex) == "{}",
                "An unrelated index is never replaced");
            File.Move(foreignIndex, foreignIndex + ".saved");
            File.Move(destination, destination + ".bak");
            Directory.CreateDirectory(destination);
            refused = false;
            try { await cache.ChangeCacheLocationAsync(chosen); }
            catch (IOException) { refused = true; }
            check(refused && File.Exists(original) && cache.CacheDirectory == legacy &&
                settings.AudioCacheLocation == legacy, "Failed settings commit preserves the original cache and location");
            Directory.Delete(destination);
            File.Move(destination + ".bak", destination);
            await cache.ChangeCacheLocationAsync(chosen);
            check(cache.CacheDirectory == managed && !File.Exists(original) &&
                cache.TryGetCachedTrack("456", out var copy, out _, false) && copy == conflict &&
                File.ReadAllBytes(copy).SequenceEqual(new byte[2048]) && files.All(File.Exists),
                "A retried migration publishes a verified copy under the dedicated child directory");
            File.WriteAllText(conflict, "replaced after indexing");
            refused = false;
            try { await cache.ClearCacheAsync(); }
            catch (IOException) { refused = true; }
            check(refused && File.ReadAllText(conflict) == "replaced after indexing",
                "Clear reports an indexed file of unexpected size and does not delete it");
            await cache.ChangeCacheLocationAsync(Path.Combine(root, "empty"), moveExistingFiles: false);
            check(cache.GetCachedTrackCount() == 0 && File.Exists(conflict),
                "Changing folders without moving does not reuse the previous index");

            var update = new UpdateInfo
            {
                LatestVersion = "1.2.3", Status = UpdateCheckStatus.Available,
                IsReadyToInstall = true, IsVelopackUpdate = true
            };
            check(!update.CanApplyOnExit("auto", "1.2.3", "1.2.3"), "Skip overrides automatic and approved installation");
            check(update.CanApplyOnExit("auto", "1.2.2", null) && update.CanApplyOnExit("notify", "", "1.2.3") &&
                !update.CanApplyOnExit("notify", "", "1.2.2"), "Only the approved release installs in notify mode");
            check(new UpdateInfo().Status == UpdateCheckStatus.Failed, "An incomplete check does not imply up-to-date");
        }
        finally
        {
            if (fixture.Parent?.FullName == Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath())) &&
                fixture.Name.StartsWith("WinYandex-Storage-", StringComparison.Ordinal))
                fixture.Delete(recursive: true);
        }
    }
}
