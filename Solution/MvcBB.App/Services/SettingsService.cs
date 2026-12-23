using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using MvcBB.App.Exceptions;
using MvcBB.App.Extensions;
using MvcBB.App.Interfaces;
using MvcBB.Shared.Models.Settings;

namespace MvcBB.App.Services
{
    public class SettingsService : ISettingsService
    {
        private readonly HttpClient _httpClient;
        private readonly IHttpContextAccessor _httpContextAccessor;
        private static readonly JsonSerializerOptions _jsonOptions = new()
        {
            PropertyNameCaseInsensitive = true
        };

        private readonly ILogger<SettingsService>? _logger;

        // Last display settings fetched successfully, shared by all requests. Used
        // as a fallback so the layout (which needs these on every page) keeps
        // rendering while the API is restarting, recycling or briefly overloaded.
        private static DisplaySettings? _lastKnownDisplaySettings;

        public SettingsService(IHttpClientFactory httpClientFactory, IHttpContextAccessor httpContextAccessor,
            ILogger<SettingsService>? logger = null)
        {
            _httpClient = httpClientFactory.CreateClient("MvcBBApi");
            _httpContextAccessor = httpContextAccessor;
            _logger = logger;
        }

        public async Task<DisplaySettings> GetDisplaySettingsAsync()
        {
            try
            {
                var response = await _httpClient.GetAsync("api/settings/display");
                response.EnsureSuccessStatusCode();

                var content = await response.Content.ReadAsStringAsync();
                var settings = JsonSerializer.Deserialize<DisplaySettings>(content, _jsonOptions)
                    ?? new DisplaySettings();
                _lastKnownDisplaySettings = settings;
                return settings;
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
            {
                // API unavailable (e.g. 503 while starting up): don't take every page
                // down with it. Fall back to the last good copy, or defaults.
                _logger?.LogWarning(ex, "Could not load display settings from the API; using {Source}.",
                    _lastKnownDisplaySettings != null ? "last known settings" : "defaults");
                return _lastKnownDisplaySettings ?? new DisplaySettings();
            }
        }

        public async Task UpdateDisplaySettingsAsync(DisplaySettings settings)
        {
            _httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", GetCurrentUserToken());

            var json = JsonSerializer.Serialize(settings);
            var content = new StringContent(json, Encoding.UTF8, "application/json");

            var response = await _httpClient.PutAsync("api/settings/display", content);
            response.EnsureSuccessOrSessionExpired();
            _lastKnownDisplaySettings = settings;
        }

        public async Task<PasswordPolicy> GetPasswordPolicyAsync()
        {
            var response = await _httpClient.GetAsync("api/settings/password-policy");
            response.EnsureSuccessStatusCode();

            var content = await response.Content.ReadAsStringAsync();
            return JsonSerializer.Deserialize<PasswordPolicy>(content, _jsonOptions)
                ?? new PasswordPolicy();
        }

        public async Task UpdatePasswordPolicyAsync(PasswordPolicy policy)
        {
            _httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", GetCurrentUserToken());

            var json = JsonSerializer.Serialize(policy);
            var content = new StringContent(json, Encoding.UTF8, "application/json");

            var response = await _httpClient.PutAsync("api/settings/password-policy", content);
            response.EnsureSuccessOrSessionExpired();
        }

        // Changing settings needs the signed-in admin's own token - the shared
        // service token is read-only and the API refuses it here.
        private string GetCurrentUserToken()
        {
            return _httpContextAccessor.HttpContext?.User.FindFirst("api_token")?.Value
                ?? throw new SessionExpiredException();
        }
    }
}
