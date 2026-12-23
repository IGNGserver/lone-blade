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
const boot = `
  const LibraryManager = {library:{}}, mergeInto = Object.assign, HEAPF32 = new Float32Array(16);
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
  window.showCampaign = ({slots,meta,save}) => {
    showSlice(slots);
    if (meta) {
      HEAPU8.set(bytes(meta), 8);
      LibraryManager.library.WatchMetaV2(8, lengthBytesUTF8(meta));
    }
    if (save) {
      stringToUTF8(JSON.stringify(save), 8, HEAPU8.length-8);
      LibraryManager.library.WatchSaveProfile(8);
    }
  };
  window.hostAvailable = () => LibraryManager.library.WatchRead(8);
  window.read = () => {
    if (!window.hostAvailable()) throw Error('Host input unavailable');
    return Array.from(HEAPF32.slice(2,12));
  };
  window.show = data => LibraryManager.library.WatchHud(...data);
  const HEAP32 = new Int32Array(32);
  window.readSlice = () => {
    if (!LibraryManager.library.WatchReadV2(8)) throw Error('V2 host unavailable');
    return Array.from(HEAPF32.slice(2,15));
  };
  window.showSlice = data => {
    HEAP32.set(data, 3);
    LibraryManager.library.WatchHudV2(12, 20);
    HEAP32.fill(-1);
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
    await page.goto(url);
    await page.waitForFunction(() => window.fixtureReady);
    assert.equal((await step())[0], 0);
    const credits = await page.request.get(url + 'credits.html');
    assert.ok(credits.ok());
    for (const [,name] of (await credits.text()).matchAll(/href="([^"]+)"/g)) {
      if (!name.startsWith('https:')) assert.ok((await page.request.get(url + name)).ok(),name);
    }
    await page.evaluate(() => document.fonts.ready);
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
    await page.goto(url);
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
    await page.goto(url);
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

(async () => {
  const browser = await chromium.launch({executablePath:process.env.CHROMIUM || undefined});
  try {
    for (const touch of [false, true]) {
      await test(browser, touch);
      await testSlice(browser, touch);
      await testCampaign(browser, touch);
    }
  }
  finally { await browser.close(); }
})().catch(error => { console.error(error); process.exitCode = 1; });
