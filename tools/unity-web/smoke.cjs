// Run only against an actual built site. No intercepted requests or substituted runtime.
const {chromium} = require('playwright');
const assert = require('node:assert/strict');

(async () => {
  const browser = await chromium.launch({executablePath:process.env.CHROMIUM || undefined});
  try {
    const page = await browser.newPage({viewport:{width:1280,height:720}});
    const errors = [];
    let wasm = false;
    page.on('pageerror', e => errors.push(e.message));
    page.on('console', m => { if (m.type() === 'error') console.error(m.text()); });
    page.on('response', r => {
      if (!r.ok()) errors.push(r.url() + ' ' + r.status());
      if (r.url().endsWith('.wasm') && r.headers()['content-type'] === 'application/wasm') wasm = true;
    });
    await page.goto(process.argv[2]);
    await page.locator('#btn-new-game').waitFor({state:'visible', timeout:120000});
    assert.ok(wasm, 'No Unity WASM fetched');
    assert.deepEqual(await page.evaluate(() => [watch.version,watch.inputCount,watch.hudCount]),[4,17,36]);
    const keys = {right:'KeyD',jump:'Space',use:'KeyE',fire:'KeyF'};
    let previous = [];
    async function hold(...actions) {
      for (const k of previous) if (!actions.includes(k)) await page.keyboard.up(keys[k]);
      for (const k of actions) if (!previous.includes(k)) await page.keyboard.down(keys[k]);
      previous = actions;
    }
    await require('./first-rooms.cjs')(page, {hold,v4:true,click: selector => page.click(selector)});
    await page.reload();
    await page.locator('#btn-new-game').waitFor({state:'visible', timeout:120000});
    const saved = await page.evaluate(() => gufengProfile.read());
    assert.equal(saved.bestRoom,3);
    assert.equal(saved.awardMask,0);
    assert.deepEqual(errors,[]);
    console.log('PASS: Unity WASM V4, pause, lanterns, locks, two drafts, room 3 loss, retry and reload');
  } finally { await browser.close(); }
})().catch(error => { console.error(error); process.exitCode = 1; });
