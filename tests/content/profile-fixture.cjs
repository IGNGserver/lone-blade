'use strict';
const assert = require('node:assert/strict');
const { create, key } = require('../../Web/profile.js');
const award4 = require('../contracts/fixtures/events-perfect-counter.json').at(-1);
const award8 = { Kind: 17, A: 1, B: 8, C: 2, Value: 1 };
const escape = { Kind: 'ProfileAward', A: 1, B: 12, C: 4, Value: 3 };
assert.equal(key, 'gufeng.profile.v1');

function mock(value = null) {
  return {
    value, writes: 0,
    getItem(k) { assert.equal(k, key); return this.value; },
    setItem(k, v) { assert.equal(k, key); this.value = v; this.writes++; }
  };
}

const storage = mock();
const open = () => create(() => storage, assert.fail);
let profile = open();
const defaults = profile.read();
assert.equal(profile.purchase(9), false);
assert.equal(profile.selectWeapon(2), false);
assert(!profile.available(1));
assert(!profile.available(0, 1));
assert.equal(profile.beginRun(0, 1), 0);
assert.equal(profile.beginRun(1), 0);
const first = profile.beginRun(0);
assert.equal(profile.award(first, { ...award4, C: 3 }), false);
assert.equal(profile.award(first, { ...award4, Value: 20 }), false);
assert.equal(profile.award(first, { ...award4, Kind: 16 }), false);
assert.equal(profile.award(first, { ...award4, Kind: undefined }), false);
assert.equal(profile.result(first, 1, 100), false);
assert.equal(storage.writes, 0);
assert(profile.award(first, award4));
assert(!profile.award(first, award4));
const refreshed = open();
assert(!refreshed.award(first, award4));
assert(!refreshed.award(first, award8));
assert(!refreshed.result(first, 0, 100));
assert(!profile.award(first, award4));
assert.equal(storage.writes, 1);
assert(profile.award(first, award8));
assert(profile.result(first, 0, 765));
assert(!profile.result(first, 0, 764));
assert(!profile.result(first, 1, 900));
assert(!profile.award(first, escape));
assert.equal(profile.read().seals, 5);
assert.equal(storage.writes, 3);
assert(profile.purchase(2));
assert.deepEqual(JSON.parse(storage.value).unlocked, [2]);
assert.equal(JSON.parse(storage.value).seals, 0);
assert.equal(storage.writes, 4);
assert(profile.selectWeapon(2));
assert(profile.setSetting('mute', true));
assert(!profile.setSetting('mute', true));
assert(!profile.setSetting('unknown', true));
profile.read().unlocked.push(9);
profile = open();
assert.equal(profile.read().weapon, 2);
assert.equal(profile.read().settings.mute, true);
assert(!profile.result(first, 0, 700));
assert(profile.available(1));
assert(!profile.available(2));
const second = profile.beginRun(1);
assert(!profile.result(second, 0, 100));
assert(!profile.award(first, award4));
assert(profile.award(second, award4));
assert(profile.award(second, award8));
assert(profile.award(second, escape));
assert(profile.result(second, 1, 900));
assert(!profile.purchase(2));
assert(profile.purchase(9));
assert(!profile.purchase(9));
assert(profile.purchase(10));
assert.deepEqual(open().read().best, [765, 900, 0]);
assert.equal(open().read().seals, 0);
assert(profile.result(profile.beginRun(), 0, 850));
assert.equal(profile.read().best[0], 765);
assert(profile.result(profile.beginRun(), 0, 700));
assert.equal(profile.read().best[0], 700);

const full = profile.beginRun(2);
assert(profile.result(full, 2, 1000));
assert.deepEqual(open().read().best, [700, 900, 1000]);
assert.equal(open().read().bestRoom, 12);
const before = storage.writes;
const endless = profile.beginRun(2, 1);
assert(endless);
for (let i = 0; i < 1000; i++) {
  profile.read();
  assert(!profile.award(endless, award8));
  assert(!profile.result(endless, 2, 200));
}
assert(!profile.lose(endless, 4));
assert(profile.lose(endless, 6));
assert.equal(storage.writes, before);

const loss = mock();
const attempt = create(() => loss, assert.fail);
const run = attempt.beginRun();
assert(attempt.award(run, award4));
assert(attempt.lose(run, 6));
assert(!attempt.award(run, award8));
assert(!attempt.result(run, 0, 700));
assert(!attempt.lose(run, 8));
assert.equal(loss.writes, 2);
assert.equal(create(() => loss, assert.fail).read().bestRoom, 6);
assert.equal(attempt.read().seals, 1);
assert(!attempt.available(1));
const old = { ...defaults };
delete old.bestRoom;
const legacy = mock(JSON.stringify(old));
assert.deepEqual(create(() => legacy, assert.fail).read(), defaults);
assert.equal(legacy.writes, 0);

for (const raw of ['{', '', 'null', '{"version":2}', ...[
  { bestRoom: 13 }, { run: 2147483648 }, { seals: -1 }, { seals: 1.5 }, { weapon: 2 }, { unlocked: [8] }, { unlocked: [9, 9] },
  { awardMask: 16 }, { clearedTier: 3 }, { best: [0] }, { settings: {} }
].map(patch => JSON.stringify({ ...defaults, ...patch }))]) {
  const store = mock(raw);
  const warnings = [];
  const session = create(() => store, m => warnings.push(m));
  assert(session.warning);
  assert(session.award(session.beginRun(), award4));
  assert.equal(session.read().seals, 1);
  assert.equal(store.value, raw);
  assert.equal(store.writes, 0);
  assert.deepEqual(warnings, [session.warning]);
}
const denied = () => { throw new Error('denied'); };
for (const get of [denied, () => ({ getItem: denied }), () => ({ ...mock(), setItem: denied })]) {
  const warnings = [];
  const session = create(get, m => warnings.push(m));
  const run = session.beginRun();
  assert(session.award(run, award4));
  assert(!session.award(run, award4));
  assert.equal(warnings.length, 1);
  assert.equal(session.read().seals, 1);
}
const shared = mock();
const stale = create(() => shared, () => {});
shared.value = '{"version":2}';
stale.award(stale.beginRun(), award4);
assert(stale.warning);
assert.equal(shared.writes, 0);
console.log('PASS profile v1: refresh, payouts, purchases, settings, results, denied/corrupt/newer/stale storage');
