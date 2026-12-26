// Real sampler and plugin in Chromium. Stub only the heap, devices and M3 HUD.
const { chromium } = require('playwright');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const root = path.resolve(__dirname, '../..');
const bridge = fs.readFileSync(path.join(root, 'Unity/Assets/Plugins/WebGL/Watch.jslib'), 'utf8');
const hudSamples = require('../contracts/fixtures/hud-20-samples.json');
const frames = require('../contracts/fixtures/input-v2-13.json');
const neutral = Array(13).fill(0);

async function run(browser) {
  const page = await browser.newPage({hasTouch: true, viewport: {width: 960, height: 720}});
  const errors = [];
  page.on('pageerror', error => errors.push(error.message));
  await page.setContent(`
    <style>button, #stick {width:80px;height:80px;touch-action:none;display:inline-block}</style>
    <canvas id="game" width="640" height="360"></canvas><br>
    <div id="stick" data-action="move"><i></i></div>
    <button data-action="fire"></button><button data-action="use"></button>
    <button data-action="roll"></button><button data-action="pause"></button>
    <br><button data-pick="1"></button><button data-pick="2"><span>card</span></button>
    <button data-pick="3"></button><button data-pick="4"></button>`);
  await page.addScriptTag({content: `
    const LibraryManager = {library:{}}, mergeInto = Object.assign;
    const heap = new ArrayBuffer(1024), HEAPF32 = new Float32Array(heap),
      HEAP32 = new Int32Array(heap), HEAPU8 = new Uint8Array(heap);
    ${bridge}
    const api = LibraryManager.library;
    let packet, metadata, devices = [], denied = false;
    const noop = () => {};
    function createWatchHud(clear) {
      return {ready:true, inMenu:false, hint:noop, enableTouch:noop, forgetPad:noop,
        hud: p => packet = p, meta: text => metadata = text};
    }
    Object.defineProperty(navigator, 'getGamepads', {value: () => {
      if (denied) throw new Error('denied');
      return devices;
    }});
    function pad(keys = [], x = 0) {
      devices = [{index:0, connected:true, mapping:'standard', axes:[x,0,0,0],
        buttons:Array.from({length:16}, (_, i) => ({pressed:keys.includes(i)}))}];
    }
    function read() {
      HEAPF32.fill(-77, 0, 15);
      if (api.WatchReadV2(4) !== 1 || HEAPF32[0] !== -77 || HEAPF32[14] !== -77)
        throw Error('Bad sample size or offset');
      return Array.from(HEAPF32.subarray(1, 14));
    }
  `});
  await page.addScriptTag({path: path.join(root, 'Web/watch.js')});
  const sample = () => page.evaluate(() => read());
  assert.deepEqual(await sample(), neutral);
  assert.deepEqual(await page.evaluate(rows => {
    const original = watch.read;
    try {
      return rows.map(row => {
        watch.read = () => row.Raw;
        return read();
      });
    } finally { watch.read = original; }
  }, frames), frames.map(row => row.Raw));

  assert.deepEqual(await page.evaluate(samples => Object.values(samples).map(slots => {
    HEAP32.set(slots, 4);
    api.WatchHudV2(16, 20);
    HEAP32.fill(-1);
    if (!(packet instanceof Int32Array)) throw Error('Missing Int32Array');
    return Array.from(packet);
  }), hudSamples), Object.values(hudSamples));
  const json = JSON.stringify({rev: 3, mode: '孤锋出关', cause: '🔥'});
  assert.equal(await page.evaluate(text => {
    const bytes = new TextEncoder().encode(text);
    HEAPU8.fill(65);
    HEAPU8.set(bytes, 19);
    api.WatchMetaV2(19, bytes.length);
    return metadata;
  }, json), json);
  assert.equal(await page.evaluate(() => {
    const original = window.watch;
    try {
      packet = metadata = null;
      HEAP32[4] = 2;
      api.WatchHudV2(16, 19);
      api.WatchHudV2(16, 21);
      HEAPF32.fill(71);
      for (const host of [null, {...original, version:1},
        {...original, read:() => Array(10)}, {...original, read:() => Array(14)}]) {
        window.watch = host;
        if (api.WatchReadV2(4) !== 0) return false;
      }
      window.watch = {...original, version:1};
      api.WatchHudV2(16, 20);
      api.WatchMetaV2(4, 3);
      return packet === null && metadata === null && HEAPF32.every(x => x === 71);
    } finally { window.watch = original; }
  }), true);

  const keys = page.keyboard;
  await keys.down('KeyE');
  await keys.down('ArrowLeft');
  await keys.down('KeyF');
  assert.deepEqual(await sample(), [-1,0,0,0,0,1,1,0,0,0,1,-1,0]);
  assert.deepEqual(await sample(), [-1,0,0,0,0,1,0,0,0,0,1,0,0]);
  await keys.up('KeyE');
  await keys.up('ArrowLeft');
  await keys.up('KeyF');
  await keys.press('NumpadEnter');
  await keys.press('ArrowRight');
  await keys.press('Space');
  assert.deepEqual(await sample(), [0,0,0,0,0,0,1,1,0,0,0,1,0]);
  await page.locator('canvas').click({position:{x:315, y:306}});
  assert.deepEqual((await sample()).slice(2, 6), [315,306,1,1]);
  for (const i of [1,2,3,4]) {
    const card = page.locator('[data-pick="' + i + '"]');
    if (i === 2) await card.locator('span').click();
    else await card.tap();
    assert.deepEqual(await sample(), [...neutral.slice(0, 12), i > 3 ? 0 : i]);
    assert.deepEqual(await sample(), neutral);
  }

  const session = await page.context().newCDPSession(page);
  const touch = (type, ...touchPoints) => session.send('Input.dispatchTouchEvent', {type, touchPoints});
  async function point(action, id) {
    const box = await page.locator('[data-action="' + action + '"]').boundingBox();
    return {x: box.x + 40, y: box.y + 40, id};
  }
  const stick = await point('move', 1), fire = await point('fire', 2), use = await point('use', 3);
  await touch('touchStart', stick);
  stick.x += 95;
  await touch('touchMove', stick);
  await touch('touchStart', stick, fire, use);
  assert.deepEqual(await sample(), [1,0,0,0,0,1,1,0,0,0,1,1,0]);
  await touch('touchCancel');
  assert.deepEqual(await sample(), neutral);
  await keys.press('Space');
  await touch('touchStart', await point('roll', 4));
  await touch('touchCancel');
  assert.equal((await sample())[7], 1, 'Cancel must not erase a keyboard edge');

  // V2 samples complete sources. The other devices keep tracking releases but
  // cannot contribute bits or replay their previous holds.
  await keys.down('KeyW');
  await keys.down('KeyF');
  assert.deepEqual(await sample(), [0,-1,0,0,0,1,0,0,0,0,0,0,0]);
  const move = await point('move', 10);
  await touch('touchStart', move, use);
  move.x += 60;
  await touch('touchMove', move, use);
  assert.deepEqual(await sample(), [1,0,0,0,0,0,1,0,0,0,1,1,0]);
  await page.evaluate(() => pad([0,7], -.75));
  assert.deepEqual(await sample(), [-.75,0,0,0,0,1,0,1,0,0,0,-1,0]);
  await keys.press('KeyE');
  assert.deepEqual(await sample(), [0,-1,0,0,0,1,1,0,0,0,0,0,0]);
  await keys.up('KeyW');
  await keys.up('KeyF');
  assert.deepEqual(await sample(), neutral, 'No replay of held touch or pad');
  await touch('touchStart', move, use, fire);
  assert.deepEqual(await sample(), [1,0,0,0,0,1,0,0,0,0,1,0,0]);
  await page.evaluate(() => pad([9,7]));
  await keys.press('Space');
  assert.deepEqual(await sample(), [0,0,0,0,0,1,0,0,1,0,0,0,0], 'Pause interrupts other sources');
  await touch('touchCancel');
  await page.evaluate(() => pad());
  assert.deepEqual(await sample(), neutral);
  await keys.press('KeyE');
  await touch('touchStart', fire);
  assert.deepEqual(await sample(), [0,0,0,0,0,1,0,0,0,0,0,0,0], 'Last DOM press wins');
  await touch('touchCancel');
  assert.deepEqual(await sample(), neutral);

  await page.evaluate(() => pad([7]));
  assert.equal((await sample())[5], 1);
  await keys.down('KeyD');
  assert.deepEqual(await sample(), [1,0,0,0,0,0,0,0,0,0,0,1,0]);
  await page.evaluate(() => { devices[0].axes[1] = -.75; });
  assert.deepEqual(await sample(), [0,-.75,0,0,0,1,0,0,0,0,0,0,0], 'New depth motion while RT held');
  await keys.press('Space');
  assert.equal((await sample())[7], 1);
  await page.evaluate(() => { devices[0].axes[1] = -.74; });
  assert.equal((await sample())[0], 1, 'Analog drift does not steal keyboard control');
  await page.evaluate(() => { devices[0].axes[2] = .5; });
  assert.deepEqual(await sample(), [0,Math.fround(-.74),.5,0,0,1,0,0,0,0,0,0,0]);
  await keys.up('KeyD');
  await page.evaluate(() => pad());
  assert.deepEqual(await sample(), neutral);

  const otherFire = {...fire, id: 8, x: fire.x + 10};
  await touch('touchStart', fire, otherFire);
  assert.equal((await sample())[5], 1);
  await touch('touchEnd', fire);
  assert.equal((await sample())[5], 1, 'Second contact keeps fire down');
  await touch('touchCancel');
  assert.deepEqual(await sample(), neutral);
  await touch('touchStart', fire, use);
  await page.evaluate(() => visualViewport.dispatchEvent(new Event('resize')));
  assert.deepEqual(await sample(), neutral, 'Toolbar resize cancels unconsumed taps');
  assert.equal(await page.locator('.down').count(), 0);
  await touch('touchCancel');
  await touch('touchStart', stick, fire);
  assert.equal((await sample())[5], 1);
  await page.setViewportSize({width:720, height:960});
  await page.evaluate(() => new Promise(resolve => requestAnimationFrame(() => requestAnimationFrame(resolve))));
  assert.deepEqual(await sample(), neutral, 'Rotation cancels both contacts');
  assert.equal(await page.locator('#stick i').evaluate(el => el.style.transform), '');
  await touch('touchCancel');
  await touch('touchStart', await point('roll', 7));
  assert.equal((await sample())[7], 1, 'New contact after rotation');
  await touch('touchCancel');
  await page.evaluate(() => {
    const button = document.querySelector('[data-action="fire"]');
    button.addEventListener('pointerdown', e => {
      button.dispatchEvent(new PointerEvent('lostpointercapture', {pointerId:e.pointerId}));
    }, {once:true});
  });
  await touch('touchStart', fire);
  assert.deepEqual(await sample(), neutral, 'Lost capture cancels the unsampled press');
  await touch('touchEnd');
  await touch('touchStart', fire);
  await page.evaluate(() => dispatchEvent(new Event('orientationchange')));
  assert.deepEqual(await sample(), neutral, 'No stale tap after orientationchange');
  await touch('touchCancel');

  await page.evaluate(() => {
    pad([7], 1);
    const first = devices[0];
    pad([3], -1);
    devices = [first, {...devices[0], index:1}];
  });
  assert.deepEqual(await sample(), [1,0,0,0,0,1,0,0,0,0,0,1,0], 'No pad summation');
  await page.evaluate(() => { denied = true; });
  assert.deepEqual(await sample(), neutral);
  await keys.press('KeyE');
  assert.equal((await sample())[6], 1, 'Denied gamepad leaves keyboard available');
  await page.evaluate(() => { denied = false; });
  assert.deepEqual(await sample(), neutral, 'Permission restored while held');
  await page.evaluate(() => pad());
  assert.deepEqual(await sample(), neutral);

  await page.evaluate(() => pad([0,5,7], -.75));
  assert.deepEqual(await sample(), [-.75,0,0,0,0,1,1,1,0,0,1,-1,0]);
  assert.deepEqual(await sample(), [-.75,0,0,0,0,1,0,0,0,0,1,0,0]);
  await page.evaluate(() => { devices = []; });
  assert.deepEqual(await sample(), neutral);
  await page.evaluate(() => pad([3,7], 1));
  assert.deepEqual(await sample(), neutral);
  await page.evaluate(() => pad());
  assert.deepEqual(await sample(), neutral);
  await page.evaluate(() => pad([9,14]));
  assert.deepEqual(await sample(), [-1,0,0,0,0,0,0,0,1,0,0,-1,0]);
  await keys.down('KeyA');
  await keys.down('KeyE');
  await touch('touchStart', fire);
  await page.evaluate(() => dispatchEvent(new Event('blur')));
  assert.deepEqual(await sample(), [...neutral.slice(0,9),1,0,0,0]);
  await page.evaluate(() => dispatchEvent(new Event('pagehide')));
  assert.deepEqual(await sample(), neutral);
  await touch('touchEnd');
  await page.evaluate(() => dispatchEvent(new Event('focus')));
  assert.deepEqual(await sample(), neutral);
  await keys.up('KeyA');
  await keys.up('KeyE');
  assert.deepEqual(await sample(), neutral, 'Pad held across focus still blocked');
  await page.evaluate(() => pad());
  assert.deepEqual(await sample(), neutral);
  await page.evaluate(() => pad([7]));
  assert.equal((await sample())[5], 1);
  await page.evaluate(() => {
    const event = new Event('gamepaddisconnected');
    event.gamepad = devices[0];
    dispatchEvent(event);
    // Same index is reused before the next poll.
    pad([3,7], 1);
  });
  assert.deepEqual(await sample(), neutral);
  await page.evaluate(() => { denied = true; });
  await keys.press('Escape');
  assert.equal((await sample())[8], 1);
  await page.evaluate(() => dispatchEvent(new Event('blur')));
  assert.equal((await sample())[9], 1);
  await page.evaluate(() => dispatchEvent(new Event('focus')));
  await keys.down('KeyF');
  assert.deepEqual(await sample(), neutral, 'No foreground neutral yet');
  assert.deepEqual(await sample(), neutral);
  await keys.up('KeyF');
  assert.deepEqual(await sample(), neutral);
  await keys.press('KeyF');
  assert.equal((await sample())[5], 1);
  assert.deepEqual(errors, []);
  console.log('PASS', browser.version(), 'V2 heap, UTF-8, HUD, keyboard, mouse, cards, touch, focus and pad');
}

