using MvcBB.App.Services;

namespace MvcBB.App.Middleware;

/// <summary>
/// Notes every page request in <see cref="OnlineVisitorTracker"/> as a
/// member, guest or bot, for the home page "Who's online" card. Runs after
/// authentication (so signed-in members are known) and after static files
/// (which never reach it). It only records; it never changes the request.
/// </summary>
public class OnlineVisitorMiddleware
{
    /// <summary>
    /// Set in <see cref="HttpContext.Items"/> once a request has been counted,
    /// so the admin Traffic page can show which requests were.
    /// </summary>
    public const string CountedItemKey = "MvcBB.App.CountedAsOnline";

    private readonly RequestDelegate _next;
    private readonly OnlineVisitorTracker _tracker;

    public OnlineVisitorMiddleware(RequestDelegate next, OnlineVisitorTracker tracker)
    {
        _next = next;
        _tracker = tracker;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            Record(context);
        }
        catch
        {
            // Counting visitors must never break a page.
        }

        await _next(context);
    }

    private void Record(HttpContext context)
    {
        var method = context.Request.Method;
        if (!HttpMethods.IsGet(method) && !HttpMethods.IsPost(method))
        {
            return;
        }

        var now = DateTime.UtcNow;
        var visitor = VisitorIdentity.From(context);
        var userAgent = context.Request.Headers.UserAgent.ToString();
        var ip = context.Connection.RemoteIpAddress?.ToString();

        switch (visitor.Kind)
        {
            case OnlineVisitorKind.Member:
                _tracker.RecordMember(visitor.UserId!, VisitorIdentity.GuestHash(ip, userAgent), now);
                break;
            case OnlineVisitorKind.Bot:
                _tracker.RecordBot(visitor.Name!, ip, now);
                break;
            default:
                _tracker.RecordGuest(VisitorIdentity.GuestHash(ip, userAgent), now);
                break;
        }

        context.Items[CountedItemKey] = true;
    }
}
