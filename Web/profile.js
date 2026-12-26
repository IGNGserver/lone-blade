'use strict';

(() => {
  const key = 'gufeng.profile.v1';
  const prices = new Map([[9, 2], [10, 3], [2, 5], [3, 6]]);
  // Bits 0..2 are the room 4, room 8 and escape payouts. Bit 3 commits the result.
  const resultBit = 8;
  const profileAward = 17; // Contract v0 SimEventKind.ProfileAward
  const payouts = new Map([[4, [1, 1]], [8, [2, 1]], [12, [4, 3]]]);
  const options = ['mute', 'reducedFlash', 'noShake'];
  const natural = n => Number.isInteger(n) && n >= 0 && n <= 2147483647;

  function fresh() {
    return {
      version: 1, seals: 0, unlocked: [], weapon: 1, clearedTier: -1, best: [0, 0, 0],
      settings: { mute: false, reducedFlash: false, noShake: false },
      run: 0, awardMask: 0, bestRoom: 0
    };
  }

  function valid(p) {
    return p && p.version === 1 && natural(p.seals) && natural(p.run) &&
      natural(p.awardMask) && p.awardMask <= 15 &&
      (p.bestRoom === undefined || (natural(p.bestRoom) && p.bestRoom <= 12)) &&
      (p.run > 0 || p.awardMask === 0) &&
      Array.isArray(p.unlocked) && p.unlocked.every(id => prices.has(id)) &&
      new Set(p.unlocked).size === p.unlocked.length &&
      (p.weapon === 1 || ([2, 3].includes(p.weapon) && p.unlocked.includes(p.weapon))) &&
      Number.isInteger(p.clearedTier) && p.clearedTier >= -1 && p.clearedTier <= 2 &&
      Array.isArray(p.best) && p.best.length === 3 &&
      p.best.every((n, i) => natural(n) && (n > 0) === (i <= p.clearedTier)) &&
      p.settings && (p.settings.hideTutorial === undefined || typeof p.settings.hideTutorial === 'boolean') &&
      [undefined, null, '', 'zh', 'en'].includes(p.settings.lang) && options.every(name => typeof p.settings[name] === 'boolean');
  }

  function warn(message) {
    if (typeof document === 'undefined') {
      console.warn(message);
      return;
    }
    const banner = document.createElement('div');
    banner.setAttribute('role', 'alert');
    banner.style.cssText = 'position:fixed;top:0;left:0;right:0;z-index:9999;background:#411;color:white;text-align:center;pointer-events:none';
    banner.textContent = message;
    (document.body || document.documentElement).appendChild(banner);
  }

  // Resolve localStorage inside the guard. Even accessing the property can throw.
  function create(getStorage = () => window.localStorage, notify = warn) {
    let state = fresh();
    let storage, original;
    let warning = '';
    // A refresh abandons the run even when its award ledger was persisted.
    let active = false, mode = 0, difficulty = null;

    function fallback(reason) {
      storage = null;
      warning = reason + '。本次进度仅保留在内存中，原存档不会被覆盖。';
      notify(warning);
    }

    try {
      storage = getStorage();
      original = storage.getItem(key);
      if (original !== null) {
        const saved = JSON.parse(original);
        if (valid(saved)) {
          state = saved;
          state.bestRoom ??= state.clearedTier >= 0 ? 12 : 0;
        } else fallback(saved?.version > 1 ? '存档版本较新' : '存档格式无效');
      }
    } catch {
      fallback('无法读取本地存档');
    }

    function save() {
      if (storage) {
        try {
          if (storage.getItem(key) !== original) {
            fallback('本地存档已在其他页面更改');
          } else {
            const next = JSON.stringify(state);
            storage.setItem(key, next);
            original = next;
          }
        } catch {
          fallback('无法写入本地存档');
        }
      }
      return true;
    }

    function available(tier, runMode = 0) {
      return natural(tier) && tier <= 2 && tier <= state.clearedTier + 1 &&
        (runMode === 0 || (runMode === 1 && state.clearedTier >= 0));
    }

    // Existing callers without a tier supply it at result(). New callers pin it here.
    function beginRun(tier = null, runMode = 0) {
      if (!available(tier === null ? 0 : tier, runMode) || !natural(state.run + 1)) return 0;
      difficulty = tier;
      mode = runMode;
      active = true;
      state.run++;
      state.awardMask = 0;
      return state.run;
    }

    function award(run, event) {
      if (!active || mode !== 0 || run !== state.run || event?.A !== 1 ||
          (event.Kind !== 'ProfileAward' && event.Kind !== profileAward)) return false;
      const payout = payouts.get(event.B);
      if (!payout || event.C !== payout[0] || event.Value !== payout[1] ||
          (state.awardMask & event.C) || !natural(state.seals + event.Value)) return false;
      state.awardMask |= event.C;
      state.seals += event.Value;
      return save();
    }

    // The escape event and result can arrive separately. Persist a missing payout
    // and best time in one write when the result arrives first.
    function result(run, tier, ticks) {
      if (!active || mode !== 0 || run !== state.run || !available(tier) ||
          (difficulty !== null && tier !== difficulty) ||
          !natural(ticks) || !ticks) return false;
      if (state.awardMask & resultBit) return false;
      if (!(state.awardMask & 4)) {
        if (!natural(state.seals + 3)) return false;
        state.seals += 3;
        state.awardMask |= 4;
      }
      active = false;
      state.bestRoom = 12;
      state.awardMask |= resultBit;
      state.clearedTier = Math.max(state.clearedTier, tier);
      state.best[tier] = Math.min(state.best[tier] || ticks, ticks);
      return save();
    }

    function lose(run, room) {
      if (!active || run !== state.run || !natural(room) || room < (mode === 1 ? 5 : 1) ||
          room > 12 || (state.awardMask & 4)) return false;
      active = false;
      if (mode === 1) return true;
      state.awardMask |= resultBit;
      state.bestRoom = Math.max(state.bestRoom, room);
      return save();
    }

    function purchase(id) {
      const price = prices.get(id);
      if (!price || state.seals < price || state.unlocked.includes(id)) return false;
      state.seals -= price;
      state.unlocked.push(id);
      return save();
    }

    function selectWeapon(id) {
      if (id === state.weapon || (id !== 1 && !([2, 3].includes(id) && state.unlocked.includes(id)))) return false;
      state.weapon = id;
      return save();
    }

    function setSetting(name, value) {
      const allowed = name === 'lang' ? ['zh', 'en'].includes(value) : options.includes(name) && typeof value === 'boolean';
      if (!allowed || state.settings[name] === value) return false;
      state.settings[name] = value;
      return save();
    }

    // Unity owns the run ledger. Keep the same guarded storage and settings on the Web.
    function commit(next) {
      if (!valid(next) || next.run < state.run) return false;
      state = JSON.parse(JSON.stringify(next));
      active = false;
      return save();
    }

    return Object.freeze({
      commit,
      read: () => JSON.parse(JSON.stringify(state)), get warning() { return warning; },
      available, beginRun, award, result, lose, purchase, selectWeapon, setSetting
    });
  }

  if (typeof module !== 'undefined' && module.exports) module.exports = { create, key };
  else window.gufengProfile = create();
})();
