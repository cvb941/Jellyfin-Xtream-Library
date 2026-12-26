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
    var CHASE_ID_RE = /\/xtreamlibrary\/chaseplay\/([^\/?#]+)\/master\.m3u8/i;
    var LIVE_EDGE_MARGIN_SEC = 2;
    var I18N = {
        en: {
            startLabel: 'Start over',
            startTitle: 'Start from beginning',
            liveTitle: 'Jump to live'
        },
        sk: {
            startLabel: 'Od za\u010diatku',
            startTitle: 'Spusti\u0165 od za\u010diatku',
            liveTitle: 'Presko\u010di\u0165 na \u017eiv\u00e9 vysielanie'
        },
        cs: {
            startLabel: 'Od za\u010d\u00e1tku',
            startTitle: 'Spustit od za\u010d\u00e1tku',
            liveTitle: 'P\u0159ej\u00edt na \u017eiv\u00e9 vys\u00edl\u00e1n\u00ed'
        },
        de: {
            startLabel: 'Von Anfang an',
            startTitle: 'Von Anfang an starten',
            liveTitle: 'Zum Live-Bild springen'
        },
        pl: {
            startLabel: 'Od pocz\u0105tku',
            startTitle: 'Ogl\u0105daj od pocz\u0105tku',
            liveTitle: 'Przejd\u017a na \u017cywo'
        },
        hu: {
            startLabel: 'Elej\u00e9r\u0151l',
            startTitle: 'Ind\u00edt\u00e1s az elej\u00e9r\u0151l',
            liveTitle: 'Ugr\u00e1s az \u00e9l\u0151 ad\u00e1sra'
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
    var boundVideo = null;
    var pollTimer = null;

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
            '.' + BTN_LIVE_CLASS + ':hover .xtream-chaseplay-dot,.' + BTN_LIVE_CLASS + ':focus .xtream-chaseplay-dot,.' + BTN_LIVE_CLASS + '.is-at-live .xtream-chaseplay-dot{background:#fff;}';
        (document.head || document.documentElement).appendChild(style);
    }

    function extractChaseId(url) {
        if (!url) {
            return '';
        }
        var match = CHASE_ID_RE.exec(String(url));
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
        if (lower.indexOf('/livetv/livestreamfiles/') !== -1) {
            return true;
        }
        if (lower.indexOf('/videos/') !== -1) {
            return lower.indexOf('master.m3u8') !== -1 ||
                lower.indexOf('main.m3u8') !== -1 ||
                lower.indexOf('/stream') !== -1;
        }
        return false;
    }

    function removeOsdButtons() {
        var nodes = document.querySelectorAll('.' + BTN_START_CLASS + ', .' + BTN_LIVE_CLASS);
        for (var i = 0; i < nodes.length; i++) {
            if (nodes[i].parentNode) {
                nodes[i].parentNode.removeChild(nodes[i]);
            }
        }
    }

    function removeOverlays() {
        var nodes = document.querySelectorAll('.' + OVERLAY_CLASS);
        for (var i = 0; i < nodes.length; i++) {
            if (nodes[i].parentNode) {
                nodes[i].parentNode.removeChild(nodes[i]);
            }
        }
        removeOsdButtons();
    }

    function parseRuntimeValue(value) {
        if (value === null || value === undefined || value === '') {
            return 0;
        }
        var parsed = parseFloat(value);
        return isFinite(parsed) && parsed > 0 ? parsed : 0;
    }

    function parseDurationText(text) {
        if (!text) {
            return 0;
        }
        var trimmed = String(text).trim();
        if (!trimmed || trimmed.charAt(0) === '-') {
            return 0;
        }
        var parts = trimmed.split(':');
        if (parts.length !== 2 && parts.length !== 3) {
            return 0;
        }
        var total = 0;
        for (var i = 0; i < parts.length; i++) {
            var n = parseInt(parts[i], 10);
            if (!isFinite(n) || n < 0) {
                return 0;
            }
            total = total * 60 + n;
        }
        return total;
    }

    function formatTime(totalSeconds) {
        var s = Math.max(0, Math.floor(totalSeconds));
        var h = Math.floor(s / 3600);
        var m = Math.floor((s % 3600) / 60);
        var sec = s % 60;
        var secStr = sec < 10 ? '0' + sec : String(sec);
        if (h > 0) {
            var mStr = m < 10 ? '0' + m : String(m);
            return h + ':' + mStr + ':' + secStr;
        }
        return m + ':' + secStr;
    }

    function getRuntimeSeconds() {
        if (activeChase && activeChase.runtimeSec > 0) {
            return activeChase.runtimeSec;
        }
        var durEl = document.querySelector('.osdDurationText');
        return parseDurationText(durEl ? durEl.textContent : '');
    }

    function getLiveEdgeSeconds(video) {
        if (!video) {
            return 0;
        }
        try {
            if (video.seekable && video.seekable.length > 0) {
                var end = video.seekable.end(video.seekable.length - 1);
                if (isFinite(end) && end > 0) {
                    return end;
                }
            }
        } catch (err) {
            // Ignore transient TimeRanges errors during stream startup.
        }
        if (isFinite(video.duration) && video.duration > 0) {
            return video.duration;
        }
        return 0;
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
        if (video && video.paused && video.play) {
            var playPromise = video.play();
            if (playPromise && playPromise.catch) {
                playPromise.catch(function () {});
            }
        }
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
            var svgNs = 'http://www.w3.org/2000/svg';
            var replaySvg = document.createElementNS(svgNs, 'svg');
            replaySvg.setAttribute('viewBox', '0 0 24 24');
            replaySvg.setAttribute('width', '15');
            replaySvg.setAttribute('height', '15');
            replaySvg.setAttribute('aria-hidden', 'true');
            replaySvg.style.marginRight = '0.35em';
            replaySvg.style.flexShrink = '0';
            var replayPath = document.createElementNS(svgNs, 'path');
            replayPath.setAttribute('fill', 'currentColor');
            replayPath.setAttribute('d', 'M12 5V1L7 6l5 5V7c3.31 0 6 2.69 6 6s-2.69 6-6 6-6-2.69-6-6H4c0 4.42 3.58 8 8 8s8-3.58 8-8-3.58-8-8-8z');
            replaySvg.appendChild(replayPath);
            startBtn.appendChild(replaySvg);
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
                    updateOverlay();
                }
            }
        }).catch(function () {
            // Ignore info lookup errors; duration fallback remains available.
        });
    }

    function activateChase(runtimeVal, id) {
        var rt = parseRuntimeValue(runtimeVal);
        var nextId = id || '';
        if (activeChase && (!nextId || activeChase.id === nextId)) {
            if (rt > 0) {
                activeChase.runtimeSec = rt;
            }
            activeChase.at = Date.now();
        } else {
            activeChase = {
                id: nextId,
                runtimeSec: rt,
                fetchedInfo: false,
                at: Date.now()
            };
        }
        if (activeChase.runtimeSec <= 0 && activeChase.id && !activeChase.fetchedInfo) {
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
        if (maxSeek > 0 && boundVideo.currentTime > maxSeek + 0.5) {
            boundVideo.currentTime = maxSeek;
        }
    }

    function unbindVideo() {
        if (!boundVideo) {
            return;
        }
        boundVideo.removeEventListener('loadedmetadata', updateOverlay);
        boundVideo.removeEventListener('durationchange', updateOverlay);
        boundVideo.removeEventListener('progress', updateOverlay);
        boundVideo.removeEventListener('seeking', onSeeking);
        boundVideo = null;
    }

    function clearChase() {
        activeChase = null;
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
                activeChase = {
                    id: id,
                    runtimeSec: 0,
                    fetchedInfo: true,
                    at: Date.now()
                };
                fetchChaseInfo(id);
            }
        } else if (activeChase && src.toLowerCase().indexOf('blob:') !== 0) {
            clearChase();
        }
    }

    function handlePlaybackInfoJson(data) {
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
        }
        clearChase();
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
        var video = document.querySelector('video');
        inspectVideoSource(video);

        if (!activeChase) {
            removeOverlays();
            return;
        }

        if (!video) {
            if (Date.now() - activeChase.at > 15000) {
                clearChase();
            } else {
                removeOverlays();
            }
            return;
        }
        bindVideo(video);

        var slider = document.querySelector('.osdPositionSlider');
        var container = findSliderContainer(slider);
        if (!container) {
            return;
        }

        var liveSec = getLiveEdgeSeconds(video);
        var runtimeSec = getRuntimeSeconds();

        if (!(liveSec > 0 && runtimeSec > 0)) {
            var old = container.querySelector('.' + OVERLAY_CLASS);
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
        window.fetch = function (input) {
            var url = '';
            if (typeof input === 'string') {
                url = input;
            } else if (input && input.url) {
                url = input.url;
            }

            if (isPlaybackInfoUrl(url)) {
                var piPromise = originalFetch.apply(this, arguments);
                piPromise.then(function (resp) {
                    if (resp && resp.ok && resp.clone) {
                        resp.clone().json().then(handlePlaybackInfoJson).catch(function () {});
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

            if (isOtherPlaybackUrl(url)) {
                clearChase();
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

        XMLHttpRequest.prototype.open = function (method, url) {
            this.__xtreamUrl = url ? String(url) : '';
            return origOpen.apply(this, arguments);
        };

        XMLHttpRequest.prototype.send = function () {
            var url = this.__xtreamUrl || '';
            var chaseId = extractChaseId(url);
            if (chaseId) {
                var xhr = this;
                xhr.addEventListener('load', function () {
                    var headerVal = null;
                    try {
                        headerVal = xhr.getResponseHeader('X-ChasePlay-Runtime');
                    } catch (err) {
                        headerVal = null;
                    }
                    activateChase(headerVal, chaseId);
                });
            } else if (isOtherPlaybackUrl(url)) {
                clearChase();
            }
            return origSend.apply(this, arguments);
        };
    }

    hookSliderClamp();
    hookFetch();
    hookXhr();

    if (!pollTimer) {
        pollTimer = window.setInterval(updateOverlay, 1000);
    }
}());
