using System.Net;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using MvcBB.App.Controllers;
using MvcBB.App.Exceptions;
using MvcBB.App.Services;

namespace MvcBB.Tests;

public class ThreadNotFoundTests
{
    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly HttpStatusCode _status;
        public StubHandler(HttpStatusCode status) => _status = status;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(_status) { Content = new StringContent("{}") });
    }

    private sealed class StubFactory : IHttpClientFactory
    {
        private readonly HttpStatusCode _status;
        public StubFactory(HttpStatusCode status) => _status = status;

        public HttpClient CreateClient(string name) =>
            new(new StubHandler(_status)) { BaseAddress = new Uri("http://localhost/") };
    }

    private sealed class RecordingLogger : ILogger<ThreadsController>
    {
        public List<(LogLevel Level, Exception? Exception)> Entries { get; } = new();

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Entries.Add((logLevel, exception));
    }

    private sealed class NullTempDataProvider : Microsoft.AspNetCore.Mvc.ViewFeatures.ITempDataProvider
    {
        public IDictionary<string, object> LoadTempData(HttpContext context) => new Dictionary<string, object>();
        public void SaveTempData(HttpContext context, IDictionary<string, object> values) { }
    }

    private static ThreadService CreateService(HttpStatusCode status) =>
        new(new StubFactory(status), new HttpContextAccessor());

    private static (ThreadsController Controller, RecordingLogger Logger) CreateController(HttpStatusCode status)
    {
        var logger = new RecordingLogger();
        var httpContext = new DefaultHttpContext();
        var controller = new ThreadsController(CreateService(status), null!, null!, null!, logger)
        {
            ControllerContext = new ControllerContext { HttpContext = httpContext },
            TempData = new Microsoft.AspNetCore.Mvc.ViewFeatures.TempDataDictionary(httpContext, new NullTempDataProvider())
        };
        return (controller, logger);
    }

    [Fact]
    public async Task GetThreadAsync_ApiNotFound_ThrowsNotFoundException()
    {
        await Assert.ThrowsAsync<NotFoundException>(() => CreateService(HttpStatusCode.NotFound).GetThreadAsync(2484));
    }

    [Fact]
    public async Task GetThreadAsync_OtherApiFailure_ThrowsPlainServiceException()
    {
        var ex = await Assert.ThrowsAsync<ServiceException>(() => CreateService(HttpStatusCode.InternalServerError).GetThreadAsync(1));
        Assert.IsNotType<NotFoundException>(ex);
    }

    [Fact]
    public async Task Details_MissingThread_Returns404NotFoundViewWithoutAnErrorLog()
    {
        var (controller, logger) = CreateController(HttpStatusCode.NotFound);

        var result = await controller.Details(2484);

        var view = Assert.IsType<ViewResult>(result);
        Assert.Equal("NotFound", view.ViewName);
        Assert.Equal(StatusCodes.Status404NotFound, controller.Response.StatusCode);
        Assert.DoesNotContain(logger.Entries, e => e.Level >= LogLevel.Warning);
        Assert.DoesNotContain(logger.Entries, e => e.Exception != null);
    }

    [Fact]
    public async Task Details_OtherApiFailure_StillLogsAnErrorAndRedirects()
    {
        var (controller, logger) = CreateController(HttpStatusCode.InternalServerError);

        var result = await controller.Details(1);

        Assert.IsType<RedirectToActionResult>(result);
        Assert.Contains(logger.Entries, e => e.Level == LogLevel.Error && e.Exception is ServiceException);
    }
}
