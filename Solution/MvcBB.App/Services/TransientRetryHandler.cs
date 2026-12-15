using System.Net.Sockets;

namespace MvcBB.App.Services
{
    /// <summary>
    /// Retries a GET or HEAD request once when the connection to the API was
    /// reset or closed mid-request (e.g. the API's app pool recycled, or a
    /// pooled connection went stale). Only reads are retried: repeating a
    /// POST/PUT/DELETE could apply it twice.
    /// </summary>
    public class TransientRetryHandler : DelegatingHandler
    {
        private const int MaxRetries = 1;
        private static readonly TimeSpan RetryDelay = TimeSpan.FromMilliseconds(200);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var canRetry = request.Method == HttpMethod.Get || request.Method == HttpMethod.Head;
            for (var attempt = 0; ; attempt++)
            {
                try
                {
                    return await base.SendAsync(request, cancellationToken);
                }
                catch (HttpRequestException ex) when (canRetry && attempt < MaxRetries && IsConnectionReset(ex))
                {
                    await Task.Delay(RetryDelay, cancellationToken);
                }
            }
        }

        private static bool IsConnectionReset(HttpRequestException ex)
        {
            for (Exception? e = ex; e != null; e = e.InnerException)
            {
                if (e is SocketException or IOException)
                {
                    return true;
                }
            }
            return false;
        }
    }
}
