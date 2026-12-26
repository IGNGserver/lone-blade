'use strict';
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const {spawnSync} = require('node:child_process');

async function fixture(page) {
  await page.setContent(`<canvas id="game" width="640" height="360"></canvas>
    <div id="stick"><i></i></div><button data-action="jump">jump</button>
    <button data-action="slide">slide</button><button data-action="fire">fire</button>`);
  const plugin = fs.readFileSync(path.resolve(__dirname, '../../Unity/Assets/Plugins/WebGL/Watch.jslib'), 'utf8');
  await page.addScriptTag({content:`
    const LibraryManager = {library:{}}, mergeInto = Object.assign;
    const HEAPF32 = new Float32Array(19), HEAP32 = new Int32Array(38), HEAPU8 = new Uint8Array(2048);
    ${plugin}
    const api = LibraryManager.library, noop = () => {};
    let devices = [], polls = 0, menu = false, presented, metadata;
    function createWatchHud(clear) {
      return {ready:true, get inMenu() { return menu; }, hint:noop, enableTouch:noop, forgetPad:noop,
        hudV3() { throw Error('called old presenter'); },
        hudV4(slots, sync) {
          if (!slots) { presented = null; return; }
          const next = slots[1] !== 1 && slots[1] !== 2 || !!(slots[2] & 1);
          if (menu !== next) clear();
          menu = next;
          presented = [Array.from(slots), sync];
        }, meta(text) { metadata = JSON.parse(text); }};
    }
    Object.defineProperty(navigator, 'getGamepads', {value() { ++polls; return devices; }});
    function pad(buttons, axes) {
      devices = [{index:0,connected:true,mapping:'standard',axes,
        buttons:Array.from({length:16}, (_,i) => ({pressed:buttons.includes(i)}))}];
    }
    function sample() {
      HEAPF32.fill(-77);
      const before = polls;
      if (!api.WatchReadV4(4) || HEAPF32[0] !== -77 || HEAPF32[18] !== -77 || polls - before > 1)
        throw Error('read failed, buffer overrun or repeated poll');
      return Array.from(HEAPF32.slice(1,18));
    }
    function show(fields) {
      HEAP32.fill(0);
      HEAP32.set(Object.assign(Array(36).fill(0), {0:4,1:1}, fields), 1);
      return api.WatchHudV4(4,36);
    }
    function meta(data) {
      const bytes = new TextEncoder().encode(JSON.stringify(data));
      HEAPU8.set(bytes,4);
      return api.WatchMetaV4(4,bytes.length);
    }
  `});
  await page.addScriptTag({path:path.resolve(__dirname, '../../Web/watch.js')});
  assert.deepEqual(await page.evaluate(() =>
    [watch.version, watch.inputCount, watch.hudCount, typeof watch.readLegacy, polls]), [4,17,36,'undefined',0]);
}

function replay(packets) {
  const proc = spawnSync('dotnet',['run','--project',path.join(__dirname,'InputTests.csproj'),'--','--web-v4'],
    {input:JSON.stringify(packets), encoding:'utf8'});
  assert.equal(proc.status,0,proc.stderr || proc.stdout);
  const ticks = proc.stdout.trim().split('\n').slice(-packets.length).map(line => JSON.parse(line));
  assert.deepEqual(ticks.map(t => [t.X,t.Y,t.FireHeld,t.TargetNavX,t.TargetNavY]), [
    [-1,0,true,1,-1], [-1,0,true,0,0], [-1,0,true,0,1], [0,0,false,0,0]
  ]);
  console.log('PASS Chromium -> V4 heap -> .NET latch, simultaneous movement, fire and directional edges');
}

