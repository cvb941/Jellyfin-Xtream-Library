using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using FluentAssertions;
using Jellyfin.Data.Enums;
using Jellyfin.Xtream.Library.Service;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.Querying;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Moq;
using Xunit;

namespace Jellyfin.Xtream.Library.Tests.Service;

public class ChasePlayChapterFilterTests
{
    private static readonly TimeZoneInfo Cet = TimeZoneInfo.CreateCustomTimeZone("CET", TimeSpan.FromHours(1), "CET", "CET");

    [Fact]
    public async Task SingleInProgressProgramme_AddsStartOverAndLiveChaptersForAndroidTv()
    {
        var nowUtc = new DateTime(2026, 12, 26, 14, 50, 0, DateTimeKind.Utc);
        var item = new BaseItemDto
        {
            Id = Guid.NewGuid(),
            Type = BaseItemKind.Video,
            ChannelId = Guid.NewGuid(),
            ChannelName = XtreamCatchupChannel.ChannelDisplayName,
            PremiereDate = new DateTime(2026, 12, 26, 14, 30, 0, DateTimeKind.Utc),
            RunTimeTicks = 3600 * TimeSpan.TicksPerSecond,
        };

        var filter = new ChasePlayChapterFilter(null, () => nowUtc, Cet);
        var nextCalled = await ExecuteAsync(
            filter,
            new ObjectResult(item),
            "MediaBrowser Client=\"Jellyfin for Android TV\", Device=\"Obývačka\", Token=\"abc\"");

        nextCalled.Should().BeTrue();
        item.Chapters.Should().HaveCount(2);
        item.Chapters![0].StartPositionTicks.Should().Be(0);
        item.Chapters[0].Name.Should().Be("Start over");
        item.Chapters[0].ImageTag.Should().BeNull();
        item.Chapters[0].ImagePath.Should().BeNull();
        item.Chapters[1].StartPositionTicks.Should().Be((1200 - 15) * TimeSpan.TicksPerSecond);
        item.Chapters[1].Name.Should().Be("● LIVE (15:50)");
        item.Chapters[1].ImageTag.Should().BeNull();
        item.Chapters[1].ImagePath.Should().BeNull();
    }

    [Fact]
    public async Task QueryResult_PopulatesInProgressAndSkipsFinishedOrOtherChannel()
    {
        var nowUtc = new DateTime(2026, 12, 26, 14, 50, 0, DateTimeKind.Utc);
        var inProgress = new BaseItemDto
        {
            Id = Guid.NewGuid(),
            Type = BaseItemKind.Video,
            ChannelId = Guid.NewGuid(),
            ChannelName = XtreamCatchupChannel.ChannelDisplayName,
            PremiereDate = new DateTime(2026, 12, 26, 14, 30, 0, DateTimeKind.Utc),
            RunTimeTicks = 3600 * TimeSpan.TicksPerSecond,
        };
        var finished = new BaseItemDto
        {
            Id = Guid.NewGuid(),
            Type = BaseItemKind.Video,
            ChannelId = Guid.NewGuid(),
            ChannelName = XtreamCatchupChannel.ChannelDisplayName,
            PremiereDate = new DateTime(2026, 12, 26, 12, 0, 0, DateTimeKind.Utc),
            RunTimeTicks = 3600 * TimeSpan.TicksPerSecond,
        };
        var otherChannel = new BaseItemDto
        {
            Id = Guid.NewGuid(),
            Type = BaseItemKind.Video,
            ChannelId = Guid.NewGuid(),
            ChannelName = "Other Channel",
            PremiereDate = new DateTime(2026, 12, 26, 14, 30, 0, DateTimeKind.Utc),
            RunTimeTicks = 3600 * TimeSpan.TicksPerSecond,
        };

        var result = new QueryResult<BaseItemDto> { Items = [inProgress, finished, otherChannel] };
        var filter = new ChasePlayChapterFilter(null, () => nowUtc, Cet);

        await ExecuteAsync(
            filter,
            new ObjectResult(result),
            "MediaBrowser Client=\"Jellyfin for Android TV\", Token=\"abc\"");

        inProgress.Chapters.Should().HaveCount(2);
        finished.Chapters.Should().BeNull();
        otherChannel.Chapters.Should().BeNull();
    }

