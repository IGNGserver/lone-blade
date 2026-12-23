'use strict';

const assert = require('node:assert/strict');
const path = require('node:path');
const { chromium } = require('playwright');
const { key } = require('../../Web/profile.js');

// Intercept all requests. Use the actual page and CSS, without a Unity loader or remote site.
async function check(browser, failure) {
  const page = await browser.newPage({ viewport: { width: 640, height: 360 } });
  const errors = [];
  page.on('pageerror', error => errors.push(error.message));
  await page.route('**/*', route => {
    const file = new URL(route.request().url()).pathname.slice(1) || 'index.html';
    if (['profile.js', 'index.html', 'watch.css'].includes(file))
      return route.fulfill({ path: path.resolve(__dirname, '../../Web', file) });
    return route.fulfill({ status: 204 });
  });
  await page.addInitScript(reason => {
    if (reason === 'denied') Object.defineProperty(window, 'localStorage', {
      get() { throw new Error('denied'); }
    });
    if (reason === 'quota') Storage.prototype.setItem = () => { throw new Error('quota'); };
  }, failure);
  await page.goto('https://profile.test/');
  if (failure === 'corrupt' || failure === 'newer') {
    const raw = failure === 'corrupt' ? '{' : '{"version":2}';
    await page.evaluate(([key, raw]) => localStorage.setItem(key, raw), [key, raw]);
    await page.reload();
  }
  assert(await page.evaluate(() => {
    const p = window.gufengProfile;
    const run = p.beginRun(0);
    return p.result(run, 0, 765) && !p.result(run, 0, 100) && p.purchase(9) && p.read().seals === 1;
  }));
  if (failure) {
    const alert = page.locator('[role="alert"]:visible');
    assert.equal(await alert.count(), 1);
    assert.match(await alert.textContent(), /仅保留在内存/);
    if (failure !== 'denied')
      assert.equal(await page.evaluate(key => localStorage.getItem(key), key),
        { newer: '{"version":2}', corrupt: '{', quota: null }[failure]);
  } else {
    await page.reload();
    const saved = await page.evaluate(() => window.gufengProfile.read());
    assert.equal(saved.seals, 1);
    assert.deepEqual(saved.unlocked, [9]);
    assert.deepEqual(saved.best, [765, 0, 0]);
  }
  assert.deepEqual(errors, []);
  await page.close();
}

(async () => {
  const browser = await chromium.launch();
  try {
    for (const reason of [null, 'corrupt', 'newer', 'denied', 'quota']) await check(browser, reason);
    console.log('PASS Chromium', browser.version(), 'localStorage reload, visible failures and original data');
  } finally {
    await browser.close();
  }
})().catch(error => { console.error(error); process.exitCode = 1; });
