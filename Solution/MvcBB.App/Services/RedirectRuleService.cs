using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using MvcBB.App.Exceptions;
using MvcBB.App.Extensions;
using MvcBB.App.Interfaces;
using MvcBB.Shared.Models.Redirect;

namespace MvcBB.App.Services
{
    /// <summary>Client for the redirect management endpoints on MvcBB.API.</summary>
    public class RedirectRuleService : IRedirectRuleService
    {
        private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

        private readonly HttpClient _httpClient;
        private readonly IHttpContextAccessor _httpContextAccessor;
        private readonly RedirectRuleCache _cache;

        public RedirectRuleService(IHttpClientFactory httpClientFactory, IHttpContextAccessor httpContextAccessor, RedirectRuleCache cache)
        {
            _httpClient = httpClientFactory.CreateClient("MvcBBApi");
            _httpContextAccessor = httpContextAccessor;
            _cache = cache;
        }

        public async Task<IReadOnlyList<RedirectRuleModel>> GetRulesAsync()
        {
            Authorize();
            var response = await _httpClient.GetAsync("api/redirects");
            response.EnsureSuccessOrSessionExpired();

            var content = await response.Content.ReadAsStringAsync();
            return JsonSerializer.Deserialize<List<RedirectRuleModel>>(content, JsonOptions) ?? new List<RedirectRuleModel>();
        }

        public async Task<RedirectRuleModel?> GetRuleAsync(int id)
        {
            Authorize();
            var response = await _httpClient.GetAsync($"api/redirects/{id}");
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return null;
            }

            response.EnsureSuccessOrSessionExpired();
            var content = await response.Content.ReadAsStringAsync();
            return JsonSerializer.Deserialize<RedirectRuleModel>(content, JsonOptions);
        }

        public async Task AddRuleAsync(RedirectRuleModel model)
        {
            Authorize();
            var response = await _httpClient.PostAsync("api/redirects", Json(model));
            await FinishAsync(response);
        }

        public async Task UpdateRuleAsync(int id, RedirectRuleModel model)
        {
            Authorize();
            var response = await _httpClient.PutAsync($"api/redirects/{id}", Json(model));
            await FinishAsync(response);
        }

        public async Task SetEnabledAsync(int id, bool isEnabled)
        {
            Authorize();
            var response = await _httpClient.PutAsync($"api/redirects/{id}/enabled", Json(new { isEnabled }));
            await FinishAsync(response);
        }

        public async Task DeleteRuleAsync(int id)
        {
            Authorize();
            var response = await _httpClient.DeleteAsync($"api/redirects/{id}");
            await FinishAsync(response);
        }

        // Whatever happened, the next request fetches the rules again: after a
        // success they're out of date, and after a failure that's the safe side to err on.
        private async Task FinishAsync(HttpResponseMessage response)
        {
            _cache.Invalidate();
            await response.EnsureSuccessWithMessageAsync();
        }

        private static StringContent Json(object value) =>
            new(JsonSerializer.Serialize(value), Encoding.UTF8, "application/json");

        // These endpoints need a real Administrator - the generic service token is refused.
        private void Authorize()
        {
            var token = _httpContextAccessor.HttpContext?.User.FindFirst("api_token")?.Value
                ?? throw new SessionExpiredException();
            _httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }
    }
}
