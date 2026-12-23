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
    await page.locator('#go').waitFor({state:'visible', timeout:120000});
    assert.ok(wasm, 'No Unity WASM fetched');
    const phase = id => page.waitForFunction(value =>
      document.querySelector('#field').dataset.phase === String(value), id, {timeout:60000});
    await phase(0);
    await page.click('#go');
    await phase(1);
    await page.click('#pause');
    await page.locator('#resume').waitFor({state:'visible'});
    await page.click('#resume');
    await page.locator('#paused').waitFor({state:'hidden'});
    for (let room = 1; room <= 2; room++) {
      // Let the latch observe a neutral frame after the overlay closes.
      await page.waitForFunction(() => document.querySelector('#pause').hidden === false);
      await page.evaluate(() => new Promise(resolve => requestAnimationFrame(() => requestAnimationFrame(resolve))));
      await page.keyboard.down('KeyF');
      await phase(2);
      await page.keyboard.up('KeyF');
      await page.keyboard.down('KeyD');
      await page.waitForFunction(() => document.querySelector('#use').textContent === '出门');
      await page.keyboard.up('KeyD');
      await page.keyboard.press('KeyE');
      await phase(3);
      await page.click('[data-pick="1"]');
      await phase(1);
    }
    // The campaign continues after the second exit. Idle in room 3 to exercise retry.
    await phase(5);
    await page.click('#go');
    await phase(1);
    assert.deepEqual(errors,[]);
    console.log('PASS: Unity WASM V2, pause, two drafts, room 3 loss and retry');
  } finally { await browser.close(); }
})().catch(error => { console.error(error); process.exitCode = 1; });
