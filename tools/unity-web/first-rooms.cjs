'use strict';
const assert = require('node:assert/strict');

// Same public controls and DOM assertions for a running WebGL player and the
// stepped browser fixture. Only the fixture can advance the clock itself.
module.exports = async function firstRooms(page, {hold, advance, click, v4 = false}) {
  const field = page.locator('#field');
  const until = async (state, budget = 240) => {
    if (advance) {
      for (let i = 0; i < budget; i++) {
        await advance();
        if (await field.evaluate((node, want) =>
          Object.entries(want).every(([k,v]) => node.dataset[k] === String(v)), state)) return;
      }
      assert.fail('Expected ' + JSON.stringify(state) + ', saw ' +
        JSON.stringify(await field.evaluate(node => ({...node.dataset}))));
    }
    await page.waitForFunction(want => Object.entries(want).every(([k,v]) =>
      document.querySelector('#field').dataset[k] === String(v)), state, {timeout:60000});
  };
  const ticks = n => advance ? advance(n) : page.waitForTimeout(1000 * n / 60);
  const neutral = async () => { await hold(); await ticks(4); };
  const tap = async () => {
    await hold('use');
    await ticks(3);
    await hold();
  };
  const walkTo = async interaction => {
    await hold('right');
    await until({interaction});
    await hold();
  };
  const jump = async (walk, air) => {
    await hold('right');
    await ticks(walk);
    await hold('right','jump');
    await ticks(air);
    await hold();
  };
  const exit = async room => {
    await until({phase:2, room, done:2});
    await walkTo(5);
    assert.equal(await page.locator('#use').textContent(), '出门');
    await tap();
    await until({phase:3, room});
    await neutral();
    await click('#cards [data-pick="1"]');
    await until({phase:1, room:room+1});
    await neutral();
  };
  const shootLock = async done => {
    await walkTo(6);
    await hold('use','fire');
    await until({done});
    await neutral();
  };

  await until({phase:0});
  await click(v4 ? '#btn-new-game' : '#go');
  await until({phase:1, room:1});
  await neutral();
  await click('#pause');
  if (advance) await advance();
  const resume = v4 ? '#pause-actions button:first-child' : '#resume';
  await page.locator(resume).waitFor({state:'visible'});
  await click(resume);
  if (advance) await advance();
  await page.locator(v4 ? '#pause-actions' : '#paused').waitFor({state:'hidden'});
  await neutral();

  assert.match(await page.locator('#objective').textContent(), /点亮灯火 0\/2/);
  await walkTo(3);
  await tap();
  await until({done:1});
  // From the first lantern's leading edge, take off before the 32px gap.
  await jump(49, 43);
  await walkTo(3);
  await tap();
  await exit(1);

  assert.match(await page.locator('#objective').textContent(), /毁掉锁具 0\/2/);
  await shootLock(1);
  await jump(29, 55);
  await shootLock(2);
  await exit(2);

  assert.match(await page.locator('#objective').textContent(), /守住城门/);
  // Stay outside the defense zone. Check defeat, then a fresh first room.
  if (advance) await advance(2100);
  await until({phase:5, room:3});
  assert.match(await page.locator('#message').textContent(), /死于低突进/);
  await neutral();
  await click('#go');
  await until({phase:1, room:1, done:0});
  await neutral();
};
