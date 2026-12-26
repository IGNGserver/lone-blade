'use strict';
// Run the actual HTML, presenter, input host, loader handshake and jslib. Only
// the Unity loader and Emscripten memory are doubles.
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const home = require('node:os').homedir();
const shared = path.join(home, '.build/westward-watch/unity-native-refactor');
process.env.PLAYWRIGHT_BROWSERS_PATH ||= path.join(shared, 'browsers');
const {chromium} = require(require.resolve('playwright', {paths:[shared,__dirname]}));
const root = path.resolve(__dirname, '../..');
const output = path.join(process.env.BUILD_SCRATCH_ROOT || path.join(home,'.build/lone-blade/gf-round2-m7m8'), 'screens');
const frames = path.join(path.dirname(output),'frames');
const source = name => fs.readFileSync(path.join(root,name), 'utf8');
const {Meta,Samples} = require('../contracts/fixtures/v3/hud-zh.json');
const old = require('../contracts/fixtures/hud-20-samples.json');
const combat = changes => Object.assign([...Samples[0].Slots], changes);
const menu = name => Object.assign([...old[name], ...Array(12).fill(0)], {0:3,31:2});
const boss = combat({2:12,7:12,9:123,10:81,11:48,12:821,13:1650,20:6,21:0,22:1,27:128});
const sizes = [[320,568],[360,640],[390,844],[414,896],[430,932],[480,320],[568,320],[640,360],
  [667,375],[812,375],[844,390],[932,430],[768,1024],[1024,768],[1190,710],[1280,720],
  [1366,768],[1600,720],[1920,1080],[720,1280],[915,412],[854,480],[896,414],[393,852],
  [375,812],[1280,800],[1024,600],[1440,900]];
async function layout(page, label) {
  const issues = await page.evaluate(() => {
    const issues = [], $ = s => document.querySelector(s), box = e => e.getBoundingClientRect();
    const visible = s => [...document.querySelectorAll(s)].filter(e => e.offsetWidth && !e.closest('[inert]'));
    const field = box($('#field')), main = box($('main'));
    const name = e => e.id || e.innerText.slice(0,12);
    const overlaps = (a,b) => Math.min(a.right,b.right) - Math.max(a.left,b.left) > 1 &&
      Math.min(a.bottom,b.bottom) - Math.max(a.top,b.top) > 1;
    const inside = (a,b) => a.left >= b.left-1 && a.top >= b.top-1 && a.right <= b.right+1 && a.bottom <= b.bottom+1;
    if (!inside(field,main) || Math.abs(field.width*9/16-field.height) > .1) issues.push('field');
    const buttons = visible('button,label,a,#stick');
    for (const e of buttons) {
      const r = box(e), control = e.closest('#touch');
      if (Math.min(r.width,r.height) < (control ? 48 : 44)-.1) issues.push([name(e),'too small']);
      if (control && overlaps(r,field)) issues.push([name(e),'covers playfield']);
      for (const [x,y] of [[0,0],[0,.43],[0,-.43],[.43,0],[-.43,0]]) {
        if (!e.contains(document.elementFromPoint(r.left+r.width*(.5+x),r.top+r.height*(.5+y))))
          issues.push([name(e),'blocked',x,y]);
      }
    }
    const parts = buttons.concat(visible('h1,h2,#message,#record,#chapter,#hint,#pauseRoom,#pauseHint,#pauseGuide,' +
      '#stats,#route,#objective,#detail,#boss span,#boss i,#counter,#hit,#mobility,aside>div'));
    for (const [i,e] of parts.entries()) {
      const r = box(e);
      if (!inside(r,main)) issues.push([name(e),'outside safe area']);
      if (e.closest('header')) {
        if ($('main').classList.contains('above')) {
          if (r.bottom > field.top) issues.push([name(e),'over portrait playfield']);
        } else if (!inside(r,field) || r.bottom > field.top + field.height*.39)
          issues.push([name(e),'actor lane']);
      }
      if (e.clientWidth && (e.scrollWidth > e.clientWidth+1 || e.scrollHeight > e.clientHeight+1))
        issues.push([name(e),'overflow', e.scrollWidth,e.clientWidth,e.scrollHeight,e.clientHeight]);
      for (const other of parts.slice(i+1)) {
        const b = box(other);
        if (overlaps(r,b)) issues.push([name(e),'covers',name(other)]);
        if (e.closest('#touch') && other.closest('#touch') &&
            Math.max(r.left-b.right,b.left-r.right,r.top-b.bottom,b.top-r.bottom)<7.9)
          issues.push([name(e),'gap',name(other)]);
      }
    }
    return issues;
  });
  assert.deepEqual(issues,[],label + ' ' + JSON.stringify(issues));
}

