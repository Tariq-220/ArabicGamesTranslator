// SPDX-License-Identifier: AGPL-3.0-only
using System.Collections.Concurrent;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using GameTranslator.Core;

namespace GameTranslator.Translation;

public sealed partial class SharedDialogueMemory
{
    public const string Origin = "https://dex-community-translation-memory.pearlypause512.chatgpt.site";
    private static readonly HttpClient Http = new(new HttpClientHandler { AllowAutoRedirect = false })
    {
        BaseAddress = new Uri(Origin), Timeout = TimeSpan.FromSeconds(5), MaxResponseContentBufferSize = 4_000_000,
    };
    private readonly ConcurrentDictionary<string, TranslationCache> memories = new();
    private readonly ConcurrentDictionary<string, byte> loaded = new();
    private readonly ConcurrentQueue<Pair> pending = new();
    private readonly Func<string?> token;
    private readonly string directory;
    private int flushing;
    private sealed record Pair(string Game, string Source, string Arabic);

    public SharedDialogueMemory(string directory, Func<string?> token)
    {
        this.directory = directory;
        this.token = token;
    }

    public void Start(string game)
    {
        if (loaded.TryAdd(game, 0)) _ = Task.Run(() => DownloadAsync(game));
    }

    public string? Find(string game, string source) =>
        memories.TryGetValue(game, out var cache) && cache.TryGet(source, out var translated) ? translated : null;

    private async Task DownloadAsync(string game)
    {
        string path = Path.Combine(directory, "shared-dialogue.jsonl");
        void Read()
        {
            if (!File.Exists(path)) return;
            var cache = new TranslationCache(targetLanguage:"ar");
            SessionTranslationMemory.ImportDialogueHistory(path, game, cache);
            if (cache.Count > 0) memories[game] = cache;
        }
        try
        {
            Read();
            using var response = await Http.GetAsync("/v1/pack").ConfigureAwait(false);
            if (!response.IsSuccessStatusCode) return;
            var bytes = await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
            if (bytes.Length is <= 0 or > 4_000_000) return;
            Directory.CreateDirectory(directory);
            string temp = Path.Combine(directory, Guid.NewGuid() + ".tmp");
            try
            {
                await File.WriteAllBytesAsync(temp, bytes).ConfigureAwait(false);
                var updated = new TranslationCache(targetLanguage:"ar");
                SessionTranslationMemory.ImportDialogueHistory(temp, game, updated);
                File.Move(temp, path, overwrite:true);
                memories[game] = updated;
            }
            finally { File.Delete(temp); }
        }
        catch (Exception error) when (error is HttpRequestException or IOException or UnauthorizedAccessException or TaskCanceledException) {}
    }

    [GeneratedRegex(@"https?://|www\.|[\w.+-]+@[\w.-]+\.[a-z]{2,}|\b(?:bearer|api[_ -]?key|password)\b|(?:\d[ -]?){8}", RegexOptions.IgnoreCase)]
    private static partial Regex Sensitive();

    public void Offer(string game, string source, string arabic)
    {
        string? gameId = CommunityCorrections.GameKey(game) switch
        {
            "grand theft auto vi" => "gta6",
            "rdr2" => "rdr2",
            _ => null,
        };
        if (gameId is null || source.Length is < 2 or > 500 || arabic.Length is < 2 or > 800 ||
            Sensitive().IsMatch(source) || Sensitive().IsMatch(arabic) ||
            !ArabicOutputQuality.Accepts(source, arabic) || ArabicRegister.NeedsRephrase(source, arabic)) return;
        if (pending.Count >= 64) pending.TryDequeue(out _);
        pending.Enqueue(new Pair(gameId, source, arabic));
        if (Interlocked.CompareExchange(ref flushing, 1, 0) == 0) _ = Task.Run(FlushAsync);
    }

    private async Task FlushAsync()
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(30)).ConfigureAwait(false);
            while (!pending.IsEmpty)
            {
                string? credential = token();
                if (string.IsNullOrEmpty(credential))
                {
                    pending.Clear();
                    return;
                }
                var batch = new List<Pair>();
                while (batch.Count < 16 && pending.TryDequeue(out var pair)) batch.Add(pair);
                if (batch.Count == 0) return;
                using var request = new HttpRequestMessage(HttpMethod.Post, "/v1/contribute");
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", credential);
                request.Content = JsonContent.Create(batch);
                using var response = await Http.SendAsync(request).ConfigureAwait(false);
                if (!response.IsSuccessStatusCode)
                {
                    if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized) pending.Clear();
                    return;
                }
            }
        }
        catch (Exception error) when (error is HttpRequestException or IOException or UnauthorizedAccessException or TaskCanceledException) {}
        finally { Interlocked.Exchange(ref flushing, 0); }
    }
}
