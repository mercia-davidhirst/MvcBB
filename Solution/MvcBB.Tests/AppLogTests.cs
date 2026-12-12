using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MvcBB.API.Controllers;
using MvcBB.API.InMemory;
using MvcBB.API.Services;
using MvcBB.App.Services.Logging;
using MvcBB.Shared.Models.Logging;

namespace MvcBB.Tests;

/// <summary>The database error log: entries, the API endpoints, the pruner, and the App's queue, logger and flusher.</summary>
public class AppLogTests
{
    private static readonly DateTime Now = new(2026, 12, 12, 12, 0, 0, DateTimeKind.Utc);

    // ---- entry normalizing ----

    [Fact]
    public void Normalize_KnownLevelsAreKept_UnknownBecomeError()
    {
        Assert.Equal("Warning", new AppLogEntry { Level = "warning" }.Normalize(Now).Level);
        Assert.Equal("Critical", new AppLogEntry { Level = "CRITICAL" }.Normalize(Now).Level);
        Assert.Equal("Error", new AppLogEntry { Level = "Information" }.Normalize(Now).Level);
        Assert.Equal("Error", new AppLogEntry { Level = "" }.Normalize(Now).Level);
    }

    [Fact]
    public void Normalize_ClipsTextToTheColumnSizes_AndResetsTheId()
    {
        var entry = new AppLogEntry
        {
            Id = 99,
            Category = new string('c', 500),
            Message = new string('m', 9000),
            Exception = new string('e', 40000),
            Source = new string('s', 100)
        }.Normalize(Now);

        Assert.Equal(0, entry.Id);
        Assert.Equal(AppLogEntry.MaxCategoryLength, entry.Category!.Length);
        Assert.Equal(AppLogEntry.MaxMessageLength, entry.Message.Length);
        Assert.Equal(AppLogEntry.MaxExceptionLength, entry.Exception!.Length);
        Assert.Equal(AppLogEntry.MaxSourceLength, entry.Source.Length);
    }

    [Fact]
    public void Normalize_BlankExceptionIsNull_AndTimeIsUtcAndNeverInTheFuture()
    {
        Assert.Null(new AppLogEntry { Exception = "  " }.Normalize(Now).Exception);
        Assert.Equal(Now, new AppLogEntry { CreatedAt = default }.Normalize(Now).CreatedAt);
        Assert.Equal(Now, new AppLogEntry { CreatedAt = Now.AddDays(3) }.Normalize(Now).CreatedAt);

        var earlier = Now.AddHours(-2);
        var kept = new AppLogEntry { CreatedAt = DateTime.SpecifyKind(earlier, DateTimeKind.Unspecified) }.Normalize(Now);
        Assert.Equal(earlier, kept.CreatedAt);
        Assert.Equal(DateTimeKind.Utc, kept.CreatedAt.Kind);
    }

    // ---- in-memory repository ----

    [Fact]
    public void Repository_ListsNewestFirst_FiltersByLevel_AndPages()
    {
        var repository = new InMemoryAppLogRepository(new InMemoryStore());
        for (var i = 0; i < 5; i++)
        {
            repository.Add(Entry(i % 2 == 0 ? "Warning" : "Error", Now.AddMinutes(i), $"m{i}"));
        }

        var all = repository.GetPage(null, 1, 2);
        Assert.Equal(5, all.Total);
        Assert.Equal(3, all.TotalPages);
        Assert.Equal(new[] { "m4", "m3" }, all.Items.Select(e => e.Message));

        var last = repository.GetPage("", 3, 2);
        Assert.Equal(new[] { "m0" }, last.Items.Select(e => e.Message));

        var errors = repository.GetPage("error", 1, 10);
        Assert.Equal(2, errors.Total);
        Assert.All(errors.Items, e => Assert.Equal("Error", e.Level));
    }

    [Fact]
    public void Repository_AssignsIds_PrunesOldEntries_AndClears()
    {
        var repository = new InMemoryAppLogRepository(new InMemoryStore());
        repository.Add(Entry("Warning", Now.AddDays(-40), "old"));
        repository.Add(Entry("Warning", Now.AddDays(-1), "recent"));

        Assert.Equal(new long[] { 2, 1 }, repository.GetPage(null, 1, 10).Items.Select(e => e.Id).OrderByDescending(i => i));
        Assert.Equal(1, repository.Prune(Now.AddDays(-30)));
        Assert.Equal("recent", Assert.Single(repository.GetPage(null, 1, 10).Items).Message);
        Assert.Equal(1, repository.Clear());
        Assert.Empty(repository.GetPage(null, 1, 10).Items);
    }

