// Exercise the shipped HTML, JS and .jslib through Chromium. Substitute only the
// absent WASM loader and heap, forwarding samples to the actual C# core over stdio.
const {chromium} = require('playwright');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const {spawn} = require('node:child_process');
const readline = require('node:readline');
const [, , url, folder] = process.argv;
const project = folder + '/Unity/Assets';
const bridge = fs.readFileSync(project + '/Plugins/WebGL/Watch.jslib', 'utf8');
const firstRooms = require('./first-rooms.cjs');
const hudV3 = require('../../tests/contracts/fixtures/v3/hud-zh.json');

async function checkHudFont(page) {
  const sample = [...hudV3.Labels, ...hudV3.Samples.flatMap(s => [s.Text, s.Hint])].join('');
  const chars = [...new Set(sample.replace(/\s/g, ''))].join('');
  await page.evaluate(async text => {
    const probe = document.createElement('span');
    probe.id = 'gate-a-font';
    probe.style.cssText = 'font:16px Song;position:absolute;opacity:0;pointer-events:none';
    probe.textContent = text;
    document.body.appendChild(probe);
    await document.fonts.ready;
  }, chars);
  const cdp = await page.context().newCDPSession(page);
  try {
    await cdp.send('DOM.enable');
    await cdp.send('CSS.enable');
    const {root} = await cdp.send('DOM.getDocument');
    const {nodeId} = await cdp.send('DOM.querySelector', {nodeId:root.nodeId, selector:'#gate-a-font'});
    const {fonts} = await cdp.send('CSS.getPlatformFontsForNode', {nodeId});
    assert.ok(fonts.length && fonts.every(f => f.isCustomFont && f.postScriptName === 'LXGWNeoZhiSong'),
      JSON.stringify(fonts));
    assert.equal(fonts.reduce((n, f) => n + f.glyphCount, 0), Array.from(chars).length);
    console.log('PASS V3 sample font:', chars.length, 'distinct glyphs, LXGW Neo ZhiSong');
  } finally {
    await cdp.detach();
    await page.locator('#gate-a-font').evaluate(e => e.remove());
  }
}
const boot = `
  const LibraryManager = {library:{}}, mergeInto = Object.assign, HEAPF32 = new Float32Array(19);
  const HEAPU8 = new Uint8Array(16384);
  const bytes = text => new TextEncoder().encode(text);
  const lengthBytesUTF8 = text => bytes(text).length;
  const _malloc = size => { if (size > HEAPU8.length - 8) throw Error('oversize'); return 8; };
  const stringToUTF8 = (text, ptr, size) => {
    if (size <= lengthBytesUTF8(text)) throw Error('truncated');
    HEAPU8.set(bytes(text), ptr);
    HEAPU8[ptr + lengthBytesUTF8(text)] = 0;
  };
  const UTF8ToString = ptr => new TextDecoder().decode(HEAPU8.subarray(ptr, HEAPU8.indexOf(0, ptr)));
  ${bridge}
  window.loadProfile = () => UTF8ToString(LibraryManager.library.WatchLoadProfile());
  window.saveProfile = save => {
    stringToUTF8(JSON.stringify(save), 8, HEAPU8.length-8);
    LibraryManager.library.WatchSaveProfile(8);
  };
  window.showCampaign = ({slots,meta,save}) => {
    showSlice(slots);
    if (meta) {
      HEAPU8.set(bytes(meta), 8);
      LibraryManager.library.WatchMetaV2(8, lengthBytesUTF8(meta));
    }
    if (save) saveProfile(save);
  };
  window.hostAvailable = () => LibraryManager.library.WatchRead(8);
  window.read = () => {
    if (!window.hostAvailable()) throw Error('Host input unavailable');
    return Array.from(HEAPF32.slice(2,12));
  };
  window.show = data => LibraryManager.library.WatchHud(...data);
  const HEAP32 = new Int32Array(39);
  window.readSlice = () => {
    if (!LibraryManager.library.WatchReadV2(8)) throw Error('V2 host unavailable');
    return Array.from(HEAPF32.slice(2,15));
  };
  window.showSlice = data => {
    HEAP32.set(data, 3);
    LibraryManager.library.WatchHudV2(12, 20);
    HEAP32.fill(-1);
  };
  window.readRound2 = () => {
    if (LibraryManager.library.WatchReadV3(8) !== 1) throw Error('V3 read rejected');
    return Array.from(HEAPF32.slice(2,17));
  };
  window.showRound2 = ({slots,meta,save}) => {
    if (meta) {
      HEAPU8.set(bytes(meta),8);
      if (LibraryManager.library.WatchMetaV3(8,lengthBytesUTF8(meta)) !== 1) throw Error('V3 meta rejected');
    }
    HEAP32.set(slots,3);
    if (LibraryManager.library.WatchHudV3(12,slots.length) !== 1) throw Error('V3 HUD rejected');
    HEAP32.fill(-1);
    if (save) saveProfile(save);
  };
  window.loadSaves = () => UTF8ToString(LibraryManager.library.WatchLoadSaves());
  window.readRound3 = () => {
    if (LibraryManager.library.WatchReadV4(8) !== 1) throw Error('V4 read rejected');
    const click = window.lastMessage?.[1] === 'MenuClick' ? window.lastMessage[2] : -1;
    window.lastMessage = null;
    return {input:Array.from(HEAPF32.slice(2,19)),click};
  };
  window.showRound3 = ({slots,meta,save,catalog}) => {
    const api = LibraryManager.library;
    if (save) saveProfile(save);
    if (catalog) {
      stringToUTF8(catalog,8,HEAPU8.length-8);
      if (!api.WatchSaveCatalog(8) || loadSaves() !== catalog) throw Error('Save mismatch');
    }
    if (meta) {
      stringToUTF8(meta,8,HEAPU8.length-8);
      if (!api.WatchMetaV4(8,lengthBytesUTF8(meta))) throw Error('V4 meta rejected');
    }
    HEAP32.set(slots,3);
    if (!api.WatchHudV4(12,slots.length)) throw Error('V4 HUD rejected');
  };
  window.devices = [];
  Object.defineProperty(navigator,'getGamepads',{value:()=>devices});
  window.pad = (indices = [], x = 0) => {
    devices = [{connected:true, mapping:'standard', index:0, axes:[x,0,0,0],
      buttons:Array.from({length:16},(_,i)=>({pressed:indices.includes(i)}))}];
  };
  window.createUnityInstance = async (canvas, config, progress) => {
    if (config.codeUrl !== 'Build/test.wasm' || config.dataUrl !== 'Build/test.data' ||
        config.frameworkUrl !== 'Build/test.framework.js') throw Error('Bad loader configuration');
    progress(1);
    canvas.style.background = "url(gate.png) center / cover";
    window.fixtureReady = true;
    return {SendMessage(...message) { window.lastMessage = message; }};
  };
`;

