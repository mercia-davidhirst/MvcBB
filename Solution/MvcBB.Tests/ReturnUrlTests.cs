using Microsoft.AspNetCore.Http;
using MvcBB.App.Extensions;

namespace MvcBB.Tests;

public class ReturnUrlTests
{
    private static HttpRequest Request(string method, string? referer = null)
    {
        var request = new DefaultHttpContext().Request;
        request.Method = method;
        request.Scheme = "https";
        request.Host = new HostString("forum.example");
        request.Path = "/Threads/LikePost/5";
        request.QueryString = new QueryString("?threadId=3");
        if (referer != null)
        {
            request.Headers.Referer = referer;
        }

        return request;
    }

    [Fact]
    public void PageRequest_ReturnsToItself()
    {
        Assert.Equal("/Threads/LikePost/5?threadId=3", Request("GET").GetReturnUrl());
    }

    [Fact]
    public void PageRequest_KeepsThePathBase()
    {
        var request = Request("GET");
        request.PathBase = "/forum";

        Assert.Equal("/forum/Threads/LikePost/5?threadId=3", request.GetReturnUrl());
    }

    [Fact]
    public void FormPost_ReturnsToThePageTheFormWasOn()
    {
        var request = Request("POST", "https://forum.example/Threads/Details/3?page=2");

        Assert.Equal("/Threads/Details/3?page=2", request.GetReturnUrl());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not a url")]
    [InlineData("https://elsewhere.example/Threads/Details/3")]
    public void FormPost_WithoutAPageOnThisSite_HasNoReturnAddress(string? referer)
    {
        Assert.Null(Request("POST", referer).GetReturnUrl());
    }
}