async function actions(page) {
  const keys = page.keyboard;
  const read = async (fields = {}) => {
    const packet = await page.evaluate(() => sample());
    assert.deepEqual(packet,Object.assign(Array(17).fill(0),fields));
    return packet;
  };
  const showHud = async fields => assert.equal(await page.evaluate(f => show(f),fields),1);
  const gamepad = (buttons = [], axes = []) => page.evaluate(([b,a]) => pad(b,a),[buttons,axes]);
  for (const [code,slot,sign] of [['Left',15,-1],['Right',15,1],['Up',16,-1],['Down',16,1]]) {
    await keys.press('Arrow' + code);
    await read({[slot]:sign});
    await read();
  }
  const trace = [];
  for (const code of ['KeyA','KeyF','ArrowRight','ArrowUp']) await keys.down(code);
  trace.push(await read({0:-1,5:1,15:1,16:-1}));
  await keys.down('ArrowRight');
  trace.push(await read({0:-1,5:1}));
  await keys.press('ArrowDown');
  trace.push(await read({0:-1,5:1,16:1}));
  for (const code of ['KeyA','KeyF','ArrowRight','ArrowUp']) await keys.up(code);
  trace.push(await read());
  if (process.argv.includes('--with-core')) replay(trace);

  await keys.down('KeyW');
  await keys.down('Space');
  await keys.press('ArrowDown');
  await read({1:-1,13:1,14:1,16:1});
  await read({1:-1,14:1});
  await keys.up('KeyW');
  await keys.up('Space');
  await gamepad([7,12,14],[1,0,.5,0]);
  await read({0:1,2:.5,5:1,15:-1,16:-1});
  await read({0:1,2:.5,5:1});
  await gamepad([13,15]);
  await read({15:1,16:1});
  await showHud({1:7});
  await read(); // Held pad cannot navigate across an overlay transition.
  await gamepad();
  await read();
  for (const button of [12,13,14,15]) {
    await gamepad([button]);
    await read({11:button % 2 ? 1 : -1});
    await read();
  }
  await gamepad([],[0,-1]);
  await read({1:-1,11:-1});
  await gamepad([1]);
  await read({8:1});
  await gamepad();
  await read();
  for (const phase of [0,3,6,7,8]) {
    await showHud({1:phase});
    for (const [code,d] of [['ArrowLeft',-1],['ArrowRight',1],['ArrowUp',-1],['ArrowDown',1],
      ['KeyW',-1],['KeyS',1],['KeyA',-1],['KeyD',1]]) {
      await keys.press(code);
      await read({11:d});
    }
  }
  await keys.press('Space');
  await read({6:1});
  await showHud({2:1});
  await keys.down('ArrowUp');
  await read({11:-1});
  await showHud({1:2});
  await read();
  await keys.up('ArrowUp');
  await keys.down('ArrowLeft');
  await page.evaluate(() => window.dispatchEvent(new Event('blur')));
  await read({9:1});
  await page.evaluate(() => window.dispatchEvent(new Event('focus')));
  await keys.down('ArrowLeft');
  await read();
  await keys.up('ArrowLeft');
  await read();
  await keys.press('ArrowLeft');
  await read({15:-1});
  await page.locator('[data-action="fire"]').tap();
  await read({5:1});
}

async function protocol(page) {
  const info = {rev:4, version:4, lang:'zh', hasSave:true, tutorialStep:2, saveSlots:[{slotId:0,occupied:true}]};
  const slots = Object.assign(Array(36).fill(0),{0:4,1:8,25:7,32:0x30014,33:0x10004,34:7,35:31});
  assert.deepEqual(await page.evaluate(([data,hud]) =>
    [meta(data),show(hud),metadata,presented[0]], [info,slots]),[1,1,info,slots]);
  for (const bad of [{0:3},{1:9},{25:8},{32:0x40000},{32:0x10000},{33:0x20000},{34:8},{35:32},{35:-1}]) {
    assert.deepEqual(await page.evaluate(fields => {
      const rejected = show(fields), fault = api.WatchReadV4(4);
      return [rejected,fault,api.WatchReadV4(4),show({}),presented[1]];
    },bad),[0,0,1,1,true]);
  }
  assert.deepEqual(await page.evaluate(data => [
    meta({rev:7,version:3}),api.WatchReadV4(4),meta(data),show({}),presented[1]
  ],info),[0,0,1,1,true]);
}

module.exports = async browser => {
  const page = await browser.newPage({hasTouch:true});
  const errors = [];
  page.on('pageerror',error => errors.push(error.message));
  try {
    await fixture(page);
    await actions(page);
    await protocol(page);
    assert.deepEqual(errors,[]);
    console.log('PASS V4 keyboard, D-pad, touch, overlays, focus, HUD masks, metadata and recovery');
  } finally { await page.close(); }
};
