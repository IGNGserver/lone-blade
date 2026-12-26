'use strict';
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const {spawnSync} = require('node:child_process');
const root = path.resolve(__dirname, '../..');
const source = name => fs.readFileSync(path.join(root,name), 'utf8');
const hud = require('../contracts/fixtures/v3/hud-zh.json');
const neutral = Array(15).fill(0);
const frame = changes => Object.assign([...neutral], changes);

async function fixture(page) {
  // Independent controls exercise missing bindings and malformed packets.
  await page.setContent(`<style>button, #stick {width:75px;height:75px;display:inline-block;touch-action:none}</style>
    <canvas id="game" width="640" height="360"></canvas><br>
    <div id="stick" data-action="move"><i></i></div>
    ${['jump','slide','fire','use','pause','roll'].map(a => '<button data-action="'+a+'">'+a+'</button>').join('')}
    <button data-pick="2">card</button><div id="mismatch" hidden></div><div id="menu"></div><div id="touch"></div>`);
  await page.addScriptTag({content:`
    const LibraryManager = {library:{}}, mergeInto = Object.assign;
    const HEAPF32 = new Float32Array(17), HEAP32 = new Int32Array(34), HEAPU8 = new Uint8Array(1024);
    ${source('Unity/Assets/Plugins/WebGL/Watch.jslib')}
    const api = LibraryManager.library;
    let devices = [], polls = 0, ready = true, status = null, synced = false, metadata = null;
    const noop = () => {};
    function createWatchHud(clear) {
      return {get ready() {return ready}, inMenu:false, enableTouch:noop, hint:noop, forgetPad:noop,
        hud() {throw Error('wrong HUD')},
        hudV3(slots, sync) {
          status = slots;
          synced = sync;
          ready = !!slots;
          document.getElementById('mismatch').hidden = ready;
        }, meta(text) {metadata = text}};
    }
    Object.defineProperty(navigator,'getGamepads',{value:() => { ++polls; return devices; }});
    function pad(buttons=[], axes=[0,0,0,0]) {
      devices = [{index:0, connected:true, mapping:'standard', axes,
        buttons:Array.from({length:16}, (_,i) => ({pressed:buttons.includes(i)}))}];
    }
    function sample() {
      HEAPF32.fill(-77);
      const n = polls;
      if (api.WatchReadV3(4) !== 1 || HEAPF32[0] !== -77 || HEAPF32[16] !== -77 || polls-n > 1)
        throw Error('V3 read failed, overran the output buffer or polled twice');
      return Array.from(HEAPF32.slice(1,16));
    }
    function show(slots) {
      HEAP32.set(slots,1);
      const result = api.WatchHudV3(4,slots.length);
      HEAP32.fill(-1);
      return result;
    }
    function meta(value) {
      const bytes = new TextEncoder().encode(JSON.stringify(value));
      HEAPU8.set(bytes,3);
      return api.WatchMetaV3(3,bytes.length);
    }
  `});
  const sampler = source('Web/watch.js');
  assert.equal(await page.evaluate(code => {
    const slide = document.querySelector('[data-action="slide"]');
    slide.dataset.action = 'roll';
    new Function(code)();
    slide.dataset.action = 'slide';
    return window.watch;
  },sampler),null,'cached DOM without slide must not advertise V3');
  await page.addScriptTag({content:sampler});
  const boot = source('Web/boot.js').replace('requiredBridge = 4;', 'requiredBridge = 3;');
  const handshake = await page.evaluate(script => {
    let loads = 0;
    const doc = {createElement:() => ({}), querySelector:id => document.querySelector(id),
      body:{appendChild:() => ++loads}};
    new Function('document',script)(doc);
    return [watch.version, watch.inputCount, watch.hudCount, typeof watch.readLegacy, loads, polls];
  },boot);
  assert.deepEqual(handshake,[3,15,32,'undefined',1,0]);
  assert.equal(await page.evaluate(data => meta(data),hud.Meta),1);
  for (const [index,row] of hud.Samples.entries()) {
    assert.deepEqual(await page.evaluate(slots => [show(slots), Array.from(status), synced,
      JSON.parse(metadata).rev],row.Slots),[1,row.Slots,index === 0,hud.Meta.rev]);
  }
}

