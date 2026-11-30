namespace MvcBB.App.Extensions;

public static class ReturnUrlExtensions
{
    /// <summary>
    /// Where to send the member back to after signing in, when this request
    /// can't carry on until they do. A page they were opening is its own
    /// return address. A form post isn't - sending the browser to that address
    /// again would only reach an error page - so it returns to the page the
    /// form was on, or null (the home page) if the browser didn't say which of
    /// this site's pages that was.
    /// </summary>
    public static string? GetReturnUrl(this HttpRequest request)
    {
        if (HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method))
        {
            return request.PathBase + request.Path + request.QueryString;
        }

        return Uri.TryCreate(request.Headers.Referer.ToString(), UriKind.Absolute, out var referer)
            && string.Equals(referer.Authority, request.Host.Value, StringComparison.OrdinalIgnoreCase)
                ? referer.PathAndQuery
                : null;
    }
}