async function test(browser, touch) {
  const page = await browser.newPage({hasTouch:touch, viewport: {width:1280, height:720}});
  const errors = [];
  page.on('pageerror', e => errors.push(e.message));
  const child = spawn('dotnet', [folder + '/checks/bin/Debug/net10.0/Checks.dll',
    project + '/Resources', 'browser'], {stdio:['pipe','pipe','inherit']});
  const lines = readline.createInterface({input:child.stdout})[Symbol.asyncIterator]();
  const read = () => page.evaluate(() => read());
  async function step(values = null, count = 1) {
    values ||= await read();
    let state;
    for (let i=0; i<count; i++) {
      child.stdin.write(JSON.stringify(values) + '\n');
      state = JSON.parse((await lines.next()).value);
    }
    await page.evaluate(data => show(data), state);
    return state;
  }
  async function center(selector) {
    const b = await page.locator(selector).boundingBox();
    return {x:b.x + b.width / 2, y:b.y + b.height / 2};
  }
  try {
    await page.route('**/Build/test.loader.js', r => r.fulfill({contentType:'text/javascript',body:boot}));
    await page.goto(url + 'v1/');
    await page.waitForFunction(() => window.fixtureReady);
    assert.equal((await step())[0], 0);
    const credits = await page.request.get(url + 'credits.html');
    assert.ok(credits.ok());
    for (const [,name] of (await credits.text()).matchAll(/href="([^"]+)"/g)) {
      if (!name.startsWith('https:')) assert.ok((await page.request.get(url + name)).ok(),name);
    }
    await page.evaluate(() => document.fonts.ready);
    await checkHudFont(page);
    await page.screenshot({path:folder + '/title.png'});
    if (touch) await page.tap('#go');
    else await page.keyboard.press('KeyE');
    assert.equal((await step())[0], 1);
    if (!touch) {
      await page.keyboard.down('KeyD');
      await step(null, 48);
      await page.keyboard.up('KeyD');
      await page.keyboard.press('KeyE');
      assert.equal((await step())[0], 2);
      await page.mouse.click(1020,540);
      const shot = await read();
      assert.deepEqual(shot.slice(2,6).map(Math.round),[510,270,1,1]);
      assert.equal((await step(shot))[3],4);
      assert.equal((await read())[5],0);
      await page.keyboard.down('KeyF');
      await page.keyboard.down('KeyA');
      await page.mouse.down();
      await page.evaluate(() => dispatchEvent(new Event('blur')));
      const loss = await read();
      assert.deepEqual(loss,[0,0,0,0,0,0,0,0,0,1]);
      assert.ok((await step(loss))[1] & 1);
      await page.evaluate(() => dispatchEvent(new Event('focus')));
      assert.deepEqual(await read(),Array(10).fill(0));
      await page.mouse.up();
      await page.keyboard.press('Escape');
      assert.equal((await step())[1] & 1,0);
      await page.evaluate(() => pad([0,7],-.75));
      assert.deepEqual((await read()).slice(5,9), [1,0,1,0]);
      assert.equal((await read())[7], 0);
      await page.evaluate(() => { devices = []; });
      assert.deepEqual(await read(), Array(10).fill(0));
      await page.evaluate(() => pad([7],1));
      assert.deepEqual(await read(), Array(10).fill(0));
      await page.evaluate(() => pad());
      await read();
      await page.evaluate(() => pad([9]));
      assert.ok((await step())[1] & 1);
    } else {
      const session = await page.context().newCDPSession(page);
      const input = (type,...touchPoints) => session.send('Input.dispatchTouchEvent',{type,touchPoints});
      for (const [width,height] of [[1024,768],[768,1024],[390,844],[844,390],[667,375],[320,568]]) {
        await page.setViewportSize({width,height});
        await page.evaluate(() => new Promise(resolve => requestAnimationFrame(() => requestAnimationFrame(resolve))));
        const boxes = await page.evaluate(() => ['field','stick','roll','use','fire','pause'].map(id =>
          document.getElementById(id).getBoundingClientRect().toJSON()));
        for (const box of boxes.slice(1)) {
          assert.ok(box.width >= 44 && box.x >= 0 && box.right <= width && box.y >= 0 && box.bottom <= height,
            JSON.stringify({width,height,box}));
        }
        for (const b of boxes.slice(1,5))
          assert.ok(b.right <= boxes[0].x || b.x >= boxes[0].right || b.y >= boxes[0].bottom,
            JSON.stringify({width,height,boxes}));
        await page.screenshot({path:folder + '/touch-' + width + '.png'});
      }
      await page.addStyleTag({content:'main { inset: 5px 44px 21px 44px }'});
      await page.setViewportSize({width:844,height:390});
      await page.evaluate(() => new Promise(resolve => requestAnimationFrame(() => requestAnimationFrame(resolve))));
      for (const name of ['#stick','#actions','#pause','#field']) {
        const b = await page.locator(name).boundingBox();
        assert.ok(b.x >= 44 && b.x+b.width <= 800 && b.y >= 5 && b.y+b.height <= 369);
      }
      const stick = {...await center('#stick'),id:1};
      const fire = {...await center('#fire'),id:2};
      await input('touchStart',stick);
      stick.x += 44;
      await input('touchMove',stick);
      await input('touchStart',stick,fire);
      const mixed = await read();
      assert.ok(mixed[0] > .95 && mixed[5]);
      await step(mixed,48);
      await page.keyboard.down('KeyW');
      await page.evaluate(() => pad([3]));
      const use = await read();
      assert.ok(use[0] > .7 && use[1] < -.7 && use[5] && use[6]);
      await page.keyboard.up('KeyW');
      assert.equal((await step(use))[0],2);
      assert.equal(await page.locator('#stick').isVisible(),true);
      assert.equal(await page.locator('#pad').isVisible(),true);
      await page.evaluate(() => {
        const event = new Event('gamepaddisconnected');
        event.gamepad = devices[0];
        devices = [];
        dispatchEvent(event);
      });
      assert.equal((await read())[0],1);
      const roll = {...await center('#roll'),id:3};
      await input('touchStart',stick,fire,roll);
      const three = await read();
      assert.ok(three[0] > .95 && three[5] && three[7]);
      await input('touchCancel');
      assert.deepEqual(await read(),Array(10).fill(0));
      await input('touchStart',stick);
      await page.evaluate(() => dispatchEvent(new Event('pagehide')));
      assert.equal((await read())[9],1);
      await input('touchEnd');
      await page.evaluate(() => dispatchEvent(new Event('pageshow')));
      assert.deepEqual(await read(),Array(10).fill(0));
    }
    assert.equal(await page.evaluate(() => {
      const host = window.watch;
      window.watch = undefined;
      try {
        show([0,0,100,5,0,0,0]);
        return window.hostAvailable();
      } finally { window.watch = host; }
    }), 0);
    assert.deepEqual(errors,[]);
    console.log('PASS:', browser.version(), touch ? 'multi-touch + simulated pad' : 'keyboard/mouse + simulated pad');
  } finally {
    child.stdin.end();
    await page.close();
  }
}
// Run the production latch and fixed-step driver behind the real V2 exports.
async function testSlice(browser, touch) {
  const page = await browser.newPage({hasTouch:touch, viewport:{width:1280,height:720}});
  const errors = [];
  page.on('pageerror', e => errors.push(e.message));
  const child = spawn('dotnet', [folder + '/checks/bin/Debug/net10.0/Checks.dll',
    project + '/Resources', 'v2'], {stdio:['pipe','pipe','inherit']});
  const lines = readline.createInterface({input:child.stdout})[Symbol.asyncIterator]();
  const click = selector => touch ? page.tap(selector) : page.click(selector);
  async function step(count = 1) {
    const raw = await page.evaluate(() => readSlice());
    let state;
    for (let i = 0; i < count; i++) {
      child.stdin.write(JSON.stringify(raw) + '\n');
      state = JSON.parse((await lines.next()).value);
    }
    assert.equal(state.length, 20);
    await page.evaluate(data => showSlice(data), state);
    return state;
  }
  try {
    await page.route('**/Build/test.loader.js', r => r.fulfill({contentType:'text/javascript',body:boot}));
    await page.goto(url + 'v2/');
    await page.waitForFunction(() => window.fixtureReady);
    assert.equal((await step())[1], 0);
    await page.check('input[name=mute]');
    assert.deepEqual(await page.evaluate(() => [gufengProfile.read().settings.mute, lastMessage]),
      [true, ['GameController','SetMuted',1]]);
    await page.reload();
    await page.waitForFunction(() => window.fixtureReady);
    await step();
    assert.ok(await page.isChecked('input[name=mute]'));
    await click('#go');
    const first = await step();
    assert.deepEqual([first[1],first[3],first[7],first[8]], [1,100,1,4]);
    await step();
    await click('#pause');
    assert.equal((await step())[2] & 1, 1);
    await click('#resume');
    assert.equal((await step())[2] & 1, 0);
    await step(96);
    await page.keyboard.down('KeyF');
    const cleared = await step(1800);
    await page.keyboard.up('KeyF');
    assert.deepEqual([cleared[1],cleared[9]], [2,4]);
    await page.keyboard.down('KeyD');
    assert.ok((await step(300))[2] & 2);
    await page.keyboard.up('KeyD');
    await page.keyboard.press('KeyE');
    const draft = await step();
    assert.equal(draft[1], 3);
    assert.deepEqual(draft.slice(15,18), [2,5,4]);
    assert.equal((await step())[1], 3);
    await click('[data-pick="1"]');
    const next = await step();
    assert.deepEqual([next[1],next[7],next[8],next[14]], [1,2,6,-1]);
    assert.equal(next[3], Math.min(100, Math.max(40,draft[3]+8)));
    await step();
    await page.keyboard.down('KeyF');
    assert.equal((await step(2400))[1], 2);
    await page.keyboard.up('KeyF');
    await page.keyboard.down('KeyD');
    await step(300);
    await page.keyboard.up('KeyD');
    await page.keyboard.press('KeyE');
    assert.equal((await step())[1], 4);
    await step();
    await click('#go');
    assert.equal((await step())[7], 1);
    assert.equal((await step(1600))[1], 5);
    await step();
    await click('#go');
    assert.equal((await step())[3], 100);
    assert.deepEqual(errors, []);
    console.log('PASS V2 13/20: settings reload, pause, exit, draft, heal, win/lose/retry,',
      touch ? 'touch + keys' : 'mouse + keys');
  } finally {
    child.stdin.end();
    await page.close();
  }
}

