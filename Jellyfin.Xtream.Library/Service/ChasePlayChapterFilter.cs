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
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Jellyfin.Data.Enums;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.Querying;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Jellyfin.Xtream.Library.Service;

/// <summary>
/// Adds synthetic <c>Start over</c> and <c>● LIVE (HH:MM)</c> chapters to in-progress catch-up
/// programmes for native clients (e.g. Jellyfin for Android TV / Chromecast) that cannot load
/// the dynamic webOS/web live-edge OSD script.
/// </summary>
public class ChasePlayChapterFilter : IAsyncResultFilter
{
    private const long MinElapsedTicks = 5 * TimeSpan.TicksPerSecond;
    private const long LiveEdgeSafetyMarginTicks = 15 * TimeSpan.TicksPerSecond;
    private const long MinElapsedForMarginTicks = 20 * TimeSpan.TicksPerSecond;

    private static readonly Regex _webClientRegex = new(
        @"Client=""?(?:Jellyfin(?:%20| )Web|Jellyfin(?:%20| )for(?:%20| )WebOS)""?",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private readonly ILibraryManager? _libraryManager;
    private readonly Func<DateTime> _utcNowProvider;
    private readonly TimeZoneInfo _timeZone;

    /// <summary>
    /// Initializes a new instance of the <see cref="ChasePlayChapterFilter"/> class.
    /// </summary>
    /// <param name="libraryManager">The Jellyfin library manager.</param>
    public ChasePlayChapterFilter(ILibraryManager libraryManager)
        : this(libraryManager, () => DateTime.UtcNow, TimeZoneInfo.Local)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="ChasePlayChapterFilter"/> class with testable clock and timezone.
    /// </summary>
    /// <param name="libraryManager">The Jellyfin library manager, or null when only DTO fields are inspected.</param>
    /// <param name="utcNowProvider">Provider returning the current UTC time.</param>
    /// <param name="timeZone">Local timezone used for formatting the LIVE chapter label.</param>
    internal ChasePlayChapterFilter(ILibraryManager? libraryManager, Func<DateTime> utcNowProvider, TimeZoneInfo timeZone)
    {
        _libraryManager = libraryManager;
        _utcNowProvider = utcNowProvider;
        _timeZone = timeZone;
    }

    /// <inheritdoc />
    public Task OnResultExecutionAsync(ResultExecutingContext context, ResultExecutionDelegate next)
    {
        if (!IsWebOsdClient(context.HttpContext.Request))
        {
            if (context.Result is ObjectResult { Value: BaseItemDto singleItem })
            {
                ApplyIfInProgressCatchup(singleItem);
            }
            else if (context.Result is ObjectResult { Value: QueryResult<BaseItemDto> queryResult }
                && queryResult.Items is not null)
            {
                foreach (var item in queryResult.Items)
                {
                    ApplyIfInProgressCatchup(item);
                }
            }
        }

        return next();
    }

    /// <summary>
    /// Determines whether the request originates from a Jellyfin Web or LG webOS client
    /// that already receives the dynamic <c>chaseplay-osd.js</c> live-edge indicator.
    /// </summary>
    /// <param name="request">The incoming HTTP request.</param>
    /// <returns><c>true</c> for Jellyfin Web or Jellyfin for WebOS clients; otherwise <c>false</c>.</returns>
    internal static bool IsWebOsdClient(HttpRequest request)
    {
        var auth = request.Headers.Authorization.ToString();
        if (!string.IsNullOrEmpty(auth) && _webClientRegex.IsMatch(auth))
        {
            return true;
        }

        var legacyAuth = request.Headers["X-Emby-Authorization"].ToString();
        return !string.IsNullOrEmpty(legacyAuth) && _webClientRegex.IsMatch(legacyAuth);
    }

    private void ApplyIfInProgressCatchup(BaseItemDto item)
    {
        if (item.Type != BaseItemKind.Video
            || !item.ChannelId.HasValue
            || !item.PremiereDate.HasValue
            || item.RunTimeTicks is not > 0
            || (item.Chapters is not null && item.Chapters.Count > 0))
        {
            return;
        }

        var premiere = item.PremiereDate.Value;
        var startUtc = premiere.Kind == DateTimeKind.Utc
            ? premiere
            : premiere.ToUniversalTime();
        var nowUtc = _utcNowProvider();
        if (nowUtc.Kind != DateTimeKind.Utc)
        {
            nowUtc = nowUtc.ToUniversalTime();
        }

        var elapsedTicks = (nowUtc - startUtc).Ticks;
        if (elapsedTicks < MinElapsedTicks || elapsedTicks >= item.RunTimeTicks.Value)
        {
            return;
        }

        if (!IsXtreamCatchupProgramme(item))
        {
            return;
        }

        var liveTicks = elapsedTicks > MinElapsedForMarginTicks
            ? elapsedTicks - LiveEdgeSafetyMarginTicks
            : elapsedTicks;
        var localNow = TimeZoneInfo.ConvertTimeFromUtc(nowUtc, _timeZone);
        var liveLabel = string.Create(CultureInfo.InvariantCulture, $"● LIVE ({localNow:HH:mm})");

        item.Chapters = new List<ChapterInfo>
        {
            new()
            {
                StartPositionTicks = 0,
                Name = "Start over",
            },
            new()
            {
                StartPositionTicks = liveTicks,
                Name = liveLabel,
            },
        };
    }

    private bool IsXtreamCatchupProgramme(BaseItemDto item)
    {
        if (!string.IsNullOrEmpty(item.ChannelName))
        {
            return string.Equals(item.ChannelName, XtreamCatchupChannel.ChannelDisplayName, StringComparison.Ordinal);
        }

        if (_libraryManager is not null && item.Id != Guid.Empty)
        {
            var entity = _libraryManager.GetItemById(item.Id);
            return entity is not null
                && CatchupItemId.TryParse(entity.ExternalId, out var parsed)
                && parsed.Kind == CatchupItemKind.Programme;
        }

        return false;
    }
}