    [Theory]
    [InlineData("Authorization", "MediaBrowser Client=\"Jellyfin Web\", Token=\"abc\"")]
    [InlineData("Authorization", "MediaBrowser Client=\"Jellyfin for WebOS\", Token=\"abc\"")]
    [InlineData("Authorization", "MediaBrowser Client=Jellyfin%20Web, Token=abc")]
    [InlineData("X-Emby-Authorization", "MediaBrowser Client=\"Jellyfin%20for%20WebOS\", Token=\"abc\"")]
    public async Task WebAndWebOsClients_SkipSyntheticChapters(string headerName, string headerValue)
    {
        var nowUtc = new DateTime(2026, 12, 26, 14, 50, 0, DateTimeKind.Utc);
        var item = new BaseItemDto
        {
            Id = Guid.NewGuid(),
            Type = BaseItemKind.Video,
            ChannelId = Guid.NewGuid(),
            ChannelName = XtreamCatchupChannel.ChannelDisplayName,
            PremiereDate = new DateTime(2026, 12, 26, 14, 30, 0, DateTimeKind.Utc),
            RunTimeTicks = 3600 * TimeSpan.TicksPerSecond,
        };

        var httpContext = new DefaultHttpContext();
        httpContext.Request.Headers[headerName] = headerValue;

        var filter = new ChasePlayChapterFilter(null, () => nowUtc, Cet);
        await ExecuteAsync(filter, new ObjectResult(item), httpContext);

        item.Chapters.Should().BeNull();
    }

    [Fact]
    public async Task MissingChannelName_FallsBackToLibraryManagerExternalId()
    {
        var nowUtc = new DateTime(2026, 12, 26, 14, 50, 0, DateTimeKind.Utc);
        var catchupId = Guid.NewGuid();
        var otherId = Guid.NewGuid();

        var libraryManager = new Mock<ILibraryManager>();
        libraryManager.Setup(m => m.GetItemById(catchupId)).Returns(new Video
        {
            ExternalId = CatchupItemId.ForProgramme(0, 10, 1700000000, 1700003600),
        });
        libraryManager.Setup(m => m.GetItemById(otherId)).Returns(new Video
        {
            ExternalId = "other-id",
        });

        var catchupItem = new BaseItemDto
        {
            Id = catchupId,
            Type = BaseItemKind.Video,
            ChannelId = Guid.NewGuid(),
            ChannelName = null,
            PremiereDate = new DateTime(2026, 12, 26, 14, 30, 0, DateTimeKind.Utc),
            RunTimeTicks = 3600 * TimeSpan.TicksPerSecond,
        };
        var otherItem = new BaseItemDto
        {
            Id = otherId,
            Type = BaseItemKind.Video,
            ChannelId = Guid.NewGuid(),
            ChannelName = null,
            PremiereDate = new DateTime(2026, 12, 26, 14, 30, 0, DateTimeKind.Utc),
            RunTimeTicks = 3600 * TimeSpan.TicksPerSecond,
        };

        var filter = new ChasePlayChapterFilter(libraryManager.Object, () => nowUtc, Cet);
        await ExecuteAsync(
            filter,
            new ObjectResult(new QueryResult<BaseItemDto> { Items = [catchupItem, otherItem] }),
            "MediaBrowser Client=\"Jellyfin for Android TV\", Token=\"abc\"");

        catchupItem.Chapters.Should().HaveCount(2);
        otherItem.Chapters.Should().BeNull();
    }