async function testCampaign(browser, touch) {
  const page = await browser.newPage({hasTouch:touch, viewport:{width:1280,height:720}});
  const errors = [];
  page.on('pageerror', e => errors.push(e.message));
  const child = spawn('dotnet', [folder + '/checks/bin/Debug/net10.0/Checks.dll',
    project + '/Resources', 'campaign'], {stdio:['pipe','pipe','inherit']});
  const lines = readline.createInterface({input:child.stdout})[Symbol.asyncIterator]();
  const click = selector => touch ? page.tap(selector) : page.click(selector);
  async function step(count = 1) {
    const raw = await page.evaluate(() => readSlice());
    let reply;
    for (let i = 0; i < count; i++) {
      child.stdin.write(JSON.stringify(raw) + '\n');
      reply = JSON.parse((await lines.next()).value);
      if (reply.save || reply.meta || i === count-1)
        await page.evaluate(data => showCampaign(data), reply);
    }
    return reply.slots;
  }
  try {
    await page.route('**/Build/test.loader.js', r => r.fulfill({contentType:'text/javascript',body:boot}));
    await page.goto(url + 'v2/');
    await page.waitForFunction(() => window.fixtureReady);
    // Start at a previously earned first-watch clear, on a fresh isolated origin.
    const initial = await page.evaluate(() => {
      const p = gufengProfile;
      const run = p.beginRun(0);
      p.award(run, {Kind:17,A:1,B:4,C:1,Value:1});
      p.award(run, {Kind:17,A:1,B:8,C:2,Value:1});
      p.result(run, 0, 18000);
      return loadProfile();
    });
    child.stdin.write(initial + '\n');
    assert.equal((await step())[18], 5);
    await click('#alternate');
    assert.equal((await step())[1], 6);
    await step();
    await click('[data-pick="3"]');
    assert.equal((await step())[18], 0);
    assert.match(await page.locator('#chapter').innerText(), /短铳/);
    await click('#alternate');
    assert.equal((await step())[19], 1);
    await step();
    await click('#go');
    assert.equal((await step())[1], 1);
    await step();
    await page.keyboard.down('KeyF');
    const clear = await step(1800);
    await page.keyboard.up('KeyF');
    assert.deepEqual([clear[1],clear[9],clear[19]],[2,4,1]);
    await page.keyboard.down('KeyD');
    await step(300);
    await page.keyboard.up('KeyD');
    await page.keyboard.press('KeyE');
    assert.equal((await step())[1],3);
    await step();
    await click('[data-pick="1"]');
    assert.equal((await step())[7],2);
    await step();
    assert.equal((await step(3000))[1],5);
    await page.reload();
    await page.waitForFunction(() => window.fixtureReady);
    const saved = await page.evaluate(() => JSON.parse(loadProfile()));
    assert.deepEqual([saved.run,saved.weapon,saved.seals,saved.unlocked,saved.awardMask],[2,2,0,[2],8]);
    assert.deepEqual(errors,[]);
    console.log('PASS campaign profile bridge, loadout, short gun, tier, draft, loss and reload',touch?'touch':'mouse');
  } finally {
    child.stdin.end();
    await page.close();
  }
}

