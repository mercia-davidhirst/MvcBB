using System.Net;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using MvcBB.App.Controllers;
using MvcBB.App.Exceptions;
using MvcBB.App.Services;

namespace MvcBB.Tests;

public class BoardRecentThreadsNotFoundTests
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

    private static ThreadService CreateService(HttpStatusCode status) =>
        new(new StubFactory(status), new HttpContextAccessor());

    [Fact]
    public async Task GetThreadsAsync_BoardApiNotFound_ThrowsNotFoundException()
    {
        await Assert.ThrowsAsync<NotFoundException>(() => CreateService(HttpStatusCode.NotFound).GetThreadsAsync(999));
    }

    [Fact]
    public async Task GetThreadsAsync_BoardApiOtherFailure_ThrowsPlainServiceException()
    {
        var ex = await Assert.ThrowsAsync<ServiceException>(() => CreateService(HttpStatusCode.InternalServerError).GetThreadsAsync(1));
        Assert.IsNotType<NotFoundException>(ex);
    }

    [Fact]
    public async Task GetRecentThreads_MissingBoard_Returns404()
    {
        var controller = new BoardsController(null!, CreateService(HttpStatusCode.NotFound));

        var result = await controller.GetRecentThreads(999);

        Assert.IsType<NotFoundResult>(result);
    }
}