    // ---- API controller ----

    [Fact]
    public void Api_StoresWhatTheAppSends_NormalizedAndAsApp()
    {
        var (controller, repository) = CreateController();

        var result = controller.Add(new List<AppLogEntry>
        {
            new() { Level = "weird", Message = "boom", CreatedAt = Now.AddYears(1), Source = "Forged" }
        });

        Assert.IsType<NoContentResult>(result);
        var stored = Assert.Single(repository.GetPage(null, 1, 10).Items);
        Assert.Equal("Error", stored.Level);
        Assert.Equal(Now, stored.CreatedAt);
        Assert.Equal("Forged", stored.Source); // kept as sent, only clipped; the endpoint is service-token only
    }

    [Fact]
    public void Api_RefusesAnEmptyOrOversizedBatch()
    {
        var (controller, repository) = CreateController();

        Assert.IsType<BadRequestObjectResult>(controller.Add(new List<AppLogEntry>()));
        var tooMany = Enumerable.Range(0, LogsController.MaxEntriesPerRequest + 1).Select(i => Entry("Error", Now, "x")).ToList();
        Assert.IsType<BadRequestObjectResult>(controller.Add(tooMany));
        Assert.Empty(repository.GetPage(null, 1, 10).Items);
    }

    [Fact]
    public void Api_GetPage_IgnoresAnUnknownLevel_AndCapsThePageSize()
    {
        var (controller, repository) = CreateController();
        repository.Add(Entry("Warning", Now, "w"));
        repository.Add(Entry("Error", Now, "e"));

        var ok = Assert.IsType<OkObjectResult>(controller.GetPage("nonsense", 1, 100000).Result);
        var page = Assert.IsType<AppLogPage>(ok.Value);

        Assert.Equal(2, page.Total);
        Assert.Equal(LogsController.MaxPageSize, page.PageSize);
    }

    [Fact]
    public void Api_Clear_EmptiesTheLog()
    {
        var (controller, repository) = CreateController();
        repository.Add(Entry("Error", Now, "e"));

        Assert.IsType<NoContentResult>(controller.Clear());
        Assert.Empty(repository.GetPage(null, 1, 10).Items);
    }

    [Fact]
    public void Api_OnlyTheServiceTokenMaySend_AndOnlyAdministratorsMayReadOrClear()
    {
        var add = typeof(LogsController).GetMethod(nameof(LogsController.Add))!;
        var get = typeof(LogsController).GetMethod(nameof(LogsController.GetPage))!;
        var clear = typeof(LogsController).GetMethod(nameof(LogsController.Clear))!;

        Assert.Equal("ApiClient", Authorize(add).Roles);
        Assert.NotNull(add.GetCustomAttributes(typeof(MvcBB.API.Filters.AllowServiceTokenWriteAttribute), false).SingleOrDefault());
        Assert.Equal("Administrator", Authorize(get).Roles);
        Assert.Equal("Administrator", Authorize(clear).Roles);
        Assert.Empty(get.GetCustomAttributes(typeof(MvcBB.API.Filters.AllowServiceTokenWriteAttribute), false));
    }

    // ---- pruner ----

    [Theory]
    [InlineData(null, 30)]
    [InlineData("", 30)]
    [InlineData("abc", 30)]
    [InlineData("0", 30)]
    [InlineData("-5", 30)]
    [InlineData("7", 7)]
    [InlineData("999999", 3650)]
    public void Pruner_ReadsTheRetentionDays(string? configured, int expected)
    {
        Assert.Equal(expected, AppLogPruner.RetentionDays(configured));
    }

