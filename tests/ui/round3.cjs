'use strict';
// Exercise the V4 presenter on the frozen branch, and the real host/plugin
// whenever the M6 sources are available (including the integration branch).
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const {chromium} = require('playwright');
const root = path.resolve(__dirname, '../..');
const wave = process.env.WATCH_V4_ROOT || root;
const host = fs.readFileSync(path.join(wave,'Web/watch.js'),'utf8');
const plugin = fs.readFileSync(path.join(wave,'Unity/Assets/Plugins/WebGL/Watch.jslib'),'utf8');
const integrated = plugin.includes('WatchHudV4:') && host.includes('ui.hudV4');
const sizes = [[320,568],[360,640],[390,844],[414,896],[430,932],[480,320],[568,320],[640,360],
  [667,375],[812,375],[844,390],[932,430],[768,1024],[1024,768],[1190,710],[1280,720],
  [1366,768],[1600,720],[1920,1080],[720,1280],[915,412],[854,480],[896,414],[393,852],
  [375,812],[1280,800],[1024,600],[1440,900]];

async function run(browser, touch) {
  const page = await browser.newPage({hasTouch:touch});
  const failures = [];
  page.on('pageerror', err => failures.push(err.message));
  await page.route('**/*', route => {
    const file = new URL(route.request().url()).pathname.slice(1);
    if (!file) return route.fulfill({contentType:'text/html',body:fs.readFileSync(path.join(root,'Web/index.html'),'utf8')
      .replace(/data-bridge="\d+"/,'data-bridge="4"')});
    if (file === 'boot.js') return route.fulfill({contentType:'text/javascript',body:''});
    if (file === 'watch.js') return route.fulfill({contentType:'text/javascript',body:integrated ? host :
      'window.ui = createWatchHud(() => {});'});
    const dir = file.endsWith('.png') ? 'assets/art' : file.endsWith('.ttf') ? 'assets/font' : 'Web';
    return route.fulfill({path:path.join(root,dir,file)});
  });
  await page.goto('https://round3.test/');
  if (integrated) await page.addScriptTag({content:`
    const HEAPU8 = new Uint8Array(65536), HEAP32 = new Int32Array(HEAPU8.buffer);
    const HEAPF32 = new Float32Array(HEAPU8.buffer), LibraryManager = {library:{}};
    const mergeInto = Object.assign, api = LibraryManager.library;
    const _malloc = () => 32768, lengthBytesUTF8 = s => new TextEncoder().encode(s).length;
    const stringToUTF8 = (s,p) => HEAPU8.set(new TextEncoder().encode(s+'\\0'),p);
    ${plugin}
  `});
  await page.evaluate(async linked => {
    await document.fonts.ready;
    window.events = [];
    window.addEventListener('watch:menu', e => events.push(e.detail));
    window.send = (p, meta) => {
      const slots = Int32Array.from(p);
      const json = JSON.stringify(meta);
      if (linked) {
        stringToUTF8(json,512);
        if (!api.WatchMetaV4(512,lengthBytesUTF8(json))) throw Error('metadata');
        HEAP32.set(slots,1);
        if (!api.WatchHudV4(4,36)) throw Error('HUD');
        HEAP32.fill(-1,1,37);
      } else if (ui.meta(json) === false || ui.hudV4(slots) === false) throw Error('V4 presenter');
      slots.fill(-1);
    };
    window.present = (phase, lang='zh', i=0, flags=0, hasSave=true, step=1) => {
      const slots = Object.assign(Array(36).fill(0), {0:4,1:phase,2:flags,3:95,4:100,5:4,6:4,7:1,
        14:i,18:10,20:4,22:2,25:step ? 0 : 7,31:1,32:65557,33:65536,34:7,35:31});
      const saveSlots = Array.from({length:4},(_,slotId) => ({slotId, occupied:hasSave, hp:115,maxHp:145,
        room:12, tier:2, weaponId:3, elapsedTicks:6120}));
      send(slots,{lang,rev:5,run:1,room:1,hasSave,saveSlots,weapon:3,tutorialStep:step,settingsReturnPhase:1,
        unlocked:[2,3,9,10],settings:{mute:true},buffs:[{kind:3,stacks:3,remainingTicks:100}]});
    };
    present(0,'zh',0,0,false);
  },integrated);
  assert(await page.locator('#btn-continue').isDisabled());
  const press = selector => touch ? page.tap(selector) : page.click(selector);
  await press('#btn-settings');
  assert.equal(await page.evaluate(() => events.at(-1).index),3);
  await page.evaluate(() => present(7));
  await press('#settings-back');
  assert.equal(await page.evaluate(() => events.at(-1).index),5);
  await page.evaluate(() => present(2,'zh',0,1));
  assert(await page.locator('#pause-actions button').nth(1).isDisabled());
  assert(await page.locator('#pause-actions button').nth(2).isEnabled());
  await page.evaluate(() => present(8,'zh',20));
  assert.equal(await page.locator('#save-panel button').nth(4).textContent(),'确认覆盖');
  assert(await page.locator('#save-panel button').nth(1).isDisabled());
  await page.evaluate(() => present(1,'zh',0,0,true,0));
  assert.match(await page.textContent('#detail'),/门已上锁/);
  assert.match(await page.textContent('#target'),/手动 #21 近身剑攻就绪/);
  assert.match(await page.textContent('#buffs'),/锋芒×3/);
  assert.match(await page.textContent('#debuffs'),/过热/);
  if (integrated) {
    await page.keyboard.press('ArrowRight');
    assert.equal(await page.evaluate(() => watch.read()[15]),1);
  }
  for (const [width,height] of sizes) {
    await page.setViewportSize({width,height});
    const issues = await page.evaluate(async () => {
      await new Promise(resolve => requestAnimationFrame(() => requestAnimationFrame(resolve)));
      const issues = [];
      for (const lang of ['zh','en']) {
        for (const [phase,flags] of [[0,0],[7,1],[8,1],[6,0],[1,1],[1,0]]) {
          present(phase,lang,phase === 8 ? 20 : phase === 6 ? 3 : 0,flags);
          const selector = phase === 1 && !flags ? '#battle-state>*, #detail, #stats, #mobility' :
            '#round3-menu button,#page-title,#page-context,#save-panel span,#page-note,#page-credits';
          const rects = [];
          for (const e of document.querySelectorAll(selector)) {
            if (!e.offsetWidth) continue;
            const r = e.getBoundingClientRect();
            const name = e.id || e.textContent;
            if (r.top < -1 || r.bottom > innerHeight+1 || r.left < -1 || r.right > innerWidth+1 ||
                e.scrollWidth > e.clientWidth+1 || e.scrollHeight > e.clientHeight+1)
              issues.push([lang,phase,name,r.x,r.y,r.width,e.scrollWidth,r.height,e.scrollHeight]);
            if (e.tagName === 'BUTTON' && (r.height < 44 || r.width < 44)) issues.push(['small',name]);
            for (const [other,b] of rects)
              if (Math.min(r.right,b.right)-Math.max(r.left,b.left)>1 && Math.min(r.bottom,b.bottom)-Math.max(r.top,b.top)>1)
                issues.push([lang,phase,name,'overlaps',other]);
            rects.push([name,r]);
          }
        }
      }
      return issues;
    });
    if (issues.length) failures.push([width,height,issues.slice(0,3)]);
  }
  if (integrated && process.env.WATCH_V4_TRACE) {
    const samples = fs.readFileSync(process.env.WATCH_V4_TRACE,'utf8').trim().split('\n').map(JSON.parse);
    await page.evaluate(samples => { for (const {slots,meta} of samples) send(slots,meta); },samples);
    console.log('PASS',samples.length,'C# HUD packets via M6');
    const json = fs.readFileSync(path.join(path.dirname(process.env.WATCH_V4_TRACE),'saves.json'),'utf8');
    assert(await page.evaluate(json => {
      stringToUTF8(json,512);
      if (api.WatchSaveCatalog(512) !== 1) return false;
      const p = api.WatchLoadSaves();
      return p > 0 && new TextDecoder().decode(HEAPU8.subarray(p,HEAPU8.indexOf(0,p))) === json;
    },json));
    await page.reload();
    assert.deepEqual(await page.evaluate(() => gufengSaves.read()),JSON.parse(json));
    console.log('PASS C# save byte parity through M6, reload');
  }
  await page.close();
  assert.deepEqual(failures,[]);
  console.log('PASS V4',integrated ? 'M6 bridge' : 'presenter',touch ? 'touch' : 'mouse',sizes.length,'viewports, zh/en');
}

(async () => {
  const browser = await chromium.launch();
  try { await run(browser,false); await run(browser,true); }
  finally { await browser.close(); }
})().catch(error => { console.error(error); process.exitCode = 1; });