// Use the real HUD, including its transition/clear callback and reload alert.
async function protocol(browser) {
  const page = await browser.newPage({hasTouch:true, viewport:{width:844,height:390}});
  const errors = [];
  page.on('pageerror', e => errors.push(e.message));
  const html = fs.readFileSync(path.join(root, 'Web/index.html'), 'utf8')
    .replace('data-bridge="4"', 'data-bridge="2"');
  await page.setContent(html.replace(/<script .*?<\/script>|<link .*?>/g, ''));
  await page.addStyleTag({path:path.join(root, 'Web/watch.css')});
  for (const file of ['hud.js','watch.js']) await page.addScriptTag({path:path.join(root, 'Web', file)});
  await page.addScriptTag({content:`
    const LibraryManager = {library:{}}, mergeInto = Object.assign;
    const HEAP32 = new Int32Array(24), HEAPF32 = new Float32Array(15), HEAPU8 = new Uint8Array(256);
    ${bridge}
    const api = LibraryManager.library;
    const show = () => api.WatchHudV2(4,20);
    const send = text => {
      const bytes = new TextEncoder().encode(text);
      HEAPU8.set(bytes, 1);
      api.WatchMetaV2(1, bytes.length);
    };
  `});
  const mismatch = page.locator('#mismatch');
  const recover = async () => {
    await page.evaluate(slots => { HEAP32.set(slots, 1); show(); }, hudSamples.Combat);
    assert.ok(await mismatch.isHidden());
    assert.ok(await page.locator('#fire').isVisible());
  };
  const failed = async () => {
    assert.ok(await mismatch.isVisible());
    assert.ok(await page.locator('#fire').isHidden());
    assert.deepEqual(await page.evaluate(() => watch.read()), neutral);
  };
  await recover();
  await page.keyboard.down('KeyF');
  await page.evaluate(() => { HEAP32[1] = 3; show(); });
  await failed();
  await recover();
  assert.deepEqual(await page.evaluate(() => watch.read()), neutral);
  await page.keyboard.up('KeyF');
  for (const [ptr,count] of [[4,19],[4,21],[5,20],[28,20],[0,20]]) {
    await page.evaluate(([ptr,n]) => api.WatchHudV2(ptr,n), [ptr,count]);
    await failed();
    await recover();
  }
  for (const value of ['{', '{}', '{"rev":2,"version":1}', '{"rev":1,"protocol":3}', null]) {
    await page.evaluate(text => {
      if (text === null) { HEAPU8[8] = 255; api.WatchMetaV2(8,1); }
      else send(text);
      show(); // A normal per-frame packet must not hide a bad low-frequency revision.
    }, value);
    await failed();
    await page.evaluate(() => send('{"rev":-1,"settings":{"mute":true}}'));
    await recover();
  }
  for (const fault of ['version','length','throw','nan','pick','align','bounds','missingMeta']) {
    assert.equal(await page.evaluate(fault => {
      const original = watch;
      HEAPF32.fill(-9);
      const bad = Array(13).fill(0);
      if (fault === 'length') bad.pop();
      if (fault === 'nan') bad[1] = NaN;
      if (fault === 'pick') bad[12] = 4;
      window.watch = {...original, read: () => {
        if (fault === 'throw') throw Error('stale host');
        return bad;
      }};
      if (fault === 'version') watch.version = 3;
      if (fault === 'missingMeta') delete watch.meta;
      try {
        return !api.WatchReadV2(fault === 'align' ? 5 : fault === 'bounds' ? 16 : 4) &&
          HEAPF32.every(v => v === -9);
      } finally { window.watch = original; }
    }, fault), true, fault);
    await failed();
    await recover();
  }
  assert.deepEqual(errors, []);
  console.log('PASS real DOM, protocol/meta alert, invalid heap rejection and recovery');
  await page.close();
}

(async () => {
  const browser = await chromium.launch({executablePath: process.env.CHROMIUM || undefined});
  try {
    await run(browser);
    await protocol(browser);
    await require('./round2-browser.cjs')(browser);
    await require('./round3-browser.cjs')(browser);
  }
  finally { await browser.close(); }
})().catch(error => { console.error(error); process.exitCode = 1; });