// These are sampled frames from the real C# campaign, not hand-assembled slots.
async function replay(page, file) {
  const rows = fs.readFileSync(file,'utf8').trim().split(/\r?\n/).map(line => JSON.parse(line));
  const result = await page.evaluate(rows => {
    const $ = id => document.getElementById(id);
    const rooms = new Set(), exits = new Set(), actions = new Set(), alerts = new Set(), phases = new Set();
    let revision, live = new Set(), draft = new Set();
    for (const {slots:s,meta:m} of rows) {
      if (revision !== m.rev && sendMeta(m) !== 1) throw Error('rejected meta ' + m.rev);
      revision = m.rev;
      if (send(s) !== 1 || !$('mismatch').hidden) throw Error('rejected frame ' + revision);
      if (s[1] === 3) draft.add(s[7]);
      if (s[1] === 1 || s[1] === 2) {
        rooms.add(s[7]);
        const title = $('objective').textContent;
        if (s[1] === 2) {
          exits.add(s[7]);
          if (s[8] > 0) live.add(s[7]);
          if (title !== (s[25]===5?'出门':'目标完成')) throw Error('gate progress ' + title);
        } else {
          if (s[20] === 1 && title !== '守住城门 ' + Math.max(1,Math.ceil(s[23]/60)) + ' 秒') throw Error(title);
          if ([2,3,4].includes(s[20]) && !title.endsWith(s[21]+'/'+s[22])) throw Error(title);
          if (s[20] === 5 && (s[24]&2) && title !== '捡起钥匙') throw Error(title);
          if (m.bossPhase) {
            const phase = m.bossPhase === 1 ? '一阶段' : '二阶段';
            if (!$('boss').textContent.includes(phase)) throw Error(phase);
            phases.add(phase);
          }
          alerts.add($('pressure').textContent);
          actions.add($('use').textContent);
        }
      }
      if (/undefined|NaN|[\u71e7\u9631]/.test(document.querySelector('main').textContent)) throw Error('bad label');
    }
    return [rooms.size,exits.size,live.size,draft.size,phases.size,[...alerts],[...actions],$('record').textContent];
  },rows);
  assert.deepEqual(result.slice(0,5),[12,12,11,11,2]);
  assert.deepEqual(result[5].sort(),['','喘气窗口','增援将至','换相休整'].sort());
  assert.ok(result[6].includes('点灯') && result[6].includes('装填'));
  assert.match(result[7],/本局关印 \+5/);
  console.log('PASS', rows.length, 'real C# frames through the JS bridge, 12 exits, 11 live, both phases, 5 seals');
}
async function composite(page) {
  const files = fs.readdirSync(frames).filter(f => f.endsWith('.hud')).sort();
  assert.ok(files.length >= 13 && files.includes('phase-two.hud'), 'missing campaign captures');
  await page.setViewportSize({width:844,height:390});
  await page.emulateMedia({reducedMotion:'reduce'});
  for (const file of files) {
    const data = JSON.parse(fs.readFileSync(path.join(frames,file),'utf8'));
    const url = fs.readFileSync(path.join(frames,file.replace('.hud','.png'))).toString('base64');
    const ok = await page.evaluate(async ({data,url}) => {
      const picture = new Image();
      picture.src = 'data:image/png;base64,'+url;
      await picture.decode();
      const canvas = document.querySelector('#game');
      canvas.getContext('2d').drawImage(picture,0,0);
      return sendMeta(data.meta) && send(data.slots);
    }, {data,url});
    assert.equal(ok,1);
    await layout(page,file);
    // Keep V2 Draft.png and Won.png intact on case-insensitive volumes.
    await page.locator('#field').screenshot({path:path.join(output,'v3-'+file.replace('.hud','.png'))});
  }
  console.log('PASS',files.length,'matching atlas and HUD samples with landscape safe insets');
}
async function run(browser,touch,en) {
  const page = await browser.newPage({hasTouch:touch,deviceScaleFactor:touch ? 1.25 : 1.5});
  const failures = [];
  page.on('pageerror', err => failures.push(err.message));
  await page.route('**/*', route => {
    const file = new URL(route.request().url()).pathname.slice(1);
    if (!file) return route.fulfill({contentType:'text/html',
      body:source('Web/index.html').replace('data-bridge="4"', 'data-bridge="3"')});
    if (file === 'boot.js') return route.fulfill({contentType:'text/javascript',
      body:source('Web/boot.js').replace('requiredBridge = 4;', 'requiredBridge = 3;')});
    if (file.startsWith('Build/')) return route.fulfill({contentType:'text/javascript',
      body:'window.createUnityInstance = async canvas => {canvas.style.background="url(gate.png) center / cover"; return {SendMessage(){window.loaded=true}}}'});
    const dir = file.endsWith('.png') ? 'assets/art' : file.endsWith('.ttf') ? 'assets/font' : 'Web';
    return route.fulfill({path:path.join(root,dir,file)});
  });
  const $ = id => page.locator('#'+id);
  const show = async slots => assert.equal(await page.evaluate(data => send(data),slots),1);
  const meta = async data => assert.equal(await page.evaluate(data => sendMeta(data),{...Meta,...data}),1);
  const text = id => $(id).innerText();
  try {
    await page.goto('http://watch.test/' + (en ? '?lang=en' : ''));
    await page.waitForFunction(() => window.loaded, null, {timeout:3000});
    await page.addScriptTag({content:`
      const LibraryManager = {library:{}}, mergeInto = Object.assign;
      const HEAPF32 = new Float32Array(17), HEAP32 = new Int32Array(34), HEAPU8 = new Uint8Array(4096);
      ${source('Unity/Assets/Plugins/WebGL/Watch.jslib')}
      const api = LibraryManager.library;
      function send(data) {
        HEAP32.set(data,1);
        const ok = api.WatchHudV3(4,data.length);
        HEAP32.fill(-1);
        return ok;
      }
      function sendMeta(data) {
        const bytes = new TextEncoder().encode(JSON.stringify(data));
        HEAPU8.set(bytes,1);
        return api.WatchMetaV3(1,bytes.length);
      }
      function read() {
        if (!api.WatchReadV3(4)) throw Error('Read failed');
        return [...HEAPF32.slice(1,16)];
      }
    `});
    await page.evaluate(() => document.fonts.ready);
    assert.deepEqual(await page.evaluate(() => [watch.version,watch.inputCount,watch.hudCount]),[3,15,32]);
    await meta({});
    for (const {Slots,Text} of Samples) {
      await show(Slots);
      if (!en) assert.equal(await text('objective'),Text);
    }
    await show(combat({7:1,20:4,21:0,25:3,30:0}));
    assert.equal(await $('use').textContent(),en?'Light':'点灯');
    if (!touch) {
      await page.keyboard.down('Space');
      await page.keyboard.down('Shift');
      await page.keyboard.down('f');
      const packet = await page.evaluate(() => read());
      assert.deepEqual([5,7,13,14].map(i => packet[i]),[1,1,1,1]);
      for (const key of ['f','Space','Shift']) await page.keyboard.up(key);
      await page.evaluate(() => read());
      await page.evaluate(() => {
        let pressed = false;
        Object.defineProperty(navigator,'getGamepads',{value:()=>[{index:0,connected:true,mapping:'standard',
          axes:[0,0,0,0],buttons:Array.from({length:16},(_,i)=>({pressed:pressed && i<2}))}]});
        read(); pressed = true;
        const s = read(); pressed = false; read();
        if (!s[7] || !s[13] || !s[14]) throw Error('controller mapping');
      });
      assert.ok(await $('pad').isVisible());
    } else {
      const cdp = await page.context().newCDPSession(page);
      const points = [];
      for (const id of ['stick','fire','jump','slide']) {
        const b = await $(id).boundingBox();
        points.push({x:b.x+b.width*(id === 'stick' ? .85 : .5),y:b.y+b.height/2,id:points.length+1});
      }
      await cdp.send('Input.dispatchTouchEvent',{type:'touchStart',touchPoints:points});
      const s = await page.evaluate(() => read());
      assert.ok(s[0]>0 && s[5] && s[7] && s[13] && s[14],String(s));
      await cdp.send('Input.dispatchTouchEvent',{type:'touchEnd',touchPoints:[]});
      assert.equal((await page.evaluate(() => read()))[14],0);
    }
    await show(combat({7:3,20:1,23:1,24:1}));
    assert.match(await text('objective'),en?/1s/:/1 秒/);
    await show(combat({7:8,20:5,24:2}));
    assert.equal(await text('objective'),en?'Pick up the key':'捡起钥匙');
    await show(combat({2:8,30:0,29:31}));
    await meta({rev:8,room:9,teach:3,pressure:1,mirrorSaved:8,wardSaved:5});
    assert.equal(await text('detail'),en?'Jump over logs':'跳过滚木');
    assert.equal(await text('pressure'),en?'Breather':'喘气窗口');
    const spent = combat({2:8,3:70,26:0,29:32,30:31});
    assert.equal(await page.evaluate(data => {
      send(data);
      return document.querySelectorAll('.pulse').length;
    },spent),6);
    assert.equal(await $('mirror').getAttribute('data-saved'),'-8');
    assert.equal(await $('ward').getAttribute('data-saved'),'-5');
    assert.equal(await text('hit'),en?'Counter hit':'金反击命中');
    await meta({rev:9,room:9,pressure:2});
    assert.equal(await text('pressure'),en?'Reinforcements':'增援将至');
    await show(combat({1:2,24:24,29:33,30:32}));
    assert.equal(await page.locator('#objective.pulse').count(),1);
    const packet = combat({1:2,24:24,29:33,30:32});
    assert.equal(await page.evaluate(data => {
      const observer = new MutationObserver(()=>{});
      observer.observe(document.querySelector('main'),{attributes:true,childList:true,subtree:true});
      for (let i=0;i<120;i++) send(data);
      return observer.takeRecords().length;
    },packet),0);
    assert.equal(await page.evaluate(() => send([3,1])),0);
    assert.ok(await $('mismatch').isVisible() && await $('touch').isHidden());
    await meta({rev:9,room:9,pressure:2});
    await show(packet);
    assert.equal(await page.locator('.pulse').count(),0);
    await show(combat({29:33,30:32,31:3}));
    assert.equal(await page.locator('.pulse').count(),0);
    await meta({rev:10,room:12,pressure:3,bossPhase:2,teach:1,settings:{reducedFlash:true}});
    await show(boss);
    assert.match(await text('boss'),en?/Phase 2/:/二阶段/);
    assert.equal(await page.locator('#detail').evaluate(e=>getComputedStyle(e,'::before').animationName),'none');
    for (const [w,h] of sizes) {
      await page.setViewportSize({width:w,height:h});
      await page.evaluate(() => new Promise(resolve=>requestAnimationFrame(()=>requestAnimationFrame(resolve))));
      for (const [i,s] of [boss,combat({7:1,20:4}),combat({1:2,24:24,25:5}),Object.assign([...boss],{2:13}),
          menu('Draft'),menu('Title'),menu('Loadout'),menu('Lost'),menu('Won')].entries()) {
        await show(s);
        await layout(page, [w,h,touch,en,i].join('/'));
      }
      if ([320,844,1280].includes(w) && touch && !en) {
        await show(boss);
        await page.screenshot({path:path.join(output,'round2-'+w+'.png')});
      }
    }
    await page.setViewportSize({width:844,height:390});
    await page.addStyleTag({content:'main{inset:10px 43px 18px 36px}'});
    await show(boss);
    await layout(page,'notch');
    if (touch && !en && process.env.HUD_TRACE) await replay(page,process.env.HUD_TRACE);
    if (touch && !en && process.env.WATCH_COMPOSITE) await composite(page);
    assert.deepEqual(failures,[]);
    console.log('PASS V3',touch?'touch':'keyboard + pad',en?'en':'zh',sizes.length,'viewports + safe area, heap, pulses, recovery');
  } finally { await page.close(); }
}
(async () => {
  if (path.resolve(output).startsWith(root+path.sep)) throw Error('Use external scratch');
  fs.mkdirSync(output,{recursive:true});
  const browser = await chromium.launch({executablePath:process.env.CHROMIUM || undefined});
  try { for (const en of [false,true]) for (const touch of [true,false]) await run(browser,touch,en); }
  finally { await browser.close(); }
})().catch(err=>{console.error(err); process.exitCode=1;});