// Replay every persist callback from the four full C# runs, including the
// escape award and result written in one display. No synthetic balances.
async function testLedger(browser) {
  const trace = fs.readFileSync(folder + '/ledger.jsonl', 'utf8').trim().split(/\r?\n/).map(line => JSON.parse(line));
  for (const run of [1,2,3,4]) {
    const entries = trace.filter(p => p.run === run);
    const balance = [0,5,10,5][run - 1];
    assert.deepEqual(entries.slice(0,4).map(p => [p.awardMask,p.seals]),
      [[1,balance+1],[3,balance+2],[7,balance+5],[15,balance+5]]);
  }
  const page = await browser.newPage();
  const errors = [];
  page.on('pageerror', e => errors.push(e.message));
  try {
    await page.route('**/Build/test.loader.js', r => r.fulfill({contentType:'text/javascript',body:boot}));
    await page.goto(url + 'v3/');
    await page.waitForFunction(() => window.fixtureReady);
    const copies = await page.evaluate(saves => saves.map(save => {
      saveProfile(save);
      return JSON.parse(loadProfile());
    }),trace);
    assert.deepEqual(copies,trace);
    await page.reload();
    await page.waitForFunction(() => window.fixtureReady);
    const last = await page.evaluate(() => JSON.parse(loadProfile()));
    assert.deepEqual(last,trace.at(-1));
    assert.deepEqual([last.run,last.awardMask,last.bestRoom,last.clearedTier,last.weapon,last.unlocked,last.seals],
      [5,8,12,2,2,[9,10,2],10]);
    assert.deepEqual(errors,[]);
    console.log('PASS V3',trace.length,'C# saves via jslib, four wins, purchases, short gun, loss and reload');
  } finally {
    await page.close();
  }
}

