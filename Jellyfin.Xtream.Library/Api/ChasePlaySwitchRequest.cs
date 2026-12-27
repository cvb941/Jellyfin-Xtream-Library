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

namespace Jellyfin.Xtream.Library.Api;

/// <summary>
/// Request payload for switching an active playback session between Live TV and catch-up.
/// </summary>
public sealed class ChasePlaySwitchRequest
{
    /// <summary>
    /// Gets or sets the target Jellyfin item ID (Live TV channel or catch-up programme).
    /// </summary>
    public string ItemId { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the optional starting playback position in ticks.
    /// </summary>
    public long? StartPositionTicks { get; set; }

    /// <summary>
    /// Gets or sets the optional client device ID used to disambiguate active sessions.
    /// </summary>
    public string? DeviceId { get; set; }
}
