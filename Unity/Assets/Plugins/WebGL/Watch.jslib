mergeInto(LibraryManager.library, {
  WatchLoadProfile: function () {
    var profile = window.gufengProfile;
    if (!profile) return 0;
    var json = JSON.stringify(profile.read());
    var size = lengthBytesUTF8(json) + 1;
    var ptr = _malloc(size);
    stringToUTF8(json, ptr, size);
    return ptr;
  },
  WatchSaveProfile: function (ptr) {
    if (window.gufengProfile) window.gufengProfile.commit(JSON.parse(UTF8ToString(ptr)));
  },
  WatchReadV2: function (ptr) {
    var host = typeof window !== 'undefined' && window.watch;
    if (!host) return 0;
    try {
      if (host.version === 2 && typeof host.read === 'function' &&
          typeof host.hud === 'function' && typeof host.meta === 'function' &&
          Number.isInteger(ptr) && ptr > 0 && !(ptr & 3) && ptr / 4 + 13 <= HEAPF32.length) {
        var sample = host.read();
        if ((Array.isArray(sample) || sample instanceof Float32Array) && sample.length === 13) {
          var i = 0;
          for (; i < 13; ++i) {
            var value = sample[i];
            if (!Number.isFinite(value) || !Number.isFinite(Math.fround(value)) ||
                (i < 2 && Math.abs(value) > 1) ||
                (i >= 4 && (!Number.isInteger(value) || value < (i === 11 ? -1 : 0) ||
                  value > (i === 12 ? 3 : 1)))) break;
          }
          if (i === 13) {
            HEAPF32.set(sample, ptr >>> 2);
            return 1;
          }
        }
      }
    } catch (error) { /* Stale host. Do not retry the read in this frame. */ }
    if (typeof host.mismatch === 'function') host.mismatch('read');
    else if (typeof document !== 'undefined') {
      // A cached host may predate the mismatch callback.
      var alert = document.getElementById('mismatch');
      if (alert) {
        alert.hidden = false;
        ['menu', 'touch', 'paused', 'settings'].forEach(function (id) {
          var element = document.getElementById(id);
          if (element) element.hidden = true;
        });
      }
    }
    return 0;
  },
  WatchHudV2: function (ptr, count) {
    var host = typeof window !== 'undefined' && window.watch;
    if (!host) return;
    var start = ptr / 4;
    if (host.version === 2 && typeof host.hud === 'function' && count === 20 &&
        Number.isInteger(start) && start > 0 && start + count <= HEAP32.length && HEAP32[start] === 2) {
      try {
        host.hud(HEAP32.slice(start, start + count));
        return;
      } catch (error) { /* Stale presenter. Report through the same alert as a bad packet. */ }
    }
    if (typeof host.mismatch === 'function') host.mismatch('hud');
  },
  WatchMetaV2: function (ptr, len) {
    var host = typeof window !== 'undefined' && window.watch;
    if (!host) return;
    if (host.version === 2 && typeof host.meta === 'function' && Number.isInteger(ptr) && ptr > 0 &&
        Number.isInteger(len) && len > 0 && ptr + len <= HEAPU8.length) {
      try {
        host.meta(new TextDecoder('utf-8', {fatal:true}).decode(HEAPU8.subarray(ptr, ptr + len)));
        return;
      } catch (error) { /* Invalid metadata must not escape into Unity. */ }
    }
    if (typeof host.mismatch === 'function') host.mismatch(host.version === 2 ? 'meta' : 'hud');
  },
  // M0 cutover: remove both V1 exports with BrowserHost.TryReadLegacy and WatchHud.
  WatchRead: function (ptr) {
    var host = typeof window !== 'undefined' && window.watch;
    if (!host || typeof host.read !== 'function' || typeof host.hud !== 'function') return 0;
    var sample = host.readLegacy ? host.readLegacy() : host.read();
    if (!sample || sample.length !== 10) return 0;
    HEAPF32.set(sample, ptr >>> 2);
    return 1;
  },
  WatchHud: function (phase, flags, hp, ammo, seconds, kills, enemies) {
    var host = typeof window !== 'undefined' && window.watch;
    if (host && typeof host.hud === 'function')
      host.hud(phase, flags, hp, ammo, seconds, kills, enemies);
  }
});
