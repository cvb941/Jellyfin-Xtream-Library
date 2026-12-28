(function () {
    'use strict';

    if (window.__xtreamChasePlayOsdLoaded) {
        return;
    }
    window.__xtreamChasePlayOsdLoaded = true;

    var STYLE_ID = 'xtream-chaseplay-style';
    var OVERLAY_CLASS = 'xtream-chaseplay-overlay';
    var BTN_START_CLASS = 'xtream-chaseplay-btn-start';
    var BTN_LIVE_CLASS = 'xtream-chaseplay-btn-live';
    var BTN_LIVETV_START_CLASS = 'xtream-livetv-btn-start';
    var BTN_LIVETV_TIMESHIFT_CLASS = 'xtream-livetv-btn-timeshift';
    var BTN_CANCEL_CLASS = 'xtream-chaseplay-btn-cancel';
    var BTN_DETAIL_NEXT_CLASS = 'xtream-detail-btn-next';
    var NEXT_BAR_CLASS = 'xtream-chaseplay-next-bar';
    var CHASE_ID_RE = /\/xtreamlibrary\/chaseplay\/([^\/?#]+)\/master\.m3u8/i;
    var VOD_ID_RE = /\/xtreamlibrary\/chaseplay\/([^\/?#]+)\/vod\.m3u8/i;
    var PLAYBACK_INFO_ITEM_RE = /\/items\/([^\/?#]+)\/playbackinfo/i;
    var VIDEO_LIVE_ID_RE = /\/videos\/([0-9a-f-]{32,36})\/(?:live|master|main)\.m3u8/i;
    var DETAILS_ROUTE_RE = /(?:^|[#\/])details(?:\?|$)/i;
    var DETAILS_ID_RE = /[?&]id=([0-9a-f-]{32,36})/i;
    var DEVICE_ID_RE = /DeviceId="?([^",\s]+)"?/i;
    var LIVE_EDGE_MARGIN_SEC = 2;
    var DETAIL_CACHE_READY_TTL_MS = 60000;
    var DETAIL_CACHE_NONE_TTL_MS = 120000;
    var I18N = {
        en: {
            startLabel: 'Start over',
            startTitle: 'Start from beginning',
            liveTitle: 'Jump to live',
            timeshiftLabel: 'Timeshift',
            timeshiftTitle: 'Switch to catch-up at live edge for seeking',
            liveTvLabel: 'Live TV',
            nextPrefix: 'Next: ',
            cancelLabel: 'Cancel'
        },
        sk: {
            startLabel: 'Od za\u010diatku',
            startTitle: 'Spusti\u0165 od za\u010diatku',
            liveTitle: 'Presko\u010di\u0165 na \u017eiv\u00e9 vysielanie',
            timeshiftLabel: 'Pret\u00e1\u010da\u0165',
            timeshiftTitle: 'Prepn\u00fa\u0165 do arch\u00edvu na \u017eiv\u00fd okraj (pret\u00e1\u010danie)',
            liveTvLabel: '\u017div\u00e1 TV',
            nextPrefix: '\u010eal\u0161ia: ',
            cancelLabel: 'Zru\u0161i\u0165'
        },
        cs: {
            startLabel: 'Od za\u010d\u00e1tku',
            startTitle: 'Spustit od za\u010d\u00e1tku',
            liveTitle: 'P\u0159ej\u00edt na \u017eiv\u00e9 vys\u00edl\u00e1n\u00ed',
            timeshiftLabel: 'P\u0159et\u00e1\u010det',
            timeshiftTitle: 'P\u0159epnout do archivu na \u017eiv\u00fd okraj (p\u0159et\u00e1\u010den\u00ed)',
            liveTvLabel: '\u017div\u00e1 TV',
            nextPrefix: 'Dal\u0161\u00ed: ',
            cancelLabel: 'Zru\u0161it'
        },
        de: {
            startLabel: 'Von Anfang an',
            startTitle: 'Von Anfang an starten',
            liveTitle: 'Zum Live-Bild springen',
            timeshiftLabel: 'Timeshift',
            timeshiftTitle: 'Zur\u00fcckspulen im Archiv am Live-Rand',
            liveTvLabel: 'Live-TV',
            nextPrefix: 'N\u00e4chste: ',
            cancelLabel: 'Abbrechen'
        },
        pl: {
            startLabel: 'Od pocz\u0105tku',
            startTitle: 'Ogl\u0105daj od pocz\u0105tku',
            liveTitle: 'Przejd\u017a na \u017cywo',
            timeshiftLabel: 'Przewijaj',
            timeshiftTitle: 'Prze\u0142\u0105cz do archiwum na \u017cywo (przewijanie)',
            liveTvLabel: 'TV na \u017cywo',
            nextPrefix: 'Nast\u0119pny: ',
            cancelLabel: 'Anuluj'
        },
        hu: {
            startLabel: 'Elej\u00e9r\u0151l',
            startTitle: 'Ind\u00edt\u00e1s az elej\u00e9r\u0151l',
            liveTitle: 'Ugr\u00e1s az \u00e9l\u0151 ad\u00e1sra',
            timeshiftLabel: 'Id\u0151eltol\u00e1s',
            timeshiftTitle: 'V\u00e1lt\u00e1s arch\u00edvumra az \u00e9l\u0151 sz\u00e9len',
            liveTvLabel: '\u00c9l\u0151 TV',
            nextPrefix: 'K\u00f6vetkez\u0151: ',
            cancelLabel: 'M\u00e9gse'
        }
    };

    function getStrings() {
        var raw = (document.documentElement && document.documentElement.getAttribute('lang')) ||
            (typeof navigator !== 'undefined' && navigator && navigator.language) ||
            'en';
        var code = String(raw).toLowerCase().split(/[-_]/)[0];
        return I18N[code] || I18N.en;
    }

    var activeChase = null;
    var activeVod = null;
    var activeLiveTv = null;
    var rejectedLiveTvIds = {};
    var LIVETV_REJECT_TTL_MS = 15000;
    var liveTvFetchSeq = 0;
    var liveTvRetryTimer = null;
    var chaseMeta = null;
    var endInfoRefreshed = false;
    var lastAuthHeader = '';
    var lastToken = '';
    var lastDeviceId = '';
    var boundVideo = null;
    var boundEndedVideo = null;
    var pollTimer = null;
    var hashChangeTimer = null;
    var isUpdatingOverlay = false;
    var autoNextCancelledForId = '';
    var autoNextTriggeredForId = '';
    var autoNextShownAt = 0;
    var detailInfoCache = {};

    function ensureStyle() {
        if (document.getElementById(STYLE_ID)) {
            return;
        }
        var style = document.createElement('style');
        style.id = STYLE_ID;
        style.type = 'text/css';
        style.textContent =
            '.' + OVERLAY_CLASS + '{position:absolute;top:0;left:0.54em;right:0.54em;bottom:0;pointer-events:none;overflow:visible;z-index:10;}' +
            '.xtream-chaseplay-available{position:absolute;left:0;top:50%;height:4px;transform:translateY(-50%);background:rgba(255,255,255,0.45);border-radius:2px;}' +
            '.xtream-chaseplay-marker{position:absolute;top:50%;width:3px;height:18px;transform:translate(-50%,-50%);background:#ff3b30;border-radius:2px;box-shadow:0 0 6px rgba(255,59,48,0.9);}' +
            '.xtream-chaseplay-badge{position:absolute;bottom:calc(50% + 13px);background:rgba(220,38,38,0.94);color:#fff;font-size:11px;font-weight:600;line-height:1;padding:3px 6px;border-radius:4px;white-space:nowrap;letter-spacing:0.03em;box-shadow:0 1px 4px rgba(0,0,0,0.7);}' +
            '.xtream-chaseplay-btn{display:inline-flex;align-items:center;justify-content:center;border-radius:1.2em;padding:0.35em 0.75em;margin:0 0.25em;font-size:0.85em;font-weight:600;line-height:1.2;color:#fff;background:rgba(255,255,255,0.14);border:1px solid rgba(255,255,255,0.22);vertical-align:middle;cursor:pointer;white-space:nowrap;transition:transform 0.12s ease,background 0.12s ease,border-color 0.12s ease;}' +
            '.xtream-chaseplay-btn:hover,.xtream-chaseplay-btn:focus{background:rgba(255,255,255,0.28);border-color:rgba(255,255,255,0.7);transform:scale(1.06);outline:none;}' +
            '.' + BTN_LIVE_CLASS + '{background:rgba(220,38,38,0.28);border-color:rgba(255,59,48,0.65);}' +
            '.' + BTN_LIVE_CLASS + ':hover,.' + BTN_LIVE_CLASS + ':focus{background:#e53935;border-color:#fff;color:#fff;}' +
            '.' + BTN_LIVE_CLASS + '.is-at-live{background:rgba(220,38,38,0.85);border-color:rgba(255,120,110,0.85);}' +
            '.xtream-chaseplay-dot{display:inline-block;width:7px;height:7px;border-radius:50%;background:#ff3b30;margin-right:0.4em;flex-shrink:0;}' +
            '.' + BTN_LIVE_CLASS + ':hover .xtream-chaseplay-dot,.' + BTN_LIVE_CLASS + ':focus .xtream-chaseplay-dot,.' + BTN_LIVE_CLASS + '.is-at-live .xtream-chaseplay-dot{background:#fff;}' +
            '.' + NEXT_BAR_CLASS + '{position:fixed;right:2.5em;bottom:7em;z-index:20;display:flex;align-items:center;gap:0.5em;padding:0.6em 0.8em;background:rgba(15,15,15,0.92);border:1px solid rgba(255,255,255,0.22);border-radius:0.8em;box-shadow:0 4px 18px rgba(0,0,0,0.65);}' +
            '.' + NEXT_BAR_CLASS + ' .xtream-chaseplay-btn:focus{border-color:#fff;box-shadow:0 0 0 2px rgba(255,255,255,0.55);}' +
            '.' + BTN_CANCEL_CLASS + '{background:rgba(255,255,255,0.08);border-color:rgba(255,255,255,0.3);color:#ddd;}' +
            '.' + BTN_CANCEL_CLASS + ':hover,.' + BTN_CANCEL_CLASS + ':focus{background:rgba(255,255,255,0.22);border-color:#fff;color:#fff;}' +
            '.' + BTN_DETAIL_NEXT_CLASS + '{width:auto;height:auto;min-width:0;padding:0.5em 1em;margin:0 0.4em;border-radius:1.4em;display:inline-flex;align-items:center;vertical-align:middle;font-size:0.95em;background:rgba(255,255,255,0.16);border:1px solid rgba(255,255,255,0.32);color:#fff;}' +
            '.' + BTN_DETAIL_NEXT_CLASS + ':hover,.' + BTN_DETAIL_NEXT_CLASS + ':focus{background:rgba(255,255,255,0.3);border-color:#fff;box-shadow:0 0 0 2px rgba(255,255,255,0.55);transform:scale(1.04);}';
        (document.head || document.documentElement).appendChild(style);
    }

    function safeDecode(value) {
        if (!value) {
            return '';
        }
        try {
            return decodeURIComponent(String(value));
        } catch (err) {
            return String(value);
        }
    }

    function readStoredCredentials() {
        var result = { token: '', deviceId: '' };
        try {
            if (!window.localStorage) {
                return result;
            }
            var devRaw = window.localStorage.getItem('_deviceId2');
            if (devRaw) {
                result.deviceId = safeDecode(devRaw);
            }
            var credRaw = window.localStorage.getItem('jellyfin_credentials');
            if (credRaw) {
                var parsed = JSON.parse(credRaw);
                if (parsed && parsed.Servers && parsed.Servers.length) {
                    for (var i = 0; i < parsed.Servers.length; i++) {
                        if (parsed.Servers[i] && parsed.Servers[i].AccessToken) {
                            result.token = parsed.Servers[i].AccessToken;
                            break;
                        }
                    }
                }
            }
        } catch (err) {
            // Ignore storage access errors.
        }
        return result;
    }

    function captureAuthHeader(name, value) {
        if (!name || !value) {
            return;
        }
        var lower = String(name).toLowerCase();
        var str = String(value);
        if (lower === 'authorization' || lower === 'x-emby-authorization') {
            if (str.toLowerCase().indexOf('mediabrowser') !== -1 || str.toLowerCase().indexOf('emby') !== -1) {
                lastAuthHeader = str;
                var m = DEVICE_ID_RE.exec(str);
                if (m && m[1]) {
                    lastDeviceId = safeDecode(m[1]);
                }
                var tm = /Token="?([^",\s]+)"?/i.exec(str);
                if (tm && tm[1]) {
                    lastToken = safeDecode(tm[1]);
                }
            }
        } else if (lower === 'x-mediabrowser-token' || lower === 'x-emby-token') {
            lastToken = str;
        }
    }

    function captureHeaders(headersObj) {
        if (!headersObj) {
            return;
        }
        try {
            if (typeof headersObj.forEach === 'function') {
                headersObj.forEach(function (val, key) { captureAuthHeader(key, val); });
            } else {
                for (var hKey in headersObj) {
                    if (Object.prototype.hasOwnProperty.call(headersObj, hKey)) {
                        captureAuthHeader(hKey, headersObj[hKey]);
                    }
                }
            }
        } catch (err) {
            // Ignore header iteration errors.
        }
    }

    function getDeviceId() {
        if (lastDeviceId) {
            return lastDeviceId;
        }
        try {
            if (window.ApiClient && typeof window.ApiClient.deviceId === 'function') {
                var apiDev = window.ApiClient.deviceId();
                if (apiDev) {
                    return safeDecode(apiDev);
                }
            }
        } catch (err) {
            // Fallback to localStorage below.
        }
        return readStoredCredentials().deviceId || '';
    }

    function getAuthHeaders() {
        var headers = { 'Content-Type': 'application/json' };
        if (lastAuthHeader) {
            headers.Authorization = lastAuthHeader;
            return headers;
        }
        var token = lastToken;
        var dev = getDeviceId();
        if (!token) {
            try {
                if (window.ApiClient && typeof window.ApiClient.accessToken === 'function') {
                    token = window.ApiClient.accessToken() || '';
                }
            } catch (err) {
                token = '';
            }
        }
        if (!token) {
            token = readStoredCredentials().token || '';
        }
        if (token) {
            headers.Authorization = 'MediaBrowser Token="' + token + '"' + (dev ? ', DeviceId="' + encodeURIComponent(dev) + '"' : '');
        }
        return headers;
    }

    function createSvgIcon(pathData) {
        var svgNs = 'http://www.w3.org/2000/svg';
        var svg = document.createElementNS(svgNs, 'svg');
        svg.setAttribute('viewBox', '0 0 24 24');
        svg.setAttribute('width', '15');
        svg.setAttribute('height', '15');
        svg.setAttribute('aria-hidden', 'true');
        svg.style.marginRight = '0.35em';
        svg.style.flexShrink = '0';
        var path = document.createElementNS(svgNs, 'path');
        path.setAttribute('fill', 'currentColor');
        path.setAttribute('d', pathData);
        svg.appendChild(path);
        return svg;
    }

    function extractChaseId(url) {
        if (!url) {
            return '';
        }
        var match = CHASE_ID_RE.exec(String(url));
        return match ? match[1] : '';
    }

    function extractVodId(url) {
        if (!url) {
            return '';
        }
        var match = VOD_ID_RE.exec(String(url));
        return match ? match[1] : '';
    }

    function extractPlaybackInfoItemId(url) {
        if (!url) {
            return '';
        }
        var match = PLAYBACK_INFO_ITEM_RE.exec(String(url));
        return match ? match[1] : '';
    }

    function extractVideoLiveId(url) {
        if (!url) {
            return '';
        }
        var match = VIDEO_LIVE_ID_RE.exec(String(url));
        return match ? match[1] : '';
    }

    function isPlaybackInfoUrl(url) {
        if (!url) {
            return false;
        }
        return String(url).toLowerCase().indexOf('/playbackinfo') !== -1;
    }

    function isOtherPlaybackUrl(url) {
        if (!url) {
            return false;
        }
        var lower = String(url).toLowerCase();
        if (lower.indexOf('/xtreamlibrary/chaseplay/') !== -1) {
            return false;
        }
        return lower.indexOf('/videos/') !== -1 &&
            (lower.indexOf('master.m3u8') !== -1 ||
                lower.indexOf('main.m3u8') !== -1 ||
                lower.indexOf('/stream') !== -1);
    }

    function removeNodesByClass(className) {
        var nodes = document.querySelectorAll('.' + className);
        for (var i = 0; i < nodes.length; i++) {
            if (nodes[i].parentNode) {
                nodes[i].parentNode.removeChild(nodes[i]);
            }
        }
    }

    function removeOsdButtons() {
        removeNodesByClass(BTN_START_CLASS);
        removeNodesByClass(BTN_LIVE_CLASS);
    }

    function removeLiveTvButtons() {
        removeNodesByClass(BTN_LIVETV_START_CLASS);
        removeNodesByClass(BTN_LIVETV_TIMESHIFT_CLASS);
    }

    function removeNextBar() {
        removeNodesByClass(NEXT_BAR_CLASS);
    }

    function removeOverlays() {
        removeNodesByClass(OVERLAY_CLASS);
        removeOsdButtons();
        removeNextBar();
    }

    function dispatchLocalPlay(itemId, startPositionTicks) {
        var ticks = startPositionTicks > 0 ? Math.floor(startPositionTicks) : 0;
        var msg = {
            MessageType: 'Play',
            Data: {
                PlayCommand: 'PlayNow',
                ItemIds: [itemId],
                StartPositionTicks: ticks
            }
        };

        try {
            var sdk = window.ApiClient && window.ApiClient._sdk;
            var subs = sdk && sdk.webSocket && sdk.webSocket.subscriptions;
            if (subs && typeof subs.get === 'function') {
                var listeners = subs.get('Play');
                if (listeners && listeners.length > 0) {
                    var invoked = false;
                    for (var i = 0; i < listeners.length; i++) {
                        try {
                            listeners[i](msg);
                            invoked = true;
                        } catch (listenerErr) {
                            // Continue to next listener.
                        }
                    }
                    if (invoked) {
                        return true;
                    }
                }
            }
        } catch (sdkErr) {
            // Fall through to legacy/server dispatch.
        }

        try {
            if (window.ApiClient && !window.ApiClient._sdk && window.Events && typeof window.Events.trigger === 'function') {
                window.Events.trigger(window.ApiClient, 'message', [msg]);
                return true;
            }
        } catch (legacyErr) {
            // Fall through to server dispatch.
        }

        return false;
    }

    function switchPlayback(itemId, startPositionTicks) {
        if (!itemId) {
            return;
        }
        if (dispatchLocalPlay(itemId, startPositionTicks)) {
            clearChase();
            clearVod();
            clearLiveTv();
            return;
        }
        if (!window.fetch) {
            return;
        }
        var payload = {
            itemId: itemId,
            startPositionTicks: startPositionTicks > 0 ? Math.floor(startPositionTicks) : 0,
            deviceId: getDeviceId()
        };
        window.fetch('../XtreamLibrary/ChasePlay/switch', {
            method: 'POST',
            headers: getAuthHeaders(),
            body: JSON.stringify(payload)
        }).then(function (resp) {
            if (resp && resp.ok) {
                clearChase();
                clearVod();
                clearLiveTv();
            }
        }).catch(function () {
            // Keep current playback if switch fails.
        });
    }

    function parseRuntimeValue(value) {
        var num = parseFloat(value);
        return isFinite(num) && num > 0 ? num : 0;
    }

    function parseDurationText(text) {
        if (!text) {
            return 0;
        }
        var trimmed = String(text).trim();
        if (trimmed.indexOf('-') === 0) {
            return 0;
        }
        var parts = trimmed.split(':');
        if (parts.length < 2 || parts.length > 3) {
            return 0;
        }
        var nums = [];
        for (var i = 0; i < parts.length; i++) {
            var val = parseInt(parts[i], 10);
            if (isNaN(val) || val < 0) {
                return 0;
            }
            nums.push(val);
        }
        if (nums.length === 3) {
            return (nums[0] * 3600) + (nums[1] * 60) + nums[2];
        }
        return (nums[0] * 60) + nums[1];
    }

    function formatTime(totalSeconds) {
        var sec = Math.max(0, Math.floor(totalSeconds));
        var h = Math.floor(sec / 3600);
        var m = Math.floor((sec % 3600) / 60);
        var s = sec % 60;
        var mm = m < 10 ? '0' + m : String(m);
        var ss = s < 10 ? '0' + s : String(s);
        if (h > 0) {
            return h + ':' + mm + ':' + ss;
        }
        return m + ':' + ss;
    }

    function getRuntimeSeconds() {
        if (activeChase && activeChase.runtimeSec > 0) {
            return activeChase.runtimeSec;
        }
        var el = document.querySelector('.videoOsdBottom .osdDuration');
        return el ? parseDurationText(el.textContent) : 0;
    }

    function getLiveEdgeSeconds(video) {
        if (!video) {
            return 0;
        }
        var best = 0;
        try {
            if (video.seekable && video.seekable.length > 0) {
                var sEnd = video.seekable.end(video.seekable.length - 1);
                if (isFinite(sEnd) && sEnd > best) {
                    best = sEnd;
                }
            }
        } catch (err) {
            // Ignore seekable read errors on older webOS builds.
        }
        if (isFinite(video.duration) && video.duration > best) {
            best = video.duration;
        }
        return best;
    }

    function getMaxSeekSeconds(video, runtimeSec) {
        var liveSec = getLiveEdgeSeconds(video);
        if (!(liveSec > 0)) {
            return 0;
        }
        if (runtimeSec > 0 && liveSec >= runtimeSec - LIVE_EDGE_MARGIN_SEC) {
            return runtimeSec;
        }
        return Math.max(0, liveSec - LIVE_EDGE_MARGIN_SEC);
    }

    function resumePlayback(video) {
        if (video && video.paused && typeof video.play === 'function') {
            try {
                var p = video.play();
                if (p && typeof p.catch === 'function') {
                    p.catch(function () {});
                }
            } catch (err) {
                // Ignore autoplay rejection.
            }
        }
    }

    function ensureLiveTvButtons() {
        if (!activeLiveTv || !activeLiveTv.current || !activeLiveTv.current.itemId) {
            removeLiveTvButtons();
            return;
        }
        var btnTarget = document.querySelector('.videoOsdBottom .btnPause') ||
            document.querySelector('.videoOsdBottom .btnPlay') ||
            document.querySelector('.videoOsdBottom .btnRewind') ||
            document.querySelector('.videoOsdBottom .buttons > div') ||
            document.querySelector('.videoOsdBottom .buttons');
        var container = null;
        if (btnTarget) {
            container = btnTarget.classList && (btnTarget.classList.contains('buttons') || btnTarget.parentNode.classList.contains('buttons'))
                ? btnTarget
                : btnTarget.parentNode;
        }
        if (!container) {
            return;
        }
        ensureStyle();
        var strings = getStrings();

        if (!container.querySelector('.' + BTN_LIVETV_START_CLASS)) {
            var startBtn = document.createElement('button');
            startBtn.type = 'button';
            startBtn.className = 'paper-icon-button-light autoSize xtream-chaseplay-btn ' + BTN_LIVETV_START_CLASS;
            startBtn.title = strings.startTitle;
            startBtn.setAttribute('aria-label', strings.startTitle);
            startBtn.appendChild(createSvgIcon('M12 5V1L7 6l5 5V7c3.31 0 6 2.69 6 6s-2.69 6-6 6-6-2.69-6-6H4c0 4.42 3.58 8 8 8s8-3.58 8-8-3.58-8-8-8z'));
            startBtn.appendChild(document.createTextNode(strings.startLabel));
            startBtn.addEventListener('click', function (ev) {
                if (ev && ev.stopPropagation) {
                    ev.stopPropagation();
                }
                if (activeLiveTv && activeLiveTv.current && activeLiveTv.current.itemId) {
                    switchPlayback(activeLiveTv.current.itemId, 0);
                }
            });
            if (btnTarget && btnTarget.parentNode === container && btnTarget !== container) {
                container.insertBefore(startBtn, btnTarget);
            } else {
                container.appendChild(startBtn);
            }
        }

        if (!container.querySelector('.' + BTN_LIVETV_TIMESHIFT_CLASS)) {
            var tsBtn = document.createElement('button');
            tsBtn.type = 'button';
            tsBtn.className = 'paper-icon-button-light autoSize xtream-chaseplay-btn ' + BTN_LIVETV_TIMESHIFT_CLASS;
            tsBtn.title = strings.timeshiftTitle;
            tsBtn.setAttribute('aria-label', strings.timeshiftTitle);
            tsBtn.appendChild(createSvgIcon('M11 18V6l-8.5 6 8.5 6zm.5-6l8.5 6V6l-8.5 6z'));
            tsBtn.appendChild(document.createTextNode(strings.timeshiftLabel));
            tsBtn.addEventListener('click', function (ev) {
                if (ev && ev.stopPropagation) {
                    ev.stopPropagation();
                }
                if (!activeLiveTv || !activeLiveTv.channelItemId) {
                    return;
                }
                var chId = activeLiveTv.channelItemId;
                window.fetch('../XtreamLibrary/ChasePlay/channel/' + encodeURIComponent(chId) + '/current')
                    .then(function (resp) { return resp && resp.ok ? resp.json() : null; })
                    .then(function (data) {
                        if (data && data.current && data.current.itemId) {
                            var startSec = Math.max(0, (parseFloat(data.current.elapsedSeconds) || 0) - 15);
                            switchPlayback(data.current.itemId, startSec * 10000000);
                        }
                    })
                    .catch(function () {});
            });
            var existingStart = container.querySelector('.' + BTN_LIVETV_START_CLASS);
            if (existingStart && existingStart.nextSibling) {
                container.insertBefore(tsBtn, existingStart.nextSibling);
            } else {
                container.appendChild(tsBtn);
            }
        }
    }

    function renderNextBar(nextId, nextName, liveId, countdownSec, currentItemId) {
        if (!nextId && !liveId) {
            removeNextBar();
            return;
        }
        ensureStyle();
        var strings = getStrings();
        var hasCancel = countdownSec !== null && typeof countdownSec === 'number' && countdownSec >= 0 && !!nextId;
        var labelText = strings.nextPrefix + (nextName || '') + (hasCancel ? ' (' + countdownSec + 's)' : '');

        var bar = document.querySelector('.' + NEXT_BAR_CLASS);
        if (!bar) {
            bar = document.createElement('div');
            bar.className = NEXT_BAR_CLASS;
            document.body.appendChild(bar);
        }

        var sig = (nextId || '') + '|' + (liveId || '') + '|' + (nextName || '') + '|' + (hasCancel ? '1' : '0') + '|' + (currentItemId || '');
        if (bar.getAttribute('data-sig') === sig) {
            var existingLabel = bar.querySelector('.xtream-next-label');
            if (existingLabel && existingLabel.textContent !== labelText) {
                existingLabel.textContent = labelText;
            }
            return;
        }
        bar.setAttribute('data-sig', sig);
        while (bar.firstChild) {
            bar.removeChild(bar.firstChild);
        }

        if (nextId) {
            var nextBtn = document.createElement('button');
            nextBtn.type = 'button';
            nextBtn.className = 'paper-icon-button-light autoSize xtream-chaseplay-btn';
            nextBtn.appendChild(createSvgIcon('M8 5v14l11-7z'));
            var nextSpan = document.createElement('span');
            nextSpan.className = 'xtream-next-label';
            nextSpan.textContent = labelText;
            nextBtn.appendChild(nextSpan);
            nextBtn.addEventListener('click', function (ev) {
                if (ev && ev.stopPropagation) {
                    ev.stopPropagation();
                }
                autoNextTriggeredForId = currentItemId || '';
                switchPlayback(nextId, 0);
            });
            bar.appendChild(nextBtn);

            if (hasCancel) {
                var cancelBtn = document.createElement('button');
                cancelBtn.type = 'button';
                cancelBtn.className = 'paper-icon-button-light autoSize xtream-chaseplay-btn ' + BTN_CANCEL_CLASS;
                cancelBtn.appendChild(document.createTextNode(strings.cancelLabel));
                cancelBtn.addEventListener('click', function (ev) {
                    if (ev && ev.stopPropagation) {
                        ev.stopPropagation();
                    }
                    autoNextCancelledForId = currentItemId || '';
                    autoNextShownAt = 0;
                    renderNextBar(nextId, nextName, liveId, null, currentItemId);
                });
                bar.appendChild(cancelBtn);
            }
        }

        if (liveId) {
            var liveBtn = document.createElement('button');
            liveBtn.type = 'button';
            liveBtn.className = 'paper-icon-button-light autoSize xtream-chaseplay-btn ' + BTN_LIVE_CLASS;
            var dot = document.createElement('span');
            dot.className = 'xtream-chaseplay-dot';
            liveBtn.appendChild(dot);
            liveBtn.appendChild(document.createTextNode(strings.liveTvLabel));
            liveBtn.addEventListener('click', function (ev) {
                if (ev && ev.stopPropagation) {
                    ev.stopPropagation();
                }
                switchPlayback(liveId, 0);
            });
            bar.appendChild(liveBtn);
        }
    }

    function applyNextBarWithAutoNext(video, totalDur, currentId, nextId, nextName, liveId) {
        var remainingSec = video && totalDur > 0 ? Math.max(0, totalDur - video.currentTime) : 0;
        var isEnded = !!(video && video.ended);

        if (remainingSec > 20 && !isEnded) {
            autoNextShownAt = 0;
        }

        if (nextId && video && (remainingSec <= 15 || isEnded) && autoNextCancelledForId !== currentId && autoNextTriggeredForId !== currentId) {
            if (!video.paused || isEnded) {
                if (!autoNextShownAt) {
                    autoNextShownAt = Date.now();
                }
                var elapsed = Date.now() - autoNextShownAt;
                var graceRemaining = Math.max(0, Math.ceil((3000 - elapsed) / 1000));
                var countdownSec = isEnded ? 0 : Math.max(Math.ceil(remainingSec - 2), graceRemaining);
                if (isEnded || (remainingSec <= 2 && elapsed >= 3000)) {
                    autoNextTriggeredForId = currentId;
                    switchPlayback(nextId, 0);
                    return;
                }
                renderNextBar(nextId, nextName, liveId, countdownSec, currentId);
                return;
            }
        }

        renderNextBar(nextId, nextName, liveId, null, currentId);
    }

    function ensureNextBar(video, runtimeSec, liveSec) {
        if (activeChase && chaseMeta && runtimeSec > 0) {
            var nearEnd = video && ((runtimeSec - video.currentTime <= 45) && (liveSec >= runtimeSec - 30));
            var isEnded = video && video.ended;
            if (!nearEnd && !isEnded) {
                if (video && (runtimeSec - video.currentTime > 60)) {
                    autoNextShownAt = 0;
                    removeNextBar();
                }
                return;
            }
            if (!endInfoRefreshed && activeChase.id) {
                endInfoRefreshed = true;
                fetchChaseInfo(activeChase.id);
            }
            applyNextBarWithAutoNext(
                video,
                runtimeSec,
                activeChase.id || '',
                chaseMeta.nextItemId || '',
                chaseMeta.nextItemName || '',
                chaseMeta.liveChannelItemId || ''
            );
            return;
        }

        if (activeVod && activeVod.meta) {
            var vodDur = activeVod.runtimeSec > 0
                ? activeVod.runtimeSec
                : (video && isFinite(video.duration) && video.duration > 0 ? video.duration : 0);
            var vodNearEnd = video && vodDur > 0 && (vodDur - video.currentTime <= 45);
            var vodEnded = video && video.ended;
            if (!vodNearEnd && !vodEnded) {
                if (video && vodDur > 0 && (vodDur - video.currentTime > 60)) {
                    autoNextShownAt = 0;
                    removeNextBar();
                }
                return;
            }
            if (!activeVod.endInfoRefreshed && activeVod.id) {
                activeVod.endInfoRefreshed = true;
                fetchVodInfo(activeVod.id);
            }
            applyNextBarWithAutoNext(
                video,
                vodDur,
                activeVod.id || '',
                activeVod.meta.nextItemId || '',
                activeVod.meta.nextItemName || '',
                ''
            );
            return;
        }

        autoNextShownAt = 0;
        removeNextBar();
    }

    function ensureOsdButtons(video, liveSec) {
        var btnRewind = document.querySelector('.videoOsdBottom .btnRewind');
        var btnFastForward = document.querySelector('.videoOsdBottom .btnFastForward');
        if (!btnRewind && !btnFastForward) {
            return;
        }
        ensureStyle();
        var strings = getStrings();

        if (btnRewind && btnRewind.parentNode && !btnRewind.parentNode.querySelector('.' + BTN_START_CLASS)) {
            var startBtn = document.createElement('button');
            startBtn.type = 'button';
            startBtn.className = 'paper-icon-button-light autoSize xtream-chaseplay-btn ' + BTN_START_CLASS;
            startBtn.title = strings.startTitle;
            startBtn.setAttribute('aria-label', strings.startTitle);
            startBtn.appendChild(createSvgIcon('M12 5V1L7 6l5 5V7c3.31 0 6 2.69 6 6s-2.69 6-6 6-6-2.69-6-6H4c0 4.42 3.58 8 8 8s8-3.58 8-8-3.58-8-8-8z'));
            startBtn.appendChild(document.createTextNode(strings.startLabel));
            startBtn.addEventListener('click', function (ev) {
                if (ev && ev.stopPropagation) {
                    ev.stopPropagation();
                }
                var v = document.querySelector('video');
                if (v) {
                    v.currentTime = 0;
                    resumePlayback(v);
                }
                updateOverlay();
            });
            btnRewind.parentNode.insertBefore(startBtn, btnRewind);
        }

        var liveBtn = null;
        if (btnFastForward && btnFastForward.parentNode) {
            liveBtn = btnFastForward.parentNode.querySelector('.' + BTN_LIVE_CLASS);
            if (!liveBtn) {
                liveBtn = document.createElement('button');
                liveBtn.type = 'button';
                liveBtn.className = 'paper-icon-button-light autoSize xtream-chaseplay-btn ' + BTN_LIVE_CLASS;
                liveBtn.title = strings.liveTitle;
                liveBtn.setAttribute('aria-label', strings.liveTitle);
                var dot = document.createElement('span');
                dot.className = 'xtream-chaseplay-dot';
                liveBtn.appendChild(dot);
                liveBtn.appendChild(document.createTextNode('LIVE'));
                liveBtn.addEventListener('click', function (ev) {
                    if (ev && ev.stopPropagation) {
                        ev.stopPropagation();
                    }
                    var v = document.querySelector('video');
                    if (v) {
                        var maxSeek = getMaxSeekSeconds(v, getRuntimeSeconds());
                        if (maxSeek > 0 && Math.abs(v.currentTime - maxSeek) > 1.5) {
                            v.currentTime = maxSeek;
                        }
                        resumePlayback(v);
                    }
                    updateOverlay();
                });
                if (btnFastForward.nextSibling) {
                    btnFastForward.parentNode.insertBefore(liveBtn, btnFastForward.nextSibling);
                } else {
                    btnFastForward.parentNode.appendChild(liveBtn);
                }
            }
        }

        if (liveBtn && liveBtn.classList && video) {
            if (liveSec > 0 && (liveSec - video.currentTime) <= 8) {
                liveBtn.classList.add('is-at-live');
            } else {
                liveBtn.classList.remove('is-at-live');
            }
        }
    }

    function fetchChaseInfo(id) {
        if (!id || !window.fetch) {
            return;
        }
        var infoUrl = '../XtreamLibrary/ChasePlay/' + encodeURIComponent(id) + '/info';
        window.fetch(infoUrl).then(function (resp) {
            if (!resp || !resp.ok) {
                return null;
            }
            return resp.json();
        }).then(function (data) {
            if (data && activeChase && activeChase.id === id) {
                var rt = parseRuntimeValue(data.runtimeSeconds);
                if (rt > 0) {
                    activeChase.runtimeSec = rt;
                }
                chaseMeta = {
                    liveChannelItemId: data.liveChannelItemId || '',
                    liveChannelName: data.liveChannelName || '',
                    nextItemId: data.nextItemId || '',
                    nextItemName: data.nextItemName || ''
                };
                updateOverlay();
            }
        }).catch(function () {
            // Ignore info lookup errors; duration fallback remains available.
        });
    }

    function fetchVodInfo(id) {
        if (!id || !window.fetch) {
            return;
        }
        var infoUrl = '../XtreamLibrary/ChasePlay/' + encodeURIComponent(id) + '/info';
        window.fetch(infoUrl).then(function (resp) {
            if (!resp || !resp.ok) {
                return null;
            }
            return resp.json();
        }).then(function (data) {
            if (data && activeVod && activeVod.id === id) {
                var rt = parseRuntimeValue(data.runtimeSeconds);
                if (rt > 0) {
                    activeVod.runtimeSec = rt;
                }
                activeVod.meta = {
                    nextItemId: data.nextItemId || '',
                    nextItemName: data.nextItemName || ''
                };
                updateOverlay();
            }
        }).catch(function () {
            // Ignore info lookup errors.
        });
    }

    function activateVod(runtimeVal, id) {
        if (!id) {
            return;
        }
        var runtimeSec = parseRuntimeValue(runtimeVal);
        if (activeVod && activeVod.id === id) {
            if (runtimeSec > 0) {
                activeVod.runtimeSec = runtimeSec;
            }
            return;
        }
        clearChase();
        clearLiveTv();
        autoNextShownAt = 0;
        activeVod = {
            id: id,
            runtimeSec: runtimeSec,
            meta: null,
            endInfoRefreshed: false,
            at: Date.now()
        };
        fetchVodInfo(id);
    }

    function clearVod() {
        activeVod = null;
        autoNextShownAt = 0;
        unbindEndedVideo();
        removeNextBar();
    }

    function isLiveTvRejected(id) {
        var until = rejectedLiveTvIds[id];
        if (!until) {
            return false;
        }
        if (Date.now() < until) {
            return true;
        }
        delete rejectedLiveTvIds[id];
        return false;
    }

    function activateLiveTv(itemId, retryCount) {
        if (!itemId || !window.fetch) {
            return;
        }
        var attempt = retryCount || 0;
        if (attempt === 0 && activeLiveTv && activeLiveTv.channelItemId === itemId) {
            return;
        }
        if (liveTvRetryTimer) {
            clearTimeout(liveTvRetryTimer);
            liveTvRetryTimer = null;
        }
        clearChase();
        clearVod();

        var seq = ++liveTvFetchSeq;
        activeLiveTv = {
            channelItemId: itemId,
            current: null,
            at: Date.now()
        };

        window.fetch('../XtreamLibrary/ChasePlay/channel/' + encodeURIComponent(itemId) + '/current')
            .then(function (resp) { return resp && resp.ok ? resp.json() : null; })
            .then(function (data) {
                if (data && data.current && data.current.itemId) {
                    if (seq === liveTvFetchSeq || (activeLiveTv && activeLiveTv.channelItemId === itemId)) {
                        activeLiveTv = {
                            channelItemId: itemId,
                            current: data.current,
                            at: Date.now()
                        };
                        delete rejectedLiveTvIds[itemId];
                        updateOverlay();
                    }
                } else if (seq === liveTvFetchSeq) {
                    if (attempt < 1) {
                        liveTvRetryTimer = setTimeout(function () {
                            liveTvRetryTimer = null;
                            if (activeLiveTv && activeLiveTv.channelItemId === itemId && !activeLiveTv.current) {
                                activateLiveTv(itemId, attempt + 1);
                            }
                        }, 1500);
                    } else {
                        rejectedLiveTvIds[itemId] = Date.now() + LIVETV_REJECT_TTL_MS;
                        clearLiveTv();
                    }
                }
            })
            .catch(function () {
                if (seq === liveTvFetchSeq) {
                    if (attempt < 1) {
                        liveTvRetryTimer = setTimeout(function () {
                            liveTvRetryTimer = null;
                            if (activeLiveTv && activeLiveTv.channelItemId === itemId && !activeLiveTv.current) {
                                activateLiveTv(itemId, attempt + 1);
                            }
                        }, 1500);
                    } else {
                        rejectedLiveTvIds[itemId] = Date.now() + LIVETV_REJECT_TTL_MS;
                        clearLiveTv();
                    }
                }
            });
    }

    function clearLiveTv() {
        if (liveTvRetryTimer) {
            clearTimeout(liveTvRetryTimer);
            liveTvRetryTimer = null;
        }
        activeLiveTv = null;
        removeLiveTvButtons();
    }

    function activateChase(runtimeVal, id) {
        clearLiveTv();
        clearVod();
        var runtimeSec = parseRuntimeValue(runtimeVal);
        var isNew = !activeChase || activeChase.id !== id;
        activeChase = {
            id: id || (activeChase ? activeChase.id : ''),
            runtimeSec: runtimeSec > 0 ? runtimeSec : (activeChase && activeChase.id === id ? activeChase.runtimeSec : 0),
            fetchedInfo: false,
            at: Date.now()
        };
        if (isNew) {
            chaseMeta = null;
            endInfoRefreshed = false;
            autoNextShownAt = 0;
        }
        if (activeChase.id && !activeChase.fetchedInfo) {
            activeChase.fetchedInfo = true;
            fetchChaseInfo(activeChase.id);
        }
        updateOverlay();
    }

    function onSeeking() {
        if (!activeChase || !boundVideo) {
            return;
        }
        var maxSeek = getMaxSeekSeconds(boundVideo, getRuntimeSeconds());
        if (maxSeek > 0 && boundVideo.currentTime > maxSeek) {
            boundVideo.currentTime = maxSeek;
        }
    }

    function onEnded() {
        updateOverlay();
    }

    function unbindVideo() {
        if (!boundVideo) {
            return;
        }
        boundVideo.removeEventListener('loadedmetadata', updateOverlay);
        boundVideo.removeEventListener('durationchange', updateOverlay);
        boundVideo.removeEventListener('progress', updateOverlay);
        boundVideo.removeEventListener('seeking', onSeeking);
        boundVideo.removeEventListener('ended', onEnded);
        boundVideo = null;
    }

    function unbindEndedVideo() {
        if (!boundEndedVideo) {
            return;
        }
        boundEndedVideo.removeEventListener('ended', onEnded);
        boundEndedVideo = null;
    }

    function bindEndedVideo(video) {
        if (boundEndedVideo === video) {
            return;
        }
        unbindEndedVideo();
        boundEndedVideo = video;
        if (boundEndedVideo) {
            boundEndedVideo.addEventListener('ended', onEnded);
        }
    }

    function clearChase() {
        activeChase = null;
        chaseMeta = null;
        endInfoRefreshed = false;
        autoNextShownAt = 0;
        unbindVideo();
        removeOverlays();
    }

    function installCurrentTimeClamp(video) {
        if (!video || video.__xtreamClampInstalled) {
            return;
        }
        try {
            var desc = Object.getOwnPropertyDescriptor(HTMLMediaElement.prototype, 'currentTime');
            if (!desc || !desc.get || !desc.set || desc.configurable === false) {
                return;
            }
            Object.defineProperty(video, 'currentTime', {
                configurable: true,
                enumerable: true,
                get: function () {
                    return desc.get.call(this);
                },
                set: function (val) {
                    if (activeChase && typeof val === 'number' && isFinite(val)) {
                        var maxSeek = getMaxSeekSeconds(this, getRuntimeSeconds());
                        if (maxSeek > 0 && val > maxSeek) {
                            var cur = desc.get.call(this);
                            if (isFinite(cur) && cur >= maxSeek - 1) {
                                return;
                            }
                            val = maxSeek;
                        }
                    }
                    desc.set.call(this, val);
                }
            });
            video.__xtreamClampInstalled = true;
        } catch (err) {
            // Keep seeking listener fallback if property interception is blocked.
        }
    }

    function bindVideo(video) {
        if (boundVideo === video) {
            return;
        }
        unbindVideo();
        boundVideo = video;
        if (boundVideo) {
            installCurrentTimeClamp(boundVideo);
            boundVideo.addEventListener('loadedmetadata', updateOverlay);
            boundVideo.addEventListener('durationchange', updateOverlay);
            boundVideo.addEventListener('progress', updateOverlay);
            boundVideo.addEventListener('seeking', onSeeking);
            boundVideo.addEventListener('ended', onEnded);
        }
    }

    function inspectVideoSource(video) {
        if (!video) {
            return;
        }
        var src = video.currentSrc || video.getAttribute('src') || video.src || '';
        if (!src) {
            return;
        }
        var id = extractChaseId(src);
        if (id) {
            if (!activeChase || activeChase.id !== id) {
                clearLiveTv();
                clearVod();
                activeChase = {
                    id: id,
                    runtimeSec: 0,
                    fetchedInfo: true,
                    at: Date.now()
                };
                chaseMeta = null;
                endInfoRefreshed = false;
                fetchChaseInfo(id);
            }
            return;
        }
        var vodId = extractVodId(src);
        if (vodId) {
            if (!activeVod || activeVod.id !== vodId) {
                clearChase();
                clearLiveTv();
                activeVod = {
                    id: vodId,
                    runtimeSec: 0,
                    meta: null,
                    endInfoRefreshed: false,
                    at: Date.now()
                };
                fetchVodInfo(vodId);
            }
            return;
        }
        var liveVidId = extractVideoLiveId(src);
        if (liveVidId && !isLiveTvRejected(liveVidId)) {
            if (!activeLiveTv || activeLiveTv.channelItemId !== liveVidId) {
                activateLiveTv(liveVidId);
            }
            return;
        }
        if (activeChase && src.toLowerCase().indexOf('blob:') !== 0) {
            clearChase();
        }
        if (activeVod && src.toLowerCase().indexOf('blob:') !== 0) {
            clearVod();
        }
    }

    function handlePlaybackInfoJson(url, data) {
        if (!data || !data.MediaSources || !data.MediaSources.length) {
            return;
        }
        for (var i = 0; i < data.MediaSources.length; i++) {
            var source = data.MediaSources[i];
            var turl = source && source.TranscodingUrl ? String(source.TranscodingUrl) : '';
            var id = extractChaseId(turl);
            if (id) {
                var rt = source.RunTimeTicks > 0 ? source.RunTimeTicks / 10000000 : 0;
                activateChase(rt, source.Id || id);
                return;
            }
            var vodId = extractVodId(turl);
            if (vodId) {
                var vrt = source.RunTimeTicks > 0 ? source.RunTimeTicks / 10000000 : 0;
                activateVod(vrt, source.Id || vodId);
                return;
            }
        }
        clearChase();
        clearVod();
        var itemId = extractPlaybackInfoItemId(url);
        if (itemId && data.MediaSources[0] && data.MediaSources[0].IsInfiniteStream === true) {
            delete rejectedLiveTvIds[itemId];
            activateLiveTv(itemId);
        } else {
            clearLiveTv();
        }
    }

    function findSliderContainer(slider) {
        var el = slider ? slider.parentNode : null;
        while (el && el !== document.body) {
            if (el.classList && el.classList.contains('sliderContainer')) {
                return el;
            }
            el = el.parentNode;
        }
        return slider ? slider.parentNode : null;
    }

    function getOrCreateOverlay(container) {
        var existing = container.querySelector('.' + OVERLAY_CLASS);
        if (existing) {
            return existing;
        }
        ensureStyle();
        if (window.getComputedStyle && window.getComputedStyle(container).position === 'static') {
            container.style.position = 'relative';
        }
        var overlay = document.createElement('div');
        overlay.className = OVERLAY_CLASS;

        var available = document.createElement('div');
        available.className = 'xtream-chaseplay-available';
        overlay.appendChild(available);

        var marker = document.createElement('div');
        marker.className = 'xtream-chaseplay-marker';
        overlay.appendChild(marker);

        var badge = document.createElement('div');
        badge.className = 'xtream-chaseplay-badge';
        overlay.appendChild(badge);

        container.appendChild(overlay);
        return overlay;
    }

    function updateOverlay() {
        if (isUpdatingOverlay) {
            return;
        }
        isUpdatingOverlay = true;
        try {
            updateOverlayCore();
        } finally {
            isUpdatingOverlay = false;
        }
    }

    function getDetailPageItemId() {
        var loc = window.location;
        if (!loc) {
            return '';
        }
        var hash = loc.hash ? String(loc.hash) : '';
        var search = loc.search ? String(loc.search) : '';
        var path = loc.pathname ? String(loc.pathname) : '';
        var candidate = '';
        if (DETAILS_ROUTE_RE.test(hash)) {
            candidate = hash;
        } else if (DETAILS_ROUTE_RE.test(path)) {
            candidate = search;
        } else {
            return '';
        }
        var match = DETAILS_ID_RE.exec(candidate);
        return match ? match[1] : '';
    }

    function isElementInHiddenView(el) {
        var node = el;
        while (node && node !== document.body) {
            if (node.classList &&
                (node.classList.contains('page') || node.classList.contains('view')) &&
                node.classList.contains('hide')) {
                return true;
            }
            node = node.parentNode;
        }
        return false;
    }

    function findVisibleDetailButtons() {
        var list = document.querySelectorAll('.mainDetailButtons');
        for (var i = 0; i < list.length; i++) {
            var el = list[i];
            if (!isElementInHiddenView(el) && el.offsetParent !== null) {
                return el;
            }
        }
        return null;
    }

    function removeDetailNextButtons(container) {
        var scope = container || document;
        var nodes = scope.querySelectorAll('.' + BTN_DETAIL_NEXT_CLASS);
        for (var i = 0; i < nodes.length; i++) {
            if (nodes[i].parentNode) {
                nodes[i].parentNode.removeChild(nodes[i]);
            }
        }
    }

    function ensureDetailNextButton() {
        var detailId = getDetailPageItemId();
        var container = detailId ? findVisibleDetailButtons() : null;
        if (!detailId || !container) {
            return;
        }

        var now = Date.now();
        var entry = detailInfoCache[detailId];
        var expired = !entry ||
            (entry.status === 'ready' && (now - entry.at > DETAIL_CACHE_READY_TTL_MS)) ||
            (entry.status === 'none' && (now - entry.at > DETAIL_CACHE_NONE_TTL_MS));

        if (expired) {
            if (!window.fetch) {
                return;
            }
            detailInfoCache[detailId] = { status: 'loading', data: null, at: now };
            var infoUrl = '../XtreamLibrary/ChasePlay/' + encodeURIComponent(detailId) + '/info';
            window.fetch(infoUrl).then(function (resp) {
                if (resp && resp.ok) {
                    return resp.json().then(function (json) {
                        detailInfoCache[detailId] = { status: 'ready', data: json, at: Date.now() };
                        updateOverlay();
                    });
                }
                detailInfoCache[detailId] = { status: 'none', data: null, at: Date.now() };
                updateOverlay();
                return null;
            }).catch(function () {
                detailInfoCache[detailId] = { status: 'none', data: null, at: Date.now() };
            });
            return;
        }

        if (entry.status === 'loading') {
            return;
        }

        if (entry.status === 'ready' && entry.data && entry.data.nextItemId) {
            var nextId = entry.data.nextItemId;
            var nextName = entry.data.nextItemName || '';
            var existing = container.querySelector('.' + BTN_DETAIL_NEXT_CLASS);
            if (existing &&
                existing.getAttribute('data-for-item') === detailId &&
                existing.getAttribute('data-next-id') === nextId) {
                return;
            }
            removeDetailNextButtons(container);
            ensureStyle();
            var strings = getStrings();
            var btn = document.createElement('button');
            btn.type = 'button';
            btn.className = 'button-flat detailButton xtream-chaseplay-btn ' + BTN_DETAIL_NEXT_CLASS;
            btn.setAttribute('data-for-item', detailId);
            btn.setAttribute('data-next-id', nextId);
            btn.appendChild(createSvgIcon('M6 18l8.5-6L6 6v12zM16 6v12h2V6h-2z'));
            btn.appendChild(document.createTextNode(strings.nextPrefix + nextName));
            btn.addEventListener('click', function (ev) {
                if (ev && ev.stopPropagation) {
                    ev.stopPropagation();
                }
                switchPlayback(nextId, 0);
            });
            var anchor = container.querySelector('.btnReplay') || container.querySelector('.btnPlay');
            if (anchor && anchor.nextSibling) {
                container.insertBefore(btn, anchor.nextSibling);
            } else {
                container.appendChild(btn);
            }
            return;
        }

        removeDetailNextButtons(container);
    }

    function updateOverlayCore() {
        ensureDetailNextButton();

        var video = document.querySelector('video');
        inspectVideoSource(video);

        if (!activeChase) {
            removeNodesByClass(OVERLAY_CLASS);
            removeOsdButtons();
            if (activeVod) {
                if (!video && Date.now() - activeVod.at > 15000) {
                    clearVod();
                } else {
                    if (video) {
                        bindEndedVideo(video);
                    }
                    ensureNextBar(video, activeVod.runtimeSec, 0);
                }
                return;
            }
            removeNextBar();
            if (activeLiveTv) {
                if (!video && Date.now() - activeLiveTv.at > 15000) {
                    clearLiveTv();
                } else {
                    ensureLiveTvButtons();
                }
            }
            return;
        }

        removeLiveTvButtons();

        if (!video) {
            if (Date.now() - activeChase.at > 15000) {
                clearChase();
            } else {
                removeOverlays();
            }
            return;
        }

        bindVideo(video);

        var runtimeSec = getRuntimeSeconds();
        var liveSec = getLiveEdgeSeconds(video);
        ensureNextBar(video, runtimeSec, liveSec);

        var slider = document.querySelector('.videoOsdBottom .osdPositionSlider');
        var container = findSliderContainer(slider);
        if (!slider || !container || !(runtimeSec > 0) || !(liveSec > 0)) {
            var old = document.querySelector('.' + OVERLAY_CLASS);
            if (old) {
                old.style.display = 'none';
            }
            return;
        }

        var pct = (liveSec / runtimeSec) * 100;
        if (pct < 0) {
            pct = 0;
        } else if (pct > 100) {
            pct = 100;
        }
        var pctStr = pct.toFixed(2) + '%';

        var overlay = getOrCreateOverlay(container);
        overlay.style.display = '';

        var available = overlay.querySelector('.xtream-chaseplay-available');
        var marker = overlay.querySelector('.xtream-chaseplay-marker');
        var badge = overlay.querySelector('.xtream-chaseplay-badge');

        if (available) {
            available.style.width = pctStr;
        }
        if (marker) {
            marker.style.left = pctStr;
        }
        if (badge) {
            badge.style.left = pctStr;
            if (pct < 10) {
                badge.style.transform = 'translateX(0)';
            } else if (pct > 90) {
                badge.style.transform = 'translateX(-100%)';
            } else {
                badge.style.transform = 'translateX(-50%)';
            }
            badge.textContent = '\u25cf LIVE ' + formatTime(liveSec);
        }

        ensureOsdButtons(video, liveSec);
    }

    function clampSliderEvent(event) {
        if (!activeChase || !event || !event.target || !event.target.classList) {
            return;
        }
        if (!event.target.classList.contains('osdPositionSlider')) {
            return;
        }
        var video = document.querySelector('video');
        if (!video) {
            return;
        }
        var runtimeSec = getRuntimeSeconds();
        var maxSeek = getMaxSeekSeconds(video, runtimeSec);
        if (!(maxSeek > 0 && runtimeSec > 0)) {
            return;
        }
        var maxPct = Math.min(100, (maxSeek / runtimeSec) * 100);
        if (parseFloat(event.target.value) > maxPct) {
            event.target.value = maxPct.toFixed(2);
        }
    }

    function hookSliderClamp() {
        document.addEventListener('input', clampSliderEvent, true);
        document.addEventListener('change', clampSliderEvent, true);
    }

    function hookFetch() {
        if (!window.fetch) {
            return;
        }
        var originalFetch = window.fetch;
        window.fetch = function (input, init) {
            var url = '';
            if (typeof input === 'string') {
                url = input;
            } else if (input && input.url) {
                url = input.url;
            }

            if (input && input.headers) {
                captureHeaders(input.headers);
            }
            if (init && init.headers) {
                captureHeaders(init.headers);
            }

            if (isPlaybackInfoUrl(url)) {
                var piPromise = originalFetch.apply(this, arguments);
                piPromise.then(function (resp) {
                    if (resp && resp.ok && resp.clone) {
                        resp.clone().json().then(function (json) {
                            handlePlaybackInfoJson(url, json);
                        }).catch(function () {});
                    }
                }).catch(function () {});
                return piPromise;
            }

            var chaseId = extractChaseId(url);
            if (chaseId) {
                var promise = originalFetch.apply(this, arguments);
                return promise.then(function (resp) {
                    try {
                        var headerVal = resp && resp.headers ? resp.headers.get('X-ChasePlay-Runtime') : null;
                        activateChase(headerVal, chaseId);
                    } catch (err) {
                        activateChase(null, chaseId);
                    }
                    return resp;
                });
            }

            var vodId = extractVodId(url);
            if (vodId) {
                activateVod(0, vodId);
                return originalFetch.apply(this, arguments);
            }

            if (isOtherPlaybackUrl(url)) {
                clearChase();
                clearVod();
            }

            return originalFetch.apply(this, arguments);
        };
    }

    function hookXhr() {
        if (!window.XMLHttpRequest) {
            return;
        }
        var origOpen = XMLHttpRequest.prototype.open;
        var origSend = XMLHttpRequest.prototype.send;
        var origSetHeader = XMLHttpRequest.prototype.setRequestHeader;

        XMLHttpRequest.prototype.open = function (method, url) {
            this.__xtreamUrl = url ? String(url) : '';
            return origOpen.apply(this, arguments);
        };

        if (origSetHeader) {
            XMLHttpRequest.prototype.setRequestHeader = function (name, value) {
                captureAuthHeader(name, value);
                return origSetHeader.apply(this, arguments);
            };
        }

        XMLHttpRequest.prototype.send = function () {
            var url = this.__xtreamUrl || '';
            var xhr = this;
            if (isPlaybackInfoUrl(url)) {
                xhr.addEventListener('load', function () {
                    try {
                        if (xhr.status >= 200 && xhr.status < 300 && xhr.responseText) {
                            handlePlaybackInfoJson(url, JSON.parse(xhr.responseText));
                        }
                    } catch (err) {
                        // Ignore non-JSON PlaybackInfo payloads.
                    }
                });
            } else {
                var chaseId = extractChaseId(url);
                if (chaseId) {
                    xhr.addEventListener('load', function () {
                        var headerVal = null;
                        try {
                            headerVal = xhr.getResponseHeader('X-ChasePlay-Runtime');
                        } catch (err) {
                            headerVal = null;
                        }
                        activateChase(headerVal, chaseId);
                    });
                } else {
                    var vodId = extractVodId(url);
                    if (vodId) {
                        activateVod(0, vodId);
                    } else if (isOtherPlaybackUrl(url)) {
                        clearChase();
                        clearVod();
                    }
                }
            }
            return origSend.apply(this, arguments);
        };
    }

    hookSliderClamp();
    hookFetch();
    hookXhr();

    window.addEventListener('hashchange', function () {
        if (hashChangeTimer) {
            window.clearTimeout(hashChangeTimer);
        }
        hashChangeTimer = window.setTimeout(function () {
            hashChangeTimer = null;
            updateOverlay();
        }, 250);
    });

    if (!pollTimer) {
        pollTimer = window.setInterval(updateOverlay, 1000);
    }
}());
