using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Jellyfin.Data.Enums;
using Jellyfin.Xtream.Library.Api;
using Jellyfin.Xtream.Library.Service;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.MediaInfo;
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

        var ok = controller.GetInfo(id).Should().BeOfType<OkObjectResult>().Subject;
        ok.Value.Should().BeEquivalentTo(new { runtimeSeconds = (double?)null });
    }

    [Fact]
    public async Task PlaybackInfoFilter_RegistersChasePlayRouteWithRunTimeTicks()
    {
        var chaseId = "filter-chase-" + Guid.NewGuid().ToString("N");
        var completedId = "filter-completed-" + Guid.NewGuid().ToString("N");

        var chaseSource = new MediaSourceInfo
        {
            Id = chaseId,
            Container = "hls",
            IsInfiniteStream = true,
            Path = "http://127.0.0.1:5050/live.m3u8",
            RunTimeTicks = 5400 * TimeSpan.TicksPerSecond,
        };
        var completedSource = new MediaSourceInfo
        {
            Id = completedId,
            Container = "hls",
            IsInfiniteStream = false,
            Path = "http://127.0.0.1:5050/vod.m3u8",
            RunTimeTicks = 3600 * TimeSpan.TicksPerSecond,
        };

        var response = new PlaybackInfoResponse
        {
            MediaSources = [chaseSource, completedSource],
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

        completedSource.TranscodingUrl.Should().BeNull();

        var factory = new Mock<IHttpClientFactory>();
        var controller = new ChasePlayController(factory.Object, NullLogger<ChasePlayController>.Instance)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() },
        };

        var ok = controller.GetInfo(chaseId).Should().BeOfType<OkObjectResult>().Subject;
        ok.Value.Should().BeEquivalentTo(new { runtimeSeconds = (double?)5400.0 });
        controller.GetInfo(completedId).Should().BeOfType<NotFoundResult>();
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
    public void GetInfo_ReturnsRuntimeSecondsOrNotFound()
    {
        var factory = new Mock<IHttpClientFactory>();
        var id = "info-test-" + Guid.NewGuid().ToString("N");
        ChasePlayController.Register(id, "http://127.0.0.1:5050/test.m3u8", 3600 * TimeSpan.TicksPerSecond);

        var controller = new ChasePlayController(factory.Object, NullLogger<ChasePlayController>.Instance)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() },
        };

        var ok = controller.GetInfo(id).Should().BeOfType<OkObjectResult>().Subject;
        ok.Value.Should().BeEquivalentTo(new { runtimeSeconds = (double?)3600.0 });
        controller.Response.Headers.CacheControl.ToString().Should().Be("no-cache");

        controller.GetInfo("missing-" + id).Should().BeOfType<NotFoundResult>();
    }

    private sealed class StubMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> handler) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(handler(request));
    }
}
