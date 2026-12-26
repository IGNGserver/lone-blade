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
  // The save store owns validation, cross-tab checks and memory fallback.
  // Unity frees the returned UTF-8 string. Zero means unavailable or rejected.
  WatchLoadSaves: function () {
    try {
      var store = window.gufengSaves;
      if (!store) return 0;
      var catalog = store.read();
      if (!catalog) return 0;
      var json = JSON.stringify(catalog);
      var size = lengthBytesUTF8(json) + 1;
      var ptr = _malloc(size);
      if (!ptr) return 0;
      stringToUTF8(json, ptr, size);
      return ptr;
    } catch (error) { return 0; }
  },
  WatchSaveCatalog: function (ptr) {
    try {
      var store = window.gufengSaves;
      if (!store || !Number.isInteger(ptr) || ptr <= 0 || ptr >= HEAPU8.length) return 0;
      var end = HEAPU8.indexOf(0, ptr);
      if (end < 0) return 0;
      var json = new TextDecoder('utf-8', {fatal:true}).decode(HEAPU8.subarray(ptr, end));
      var catalog = JSON.parse(json);
      if (!catalog || catalog.version !== 1 || !Array.isArray(catalog.slots) || catalog.slots.length !== 4)
        return 0;
      return store.commit(catalog) === true ? 1 : 0;
    } catch (error) { return 0; }
  },
  // Emscripten links $watchBridge as watchBridge. The browser fixtures execute
  // the raw library before linking and call its methods on the library object.
  $watchBridge: {
    reader: null,
    writeFault: null,
    packet: null,

    matches: function (host, version) {
      if (!host || typeof host.read !== 'function' || typeof host.hud !== 'function') return false;
      if (version === 1 && host.version === 2)
        return typeof host.readLegacy === 'function' && this.matches(host, 2);
      if (version !== host.version || (version !== 1 && typeof host.meta !== 'function')) return false;
      if (version === 4) return host.inputCount === 17 && host.hudCount === 36;
      if (version === 3) return host.inputCount === 15 && host.hudCount === 32;
      // Original V1 and V2 hosts do not advertise sizes. Reject conflicting declarations.
      return (host.inputCount === undefined || host.inputCount === (version === 1 ? 10 : 13)) &&
        (host.hudCount === undefined || host.hudCount === (version === 1 ? 7 : 20));
    },

    fail: function (host, kind) {
      // A failed send must interrupt the next sample, even for the void V2 exports.
      var previous = this.reader;
      if (kind === 'read') this.reader = this.writeFault = null;
      else this.writeFault = previous || host;
      // window.watch can vanish while its DOM listeners remain registered.
      // Clear those holds and mark its next HUD as a state sync as well.
      if (previous && previous !== host) {
        try {
          if (typeof previous.mismatch === 'function') previous.mismatch('read');
        } catch (error) { /* Continue with the current host or fallback alert. */ }
      }
      try {
        if (host && typeof host.mismatch === 'function') {
          host.mismatch(kind);
          return 0;
        }
      } catch (error) { /* A cached presenter may itself be broken. */ }
      if (typeof document !== 'undefined') {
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

    validInput: function (sample, count) {
      if (!(Array.isArray(sample) || sample instanceof Float32Array) || sample.length !== count) return false;
      // Copy each slot once. A host getter must not change a validated value
      // or throw partway through HEAPF32.set().
      var packet = this.packet || (this.packet = []);
      packet.length = count;
      for (var i = 0; i < count; ++i) {
        var v = sample[i];
        if (!Number.isFinite(v) || (i < 2 && Math.abs(v) > 1) ||
            (i >= 4 && (!Number.isInteger(v) || v < (i === 11 || i === 15 || i === 16 ? -1 : 0) ||
             v > (i === 12 ? 3 : 1)))) return false;
        packet[i] = v;
      }
      return packet[4] ? packet[2] >= 0 && packet[2] <= 640 && packet[3] >= 0 && packet[3] <= 360
        : Math.abs(packet[2]) <= 1 && packet[3] === 0;
    },

    read: function (version, ptr) {
      var host, count = version === 4 ? 17 : version === 3 ? 15 : version === 2 ? 13 : 10;
      try {
        host = typeof window !== 'undefined' && window.watch;
        if (this.matches(host, version) && (!this.reader || this.reader === host) &&
            this.writeFault !== host && Number.isInteger(ptr) && ptr > 0 && !(ptr & 3) &&
            ptr / 4 + count <= HEAPF32.length) {
          var sample = version === 1 && host.version === 2 ? host.readLegacy() : host.read();
          if (this.validInput(sample, count)) {
            HEAPF32.set(this.packet, ptr / 4);
            this.reader = host;
            this.writeFault = null;
            return 1;
          }
        }
      } catch (error) { /* Never retry or fall back after consuming a sample. */ }
      return this.fail(host, 'read');
    },

    hud: function (version, ptr, count) {
      var host, start;
      try {
        host = typeof window !== 'undefined' && window.watch;
        if (!Number.isInteger(ptr)) return this.fail(host, 'hud');
        start = ptr / 4;
        if (this.matches(host, version) && count === (version === 4 ? 36 : version === 3 ? 32 : 20) &&
            Number.isInteger(start) && start > 0 && start + count <= HEAP32.length &&
            HEAP32[start] === version && host.hud(HEAP32.slice(start, start + count)) !== false)
          return 1;
      } catch (error) { /* Report a stale presenter like a malformed packet. */ }
      return this.fail(host, 'hud');
    },

    meta: function (version, ptr, len) {
      var host;
      try {
        host = typeof window !== 'undefined' && window.watch;
        if (!this.matches(host, version)) return this.fail(host, 'hud');
        if (Number.isInteger(ptr) && ptr > 0 && Number.isInteger(len) && len > 0 &&
            ptr + len <= HEAPU8.length) {
          var text = new TextDecoder('utf-8', {fatal:true}).decode(HEAPU8.subarray(ptr, ptr + len));
          var data = JSON.parse(text);
          if (data && data.rev === (data.rev | 0) && data.rev >= -1 &&
              (data.version === undefined || data.version === version) &&
              (data.protocol === undefined || data.protocol === version) && host.meta(text) !== false)
            return 1;
        }
      } catch (error) { /* Bad UTF-8, JSON or host. */ }
      return this.fail(host, 'meta');
    }
  },

  WatchRead__deps: ['$watchBridge'],
  WatchRead: function (ptr) {
    var bridge = typeof watchBridge !== 'undefined' ? watchBridge : this.$watchBridge;
    return bridge.read(1, ptr);
  },
  WatchHud__deps: ['$watchBridge'],
  WatchHud: function (phase, flags, hp, ammo, seconds, kills, enemies) {
    var bridge = typeof watchBridge !== 'undefined' ? watchBridge : this.$watchBridge;
    var host;
    try {
      host = typeof window !== 'undefined' && window.watch;
      if (arguments.length === 7 && bridge.matches(host, 1)) {
        for (var i = 0; i < 7; i++) if (arguments[i] !== (arguments[i] | 0)) return bridge.fail(host, 'hud');
        if (host.hud(phase, flags, hp, ammo, seconds, kills, enemies) !== false) return 1;
      }
    } catch (error) { /* Stale V1 presenter. */ }
    return bridge.fail(host, 'hud');
  },
  WatchReadV2__deps: ['$watchBridge'],
  WatchReadV2: function (ptr) {
    var bridge = typeof watchBridge !== 'undefined' ? watchBridge : this.$watchBridge;
    return bridge.read(2, ptr);
  },
  WatchHudV2__deps: ['$watchBridge'],
  WatchHudV2: function (ptr, count) {
    var bridge = typeof watchBridge !== 'undefined' ? watchBridge : this.$watchBridge;
    return bridge.hud(2, ptr, count);
  },
  WatchMetaV2__deps: ['$watchBridge'],
  WatchMetaV2: function (ptr, len) {
    var bridge = typeof watchBridge !== 'undefined' ? watchBridge : this.$watchBridge;
    return bridge.meta(2, ptr, len);
  },
  WatchReadV3__deps: ['$watchBridge'],
  WatchReadV3: function (ptr) {
    var bridge = typeof watchBridge !== 'undefined' ? watchBridge : this.$watchBridge;
    return bridge.read(3, ptr);
  },
  WatchHudV3__deps: ['$watchBridge'],
  WatchHudV3: function (ptr, count) {
    var bridge = typeof watchBridge !== 'undefined' ? watchBridge : this.$watchBridge;
    return bridge.hud(3, ptr, count);
  },
  WatchMetaV3__deps: ['$watchBridge'],
  WatchMetaV3: function (ptr, len) {
    var bridge = typeof watchBridge !== 'undefined' ? watchBridge : this.$watchBridge;
    return bridge.meta(3, ptr, len);
  },
  WatchReadV4__deps: ['$watchBridge'],
  WatchReadV4: function (ptr) {
    var bridge = typeof watchBridge !== 'undefined' ? watchBridge : this.$watchBridge;
    return bridge.read(4, ptr);
  },
  WatchHudV4__deps: ['$watchBridge'],
  WatchHudV4: function (ptr, count) {
    var bridge = typeof watchBridge !== 'undefined' ? watchBridge : this.$watchBridge;
    return bridge.hud(4, ptr, count);
  },
  WatchMetaV4__deps: ['$watchBridge'],
  WatchMetaV4: function (ptr, len) {
    var bridge = typeof watchBridge !== 'undefined' ? watchBridge : this.$watchBridge;
    return bridge.meta(4, ptr, len);
  }
});