    [Fact]
    public void Pruner_DeletesEntriesOlderThanTheRetention()
    {
        var store = new InMemoryStore();
        var repository = new InMemoryAppLogRepository(store);
        repository.Add(Entry("Error", Now.AddDays(-45), "old"));
        repository.Add(Entry("Error", Now.AddDays(-10), "kept"));

        var services = new ServiceCollection()
            .AddSingleton<MvcBB.Shared.Interfaces.IAppLogRepository>(repository)
            .BuildServiceProvider();
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["AppLog:RetentionDays"] = "30" })
            .Build();
        var pruner = new AppLogPruner(
            services.GetRequiredService<Microsoft.Extensions.DependencyInjection.IServiceScopeFactory>(),
            new FixedTime(Now), configuration, NullLogger<AppLogPruner>.Instance);

        Assert.Equal(1, pruner.Prune());
        Assert.Equal("kept", Assert.Single(repository.GetPage(null, 1, 10).Items).Message);
    }

    // ---- App queue ----

    [Fact]
    public void Queue_DropsTheOldest_WhenFull_AndCountsThem()
    {
        var queue = new AppLogQueue(3);
        for (var i = 1; i <= 5; i++)
        {
            queue.Enqueue(Entry("Warning", Now, $"m{i}"));
        }

        Assert.Equal(3, queue.Count);
        Assert.Equal(2, queue.Dropped);
        Assert.Equal(new[] { "m3", "m4", "m5" }, queue.Peek(10).Select(e => e.Message));
    }

    [Fact]
    public void Queue_PeekLeavesEntries_AndRemoveTakesOnlyThoseGiven()
    {
        var queue = new AppLogQueue(10);
        var a = Entry("Warning", Now, "a");
        var b = Entry("Warning", Now, "b");
        queue.Enqueue(a);
        queue.Enqueue(b);

        Assert.Single(queue.Peek(1));
        Assert.Equal(2, queue.Count);
        queue.Remove(new[] { a });
        Assert.Same(b, Assert.Single(queue.Peek(10)));
    }

    // ---- App logger provider ----

    [Fact]
    public void Logger_QueuesWarningsAndAbove_NotInformation()
    {
        var queue = new AppLogQueue(10);
        var logger = new DatabaseLoggerProvider(queue, new AppLogOptions(), new FixedTime(Now)).CreateLogger("MvcBB.App.Something");

        logger.LogInformation("hello");
        logger.LogWarning("The key folder {Folder} is not writable", "App_Data");
        logger.LogError(new InvalidOperationException("kaboom"), "It broke");
        logger.LogCritical("fatal");

        var entries = queue.Peek(10);
        Assert.Equal(new[] { "Warning", "Error", "Critical" }, entries.Select(e => e.Level));
        Assert.Equal("The key folder App_Data is not writable", entries[0].Message);
        Assert.Equal("MvcBB.App.Something", entries[0].Category);
        Assert.Equal(Now, entries[0].CreatedAt);
        Assert.Contains("kaboom", entries[1].Exception);
        Assert.Null(entries[0].Exception);
    }

    [Fact]
    public void Logger_HonoursTheMinimumLevel()
    {
        var queue = new AppLogQueue(10);
        var options = new AppLogOptions { MinimumLevel = "Error" };
        var logger = new DatabaseLoggerProvider(queue, options, new FixedTime(Now)).CreateLogger("X");

        logger.LogWarning("w");
        logger.LogError("e");

        Assert.Equal("e", Assert.Single(queue.Peek(10)).Message);
    }

    [Theory]
    [InlineData("Information")]
    [InlineData("Trace")]
    [InlineData("None")]
    [InlineData("nonsense")]
    public void Options_NeverReportBelowWarning(string configured)
    {
        Assert.Equal(LogLevel.Warning, new AppLogOptions { MinimumLevel = configured }.EffectiveMinimumLevel);
    }

    [Theory]
    [InlineData("MvcBB.App.Services.Logging.AppLogFlusher")]
    [InlineData("System.Net.Http.HttpClient.MvcBBApi.LogicalHandler")]
    public void Logger_IgnoresItsOwnAndTheHttpClientsLogging_SoAFailedSendCantLoopForever(string category)
    {
        var queue = new AppLogQueue(10);
        var logger = new DatabaseLoggerProvider(queue, new AppLogOptions(), new FixedTime(Now)).CreateLogger(category);

        logger.LogError("send failed");

        Assert.Equal(0, queue.Count);
    }

    // ---- App flusher ----

    [Fact]
    public async Task Flusher_SendsQueuedEntries_AndEmptiesTheQueue_OnceTheApiAnswers()
    {
        var queue = new AppLogQueue(500);
        queue.Enqueue(Entry("Warning", Now, "startup warning"));
        var sender = new FakeSender { Accept = false };
        var eventLog = new FakeEventLog();
        var flusher = CreateFlusher(queue, sender, eventLog, Now);

        // API not up yet: the warning waits (it is far younger than the hold time).
        Assert.Equal(0, await flusher.FlushAsync(CancellationToken.None));
        Assert.Equal(1, queue.Count);
        Assert.Empty(eventLog.Written);

        sender.Accept = true;
        Assert.Equal(1, await flusher.FlushAsync(CancellationToken.None));
        Assert.Equal(0, queue.Count);
        Assert.Equal("startup warning", Assert.Single(sender.Sent).Message);
        Assert.Empty(eventLog.Written);
    }

    [Fact]
    public async Task Flusher_FallsBackToTheEventLog_ForEntriesHeldPastTheHoldTime()
    {
        var queue = new AppLogQueue(500);
        queue.Enqueue(Entry("Error", Now.AddMinutes(-10), "old"));
        queue.Enqueue(Entry("Error", Now.AddMinutes(-1), "young"));
        var eventLog = new FakeEventLog();
        var flusher = CreateFlusher(queue, new FakeSender { Accept = false }, eventLog, Now);

        await flusher.FlushAsync(CancellationToken.None);

        Assert.Equal("old", Assert.Single(eventLog.Written).Message);
        Assert.Equal("young", Assert.Single(queue.Peek(10)).Message);
    }

    [Fact]
    public async Task Flusher_SendsInBatches()
    {
        var queue = new AppLogQueue(500);
        for (var i = 0; i < AppLogFlusher.BatchSize + 20; i++)
        {
            queue.Enqueue(Entry("Warning", Now, $"m{i}"));
        }
        var sender = new FakeSender { Accept = true };

        var sent = await CreateFlusher(queue, sender, new FakeEventLog(), Now).FlushAsync(CancellationToken.None);

        Assert.Equal(AppLogFlusher.BatchSize + 20, sent);
        Assert.Equal(new[] { AppLogFlusher.BatchSize, 20 }, sender.BatchSizes);
    }

    [Fact]
    public async Task Flusher_OnShutdown_TriesOnceMore_ThenWritesWhatIsLeftToTheEventLog()
    {
        var queue = new AppLogQueue(500);
        queue.Enqueue(Entry("Error", Now, "unsent"));
        var eventLog = new FakeEventLog();
        var flusher = CreateFlusher(queue, new FakeSender { Accept = false }, eventLog, Now);

        await flusher.StopAsync(CancellationToken.None);

        Assert.Equal("unsent", Assert.Single(eventLog.Written).Message);
        Assert.Equal(0, queue.Count);
    }

    [Fact]
    public void EventLogText_IncludesLevelCategoryMessageAndException_AndIsBounded()
    {
        var text = WindowsEventLogWriter.Format(new AppLogEntry
        {
            Level = "Error", Category = "Some.Class", Message = "It broke", Exception = new string('x', 50000), CreatedAt = Now
        });

        Assert.Contains("Error", text);
        Assert.Contains("Some.Class", text);
        Assert.Contains("It broke", text);
        Assert.True(text.Length <= 30000);
    }

    // ---- helpers ----

    private static AppLogEntry Entry(string level, DateTime at, string message) =>
        new() { Level = level, CreatedAt = at, Message = message };

    private static (LogsController Controller, InMemoryAppLogRepository Repository) CreateController()
    {
        var repository = new InMemoryAppLogRepository(new InMemoryStore());
        var controller = new LogsController(repository, new FixedTime(Now))
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
        return (controller, repository);
    }

    private static Microsoft.AspNetCore.Authorization.AuthorizeAttribute Authorize(System.Reflection.MethodInfo method) =>
        (Microsoft.AspNetCore.Authorization.AuthorizeAttribute)method.GetCustomAttributes(typeof(Microsoft.AspNetCore.Authorization.AuthorizeAttribute), false).Single();

    private static AppLogFlusher CreateFlusher(AppLogQueue queue, IAppLogSender sender, IEventLogWriter eventLog, DateTime now) =>
        new(queue, sender, eventLog, new FixedTime(now), Options.Create(new AppLogOptions { HoldForMinutes = 5 }));

    private sealed class FixedTime : TimeProvider
    {
        private readonly DateTime _utc;
        public FixedTime(DateTime utc) => _utc = utc;
        public override DateTimeOffset GetUtcNow() => new(_utc, TimeSpan.Zero);
    }

    private sealed class FakeSender : IAppLogSender
    {
        public bool Accept;
        public List<AppLogEntry> Sent { get; } = new();
        public List<int> BatchSizes { get; } = new();

        public Task<bool> SendAsync(IReadOnlyList<AppLogEntry> entries, CancellationToken cancellationToken)
        {
            if (!Accept)
            {
                return Task.FromResult(false);
            }

            Sent.AddRange(entries);
            BatchSizes.Add(entries.Count);
            return Task.FromResult(true);
        }
    }

    private sealed class FakeEventLog : IEventLogWriter
    {
        public List<AppLogEntry> Written { get; } = new();

        public bool Write(AppLogEntry entry)
        {
            Written.Add(entry);
            return true;
        }
    }
}
