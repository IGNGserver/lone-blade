'use strict';

const assert = require('node:assert/strict');
const {create, key} = require('../../Web/save.js');
const profile = require('../../Web/profile.js');

function checkpoint(slotId) {
  return {slotId, occupied:true, version:1, savedAtUnix:1780000000, room:4, tier:1, seed:20261222,
    weaponId:3, phase:3, hp:71, maxHp:115, ammo:3, kills:21, counters:4, sealsEarned:1, elapsedTicks:6120,
    tutorialStep:0, awardMask:1, ranks:[1,0,1,0], relics:[5], instantReload:false, ward:true,
    draftOffer:[1,8,12], overheatTicks:45, sharpStacks:2, windStepTicks:0, farSpreadCount:0,
    farSpreadPenaltyTicks:0, bladeMomentumTicks:36};
}
module.exports = checkpoint;

if (require.main === module) {
  const db = new Map();
  const storage = {getItem:k => db.get(k) ?? null, setItem:(k,v) => db.set(k,v)};
  const store = () => create(() => storage, () => {});
  const p = profile.create(() => storage);
  assert(p.commit({...p.read(),seals:6}));
  assert(p.purchase(3) && p.selectWeapon(3) && p.setSetting('lang','en'));
  const before = db.get(profile.key);
  const writer = store(), stale = store(), catalog = writer.read();
  assert.equal(catalog.slots.length,4);
  catalog.slots[1] = checkpoint(1);
  assert(writer.commit(catalog));
  assert.deepEqual(store().read(), catalog);
  const raw = db.get(key);
  catalog.slots[1].hp = 0;
  assert.equal(writer.read().slots[1].hp,71);
  for (const bad of [{hp:0},{version:2},{slotId:0},{tier:3},{phase:4},{room:13},{seed:0},{ammo:-1},
    {draftOffer:[1,1,2]},{weaponId:4},{relics:[11]},{relics:[6,6]},{ranks:[4,0,0,0]},{sharpStacks:4}]) {
    catalog.slots[1] = {...checkpoint(1), ...bad};
    assert.equal(writer.commit(catalog),false);
  }
  assert(!stale.commit(stale.read()) && stale.warning);
  assert.equal(db.get(key),raw);
  for (const corrupt of ['{','{"version":2}', JSON.stringify(catalog)]) {
    db.set(key,corrupt);
    const bad = store();
    assert(bad.warning);
    assert(!bad.commit(writer.read()));
    assert.equal(db.get(key),corrupt);
    assert.deepEqual(bad.read(),writer.read());
  }
  assert.equal(db.get(profile.key),before);
  assert.equal(p.read().settings.lang,'en');
  assert.equal(p.read().weapon,3);
  console.log('PASS V4 catalog guards, snapshots, stale writes, fallback, weapon 3 and language');
}
