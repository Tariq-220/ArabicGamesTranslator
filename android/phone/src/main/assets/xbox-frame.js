// SPDX-License-Identifier: AGPL-3.0-only
// Independent implementation: reads only an accessible live Xbox video, never login fields.
(function () {
  const output = (status, extra) => JSON.stringify(Object.assign({status}, extra || {}));
  if (!/(^|\.)xbox\.com$/.test(location.hostname)) return output('NOT_XBOX');
  // A compact preview changes CSS dimensions, never the MediaStream resolution.
  const previous = window.__arabicGameReader;
  const locked = window.__arabicLocked;
  const videos = Array.from(document.querySelectorAll('video')).filter(v => {
    const r = v.getBoundingClientRect();
    const tracks = v.srcObject && typeof v.srcObject.getVideoTracks === 'function' ? v.srcObject.getVideoTracks() : [];
    if (!tracks.some(t => t.readyState === 'live') || !(locked ? previous && previous.video === v : r.width > 0 && r.height > 0)) return false;
    if (locked && window.__arabicWakeRecovery && v.paused && v === previous.video && typeof v.play === 'function') {
      const now = Date.now();
      if (!previous.lastResume || now - previous.lastResume > 1000) {
        previous.lastResume = now;
        try { const resumed = v.play(); if (resumed && resumed.catch) resumed.catch(() => {}); } catch (e) { /* retry on next poll */ }
      }
    }
    return v.readyState >= 2 && !v.paused && v.videoWidth > 0;
  });
  if (!videos.length) {
    const now = Date.now(), checked = window.__arabicXboxStatusCheck;
    if (checked && now - checked.at < 850) return output(checked.status);
    const body = document.body && document.body.innerText;
    const message = (body || '').replace(/\s+/g,' ').toLowerCase();
    const refused = /(?:couldn['’]t|could not|unable to|can['’]t|cannot|failed to) start (?:a |your |the )?(?:game |streaming |remote play |stream )?session/.test(message) ||
      /(?:تعذر|يتعذر) بدء جلسة (?:بث|لعب)|لم نتمكن من بدء جلسة/.test(message);
    const status = refused ? 'SESSION_FAILED' : 'WAIT_VIDEO';
    window.__arabicXboxStatusCheck = {at: now, status};
    return output(status);
  }
  window.__arabicXboxStatusCheck = null;
  if (window.__arabicStatusOnly) return output('VIDEO_READY');
  const video = videos.reduce((a,b) => a.videoWidth*a.videoHeight >= b.videoWidth*b.videoHeight ? a : b);
  // WebView may report zero/stale quality counters for a live MediaStream.
  // Playback time is an independent progress signal; never rely on the counter alone.
  let qualityFrames = 0;
  try { const q = video.getVideoPlaybackQuality && video.getVideoPlaybackQuality(); qualityFrames = q && Number.isFinite(q.totalVideoFrames) ? q.totalVideoFrames : 0; } catch (e) { /* use playback time */ }
  const playbackTime = Number.isFinite(video.currentTime) ? video.currentTime : 0;
  const mode = window.__arabicRegion || 'subtitles';
  const full = !!window.__arabicCardsFull;
  const rect = full ? [0,0,1,1] : Array.isArray(window.__arabicBounds) && window.__arabicBounds.length === 4 && window.__arabicBounds.every(Number.isFinite) ? window.__arabicBounds : mode === 'phoneRight' ? [.55,.08,.44,.89] : mode === 'phoneLeft' ? [.01,.08,.44,.89] : mode === 'all' ? [0,0,1,1] : mode === 'left' ? [0,0,.65,1] : mode === 'right' ? [.35,0,.65,1] : [.10,.62,.80,.35];
  const count = [qualityFrames, playbackTime, ...rect].join(':');
  let state = window.__arabicGameReader;
  if (!state || state.video !== video || state.stream !== video.srcObject) {
    if (video.style) {
      video.style.setProperty('object-fit', 'contain', 'important');
      video.style.setProperty('object-position', 'center', 'important');
    }
    state = window.__arabicGameReader = {video, stream: video.srcObject, count: null, canvas: document.createElement('canvas')};
  }
  if (state.count === count) return output('WAIT_FRAME');
  try {
    // Crop before transferring a frame to Android: subtitle area only, no entire-screen copy.
    const sx = Math.floor(video.videoWidth * rect[0]), sy = Math.floor(video.videoHeight * rect[1]);
    const sw = Math.max(1, Math.floor(video.videoWidth * rect[2])), sh = Math.max(1, Math.floor(video.videoHeight * rect[3]));
    const scale = Math.min(1, (locked ? (full ? 1100 : 850) : window.__arabicCardsFull ? 1280 : mode === 'subtitles' ? 1000 : 1280) / sw);
    const canvas = state.canvas, w = Math.round(sw * scale), h = Math.round(sh * scale);
    if (canvas.width !== w) canvas.width = w;
    if (canvas.height !== h) canvas.height = h;
    canvas.getContext('2d').drawImage(video, sx, sy, sw, sh, 0, 0, w, h);
    let image = canvas.toDataURL('image/jpeg', locked ? .67 : .80);
    if (image.length >= 800000) image = canvas.toDataURL('image/jpeg', .50);
    state.count = count;
    return output('FRAME', {image,full,aspect: video.videoWidth / video.videoHeight,dialogueBounds: window.__arabicBounds});
  } catch (e) { return output(e && e.name === 'SecurityError' ? 'CAPTURE_BLOCKED' : 'WAIT_CAPTURE'); }
})();
