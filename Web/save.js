'use strict';

// Run checkpoints are independent of the permanent profile. Preserve the
// property order supplied by SaveSession (it compares serialized snapshots).
(() => {
  const key = 'gufeng.saves.v1';
  const copy = value => JSON.parse(JSON.stringify(value));
  const int = (n, lo = 0, hi = 2147483647) => Number.isInteger(n) && n >= lo && n <= hi;
  const list = (a, size, lo, hi) => Array.isArray(a) && a.length === size && a.every(n => int(n, lo, hi));
  const distinct = a => new Set(a).size === a.length;
  const counters = ['kills','counters','sealsEarned','elapsedTicks','overheatTicks','windStepTicks',
    'farSpreadCount','farSpreadPenaltyTicks','bladeMomentumTicks'];

  function empty() {
    return {version:1, slots:Array.from({length:4}, (_, slotId) => ({slotId, occupied:false, version:1}))};
  }

  function validSlot(s, i) {
    if (s?.slotId !== i || s.version !== 1 || typeof s.occupied !== 'boolean') return false;
    if (!s.occupied) return true;
    return int(s.savedAtUnix, 0, Number.MAX_SAFE_INTEGER) && int(s.room, 1, 12) && int(s.tier, 0, 2) &&
      int(s.seed, 1) && int(s.weaponId, 1, 3) && [1,3].includes(s.phase) &&
      int(s.maxHp, 1) && int(s.hp, 1, s.maxHp) && int(s.ammo, 0, 8) && counters.every(k => int(s[k])) &&
      int(s.tutorialStep, 0, 6) && int(s.awardMask, 0, 15) && int(s.sharpStacks, 0, 3) &&
      list(s.ranks, 4, 0, 3) && list(s.relics, s.relics?.length, 5, 10) && distinct(s.relics) &&
      typeof s.instantReload === 'boolean' && typeof s.ward === 'boolean' &&
      list(s.draftOffer, 3, s.phase === 3 ? 1 : 0, 13) && (s.phase !== 3 || distinct(s.draftOffer));
  }

  function valid(catalog) {
    return catalog?.version === 1 && Array.isArray(catalog.slots) && catalog.slots.length === 4 &&
      catalog.slots.every(validSlot);
  }

  function warn(message) {
    const banner = document.createElement('div');
    banner.id = 'save-warning';
    banner.setAttribute('role', 'alert');
    banner.textContent = message;
    document.body.append(banner);
  }

  function create(getStorage = () => window.localStorage, notify = warn) {
    let state = empty(), original, storage, warning = '';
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
        if (valid(saved)) state = saved;
        else fallback(saved?.version > 1 ? '存档版本较新' : '存档格式无效');
      }
    } catch {
      fallback('无法读取本地存档');
    }

    function commit(catalog) {
      let next;
      try {
        next = copy(catalog);
        if (!valid(next)) return false;
      } catch { return false; }
      state = next;
      if (!storage) return false;
      try {
        if (storage.getItem(key) !== original) {
          fallback('本地存档已在其他页面更改');
          return false;
        }
        const json = JSON.stringify(next);
        storage.setItem(key, json);
        original = json;
        return true;
      } catch {
        fallback('无法写入本地存档');
        return false;
      }
    }
    return Object.freeze({read:() => copy(state), commit, get warning() { return warning; }});
  }

  if (typeof module !== 'undefined' && module.exports) module.exports = {create, key};
  else if (document.documentElement.dataset.bridge === '4') window.gufengSaves = create();
})();