async function actions(page) {
  const keys = page.keyboard, read = () => page.evaluate(() => sample());
  const check = async (changes={}, label) => assert.deepEqual(await read(),frame(changes),label);
  const setPad = (buttons,axes) => page.evaluate(([buttons,axes]) => pad(buttons,axes),[buttons,axes]);
  await keys.press('Space');
  await check({13:1},'tap');
  await check();
  await keys.down('Space');
  await keys.down('ShiftLeft');
  await keys.down('KeyF');
  await check({5:1,7:1,13:1,14:1});
  await keys.down('Space');
  await check({5:1,14:1},'repeat is not a new jump');
  await keys.up('ShiftLeft');
  await keys.up('Space');
  await keys.up('KeyF');
  for (const key of ['ShiftRight','KeyC']) {
    await keys.down(key);
    await check({7:1});
    await check();
    await keys.up(key);
  }
  await keys.down('KeyE');
  await page.locator('#game').click({position:{x:315,y:160}});
  await check({2:315,3:160,4:1,5:1,6:1,10:1});
  await keys.up('KeyE');
  await check();
  await setPad([0,1,7],[-1,0,1,0]);
  await check({0:-1,2:1,5:1,7:1,11:-1,13:1,14:1},'backpedal with right stick aim');
  await check({0:-1,2:1,5:1,14:1});
  await keys.press('Space');
  await check({13:1},'fresh keyboard edge owns the whole packet');
  await setPad([0,1,7],[-1,0,.98,0]);
  await check();
  await setPad([0,1,7],[-1,0,-.75,0]);
  await check({0:-1,2:-.75,5:1,14:1});
  await setPad([9]);
  await keys.press('KeyC');
  await check({8:1},'global pause');
  await setPad([2,5],[0,0,.2,0]);
  await check({5:1,6:1,10:1},'west + RB, right stick dead zone');
  await setPad([2]);
  await check({5:1},'release RB before disconnecting');
  await page.evaluate(() => {
    const event = new Event('gamepaddisconnected');
    event.gamepad = devices[0];
    dispatchEvent(event);
    pad([0,1,7]);
  });
  await check({},'old gamepad holds ignored');
  await setPad([1]);
  await check();
  await setPad([0]);
  await check();
  await setPad([]);
  await check();
  await setPad([0]);
  await check({13:1,14:1});
  await page.evaluate(() => dispatchEvent(new Event('blur')));
  await check({9:1});
  await check();
  await page.evaluate(() => dispatchEvent(new Event('focus')));
  await keys.down('ShiftRight');
  await check();
  await keys.press('Space');
  await check({},'slide is physically down during rearm');
  await keys.up('ShiftRight');
  await check();
  await setPad([1]);
  await check({},'non-neutral pad after focus');
  await setPad([]);
  await check();
  await setPad([1]);
  await check({7:1});
  await setPad([3]);
  await check({6:1,10:1});
  await page.evaluate(() => { devices = []; });
  await check({9:1},'disconnected use must not commit a release');
  await setPad([]);
  await check();
  await keys.down('KeyF');
  await keys.down('Space');
  await check({5:1,13:1,14:1});
  await page.evaluate(() => dispatchEvent(new Event('orientationchange')));
  await check({},'screen change clears keyboard and pointer holds');
  await keys.up('KeyF');
  await keys.up('Space');
}

async function contacts(page) {
  const cdp = await page.context().newCDPSession(page);
  const touch = (type,...touchPoints) => cdp.send('Input.dispatchTouchEvent',{type,touchPoints});
  const read = () => page.evaluate(() => sample());
  const pos = async (action,id) => {
    const b = await page.locator('[data-action="'+action+'"]').boundingBox();
    return {x:b.x+b.width/2,y:b.y+b.height/2,id};
  };
  const stick = await pos('move',1), fire = await pos('fire',2), jump = await pos('jump',3),
    slide = await pos('slide',4), use = await pos('use',5);
  await touch('touchStart',stick,fire);
  stick.x += 43;
  stick.y -= 43;
  await touch('touchMove',stick,fire);
  const diagonal = Math.fround(Math.SQRT1_2);
  const base = {0:diagonal,1:-diagonal,5:1};
  assert.deepEqual(await read(),frame({...base,11:1}));
  for (let i=0; i<10; i++) {
    await touch('touchStart',stick,fire,jump);
    assert.deepEqual(await read(),frame({...base,13:1,14:1}));
    await touch('touchStart',stick,fire,jump,slide);
    assert.deepEqual(await read(),frame({...base,7:1,14:1}));
    await touch('touchEnd',slide);
    assert.deepEqual(await read(),frame({...base,14:1}));
    await touch('touchEnd',jump);
    assert.deepEqual(await read(),frame(base));
  }
  await touch('touchStart',stick,fire,jump,slide);
  await touch('touchEnd',jump,slide);
  assert.deepEqual(await read(),frame({...base,7:1,13:1}),'both short taps while firing');
  await touch('touchCancel');
  assert.deepEqual(await read(),neutral);
  await touch('touchStart',jump);
  assert.deepEqual(await read(),frame({13:1,14:1}));
  const second = {...jump,id:6,x:jump.x+10};
  await touch('touchStart',jump,second);
  await touch('touchEnd',jump);
  assert.deepEqual(await read(),frame({14:1}),'second contact must not retrigger jump');
  await touch('touchCancel');
  await touch('touchStart',jump,slide,fire,use);
  await touch('touchCancel');
  assert.deepEqual(await read(),neutral,'cancel before read');
  await touch('touchStart',use);
  assert.deepEqual(await read(),frame({6:1,10:1}));
  await touch('touchCancel');
  assert.deepEqual(await read(),frame({9:1}),'cancel use must not commit an interaction');
  await touch('touchStart',jump,slide,fire);
  await page.evaluate(() => visualViewport.dispatchEvent(new Event('scroll')));
  assert.deepEqual(await read(),neutral);
  assert.equal(await page.locator('.down').count(),0);
  await touch('touchCancel');
  await page.locator('[data-action="roll"]').tap();
  assert.deepEqual(await read(),neutral,'V1/V2 action is not a V3 alias');
  await page.locator('[data-pick]').tap();
  assert.deepEqual(await read(),frame({12:2}));
  await cdp.detach();
}

