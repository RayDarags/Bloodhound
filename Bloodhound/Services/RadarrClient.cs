using System;
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading.Tasks;

namespace Bloodhound
{
    public sealed class RadarrClient
    {
        private readonly HttpClient _http;

        public RadarrClient(HttpClient http, PluginConfiguration cfg)
        {
            _http = http ?? throw new ArgumentNullException(nameof(http));

            var baseUrl = (cfg.RadarrUrl ?? "").TrimEnd('/');
            if (!baseUrl.EndsWith("/api/v3", StringComparison.OrdinalIgnoreCase))
            {
                baseUrl += "/api/v3";
            }

            _http.BaseAddress = new Uri(baseUrl + "/");
            _http.DefaultRequestHeaders.Remove("X-Api-Key");
            if (!string.IsNullOrWhiteSpace(cfg.RadarrApiKey))
                _http.DefaultRequestHeaders.Add("X-Api-Key", cfg.RadarrApiKey);

            _http.Timeout = TimeSpan.FromSeconds(15);
        }

        // ---- Lookups ----

        // can return null from Radarr; controller already coalesces to Array.Empty<object>()
        public Task<object[]?> Lookup(string term)
            => _http.GetFromJsonAsync<object[]>(
                $"movie/lookup?term={Uri.EscapeDataString(term ?? string.Empty)}");

        // single movie or null if not found
        public async Task<dynamic?> LookupByTmdb(int tmdbId)
        {
            if (tmdbId <= 0) return null;

            // Radarr supports term=tmdb:<id>
            var arr = await _http.GetFromJsonAsync<object[]>($"movie/lookup?term=tmdb:{tmdbId}")
                      .ConfigureAwait(false);
            return (arr is { Length: > 0 }) ? arr[0] : null;
        }

        // ---- Library / metadata ----

        public Task<dynamic[]?> GetAllMovies()
            => _http.GetFromJsonAsync<dynamic[]>("movie");

        public Task<dynamic[]?> GetQualityProfiles()
            => _http.GetFromJsonAsync<dynamic[]>("qualityprofile");

        public Task<dynamic[]?> GetRootFolders()
            => _http.GetFromJsonAsync<dynamic[]>("rootfolder");

        // ---- Actions ----

        public async Task<dynamic?> AddMovie(object payload)
        {
            var resp = await _http.PostAsJsonAsync("movie", payload).ConfigureAwait(false);
            resp.EnsureSuccessStatusCode();
            return await resp.Content.ReadFromJsonAsync<dynamic>().ConfigureAwait(false);
        }

        public Task<dynamic[]?> Queue()
            => _http.GetFromJsonAsync<dynamic[]>("queue");
    }
}