async function testRound2(browser, device, market = false) {
  const touch = device === 'touch';
  const page = await browser.newPage({hasTouch:touch, viewport:{width:1280,height:720}});
  const errors = [];
  page.on('pageerror', e => errors.push(e.message));
  const child = spawn('dotnet', [folder + '/checks/bin/Debug/net10.0/Checks.dll',
    project + '/Resources', market ? 'v3-market' : 'v3'], {stdio:['pipe','pipe','inherit']});
  const lines = readline.createInterface({input:child.stdout})[Symbol.asyncIterator]();
  const cdp = touch && await page.context().newCDPSession(page);
  let previous = [], packet;
  async function hold(...actions) {
    if (touch) {
      if (previous.length) await cdp.send('Input.dispatchTouchEvent', {type:'touchEnd',touchPoints:[]});
      const touchPoints = [];
      for (const action of actions) {
        const move = action === 'right';
        const box = await page.locator(move ? '#stick' : '#' + action).boundingBox();
        assert.ok(box, action);
        touchPoints.push({x:box.x+box.width*(move ? .92 : .5),y:box.y+box.height/2,id:touchPoints.length+1});
      }
      if (actions.length) await cdp.send('Input.dispatchTouchEvent',{type:'touchStart',touchPoints});
    } else if (device === 'pad') {
      await page.evaluate(a => pad(a.map(k => ({jump:0,use:3,fire:7,right:15})[k])),actions);
    } else {
      const keys = {right:'KeyD',jump:'Space',use:'KeyE',fire:'KeyF'};
      for (const k of previous) if (!actions.includes(k)) await page.keyboard.up(keys[k]);
      for (const k of actions) if (!previous.includes(k)) await page.keyboard.down(keys[k]);
    }
    previous = actions;
  }
  async function advance(count = 1) {
    // Reuse only a stable hold. Sample the first two frames separately so
    // taps, navigation and releases never repeat during a long wait.
    let raw;
    for (let i = 0; i < count; ++i) {
      if (i < 2) raw = await page.evaluate(() => readRound2());
      assert.equal(raw.length, 15);
      child.stdin.write(JSON.stringify(raw)+'\n');
      const reply = JSON.parse((await lines.next()).value);
      packet = reply.slots;
      assert.equal(packet.length,32);
      assert.equal(packet[0],3);
      if (reply.save || reply.meta || i === count-1)
        await page.evaluate(data => showRound2(data),reply);
    }
  }
  try {
    await page.route('**/Build/test.loader.js', r => r.fulfill({contentType:'text/javascript',body:boot}));
    await page.goto(url + 'v3/');
    await page.waitForFunction(() => window.fixtureReady);
    assert.deepEqual(await page.evaluate(() => [watch.version,watch.inputCount,watch.hudCount]),[3,15,32]);
    child.stdin.write(await page.evaluate(() => loadProfile())+'\n');
    const click = selector => touch ? page.tap(selector) : page.click(selector);
    if (market) {
      // The .NET pilot earns entry via 1..5. From room 6 only device input
      // crosses the bridge, including both prop shots and the raised cart.
      await advance();
      assert.deepEqual([packet[7],packet[18],packet[21]],[6,1,0]);
      assert.match(await page.locator('#objective').textContent(), /毁掉粮车 0\/2/);
      const reach = async (slot,value) => {
        for (let i=0; packet[slot] !== value && i<240; ++i) await advance();
        assert.equal(packet[slot],value, JSON.stringify(packet));
      };
      const move = async (n,...keys) => { await hold(...keys); await advance(n); };
      await hold('right');
      await reach(25,6);
      await hold('use','fire');
      await reach(21,1);
      await move(1);
      await move(17,'right');
      await move(45,'right','jump');
      await move(5,'right');
      await move(23,'right','jump');
      await move(18);
      if (packet[25] !== 6) {
        await hold('right');
        await reach(25,6);
      }
      await hold('use','fire');
      await reach(21,2);
      assert.equal(packet[1],2);
      await hold('right');
      await reach(25,5);
      await move(1,'use');
      assert.equal(packet[1],3);
      await move(1);
      await click('#cards [data-pick="1"]');
      await advance();
      assert.equal(packet[7],7);
      assert.deepEqual(errors,[]);
      console.log('PASS V3 room 6',device,'two carts, gap, raised platform, exit and draft');
      return;
    }
    await firstRooms(page, {hold,advance,click});
    assert.deepEqual([packet[3],packet[5],packet[31]],[100,5,2]);
    await page.screenshot({path:folder+'/round2-'+device+'.png'});
    await page.reload();
    await page.waitForFunction(() => window.fixtureReady);
    const saved = await page.evaluate(() => JSON.parse(loadProfile()));
    assert.deepEqual([saved.run,saved.bestRoom,saved.seals,saved.awardMask],[1,3,0,8]);
    assert.deepEqual(errors,[]);
    console.log('PASS V3 15/32',device,'lanterns, jump, locks, pause, two drafts, room 3 death, retry and persisted result');
  } finally {
    child.stdin.end();
    await page.close();
  }
}

