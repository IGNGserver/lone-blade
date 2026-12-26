'use strict';

const assert = require('node:assert/strict');
const path = require('node:path');
const {chromium} = require('playwright');
const checkpoint = require('./save-fixture.cjs');
const {key} = require('../../Web/save.js');

(async () => {
  const browser = await chromium.launch();
  try {
    const context = await browser.newContext();
    await context.route('**/*', route => route.request().url().endsWith('/save.js') ?
      route.fulfill({path:path.resolve(__dirname,'../../Web/save.js')}) :
      route.fulfill({contentType:'text/html',body:'<html data-bridge="4"><body><script src="/save.js"></script></body></html>'}));
    const page = await context.newPage(), stale = await context.newPage();
    for (const p of [page,stale]) await p.goto('https://saves.test/');
    const write = slot => {
      const next = gufengSaves.read();
      next.slots[slot.slotId] = slot;
      return gufengSaves.commit(next);
    };
    assert(await page.evaluate(write,checkpoint(1)));
    assert(!await stale.evaluate(write,checkpoint(2)));
    await page.reload();
    assert.deepEqual(await page.evaluate(() => gufengSaves.read().slots[1]),checkpoint(1));
    assert.equal(await page.evaluate(() => gufengSaves.read().slots[2].occupied),false);
    for (const raw of ['{','{"version":9}']) {
      await page.evaluate(([k,v]) => localStorage.setItem(k,v),[key,raw]);
      await page.reload();
      assert(!await page.evaluate(write,checkpoint(1)));
      assert(await page.locator('#save-warning').isVisible());
      assert.equal(await page.evaluate(k => localStorage.getItem(k),key),raw);
    }
    console.log('PASS V4 Chromium reload, draft checkpoint, stale tab and preserved corrupt/future data');
  } finally { await browser.close(); }
})().catch(error => { console.error(error); process.exitCode = 1; });
