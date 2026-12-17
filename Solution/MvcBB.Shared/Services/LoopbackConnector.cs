using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.Logging;

namespace MvcBB.Shared.Services
{
    /// <summary>
    /// Optional: when a service is hosted on the same server as the caller but
    /// is reached through its public address (for example behind a CDN proxy),
    /// every call pays for the round trip out and back. This opens the TCP
    /// connection to a local address instead. Only the socket is redirected:
    /// the request URL, Host header, SNI and certificate validation still use
    /// the original host name, so TLS is validated exactly as before.
    /// If the local connect fails a warning is logged and a normal connect is
    /// made, so enabling it can't break the connection.
    /// </summary>
    public sealed class LoopbackConnector
    {
        private readonly string _host;
        private readonly IPAddress _address;
        private readonly ILogger _logger;

        public LoopbackConnector(string host, IPAddress address, ILogger logger)
        {
            _host = host;
            _address = address;
            _logger = logger;
        }

        /// <summary>Parses an optional address override; blank means 127.0.0.1.</summary>
        public static IPAddress ParseAddress(string? configured)
        {
            if (string.IsNullOrWhiteSpace(configured)) return IPAddress.Loopback;
            return IPAddress.TryParse(configured.Trim(), out var ip)
                ? ip
                : throw new InvalidOperationException(
                    $"Loopback address '{configured}' is not a valid IP address");
        }

        /// <summary>Points the handler's connections for <paramref name="baseUri"/>'s host at the local address.</summary>
        public static void Apply(SocketsHttpHandler handler, Uri baseUri, string? address, ILogger logger) =>
            handler.ConnectCallback = new LoopbackConnector(baseUri.Host, ParseAddress(address), logger).ConnectAsync;

        /// <summary>
        /// The local endpoint to connect to for the requested host, or null when
        /// a normal DNS connect applies (some other host).
        /// </summary>
        public IPEndPoint? SelectEndpoint(string requestedHost, int port) =>
            string.Equals(requestedHost, _host, StringComparison.OrdinalIgnoreCase)
                ? new IPEndPoint(_address, port)
                : null;

        public async ValueTask<Stream> ConnectAsync(SocketsHttpConnectionContext context, CancellationToken ct)
        {
            var endpoint = SelectEndpoint(context.DnsEndPoint.Host, context.DnsEndPoint.Port);
            if (endpoint != null)
            {
                var local = new Socket(endpoint.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
                try
                {
                    await local.ConnectAsync(endpoint, ct).ConfigureAwait(false);
                    _logger.LogDebug("Connection to {Host} used local endpoint {Endpoint}", _host, endpoint);
                    return new NetworkStream(local, ownsSocket: true);
                }
                catch (Exception ex) when (ex is SocketException || ex is IOException)
                {
                    local.Dispose();
                    _logger.LogWarning(ex,
                        "Local connect to {Endpoint} failed; falling back to a normal connect to {Host}",
                        endpoint, _host);
                }
            }

            var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            try
            {
                await socket.ConnectAsync(context.DnsEndPoint, ct).ConfigureAwait(false);
                return new NetworkStream(socket, ownsSocket: true);
            }
            catch
            {
                socket.Dispose();
                throw;
            }
        }
    }
}
