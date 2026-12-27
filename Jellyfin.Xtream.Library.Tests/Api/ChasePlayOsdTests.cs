using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Claims;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Jellyfin.Data.Enums;
using Jellyfin.Xtream.Library.Api;
using Jellyfin.Xtream.Library.Service;
using MediaBrowser.Controller.Channels;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.LiveTv;
using MediaBrowser.Controller.Session;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.MediaInfo;
using MediaBrowser.Model.Querying;
using MediaBrowser.Model.Session;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace Jellyfin.Xtream.Library.Tests.Api;

public class ChasePlayOsdTests
{
    [Fact]
    public async Task GetMasterPlaylist_ExposesRuntimeHeaderWhenRegistered()
    {
        var handler = new StubMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("#EXTM3U\n", Encoding.UTF8, "application/vnd.apple.mpegurl"),
        });
        var factory = new Mock<IHttpClientFactory>();
        factory.Setup(f => f.CreateClient(It.IsAny<string>())).Returns(new HttpClient(handler));

        var id = "osd-test-" + Guid.NewGuid().ToString("N");
        ChasePlayController.Register(id, "http://127.0.0.1:5050/test.m3u8", 7500 * TimeSpan.TicksPerSecond);

        var controller = new ChasePlayController(factory.Object, NullLogger<ChasePlayController>.Instance)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() },
        };

        var result = await controller.GetMasterPlaylist(id, CancellationToken.None);

        var content = result.Should().BeOfType<ContentResult>().Subject;
        content.ContentType.Should().Be("application/vnd.apple.mpegurl");
        content.Content.Should().Contain("#EXTM3U");
        controller.Response.Headers["X-ChasePlay-Runtime"].ToString().Should().Be("7500.000");
        controller.Response.Headers["Access-Control-Expose-Headers"].ToString().Should().Be("X-ChasePlay-Runtime");
    }

    [Fact]
    public async Task GetMasterPlaylist_OmitsRuntimeHeaderWhenRuntimeNotRegistered()
    {
        var handler = new StubMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("#EXTM3U\n", Encoding.UTF8, "application/vnd.apple.mpegurl"),
        });
        var factory = new Mock<IHttpClientFactory>();
        factory.Setup(f => f.CreateClient(It.IsAny<string>())).Returns(new HttpClient(handler));

        var id = "osd-noruntime-" + Guid.NewGuid().ToString("N");
        ChasePlayController.Register(id, "http://127.0.0.1:5050/test.m3u8");

        var controller = new ChasePlayController(factory.Object, NullLogger<ChasePlayController>.Instance)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() },
        };

        var result = await controller.GetMasterPlaylist(id, CancellationToken.None);

        var content = result.Should().BeOfType<ContentResult>().Subject;
        content.Content.Should().Contain("#EXTM3U");
        controller.Response.Headers.ContainsKey("X-ChasePlay-Runtime").Should().BeFalse();

        var ok = (await controller.GetInfo(id)).Should().BeOfType<OkObjectResult>().Subject;
        ok.Value.Should().BeEquivalentTo(new
        {
            runtimeSeconds = (double?)null,
            isLive = true,
            liveChannelItemId = (string?)null,
            liveChannelName = (string?)null,
            nextItemId = (string?)null,
            nextItemName = (string?)null,
        });
    }

    [Fact]
    public async Task GetVodPlaylist_OmitsRuntimeHeaderEvenWhenRegisteredWithRuntime()
    {
        var handler = new StubMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("#EXTM3U\n", Encoding.UTF8, "application/vnd.apple.mpegurl"),
        });
        var factory = new Mock<IHttpClientFactory>();
        factory.Setup(f => f.CreateClient(It.IsAny<string>())).Returns(new HttpClient(handler));

        var id = "vod-test-" + Guid.NewGuid().ToString("N");
        ChasePlayController.Register(id, "http://127.0.0.1:5050/timeshift/u/p/60/2026-12-27:10-00/4044.m3u8", 3600 * TimeSpan.TicksPerSecond, isLive: false);

        var controller = new ChasePlayController(factory.Object, NullLogger<ChasePlayController>.Instance)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() },
        };

        var result = await controller.GetVodPlaylist(id, CancellationToken.None);

        var content = result.Should().BeOfType<ContentResult>().Subject;
        content.ContentType.Should().Be("application/vnd.apple.mpegurl");
        content.Content.Should().Contain("#EXTM3U");
        controller.Response.Headers.ContainsKey("X-ChasePlay-Runtime").Should().BeFalse();
    }

    [Fact]
    public async Task PlaybackInfoFilter_RegistersChasePlayAndTimeshiftVodRoutes()
    {
        var chaseId = "filter-chase-" + Guid.NewGuid().ToString("N");
        var vodCatchupId = "filter-vod-" + Guid.NewGuid().ToString("N");
        var nonTimeshiftVodId = "filter-other-" + Guid.NewGuid().ToString("N");

        var chaseSource = new MediaSourceInfo
        {
            Id = chaseId,
            Container = "hls",
            IsInfiniteStream = true,
            Path = "http://127.0.0.1:5050/timeshift/u/p/90/2026-12-27:16-00/4044.m3u8",
            RunTimeTicks = 5400 * TimeSpan.TicksPerSecond,
        };
        var vodCatchupSource = new MediaSourceInfo
        {
            Id = vodCatchupId,
            Container = "hls",
            IsInfiniteStream = false,
            Path = "http://127.0.0.1:5050/timeshift/u/p/60/2026-12-27:10-00/4044.m3u8",
            RunTimeTicks = 3600 * TimeSpan.TicksPerSecond,
        };
        var nonTimeshiftVodSource = new MediaSourceInfo
        {
            Id = nonTimeshiftVodId,
            Container = "hls",
            IsInfiniteStream = false,
            Path = "http://127.0.0.1:5050/vod/movie.m3u8",
            RunTimeTicks = 3600 * TimeSpan.TicksPerSecond,
        };

        var response = new PlaybackInfoResponse
        {
            MediaSources = [chaseSource, vodCatchupSource, nonTimeshiftVodSource],
        };

        var actionContext = new ActionContext(new DefaultHttpContext(), new RouteData(), new ActionDescriptor());
        var resultExecutingContext = new ResultExecutingContext(
            actionContext,
            new List<IFilterMetadata>(),
            new ObjectResult(response),
            controller: new object());

        var nextCalled = false;
        ResultExecutionDelegate next = () =>
        {
            nextCalled = true;
            return Task.FromResult(new ResultExecutedContext(
                actionContext,
                new List<IFilterMetadata>(),
                resultExecutingContext.Result,
                controller: new object()));
        };

        var filter = new ChasePlayPlaybackInfoFilter();
        await filter.OnResultExecutionAsync(resultExecutingContext, next);

        nextCalled.Should().BeTrue();
        chaseSource.TranscodingUrl.Should().Be($"/XtreamLibrary/ChasePlay/{chaseId}/master.m3u8");
        chaseSource.SupportsDirectPlay.Should().BeFalse();
        chaseSource.SupportsDirectStream.Should().BeFalse();
        chaseSource.SupportsTranscoding.Should().BeTrue();
        chaseSource.TranscodingSubProtocol.Should().Be(MediaStreamProtocol.hls);

        vodCatchupSource.TranscodingUrl.Should().Be($"/XtreamLibrary/ChasePlay/{vodCatchupId}/vod.m3u8");
        vodCatchupSource.SupportsDirectPlay.Should().BeFalse();
        vodCatchupSource.SupportsTranscoding.Should().BeTrue();

        nonTimeshiftVodSource.TranscodingUrl.Should().BeNull();

        var factory = new Mock<IHttpClientFactory>();
        var controller = new ChasePlayController(factory.Object, NullLogger<ChasePlayController>.Instance)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() },
        };

        var okChase = (await controller.GetInfo(chaseId)).Should().BeOfType<OkObjectResult>().Subject;
        okChase.Value.Should().BeEquivalentTo(new
        {
            runtimeSeconds = (double?)5400.0,
            isLive = true,
            liveChannelItemId = (string?)null,
            liveChannelName = (string?)null,
            nextItemId = (string?)null,
            nextItemName = (string?)null,
        });

        var okVod = (await controller.GetInfo(vodCatchupId)).Should().BeOfType<OkObjectResult>().Subject;
        okVod.Value.Should().BeEquivalentTo(new
        {
            runtimeSeconds = (double?)3600.0,
            isLive = false,
            liveChannelItemId = (string?)null,
            liveChannelName = (string?)null,
            nextItemId = (string?)null,
            nextItemName = (string?)null,
        });

        (await controller.GetInfo(nonTimeshiftVodId)).Should().BeOfType<NotFoundResult>();
    }

    [Fact]
    public async Task GetCurrentChannelCatchup_ReturnsCurrentlyAiringProgramme()
    {
        var nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var channelId = Guid.NewGuid();
        var progId = Guid.NewGuid();

        var tvChannel = new LiveTvChannel
        {
            Id = channelId,
            Name = "Jednotka HD",
            ExternalId = "xtream_4099",
        };
        var currentProg = new Video
        {
            Id = progId,
            Name = "27.12. 17:15 Sissi",
            ExternalId = CatchupItemId.ForProgramme(0, 4099, nowUnix - 600, nowUnix + 1800),
        };

        var libraryManager = new Mock<ILibraryManager>();
        libraryManager.Setup(m => m.GetItemById(channelId)).Returns(tvChannel);
        libraryManager.Setup(m => m.GetItemList(It.IsAny<InternalItemsQuery>()))
            .Returns((InternalItemsQuery q) =>
                q.IncludeItemTypes.Length == 1 && q.IncludeItemTypes[0] == BaseItemKind.Video
                    ? new List<BaseItem> { currentProg }
                    : new List<BaseItem>());

        var controller = new ChasePlayController(
            new Mock<IHttpClientFactory>().Object,
            NullLogger<ChasePlayController>.Instance,
            libraryManager.Object,
            new Mock<ISessionManager>().Object,
            null!,
            null!)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() },
        };

        var ok = (await controller.GetCurrentChannelCatchup(channelId.ToString("N"))).Should().BeOfType<OkObjectResult>().Subject;
        var json = System.Text.Json.JsonSerializer.Serialize(ok.Value);
        json.Should().Contain(progId.ToString("N"));
        json.Should().Contain("27.12. 17:15 Sissi");

        (await controller.GetCurrentChannelCatchup(Guid.NewGuid().ToString("N"))).Should().BeOfType<NotFoundResult>();
    }

    [Fact]
    public async Task SwitchPlayback_DispatchesPlayNowToMatchingUserSession()
    {
        var userId = Guid.NewGuid();
        var targetId = Guid.NewGuid();
        var nonCatchupId = Guid.NewGuid();

        var libraryManager = new Mock<ILibraryManager>();
        libraryManager.Setup(m => m.GetItemById(targetId)).Returns(new Video
        {
            Id = targetId,
            ExternalId = CatchupItemId.ForProgramme(0, 4099, 1700000000, 1700003600),
        });
        libraryManager.Setup(m => m.GetItemById(nonCatchupId)).Returns(new Video
        {
            Id = nonCatchupId,
            ExternalId = "regular-movie",
        });

        var session = new SessionInfo(new Mock<ISessionManager>().Object, NullLogger.Instance)
        {
            Id = "sess-1",
            UserId = userId,
            DeviceId = "dev-tv",
        };
        var sessionManager = new Mock<ISessionManager>();
        sessionManager.SetupGet(m => m.Sessions).Returns(new[] { session });

        var httpCtx = new DefaultHttpContext();
        httpCtx.User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim("Jellyfin-UserId", userId.ToString()) }, "Test"));

        var controller = new ChasePlayController(
            new Mock<IHttpClientFactory>().Object,
            NullLogger<ChasePlayController>.Instance,
            libraryManager.Object,
            sessionManager.Object,
            null!,
            null!)
        {
            ControllerContext = new ControllerContext { HttpContext = httpCtx },
        };

        var result = await controller.SwitchPlayback(new ChasePlaySwitchRequest
        {
            ItemId = targetId.ToString("N"),
            StartPositionTicks = 123_000_000,
            DeviceId = "dev-tv",
        });

        result.Should().BeOfType<NoContentResult>();
        sessionManager.Verify(
            m => m.SendPlayCommand(
                "sess-1",
                "sess-1",
                It.Is<PlayRequest>(r =>
                    r.PlayCommand == PlayCommand.PlayNow
                    && r.ItemIds.Length == 1
                    && r.ItemIds[0] == targetId
                    && r.StartPositionTicks == 123_000_000),
                It.IsAny<CancellationToken>()),
            Times.Once);

        var bad = await controller.SwitchPlayback(new ChasePlaySwitchRequest { ItemId = nonCatchupId.ToString("N") });
        bad.Should().BeOfType<BadRequestResult>();
    }

    [Fact]
    public async Task GetInfo_IncludesLiveChannelAndNextProgrammeWhenAvailable()
    {
        var nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var id = Guid.NewGuid().ToString("N");
        var progGuid = Guid.Parse(id);
        var nextGuid = Guid.NewGuid();
        var liveGuid = Guid.NewGuid();

        var curProg = new Video
        {
            Id = progGuid,
            Name = "27.12. 17:00 Správy",
            ExternalId = CatchupItemId.ForProgramme(0, 4099, nowUnix - 1800, nowUnix - 60),
        };
        var nextProg = new Video
        {
            Id = nextGuid,
            Name = "27.12. 17:30 Počasie",
            ExternalId = CatchupItemId.ForProgramme(0, 4099, nowUnix - 60, nowUnix + 1800),
        };
        var liveChannel = new LiveTvChannel
        {
            Id = liveGuid,
            Name = "Jednotka HD",
            ExternalId = "xtream_4099",
        };

        var libraryManager = new Mock<ILibraryManager>();
        libraryManager.Setup(m => m.GetItemById(progGuid)).Returns(curProg);
        libraryManager.Setup(m => m.GetItemList(It.IsAny<InternalItemsQuery>()))
            .Returns((InternalItemsQuery q) =>
            {
                if (q.IncludeItemTypes.Length == 1 && q.IncludeItemTypes[0] == BaseItemKind.LiveTvChannel)
                {
                    return new List<BaseItem> { liveChannel };
                }

                if (q.IncludeItemTypes.Length == 1 && q.IncludeItemTypes[0] == BaseItemKind.Video)
                {
                    return new List<BaseItem> { curProg, nextProg };
                }

                return new List<BaseItem>();
            });

        ChasePlayController.Register(id, "http://127.0.0.1:5050/test.m3u8", 1740 * TimeSpan.TicksPerSecond, isLive: true);
        var controller = new ChasePlayController(
            new Mock<IHttpClientFactory>().Object,
            NullLogger<ChasePlayController>.Instance,
            libraryManager.Object,
            new Mock<ISessionManager>().Object,
            null!,
            null!)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() },
        };

        var ok = (await controller.GetInfo(id)).Should().BeOfType<OkObjectResult>().Subject;
        ok.Value.Should().BeEquivalentTo(new
        {
            runtimeSeconds = (double?)1740.0,
            isLive = true,
            liveChannelItemId = (string?)liveGuid.ToString("N"),
            liveChannelName = (string?)"Jednotka HD",
            nextItemId = (string?)nextGuid.ToString("N"),
            nextItemName = (string?)"27.12. 17:30 Počasie",
        });
    }

    [Fact]
    public void GetOsdScript_ReturnsEmbeddedWebOsSafeJavaScript()
    {
        var factory = new Mock<IHttpClientFactory>();
        var controller = new ChasePlayController(factory.Object, NullLogger<ChasePlayController>.Instance)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() },
        };

        var result = controller.GetOsdScript();

        var content = result.Should().BeOfType<ContentResult>().Subject;
        content.ContentType.Should().Be("application/javascript; charset=utf-8");
        content.Content.Should().Contain("xtream-chaseplay-overlay");
        content.Content.Should().Contain("X-ChasePlay-Runtime");
        content.Content.Should().Contain("/playbackinfo");
        content.Content.Should().Contain("currentSrc");
        content.Content.Should().Contain("LIVE_EDGE_MARGIN_SEC");
        content.Content.Should().Contain("osdPositionSlider");
        content.Content.Should().Contain("currentTime");
        content.Content.Should().Contain("xtream-chaseplay-btn-start");
        content.Content.Should().Contain("xtream-chaseplay-btn-live");
        content.Content.Should().Contain("xtream-livetv-btn-start");
        content.Content.Should().Contain("xtream-livetv-btn-timeshift");
        content.Content.Should().Contain("xtream-chaseplay-next-bar");
        content.Content.Should().Contain("vod\\.m3u8");
        content.Content.Should().Contain("activateVod");
        content.Content.Should().Contain("VIDEO_LIVE_ID_RE");
        content.Content.Should().Contain("isUpdatingOverlay");
        content.Content.Should().Contain("jellyfin_credentials");
        content.Content.Should().Contain("/switch");
        content.Content.Should().Contain("ensureOsdButtons");
        content.Content.Should().Contain("Start over");
        content.Content.Should().Contain("getStrings");
        content.Content.Should().Contain("http://www.w3.org/2000/svg");
        content.Content.Should().Contain("createElementNS(svgNs, 'svg')");
        content.Content.Should().Contain("sk:");
        content.Content.Should().Contain("cs:");
        content.Content.Should().Contain("de:");
        content.Content.Should().Contain("pl:");
        content.Content.Should().Contain("hu:");
        content.Content.Should().NotContain("\u21ba");
        content.Content.Should().NotContain("?.");
        content.Content.Should().NotContain("??");
        content.Content.Should().NotContain("replaceAll");
    }

    [Theory]
    [InlineData("/web/index.html")]
    [InlineData("/web/")]
    [InlineData("/index.html")]
    [InlineData("/web")]
    public async Task WebInjection_InjectsScriptBeforeBodyCloseAndClearsEtag(string path)
    {
        var ctx = new DefaultHttpContext();
        ctx.Request.Method = HttpMethods.Get;
        ctx.Request.Path = path;
        ctx.Request.Headers.IfNoneMatch = "\"abc\"";
        ctx.Request.Headers.AcceptEncoding = "gzip";
        ctx.Response.Body = new MemoryStream();

        RequestDelegate next = async c =>
        {
            c.Request.Headers.ContainsKey("If-None-Match").Should().BeFalse();
            c.Request.Headers.ContainsKey("Accept-Encoding").Should().BeFalse();
            c.Response.StatusCode = StatusCodes.Status200OK;
            c.Response.ContentType = "text/html; charset=utf-8";
            c.Response.Headers.ETag = "\"abc\"";
            var bytes = Encoding.UTF8.GetBytes("<html><body><div>ok</div></body></html>");
            await c.Response.Body.WriteAsync(bytes);
        };

        await ChasePlayWebInjectionStartupFilter.InvokeAsync(ctx, next);

        ctx.Response.Body.Position = 0;
        var html = await new StreamReader(ctx.Response.Body, Encoding.UTF8).ReadToEndAsync();
        html.Should().Contain("<script defer=\"defer\" src=\"../XtreamLibrary/ChasePlay/osd.js\"></script></body>");
        ctx.Response.Headers.ContainsKey("ETag").Should().BeFalse();
        ctx.Response.Headers.CacheControl.ToString().Should().Be("no-cache, no-store, must-revalidate");
        ctx.Response.ContentLength.Should().Be(Encoding.UTF8.GetByteCount(html));
        ctx.Request.Headers.IfNoneMatch.ToString().Should().Be("\"abc\"");
        ctx.Request.Headers.AcceptEncoding.ToString().Should().Be("gzip");
    }

    [Fact]
    public async Task WebInjection_SkipsDuplicateAndNonIndexPaths()
    {
        var nonIndex = new DefaultHttpContext();
        nonIndex.Request.Method = HttpMethods.Get;
        nonIndex.Request.Path = "/web/main.bundle.js";
        nonIndex.Response.Body = new MemoryStream();
        await ChasePlayWebInjectionStartupFilter.InvokeAsync(nonIndex, async c =>
        {
            c.Response.ContentType = "application/javascript";
            await c.Response.Body.WriteAsync(Encoding.UTF8.GetBytes("console.log(1);"));
        });
        nonIndex.Response.Body.Position = 0;
        (await new StreamReader(nonIndex.Response.Body).ReadToEndAsync()).Should().Be("console.log(1);");

        var dup = new DefaultHttpContext();
        dup.Request.Method = HttpMethods.Get;
        dup.Request.Path = "/web/index.html";
        dup.Response.Body = new MemoryStream();
        var already = "<html><body><script src=\"../XtreamLibrary/ChasePlay/osd.js\"></script></body></html>";
        await ChasePlayWebInjectionStartupFilter.InvokeAsync(dup, async c =>
        {
            c.Response.ContentType = "text/html";
            await c.Response.Body.WriteAsync(Encoding.UTF8.GetBytes(already));
        });
        dup.Response.Body.Position = 0;
        (await new StreamReader(dup.Response.Body).ReadToEndAsync()).Should().Be(already);
    }

    [Fact]
    public async Task WebInjection_PassesThroughNonGetNon200AndNonHtml()
    {
        var post = new DefaultHttpContext();
        post.Request.Method = HttpMethods.Post;
        post.Request.Path = "/web/index.html";
        post.Response.Body = new MemoryStream();
        var body = "<html><body><div>ok</div></body></html>";
        await ChasePlayWebInjectionStartupFilter.InvokeAsync(post, async c =>
        {
            c.Response.StatusCode = StatusCodes.Status200OK;
            c.Response.ContentType = "text/html";
            await c.Response.Body.WriteAsync(Encoding.UTF8.GetBytes(body));
        });
        post.Response.Body.Position = 0;
        (await new StreamReader(post.Response.Body).ReadToEndAsync()).Should().Be(body).And.NotContain("<script");

        var notFound = new DefaultHttpContext();
        notFound.Request.Method = HttpMethods.Get;
        notFound.Request.Path = "/web/index.html";
        notFound.Response.Body = new MemoryStream();
        await ChasePlayWebInjectionStartupFilter.InvokeAsync(notFound, async c =>
        {
            c.Response.StatusCode = StatusCodes.Status404NotFound;
            c.Response.ContentType = "text/html";
            await c.Response.Body.WriteAsync(Encoding.UTF8.GetBytes(body));
        });
        notFound.Response.Body.Position = 0;
        (await new StreamReader(notFound.Response.Body).ReadToEndAsync()).Should().Be(body).And.NotContain("<script");

        var json = new DefaultHttpContext();
        json.Request.Method = HttpMethods.Get;
        json.Request.Path = "/web/index.html";
        json.Response.Body = new MemoryStream();
        var jsonBody = "{\"html\":\"</body>\"}";
        await ChasePlayWebInjectionStartupFilter.InvokeAsync(json, async c =>
        {
            c.Response.StatusCode = StatusCodes.Status200OK;
            c.Response.ContentType = "application/json";
            await c.Response.Body.WriteAsync(Encoding.UTF8.GetBytes(jsonBody));
        });
        json.Response.Body.Position = 0;
        (await new StreamReader(json.Response.Body).ReadToEndAsync()).Should().Be(jsonBody).And.NotContain("<script");
    }

    [Fact]
    public async Task GetInfo_ReturnsRuntimeSecondsOrNotFound()
    {
        var factory = new Mock<IHttpClientFactory>();
        var id = "info-test-" + Guid.NewGuid().ToString("N");
        ChasePlayController.Register(id, "http://127.0.0.1:5050/test.m3u8", 3600 * TimeSpan.TicksPerSecond);

        var controller = new ChasePlayController(factory.Object, NullLogger<ChasePlayController>.Instance)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() },
        };

        var ok = (await controller.GetInfo(id)).Should().BeOfType<OkObjectResult>().Subject;
        ok.Value.Should().BeEquivalentTo(new
        {
            runtimeSeconds = (double?)3600.0,
            isLive = true,
            liveChannelItemId = (string?)null,
            liveChannelName = (string?)null,
            nextItemId = (string?)null,
            nextItemName = (string?)null,
        });
        controller.Response.Headers.CacheControl.ToString().Should().Be("no-cache");

        (await controller.GetInfo("missing-" + id)).Should().BeOfType<NotFoundResult>();
    }


    [Fact]
    public async Task GetCurrentChannelCatchup_LoadsTodayFolderViaChannelManagerWhenNotCachedInDb()
    {
        var nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var channelId = Guid.NewGuid();
        var catchupChannelId = Guid.NewGuid();
        var chFolderId = Guid.NewGuid();
        var todayFolderId = Guid.NewGuid();
        var progId = Guid.NewGuid();

        var tvChannel = new LiveTvChannel { Id = channelId, Name = "Markíza HD", ExternalId = "xtream_4044" };
        var catchupRoot = new Channel { Id = catchupChannelId, Name = XtreamCatchupChannel.ChannelDisplayName };
        var chFolder = new Folder { Id = chFolderId, ExternalId = CatchupItemId.ForChannel(0, 4044), Name = "Markíza" };
        var todayFolder = new Folder { Id = todayFolderId, ExternalId = CatchupItemId.ForDay(0, 4044, 0), Name = "2026-12-27 (Today, ne)" };
        var currentProg = new Video
        {
            Id = progId,
            Name = "27.12. 18:00 Film",
            ExternalId = CatchupItemId.ForProgramme(0, 4044, nowUnix - 300, nowUnix + 3300),
        };

        var loadedToday = false;
        var libraryManager = new Mock<ILibraryManager>();
        libraryManager.Setup(m => m.GetItemById(channelId)).Returns(tvChannel);
        libraryManager.Setup(m => m.GetItemList(It.IsAny<InternalItemsQuery>()))
            .Returns((InternalItemsQuery q) =>
            {
                if (q.IncludeItemTypes.Length == 1 && q.IncludeItemTypes[0] == BaseItemKind.Channel)
                {
                    return new List<BaseItem> { catchupRoot };
                }

                if (q.IncludeItemTypes.Length == 1 && q.IncludeItemTypes[0] == BaseItemKind.Video)
                {
                    return loadedToday ? new List<BaseItem> { currentProg } : new List<BaseItem>();
                }

                return new List<BaseItem>();
            });

        var channelManager = new Mock<IChannelManager>();
        channelManager.Setup(m => m.GetChannelItemsInternal(It.IsAny<InternalItemsQuery>(), It.IsAny<IProgress<double>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((InternalItemsQuery q, IProgress<double> _, CancellationToken _) =>
            {
                if (q.ParentId == Guid.Empty)
                {
                    return new QueryResult<BaseItem>(new[] { chFolder });
                }

                if (q.ParentId == chFolderId)
                {
                    return new QueryResult<BaseItem>(new[] { todayFolder });
                }

                if (q.ParentId == todayFolderId)
                {
                    loadedToday = true;
                    return new QueryResult<BaseItem>(new[] { currentProg });
                }

                return new QueryResult<BaseItem>(Array.Empty<BaseItem>());
            });

        var controller = new ChasePlayController(
            new Mock<IHttpClientFactory>().Object,
            NullLogger<ChasePlayController>.Instance,
            libraryManager.Object,
            new Mock<ISessionManager>().Object,
            null!,
            channelManager.Object)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() },
        };

        var ok = (await controller.GetCurrentChannelCatchup(channelId.ToString("N"))).Should().BeOfType<OkObjectResult>().Subject;
        var json = System.Text.Json.JsonSerializer.Serialize(ok.Value);
        json.Should().Contain(progId.ToString("N"));
        json.Should().Contain("27.12. 18:00 Film");
        loadedToday.Should().BeTrue();
    }

    [Fact]
    public async Task GetInfo_ForFinishedVodReturnsNextProgramme()
    {
        var nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var id = Guid.NewGuid().ToString("N");
        var progGuid = Guid.Parse(id);
        var nextGuid = Guid.NewGuid();

        var curProg = new Video
        {
            Id = progGuid,
            Name = "27.12. 14:00 Prvy",
            ExternalId = CatchupItemId.ForProgramme(0, 4099, nowUnix - 7200, nowUnix - 3600),
        };
        var nextProg = new Video
        {
            Id = nextGuid,
            Name = "27.12. 15:00 Druhy",
            ExternalId = CatchupItemId.ForProgramme(0, 4099, nowUnix - 3600, nowUnix - 600),
        };

        var libraryManager = new Mock<ILibraryManager>();
        libraryManager.Setup(m => m.GetItemById(progGuid)).Returns(curProg);
        libraryManager.Setup(m => m.GetItemList(It.IsAny<InternalItemsQuery>()))
            .Returns((InternalItemsQuery q) =>
                q.IncludeItemTypes.Length == 1 && q.IncludeItemTypes[0] == BaseItemKind.Video
                    ? new List<BaseItem> { curProg, nextProg }
                    : new List<BaseItem>());

        ChasePlayController.Register(id, "http://127.0.0.1:5050/timeshift/u/p/60/2026-12-27:14-00/4099.m3u8", 3600 * TimeSpan.TicksPerSecond, isLive: false);
        var controller = new ChasePlayController(
            new Mock<IHttpClientFactory>().Object,
            NullLogger<ChasePlayController>.Instance,
            libraryManager.Object,
            new Mock<ISessionManager>().Object,
            null!,
            null!)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() },
        };

        var ok = (await controller.GetInfo(id)).Should().BeOfType<OkObjectResult>().Subject;
        ok.Value.Should().BeEquivalentTo(new
        {
            runtimeSeconds = (double?)3600.0,
            isLive = false,
            liveChannelItemId = (string?)null,
            liveChannelName = (string?)null,
            nextItemId = (string?)nextGuid.ToString("N"),
            nextItemName = (string?)"27.12. 15:00 Druhy",
        });
    }


    [Fact]
    public async Task SwitchPlayback_DecodesDeviceIdAndDoesNotHijackOtherSessionWhenUserEmpty()
    {
        var otherUserId = Guid.NewGuid();
        var targetId = Guid.NewGuid();

        var libraryManager = new Mock<ILibraryManager>();
        libraryManager.Setup(m => m.GetItemById(targetId)).Returns(new Video
        {
            Id = targetId,
            ExternalId = CatchupItemId.ForProgramme(0, 4099, 1700000000, 1700003600),
        });

        var otherSession = new SessionInfo(new Mock<ISessionManager>().Object, NullLogger.Instance)
        {
            Id = "sess-other",
            UserId = otherUserId,
            DeviceId = "dev=1",
        };
        var sessionManager = new Mock<ISessionManager>();
        sessionManager.SetupGet(m => m.Sessions).Returns(new[] { otherSession });

        var controller = new ChasePlayController(
            new Mock<IHttpClientFactory>().Object,
            NullLogger<ChasePlayController>.Instance,
            libraryManager.Object,
            sessionManager.Object,
            null!,
            null!)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() },
        };

        // Unknown device + empty userId MUST return 404 (never hijack another user's session).
        var miss = await controller.SwitchPlayback(new ChasePlaySwitchRequest
        {
            ItemId = targetId.ToString("N"),
            DeviceId = "nonexistent-device",
        });
        miss.Should().BeOfType<NotFoundResult>();
        sessionManager.Verify(m => m.SendPlayCommand(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<PlayRequest>(), It.IsAny<CancellationToken>()), Times.Never);

        // URL-encoded DeviceId matches session with decoded value "dev=1".
        var hit = await controller.SwitchPlayback(new ChasePlaySwitchRequest
        {
            ItemId = targetId.ToString("N"),
            DeviceId = "dev%3D1",
        });
        hit.Should().BeOfType<NoContentResult>();
        sessionManager.Verify(m => m.SendPlayCommand("sess-other", "sess-other", It.IsAny<PlayRequest>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task GetInfo_UnregisteredCatchupProgrammeInLibrary_ReturnsMetadataAndNextProgramme()
    {
        var nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var progGuid = Guid.NewGuid();
        var nextGuid = Guid.NewGuid();
        var id = progGuid.ToString("N");

        var curProg = new Video
        {
            Id = progGuid,
            Name = "27.12. 12:00 Predchadzajuci",
            ExternalId = CatchupItemId.ForProgramme(0, 4123, nowUnix - 7200, nowUnix - 3600),
        };
        var nextProg = new Video
        {
            Id = nextGuid,
            Name = "27.12. 13:00 Nasledujuci",
            ExternalId = CatchupItemId.ForProgramme(0, 4123, nowUnix - 3600, nowUnix - 600),
        };

        var libraryManager = new Mock<ILibraryManager>();
        libraryManager.Setup(m => m.GetItemById(progGuid)).Returns(curProg);
        libraryManager.Setup(m => m.GetItemList(It.IsAny<InternalItemsQuery>()))
            .Returns((InternalItemsQuery q) =>
                q.IncludeItemTypes.Length == 1 && q.IncludeItemTypes[0] == BaseItemKind.Video
                    ? new List<BaseItem> { curProg, nextProg }
                    : new List<BaseItem>());

        var controller = new ChasePlayController(
            new Mock<IHttpClientFactory>().Object,
            NullLogger<ChasePlayController>.Instance,
            libraryManager.Object,
            new Mock<ISessionManager>().Object,
            null!,
            null!)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() },
        };

        var ok = (await controller.GetInfo(id)).Should().BeOfType<OkObjectResult>().Subject;
        ok.Value.Should().BeEquivalentTo(new
        {
            runtimeSeconds = (double?)3600.0,
            isLive = false,
            liveChannelItemId = (string?)null,
            liveChannelName = (string?)null,
            nextItemId = (string?)nextGuid.ToString("N"),
            nextItemName = (string?)"27.12. 13:00 Nasledujuci",
        });
    }

    [Fact]
    public void GetOsdScript_ContainsLocalPlayDispatchAutoNextAndDetailNextButton()
    {
        var factory = new Mock<IHttpClientFactory>();
        var controller = new ChasePlayController(factory.Object, NullLogger<ChasePlayController>.Instance)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() },
        };

        var result = controller.GetOsdScript();

        var content = result.Should().BeOfType<ContentResult>().Subject;
        content.Content.Should().Contain("subscriptions");
        content.Content.Should().Contain("PlayNow");
        content.Content.Should().Contain("xtream-chaseplay-btn-cancel");
        content.Content.Should().Contain("xtream-detail-btn-next");
        content.Content.Should().NotContain("?.");
        content.Content.Should().NotContain("??");
        content.Content.Should().NotContain("replaceAll");
        content.Content.Should().NotContain("\u21ba");
    }

    [Fact]
    public async Task GetCurrentChannelCatchup_SerializesConcurrentColdLoads_AndReturnsCurrentForBoth()
    {
        var nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        const int providerIndex = 0;
        const int streamId = 4146;

        var tvChannelId = Guid.NewGuid();
        var tvChannel = new LiveTvChannel
        {
            Id = tvChannelId,
            Name = "Dvojka HD",
            ExternalId = $"xtream_{providerIndex}_{streamId}",
        };
        var catchupRoot = new Channel
        {
            Id = Guid.NewGuid(),
            Name = XtreamCatchupChannel.ChannelDisplayName,
        };
        var channelFolder = new Folder
        {
            Id = Guid.NewGuid(),
            Name = "Dvojka",
            ExternalId = CatchupItemId.ForChannel(providerIndex, streamId),
        };
        var todayFolder = new Folder
        {
            Id = Guid.NewGuid(),
            Name = "Today",
            ExternalId = CatchupItemId.ForDay(providerIndex, streamId, 0),
        };
        var loadedProg = new Video
        {
            Id = Guid.NewGuid(),
            Name = "28.12. Test Programme",
            ExternalId = CatchupItemId.ForProgramme(
                providerIndex,
                streamId,
                nowUnix - 600,
                nowUnix + 1800),
        };

        var loaded = false;
        var level3Calls = 0;
        var lib = new Mock<ILibraryManager>();
        lib.Setup(l => l.GetItemById(tvChannelId)).Returns(tvChannel);
        lib.Setup(l => l.GetItemList(It.Is<InternalItemsQuery>(q => q.IncludeItemTypes.Contains(BaseItemKind.Channel))))
            .Returns(new List<BaseItem> { catchupRoot });
        lib.Setup(l => l.GetItemList(It.Is<InternalItemsQuery>(q => q.IncludeItemTypes.Contains(BaseItemKind.Video))))
            .Returns(() => loaded ? new List<BaseItem> { loadedProg } : new List<BaseItem>());

        var chanMgr = new Mock<IChannelManager>();
        chanMgr.Setup(c => c.GetChannelItemsInternal(It.IsAny<InternalItemsQuery>(), It.IsAny<IProgress<double>>(), It.IsAny<CancellationToken>()))
            .Returns<InternalItemsQuery, IProgress<double>, CancellationToken>(async (q, _, ct) =>
            {
                if (q.ParentId == Guid.Empty)
                {
                    return new QueryResult<BaseItem>(new[] { (BaseItem)channelFolder });
                }

                if (q.ParentId == channelFolder.Id)
                {
                    return new QueryResult<BaseItem>(new[] { (BaseItem)todayFolder });
                }

                Interlocked.Increment(ref level3Calls);
                await Task.Delay(120, ct).ConfigureAwait(false);
                loaded = true;
                return new QueryResult<BaseItem>(new[] { (BaseItem)loadedProg });
            });

        var controller1 = new ChasePlayController(
            new Mock<IHttpClientFactory>().Object,
            NullLogger<ChasePlayController>.Instance,
            lib.Object,
            new Mock<ISessionManager>().Object,
            null!,
            chanMgr.Object)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() },
        };
        var controller2 = new ChasePlayController(
            new Mock<IHttpClientFactory>().Object,
            NullLogger<ChasePlayController>.Instance,
            lib.Object,
            new Mock<ISessionManager>().Object,
            null!,
            chanMgr.Object)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() },
        };

        var results = await Task.WhenAll(
            controller1.GetCurrentChannelCatchup(tvChannelId.ToString("N")),
            controller2.GetCurrentChannelCatchup(tvChannelId.ToString("N")));

        level3Calls.Should().Be(1);
        foreach (var r in results)
        {
            var ok = r.Should().BeOfType<OkObjectResult>().Subject;
            var json = System.Text.Json.JsonSerializer.Serialize(ok.Value);
            using var doc = System.Text.Json.JsonDocument.Parse(json);
            doc.RootElement.GetProperty("current").ValueKind.Should().Be(System.Text.Json.JsonValueKind.Object);
            doc.RootElement.GetProperty("current").GetProperty("name").GetString().Should().Be("28.12. Test Programme");
        }
    }

    [Fact]
    public void OsdScript_UsesTtlRejectionAndRetryInsteadOfPermanentReject()
    {
        using var stream = typeof(ChasePlayController).Assembly.GetManifestResourceStream(
            "Jellyfin.Xtream.Library.Configuration.Web.chaseplay-osd.js");
        stream.Should().NotBeNull();
        using var reader = new StreamReader(stream!, Encoding.UTF8);
        var js = reader.ReadToEnd();
        js.Should().Contain("LIVETV_REJECT_TTL_MS");
        js.Should().Contain("isLiveTvRejected");
        js.Should().NotContain("rejectedLiveTvIds[itemId] = true");
    }

    [Fact]
    public void SelectBestVideoVariant_KeepsHighestVideoVariantAndPreservesAudioAndSubtitles()
    {
        const string multi = """
            #EXTM3U
            #EXT-X-VERSION:7
            #EXT-X-MEDIA:TYPE=AUDIO,GROUP-ID="audio",NAME="Slovak",LANGUAGE="slk",DEFAULT=YES,AUTOSELECT=YES,URI="http://127.0.0.1:5050/hls/abc/audio/0.m3u8"
            #EXT-X-MEDIA:TYPE=AUDIO,GROUP-ID="audio",NAME="Original",LANGUAGE="mul",DEFAULT=NO,AUTOSELECT=YES,URI="http://127.0.0.1:5050/hls/abc/audio/1.m3u8"
            #EXT-X-MEDIA:TYPE=SUBTITLES,GROUP-ID="subs",NAME="Slovak",LANGUAGE="slo",DEFAULT=NO,AUTOSELECT=YES,URI="http://127.0.0.1:5050/hls/abc/subtitles/0.m3u8"
            #EXT-X-STREAM-INF:BANDWIDTH=3400000,RESOLUTION=1280x720,CODECS="hvc1.1.6.L120.b0,mp4a.40.2",AUDIO="audio",SUBTITLES="subs"
            http://127.0.0.1:5050/hls/abc/video/0.m3u8
            #EXT-X-STREAM-INF:BANDWIDTH=1300000,RESOLUTION=960x540,CODECS="hvc1.1.6.L90.b0,mp4a.40.2",AUDIO="audio",SUBTITLES="subs"
            http://127.0.0.1:5050/hls/abc/video/1.m3u8
            #EXT-X-STREAM-INF:BANDWIDTH=360000,RESOLUTION=480x270,CODECS="hvc1.1.6.L63.b0,mp4a.40.2",AUDIO="audio",SUBTITLES="subs"
            http://127.0.0.1:5050/hls/abc/video/2.m3u8
            """;

        var filtered = ChasePlayController.SelectBestVideoVariant(multi);
        filtered.Should().Contain("BANDWIDTH=3400000,RESOLUTION=1280x720");
        filtered.Should().Contain("http://127.0.0.1:5050/hls/abc/video/0.m3u8");
        filtered.Should().NotContain("video/1.m3u8");
        filtered.Should().NotContain("video/2.m3u8");
        filtered.Should().Contain("TYPE=AUDIO,GROUP-ID=\"audio\",NAME=\"Slovak\"");
        filtered.Should().Contain("TYPE=AUDIO,GROUP-ID=\"audio\",NAME=\"Original\"");
        filtered.Should().Contain("TYPE=SUBTITLES,GROUP-ID=\"subs\",NAME=\"Slovak\"");

        const string single = "#EXTM3U\n#EXT-X-STREAM-INF:BANDWIDTH=1300000\nvideo/0.m3u8\n";
        ChasePlayController.SelectBestVideoVariant(single).Should().Be(single);
    }

    [Fact]
    public async Task PlaybackInfoFilter_RoutesXtreamVodMovieHlsWithoutFfmpeg()
    {
        var hlsMovieId = "vod-movie-hls-" + Guid.NewGuid().ToString("N");
        var unprobedMovieId = "vod-movie-unprobed-" + Guid.NewGuid().ToString("N");
        var mp4MovieId = "vod-movie-mp4-" + Guid.NewGuid().ToString("N");
        var otherHlsId = "vod-other-hls-" + Guid.NewGuid().ToString("N");

        var hlsMovie = new MediaSourceInfo
        {
            Id = hlsMovieId,
            Container = "hls",
            IsInfiniteStream = false,
            Path = "http://127.0.0.1:5050/movie/u/p/12345.m3u8",
            RunTimeTicks = 5400 * TimeSpan.TicksPerSecond,
        };
        var unprobedMovie = new MediaSourceInfo
        {
            Id = unprobedMovieId,
            Container = null,
            IsInfiniteStream = false,
            Path = "http://127.0.0.1:5050/movie/u/p/67890.m3u8",
            RunTimeTicks = 3600 * TimeSpan.TicksPerSecond,
        };
        var mp4Movie = new MediaSourceInfo
        {
            Id = mp4MovieId,
            Container = "mp4",
            IsInfiniteStream = false,
            Path = "http://127.0.0.1:5050/movie/u/p/12345.mp4",
            RunTimeTicks = 5400 * TimeSpan.TicksPerSecond,
        };
        var otherHls = new MediaSourceInfo
        {
            Id = otherHlsId,
            Container = "hls",
            IsInfiniteStream = false,
            Path = "http://127.0.0.1:5050/vod/other.m3u8",
            RunTimeTicks = 3600 * TimeSpan.TicksPerSecond,
        };

        var response = new PlaybackInfoResponse
        {
            MediaSources = [hlsMovie, unprobedMovie, mp4Movie, otherHls],
        };

        var actionContext = new ActionContext(new DefaultHttpContext(), new RouteData(), new ActionDescriptor());
        var resultExecutingContext = new ResultExecutingContext(
            actionContext,
            new List<IFilterMetadata>(),
            new ObjectResult(response),
            controller: new object());

        ResultExecutionDelegate next = () => Task.FromResult(new ResultExecutedContext(
            actionContext,
            new List<IFilterMetadata>(),
            resultExecutingContext.Result,
            controller: new object()));

        var filter = new ChasePlayPlaybackInfoFilter();
        await filter.OnResultExecutionAsync(resultExecutingContext, next);

        hlsMovie.TranscodingUrl.Should().Be($"/XtreamLibrary/ChasePlay/{hlsMovieId}/vod.m3u8");
        hlsMovie.SupportsDirectPlay.Should().BeFalse();
        hlsMovie.SupportsDirectStream.Should().BeFalse();
        hlsMovie.SupportsTranscoding.Should().BeTrue();
        hlsMovie.TranscodingSubProtocol.Should().Be(MediaStreamProtocol.hls);

        unprobedMovie.TranscodingUrl.Should().Be($"/XtreamLibrary/ChasePlay/{unprobedMovieId}/vod.m3u8");
        unprobedMovie.SupportsDirectPlay.Should().BeFalse();
        unprobedMovie.SupportsTranscoding.Should().BeTrue();

        mp4Movie.TranscodingUrl.Should().BeNull();
        otherHls.TranscodingUrl.Should().BeNull();

        var controller = new ChasePlayController(new Mock<IHttpClientFactory>().Object, NullLogger<ChasePlayController>.Instance)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() },
        };

        var ok = (await controller.GetInfo(hlsMovieId)).Should().BeOfType<OkObjectResult>().Subject;
        ok.Value.Should().BeEquivalentTo(new
        {
            runtimeSeconds = (double?)5400.0,
            isLive = false,
            liveChannelItemId = (string?)null,
            liveChannelName = (string?)null,
            nextItemId = (string?)null,
            nextItemName = (string?)null,
        });
    }

    private sealed class StubMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> handler) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(handler(request));
    }
}
