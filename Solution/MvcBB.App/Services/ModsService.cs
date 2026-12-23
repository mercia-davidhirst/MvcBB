using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Caching.Memory;
using MvcBB.App.Exceptions;
using MvcBB.App.Interfaces;
using MvcBB.ModKit;
using MvcBB.Shared.Models.Mod;

namespace MvcBB.App.Services
{
    /// <summary>Client for the mod-registry endpoints on MvcBB.API (see ModsController).</summary>
    public class ModsService : IModsService
    {
        private static readonly TimeSpan CacheDuration = TimeSpan.FromSeconds(10);

        private readonly HttpClient _httpClient;
        private readonly IHttpContextAccessor _httpContextAccessor;
        private readonly IMemoryCache _cache;
        private static readonly JsonSerializerOptions _jsonOptions = new()
        {
            PropertyNameCaseInsensitive = true
        };

        private readonly ILogger<ModsService>? _logger;

        // Last enabled-mod list fetched successfully; fallback while the API is down.
        private static HashSet<string>? _lastKnownEnabledModIds;

        public ModsService(IHttpClientFactory httpClientFactory, IHttpContextAccessor httpContextAccessor, IMemoryCache cache,
            ILogger<ModsService>? logger = null)
        {
            _logger = logger;
            _httpClient = httpClientFactory.CreateClient("MvcBBApi");
            _httpContextAccessor = httpContextAccessor;
            _cache = cache;
        }

        public async Task<IEnumerable<ModRecord>> GetAllAsync()
        {
            AttachAdminToken();
            var response = await _httpClient.GetAsync("api/mods");
            response.EnsureSuccessStatusCode();

            var content = await response.Content.ReadAsStringAsync();
            return JsonSerializer.Deserialize<IEnumerable<ModRecord>>(content, _jsonOptions) ?? Array.Empty<ModRecord>();
        }

        public async Task SetEnabledAsync(string id, bool enabled)
        {
            AttachAdminToken();
            var response = await _httpClient.PostAsync($"api/mods/{id}/{(enabled ? "enable" : "disable")}", content: null);
            response.EnsureSuccessStatusCode();

            // The API's own cache self-invalidates on toggle, but this process's
            // locally-cached copy (used by nav rendering and the App-side
            // ModEnabledFilter) won't notice until this is cleared too.
            _cache.Remove(ModCacheKeys.EnabledModIds);
        }

        public async Task<HashSet<string>> GetEnabledModIdsAsync()
        {
            if (_cache.TryGetValue(ModCacheKeys.EnabledModIds, out HashSet<string>? cached) && cached != null)
                return cached;

            try
            {
                var response = await _httpClient.GetAsync("api/mods/enabled");
                response.EnsureSuccessStatusCode();

                var content = await response.Content.ReadAsStringAsync();
                var enabledIds = JsonSerializer.Deserialize<HashSet<string>>(content, _jsonOptions) ?? new HashSet<string>();

                _cache.Set(ModCacheKeys.EnabledModIds, enabledIds, CacheDuration);
                _lastKnownEnabledModIds = enabledIds;
                return enabledIds;
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
            {
                // API unavailable: the layout calls this on every page, so fall back
                // to the last good list (or none) rather than failing the page. The
                // fallback isn't cached, so the next request tries the API again.
                _logger?.LogWarning(ex, "Could not load enabled mods from the API; using {Source}.",
                    _lastKnownEnabledModIds != null ? "last known list" : "an empty list");
                return _lastKnownEnabledModIds ?? new HashSet<string>();
            }
        }

        private void AttachAdminToken()
        {
            var token = _httpContextAccessor.HttpContext?.User.FindFirst("api_token")?.Value
                ?? throw new SessionExpiredException();
            _httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }
    }
}