async function testRound3(browser) {
  const page = await browser.newPage({viewport:{width:1280,height:720}});
  const errors = [];
  page.on('pageerror', e => errors.push(e.message));
  page.setDefaultTimeout(5000);
  let child, lines, packet, meta, jumped = false, maxHits = 0;
  async function frame(count = 1) {
    for (let n = 0; n < count; n++) {
      const raw = await page.evaluate(() => readRound3());
      assert.equal(raw.input.length,17);
      child.stdin.write(JSON.stringify(raw)+'\n');
      const reply = JSON.parse((await lines.next()).value);
      packet = reply.slots;
      assert.equal(packet.length,36);
      assert.equal(packet[0],4);
      if (reply.meta) meta = JSON.parse(reply.meta);
      jumped ||= reply.jumped;
      maxHits = Math.max(maxHits,reply.hits);
      await page.evaluate(data => showRound3(data),reply);
    }
  }
  async function open() {
    if (child) {
      child.stdin.end();
      await page.reload();
    } else await page.goto(url);
    await page.waitForFunction(() => window.fixtureReady);
    assert.deepEqual(await page.evaluate(() => [watch.version,watch.inputCount,watch.hudCount]),[4,17,36]);
    child = spawn('dotnet', [folder + '/checks/bin/Debug/net10.0/Checks.dll',
      project + '/Resources', 'v4'], {stdio:['pipe','pipe','inherit']});
    lines = readline.createInterface({input:child.stdout})[Symbol.asyncIterator]();
    child.stdin.write(await page.evaluate(() => loadProfile()+'\n'+loadSaves())+'\n');
    await frame(2);
    assert.equal(packet[1],0);
  }
  async function click(selector, index = 0) {
    await page.locator(selector).nth(index).click();
    await frame(2);
  }
  try {
    await page.route('**/Build/test.loader.js', r => r.fulfill({contentType:'text/javascript',body:boot}));
    await open();
    assert.ok(await page.isDisabled('#btn-continue'));
    await click('#btn-settings');
    assert.equal(packet[1],7);
    await click('#settings-panel button',3);
    assert.equal(meta.lang,'en');
    await click('#settings-panel button',4);
    assert.equal(meta.tutorialEnabled,false);
    await open();
    assert.equal(meta.tutorialEnabled,false);
    await click('#btn-settings');
    await click('#settings-panel button',4);
    await click('#settings-back');
    await click('#btn-new-game');
    assert.equal(meta.tutorialStep,1);
    assert.equal(meta.saveSlots[0].room,1);
    for (let t = 0; packet[8] < 2 && t < 360; t += 10) await frame(10);
    const first = packet[32] & 65535;
    for (const key of ['ArrowRight','ArrowLeft','ArrowDown','ArrowUp']) {
      await page.keyboard.press(key);
      await frame();
      if (packet[32] & 65536) break;
    }
    assert.ok(first && (packet[32] & 65536) && (packet[32] & 65535) !== first, 'manual aim');
    await click('#pause');
    await click('#pause-actions button',1);
    assert.equal(packet[1],8);
    await click('#save-panel button',4);
    const slot = await page.evaluate(() => JSON.parse(loadSaves()).slots[1]);
    assert.ok(slot.occupied && slot.elapsedTicks > 0);
    await open();
    assert.equal(meta.lang,'en');
    await click('#btn-continue');
    await click('#save-panel button',3);
    assert.equal(packet[1],1);
    assert.equal(packet[3],slot.hp);
    assert.deepEqual(await page.evaluate(() => JSON.parse(loadSaves()).slots[1]),slot);
    // Leave both lanterns dark. Jump the gap, cleave the group on the
    // far bank and approach the closed door without completing the goal.
    await frame(229);
    await page.keyboard.down('KeyD');
    await frame(105);
    await page.keyboard.down('Space');
    await frame(17);
    await page.keyboard.up('Space');
    await frame();
    await page.keyboard.down('Space');
    await frame(39);
    await page.keyboard.up('Space');
    await page.keyboard.down('KeyF');
    for (let t = 0; t < 120 && packet[25] !== 7; ++t) await frame();
    await page.keyboard.up('KeyD');
    await page.keyboard.up('KeyF');
    assert.ok(jumped && maxHits >= 2, JSON.stringify({jumped,maxHits}));
    assert.equal(packet[25],7);
    assert.match(await page.locator('#detail').textContent(),/Locked/);
    await click('#pause');
    await click('#pause-actions button',3);
    await click('#settings-panel button',3);
    await click('#settings-back');
    assert.ok(packet[2] & 1);
    await click('#pause-actions button',4);
    assert.equal(packet[1],0);
    let previous = [];
    async function hold(...actions) {
      const keys = {right:'KeyD',jump:'Space',use:'KeyE',fire:'KeyF'};
      for (const k of previous) if (!actions.includes(k)) await page.keyboard.up(keys[k]);
      for (const k of actions) if (!previous.includes(k)) await page.keyboard.down(keys[k]);
      previous = actions;
    }
    await firstRooms(page, {hold, advance:frame, click:selector => page.click(selector), v4:true});
    assert.deepEqual(errors,[]);
    console.log('PASS V4 17/36, title, settings, tutorial, lock switch, double jump, cleave, locked door, manual save, reload, pause, two drafts and retry');
  } finally {
    child?.stdin.end();
    await page.close();
  }
}

(async () => {
  const browser = await chromium.launch({executablePath:process.env.CHROMIUM || undefined});
  try {
    await testRound3(browser);
    await testLedger(browser);
    for (const device of ['keys','touch','pad']) {
      await testRound2(browser,device);
      await testRound2(browser,device,true);
    }
    for (const touch of [false, true]) {
      await test(browser, touch);
      await testSlice(browser, touch);
      await testCampaign(browser, touch);
    }
  }
  finally { await browser.close(); }
})().catch(error => { console.error(error); process.exitCode = 1; });