    [Fact]
    public async Task ExistingChaptersOrTooEarly_AreNotOverwrittenOrAdded()
    {
        var nowUtc = new DateTime(2026, 12, 26, 14, 30, 2, DateTimeKind.Utc);
        var tooEarly = new BaseItemDto
        {
            Id = Guid.NewGuid(),
            Type = BaseItemKind.Video,
            ChannelId = Guid.NewGuid(),
            ChannelName = XtreamCatchupChannel.ChannelDisplayName,
            PremiereDate = new DateTime(2026, 12, 26, 14, 30, 0, DateTimeKind.Utc),
            RunTimeTicks = 3600 * TimeSpan.TicksPerSecond,
        };

        var existingChapter = new ChapterInfo { StartPositionTicks = 123, Name = "Existing" };
        var withChapters = new BaseItemDto
        {
            Id = Guid.NewGuid(),
            Type = BaseItemKind.Video,
            ChannelId = Guid.NewGuid(),
            ChannelName = XtreamCatchupChannel.ChannelDisplayName,
            PremiereDate = new DateTime(2026, 12, 26, 14, 0, 0, DateTimeKind.Utc),
            RunTimeTicks = 3600 * TimeSpan.TicksPerSecond,
            Chapters = [existingChapter],
        };

        var filter = new ChasePlayChapterFilter(null, () => nowUtc, Cet);
        await ExecuteAsync(
            filter,
            new ObjectResult(new QueryResult<BaseItemDto> { Items = [tooEarly, withChapters] }),
            "MediaBrowser Client=\"Jellyfin for Android TV\", Token=\"abc\"");

        tooEarly.Chapters.Should().BeNull();
        withChapters.Chapters.Should().ContainSingle().Which.Should().BeSameAs(existingChapter);
    }

    [Fact]
    public async Task ElapsedBetweenFiveAndTwentySeconds_UsesRawElapsedWithoutMargin()
    {
        var nowUtc = new DateTime(2026, 12, 26, 14, 30, 12, DateTimeKind.Utc);
        var item = new BaseItemDto
        {
            Id = Guid.NewGuid(),
            Type = BaseItemKind.Video,
            ChannelId = Guid.NewGuid(),
            ChannelName = XtreamCatchupChannel.ChannelDisplayName,
            PremiereDate = new DateTime(2026, 12, 26, 14, 30, 0, DateTimeKind.Utc),
            RunTimeTicks = 3600 * TimeSpan.TicksPerSecond,
        };

        var filter = new ChasePlayChapterFilter(null, () => nowUtc, Cet);
        await ExecuteAsync(
            filter,
            new ObjectResult(item),
            "MediaBrowser Client=\"Jellyfin for Android TV\", Token=\"abc\"");

        item.Chapters.Should().HaveCount(2);
        item.Chapters![1].StartPositionTicks.Should().Be(12 * TimeSpan.TicksPerSecond);
    }

    private static Task<bool> ExecuteAsync(ChasePlayChapterFilter filter, IActionResult actionResult, string authHeader)
    {
        var ctx = new DefaultHttpContext();
        ctx.Request.Headers.Authorization = authHeader;
        return ExecuteAsync(filter, actionResult, ctx);
    }

    private static async Task<bool> ExecuteAsync(ChasePlayChapterFilter filter, IActionResult actionResult, HttpContext httpContext)
    {
        var actionContext = new ActionContext(httpContext, new RouteData(), new ActionDescriptor());
        var executing = new ResultExecutingContext(
            actionContext,
            new List<IFilterMetadata>(),
            actionResult,
            controller: new object());

        var nextCalled = false;
        ResultExecutionDelegate next = () =>
        {
            nextCalled = true;
            return Task.FromResult(new ResultExecutedContext(
                actionContext,
                new List<IFilterMetadata>(),
                executing.Result,
                controller: new object()));
        };

        await filter.OnResultExecutionAsync(executing, next);
        return nextCalled;
    }
}
