using System.Net.Http.Headers;
using System.Text.Json;
using MvcBB.App.Exceptions;
using MvcBB.App.Extensions;
using MvcBB.App.Interfaces;
using MvcBB.Shared.Models.Logging;

namespace MvcBB.App.Services
{
    /// <summary>Client for the log endpoints on MvcBB.API. Both need the signed-in administrator's own token.</summary>
    public class AppLogService : IAppLogService
    {
        private readonly HttpClient _httpClient;
        private readonly IHttpContextAccessor _httpContextAccessor;
        private static readonly JsonSerializerOptions _jsonOptions = new()
        {
            PropertyNameCaseInsensitive = true
        };

        public AppLogService(IHttpClientFactory httpClientFactory, IHttpContextAccessor httpContextAccessor)
        {
            _httpClient = httpClientFactory.CreateClient("MvcBBApi");
            _httpContextAccessor = httpContextAccessor;
        }

        public async Task<AppLogPage> GetPageAsync(string? level, int page, int pageSize)
        {
            Authorize();
            var url = $"api/logs?page={page}&pageSize={pageSize}"
                + (string.IsNullOrEmpty(level) ? string.Empty : $"&level={Uri.EscapeDataString(level)}");
            var response = await _httpClient.GetAsync(url);
            response.EnsureSuccessOrSessionExpired();

            var content = await response.Content.ReadAsStringAsync();
            return JsonSerializer.Deserialize<AppLogPage>(content, _jsonOptions) ?? new AppLogPage();
        }

        public async Task ClearAsync()
        {
            Authorize();
            var response = await _httpClient.DeleteAsync("api/logs");
            response.EnsureSuccessOrSessionExpired();
        }

        private void Authorize()
        {
            var token = _httpContextAccessor.GetApiTokenOrNull() ?? throw new SessionExpiredException();
            _httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }
    }
}
