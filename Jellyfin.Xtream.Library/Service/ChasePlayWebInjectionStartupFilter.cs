// Copyright (C) 2024  Roland Breitschaft

// This program is free software: you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation, either version 3 of the License, or
// (at your option) any later version.

// This program is distributed in the hope that it will be useful,
// but WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
// GNU General Public License for more details.

// You should have received a copy of the GNU General Public License
// along with this program.  If not, see <https://www.gnu.org/licenses/>.

using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Primitives;

namespace Jellyfin.Xtream.Library.Service;

/// <summary>
/// Injects the chase-play live-edge OSD script tag into Jellyfin Web's index.html response.
/// </summary>
public class ChasePlayWebInjectionStartupFilter : IStartupFilter
{
    private const string ScriptTag = "<script defer=\"defer\" src=\"../XtreamLibrary/ChasePlay/osd.js\"></script>";

    /// <inheritdoc />
    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next)
    {
        return app =>
        {
            app.Use(InvokeAsync);
            next(app);
        };
    }

    /// <summary>
    /// Middleware handler that injects the OSD script into matching index.html GET responses.
    /// </summary>
    /// <param name="context">The HTTP context.</param>
    /// <param name="next">The next middleware delegate.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    internal static async Task InvokeAsync(HttpContext context, RequestDelegate next)
    {
        if (!HttpMethods.IsGet(context.Request.Method) || !IsIndexHtmlPath(context.Request.Path.Value))
        {
            await next(context).ConfigureAwait(false);
            return;
        }

        var hasIfNoneMatch = context.Request.Headers.TryGetValue("If-None-Match", out var ifNoneMatch);
        var hasIfModifiedSince = context.Request.Headers.TryGetValue("If-Modified-Since", out var ifModifiedSince);
        var hasAcceptEncoding = context.Request.Headers.TryGetValue("Accept-Encoding", out var acceptEncoding);

        context.Request.Headers.Remove("If-None-Match");
        context.Request.Headers.Remove("If-Modified-Since");
        context.Request.Headers.Remove("Accept-Encoding");

        var originalBody = context.Response.Body;
        using var buffer = new MemoryStream();
        context.Response.Body = buffer;

        try
        {
            await next(context).ConfigureAwait(false);
        }
        finally
        {
            context.Response.Body = originalBody;
            RestoreHeader(context.Request.Headers, "If-None-Match", hasIfNoneMatch, ifNoneMatch);
            RestoreHeader(context.Request.Headers, "If-Modified-Since", hasIfModifiedSince, ifModifiedSince);
            RestoreHeader(context.Request.Headers, "Accept-Encoding", hasAcceptEncoding, acceptEncoding);
        }

        buffer.Position = 0;

        if (context.Response.StatusCode == StatusCodes.Status200OK
            && context.Response.ContentType is not null
            && context.Response.ContentType.Contains("text/html", StringComparison.OrdinalIgnoreCase))
        {
            using var reader = new StreamReader(buffer, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, leaveOpen: true);
            var html = await reader.ReadToEndAsync().ConfigureAwait(false);

            if (!html.Contains("ChasePlay/osd.js", StringComparison.OrdinalIgnoreCase))
            {
                var bodyCloseIndex = html.LastIndexOf("</body>", StringComparison.OrdinalIgnoreCase);
                if (bodyCloseIndex >= 0)
                {
                    html = html.Insert(bodyCloseIndex, ScriptTag);
                    var updatedBytes = Encoding.UTF8.GetBytes(html);
                    context.Response.Headers.Remove("ETag");
                    context.Response.Headers.CacheControl = "no-cache, no-store, must-revalidate";
                    context.Response.ContentLength = updatedBytes.Length;
                    await originalBody.WriteAsync(updatedBytes).ConfigureAwait(false);
                    return;
                }
            }

            buffer.Position = 0;
        }

        await buffer.CopyToAsync(originalBody).ConfigureAwait(false);
    }

    private static bool IsIndexHtmlPath(string? path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return false;
        }

        return path.EndsWith("/web/index.html", StringComparison.OrdinalIgnoreCase)
            || path.Equals("/index.html", StringComparison.OrdinalIgnoreCase)
            || path.Equals("/web/", StringComparison.OrdinalIgnoreCase)
            || path.Equals("/web", StringComparison.OrdinalIgnoreCase);
    }

    private static void RestoreHeader(IHeaderDictionary headers, string name, bool existed, StringValues value)
    {
        if (existed)
        {
            headers[name] = value;
        }
    }
}