async function reconnect(page) {
  const slots = hud.Samples[0].Slots;
  await page.keyboard.down('Space');
  await page.keyboard.down('KeyF');
  assert.equal(await page.evaluate(() => sample()[14]),1);
  for (const [i,v] of [[0,2],[8,-1],[10,-1],[20,7],[24,32],[25,7],[26,4],[30,64]]) {
    const bad = [...slots];
    bad[i] = v;
    assert.deepEqual(await page.evaluate(data => {
      const result = show(data);
      const before = polls;
      const code = api.WatchReadV3(4);
      return [result,code,polls-before,document.getElementById('mismatch').hidden];
    },bad),[0,0,0,false]);
    assert.deepEqual(await page.evaluate(() => sample()),neutral);
    assert.deepEqual(await page.evaluate(data => [show(data),synced,show(data),synced],slots),[1,true,1,false]);
  }
  await page.keyboard.up('Space');
  await page.keyboard.up('KeyF');
  assert.deepEqual(await page.evaluate(() => {
    HEAPU8[4] = 255;
    return [api.WatchMetaV3(4,1), api.WatchReadV3(4), sample()];
  }),[0,0,neutral]);
  assert.deepEqual(await page.evaluate(([data,slots]) => [meta(data),show(slots),synced], [hud.Meta,slots]),[1,1,true]);
  assert.equal(await page.evaluate(() => {
    const old = window.watch;
    window.watch = null;
    try { return api.WatchReadV3(4); }
    finally { window.watch = old; }
  }),0);
  await page.keyboard.press('KeyC');
  assert.deepEqual(await page.evaluate(() => sample()),neutral,'no old listener replay while absent');
  assert.deepEqual(await page.evaluate(([data,slots]) => [meta(data),show(slots),synced], [hud.Meta,slots]),[1,1,true]);
  await page.keyboard.press('Space');
  assert.deepEqual(await page.evaluate(() => sample()),frame({13:1}));
}

async function trace(page) {
  const batch = () => page.evaluate(() => Array.from({length:50},sample));
  const run = (packets,expected) => {
    const proc = spawnSync('dotnet',['run','--project',path.join(__dirname,'InputTests.csproj'),'--','--web'],
      {input:JSON.stringify(packets),encoding:'utf8'});
    assert.equal(proc.status,0,proc.stderr || proc.stdout);
    assert.deepEqual(JSON.parse(proc.stdout.trim().split('\n').at(-1)),{...expected,SupportId:1});
  };
  await page.keyboard.press('Space');
  await page.keyboard.press('KeyC');
  await page.keyboard.press('KeyF');
  run(await batch(),{launches:1, peak:4768, slides:0, fireTicks:1});
  await page.evaluate(() => pad([0]));
  run(await batch(),{launches:1, peak:13984, slides:0, fireTicks:0});
  await page.evaluate(() => pad());
  await page.locator('[data-action="slide"]').tap();
  run(await batch(),{launches:0, peak:0, slides:1, fireTicks:0});
  console.log('PASS Chromium -> V3 heap -> .NET latch -> M1, short/held jumps, simultaneous fire intent and touch slide');
}

module.exports = async browser => {
  const page = await browser.newPage({hasTouch:true,viewport:{width:960,height:680}});
  const errors = [];
  page.on('pageerror', e => errors.push(e.message));
  try {
    await fixture(page);
    await actions(page);
    await contacts(page);
    await reconnect(page);
    if (process.argv.includes('--with-core')) await trace(page);
    assert.deepEqual(errors,[]);
    console.log('PASS V3 handshake, HUD sync, keyboard, mouse, pad, multi-contact, blur and bridge recovery');
  } finally { await page.close(); }
};
