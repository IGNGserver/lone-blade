'use strict';
// Exercise the actual HUD factory, page and input script without a Unity build.
const assert = require('node:assert/strict');
const path = require('node:path');
const fs = require('node:fs');
const home = require('node:os').homedir();
const shared = path.join(home, '.build/westward-watch/unity-native-refactor');
process.env.PLAYWRIGHT_BROWSERS_PATH ||= path.join(shared, 'browsers');
const { chromium } = require(require.resolve('playwright', { paths: [shared, __dirname] }));
const root = path.resolve(__dirname, '../..');
const output = path.join(process.env.BUILD_SCRATCH_ROOT || path.join(home,'.build/westward-watch/gf-w2-ui'), 'screens');
const samples = require('../contracts/fixtures/hud-20-samples.json');

// Check actual hit testing in addition to bounding boxes. Tall menus can use
// empty bars. Play HUD stays inside the field and above the actors' lane.
async function checkLayout(page, touch, label) {
  const errors = await page.evaluate(touch => {
    const errors = [], box = e => e.getBoundingClientRect();
    const field = box(document.querySelector('#field'));
    const main = box(document.querySelector('main'));
    const overlaps = (a,b) => Math.min(a.right,b.right) - Math.max(a.left,b.left) > 1 &&
      Math.min(a.bottom,b.bottom) - Math.max(a.top,b.top) > 1;
    const visible = selector => [...document.querySelectorAll(selector)]
      .filter(el => box(el).width && !el.closest('[inert]'));
    const name = e => e.id || e.innerText.slice(0,8);
    const targets = visible('button, label, a, #stick');
    for (const el of targets) {
      const b = box(el), size = touch ? 88 : 44;
      if (Math.min(b.width,b.height) < size - .1) errors.push([name(el),'hit size', b.width,b.height]);
      for (const [dx,dy] of [[0,0],[1,0],[-1,0],[0,1],[0,-1]]) {
        const x = b.left + b.width/2 + dx*(size/2-1), y = b.top + b.height/2 + dy*(size/2-1);
        if (!el.contains(document.elementFromPoint(x,y))) errors.push([name(el),'blocked',dx,dy]);
      }
      if (el.closest('#touch') && overlaps(b,field)) errors.push([name(el),'covers field']);
    }
    const mission = visible('#objective,#detail,#boss span,#boss i,#counter');
    for (const [i,el] of mission.entries()) {
      for (const other of mission.slice(i+1)) {
        if (overlaps(box(el),box(other))) errors.push([name(el),'covers',name(other)]);
      }
    }
    const parts = targets.concat(visible(
      'h1,h2,#message,#record,#chapter,#hint,#pauseRoom,#pauseHint,#pauseGuide,#stats,#mission,#mobility,aside>div'));
    for (const [i,el] of parts.entries()) {
      const b = box(el);
      const bounds = el.closest('#touch,:is(.portrait,.compact) #menu,:is(.portrait,.compact) #paused') ? main : field;
      if (b.left < bounds.left-1 || b.top < bounds.top-1 || b.right > bounds.right+1 || b.bottom > bounds.bottom+1)
        errors.push([name(el),'clipped',b.x,b.y,b.width,b.height]);
      if (el.closest('header') && b.bottom > field.top + field.height * .59)
        errors.push([name(el),'covers actors']);
      if (el.scrollWidth > el.clientWidth+1 || el.scrollHeight > el.clientHeight+1)
        errors.push([name(el),'overflow',el.scrollWidth,el.clientWidth,el.scrollHeight,el.clientHeight]);
      for (const other of parts.slice(i+1)) {
        if (overlaps(b,box(other))) errors.push([name(el),'overlaps',name(other)]);
      }
    }
    return errors;
  }, touch);
  assert.deepEqual(errors, [], label + ' ' + JSON.stringify(errors));
}

async function checkFont(page, cdp, rootId) {
  const {execFileSync} = require('node:child_process');
  const chars = execFileSync('python3', [path.join(__dirname,'font-coverage.py'),'--chars'],
    {encoding:'utf8'}).trimEnd().split('\n').at(-1);
  await page.evaluate(async chars => {
    const probe = document.createElement('p');
    probe.id = 'font-probe';
    probe.style.cssText = 'position:absolute;opacity:0;white-space:pre;pointer-events:none';
    probe.textContent = chars;
    document.body.append(probe);
    await document.fonts.ready;
  }, chars);
  const {nodeId} = await cdp.send('DOM.querySelector', {nodeId:rootId, selector:'#font-probe'});
  const {fonts} = await cdp.send('CSS.getPlatformFontsForNode', {nodeId});
  assert.ok(fonts.length && fonts.every(f => f.isCustomFont && f.postScriptName === 'LXGWNeoZhiSong'), JSON.stringify(fonts));
  assert.ok(fonts.reduce((n,f) => n + f.glyphCount, 0) >= Array.from(chars).length);
  await page.evaluate(() => document.querySelector('#font-probe').remove());
  console.log('PASS', chars.length, 'non-ASCII characters, no font fallback', fonts);
}

async function run(browser, hasTouch) {
  const page = await browser.newPage({hasTouch, viewport: {width:1280, height:720}});
  const errors = [];
  page.on('pageerror', error => errors.push(error.message));
  // Request the V2 compatibility version of the same page and loader.
  await page.route('**/*', route => {
    const file = new URL(route.request().url()).pathname.slice(1);
    if (!file) return route.fulfill({contentType:'text/html', body:
      fs.readFileSync(path.join(root,'Web/index.html'),'utf8').replace('data-bridge="4"', 'data-bridge="2"')});
    if (file === 'boot.js') return route.fulfill({contentType:'text/javascript', body:
      fs.readFileSync(path.join(root,'Web/boot.js'),'utf8').replace('const requiredBridge = 4;', 'const requiredBridge = 2;')});
    if (file.startsWith('Build/')) return route.fulfill({contentType:'text/javascript', body:`
      window.createUnityInstance = async canvas => {
        canvas.style.background = 'url(street.png) center / cover';
        return {SendMessage(...args) { window.lastMessage = args; }};
      };`});
    const dir = file.endsWith('.png') ? 'assets/art' : file.endsWith('.ttf') ? 'assets/font' : 'Web';
    return route.fulfill({path:path.join(root, dir, file || 'index.html')});
  });
  const $ = selector => page.locator(selector);
  const show = data => page.evaluate(packet => {
    const heap = Int32Array.from(packet);
    window.watch.hud(heap);
    heap.fill(-1);
  }, data);
  const resize = async (width, height) => {
    await page.setViewportSize({width,height});
    await page.evaluate(() => new Promise(resolve => requestAnimationFrame(() => requestAnimationFrame(resolve))));
  };
  const capture = name => page.screenshot({path:path.join(output, name + '.png')});
  try {
    await page.goto('http://watch.test/');
    await page.waitForFunction(() => window.lastMessage);
    await page.evaluate(() => document.fonts.ready);
    assert.ok(await page.evaluate(() => [...document.fonts].some(f => f.family === 'Song' && f.status === 'loaded')));
    const cdp = await page.context().newCDPSession(page);
    await cdp.send('DOM.enable');
    await cdp.send('CSS.enable');
    const {root:documentNode} = await cdp.send('DOM.getDocument');
    const {nodeId} = await cdp.send('DOM.querySelector', {nodeId:documentNode.nodeId,selector:'h1'});
    const {fonts} = await cdp.send('CSS.getPlatformFontsForNode', {nodeId});
    assert.ok(fonts.some(f => f.isCustomFont && f.glyphCount >= 4) && fonts.every(f => f.isCustomFont),
      'Title must use the bundled font for every glyph');
    await checkFont(page, cdp, documentNode.nodeId);
    for (const [name, packet] of Object.entries(samples)) {
      await show(packet);
      const is = async selector => assert.ok(await $(selector).isVisible(), name + ' ' + selector);
      const has = async (selector, value) => assert.ok((await $(selector).innerText()).includes(value),name + ' ' + value);
      switch (name) {
        case 'Title':
          await has('h1','孤锋出关');
          await has('#go','出关');
          assert.match(await $('h1').evaluate(el => getComputedStyle(el).fontFamily), /^Song/);
          break;
        case 'Combat':
          await has('#objective','内城 2/4');
          await has('#detail','余敌 1');
          await has('#detail','锁定机关');
          await has('#counter','反击');
          await has('#hp','85 / 100');
          await has('#ammo','●●●●○');
          await has('#rollState','0.2');
          break;
        case 'ExitReady':
          await has('#detail','确认出门');
          assert.ok(await $('#counter').isHidden());
          break;
        case 'Draft':
          assert.deepEqual(await $('#cards button').evaluateAll(nodes => nodes.map(n => n.dataset.pick)), ['1','2','3']);
          assert.deepEqual(await $('#cards b').allTextContents(), ['火力','铜铃','身法']);
          assert.equal(await $('#cards [aria-pressed=true]').getAttribute('data-pick'), '2');
          break;
        case 'Won': await has('h1','破晓出关'); await has('#message','98'); await has('#chapter','关印 5'); break;
        case 'Lost': await has('h1','止步长街'); await has('#message','0/100'); break;
        case 'Loadout': await has('h1','整备'); await has('#chapter','三更'); await has('#cards','短铳'); break;
        case 'Paused':
          await is('#paused');
          await is('header');
          assert.ok(await $('header').evaluate(el => el.inert));
          await is('#resume');
          break;
        case 'Boss':
          await has('#boss','825 / 1650');
          assert.equal(await $('#boss i').evaluate(el => el.style.width), '50%');
          await has('#ammo','装填');
          assert.ok(await $('#paused').isHidden());
          break;
      }
      if (!hasTouch) await capture(name);
    }

    await show(Object.assign([...samples.Combat], {2:0, 7:1, 11:0}));
    assert.ok(await $('#counter').isHidden());
    assert.ok(await $('#boss').isHidden());
    await show(samples.Title);
    await page.evaluate(() => {
      window.changes = [];
      window.addEventListener('watch:settings', event => changes.push(event.detail));
      document.body.append(new Audio());
      watch.meta('{"rev":1,"settings":{"mute":false,"noShake":false,"reducedFlash":false}}');
    });
    for (const key of ['mute','reducedFlash','noShake']) await $('input[name=' + key + ']').check();
    assert.deepEqual(await page.evaluate(() => [changes.length, changes.at(-1), document.querySelector('audio').muted]),
      [3, {mute:true,reducedFlash:true,noShake:true}, true]);
    assert.ok(await page.evaluate(() => document.body.matches('.reduced-flash.no-shake.muted')));
    await page.reload();
    await page.waitForFunction(() => window.lastMessage);
    assert.deepEqual(await page.evaluate(() => [window.lastMessage,gufengProfile.read().settings,
      document.body.matches('.reduced-flash.no-shake.muted')]),
      [['GameController','SetMuted',1],{mute:true,reducedFlash:true,noShake:true},true]);
    await show(samples.Draft);
    await page.evaluate(() => watch.meta('{"rev":2,"ranks":[0,1,0,0]}'));
    assert.match(await $('[data-pick="1"]').innerText(),/12 → 14/);
    const mutations = await page.evaluate(packet => {
      const observer = new MutationObserver(() => {});
      observer.observe(document.querySelector('main'), {subtree:true, childList:true, characterData:true, attributes:true});
      const parse = JSON.parse, stringify = JSON.stringify;
      JSON.parse = JSON.stringify = () => { throw Error('per-frame JSON'); };
      try {
        for (let i=0; i<120; ++i) watch.hud(packet);
        return observer.takeRecords().length;
      } finally { JSON.parse = parse; JSON.stringify = stringify; }
    }, samples.Draft);
    assert.equal(mutations,0);
    // A changed packet updates existing buttons, including after the heap was overwritten.
    const first = await $('[data-pick="1"]').elementHandle();
    await show(Object.assign([...samples.Draft], {14:0}));
    assert.equal(await first.getAttribute('aria-pressed'),'true');
    assert.ok(await first.evaluate(el => el.isConnected));
    // Run V2 menu edges through the real M4 consumer. Held/repeated commands must
    // not combine Use with Pick or carry into another selection.
    const read = () => page.evaluate(() => watch.read());
    const cursor = () => page.evaluate(() => document.activeElement.dataset.pick);
    await show(samples.Title);
    await $('input[name=mute]').focus();
    const mute = await $('input[name=mute]').isChecked();
    await page.keyboard.down('Enter');
    await page.keyboard.down('Enter');
    await page.keyboard.up('Enter');
    assert.equal(await $('input[name=mute]').isChecked(), !mute);
    assert.equal((await read())[6], 0);
    await show(samples.Draft);
    assert.equal(await cursor(), '2');
    await page.keyboard.down('ArrowRight');
    assert.equal((await read())[11], 1);
    assert.equal((await read())[11], 0);
    await page.keyboard.up('ArrowRight');
    await show(Object.assign([...samples.Draft], {14:2}));
    assert.equal(await cursor(), '3');
    await page.keyboard.down('Enter');
    await page.keyboard.down('Enter');
    const confirm = await read();
    assert.deepEqual([confirm[6],confirm[12]], [1,0]);
    assert.equal((await read())[6], 0);
    await page.keyboard.up('Enter');
    await page.keyboard.press('Shift+Tab');
    assert.equal(await cursor(), '2');
    await page.keyboard.press('Enter');
    const direct = await read();
    assert.deepEqual([direct[6],direct[12]], [0,2]);
    assert.equal((await read())[12], 0);
    await page.evaluate(() => {
      window.pad = {connected:true, mapping:'standard', index:0, axes:[0,0,0,0],
        buttons:Array.from({length:16}, () => ({pressed:false}))};
      Object.defineProperty(navigator,'getGamepads',{value:() => [window.pad]});
    });
    await read();
    await page.evaluate(() => { window.pad.buttons[14].pressed = true; });
    assert.equal((await read())[11], -1);
    assert.equal((await read())[11], 0);
    await show(samples.Draft);
    assert.equal(await cursor(), '2');
    await page.evaluate(() => {
      window.pad.buttons[14].pressed = false;
      window.pad.buttons[3].pressed = true;
    });
    assert.equal((await read())[6], 1);
    assert.equal((await read())[6], 0);
    await page.evaluate(() => { window.pad.buttons[3].pressed = false; });
    await read();

    const meta = value => page.evaluate(value => watch.meta(JSON.stringify(value)), value);
    await meta({rev:3, ranks:[1,2,2,1], unlocked:[9,2], weapon:2, best:[4200,0,0],
      bestRoom:12, cause:3, result:{counters:8, timeTicks:4261, seals:3},
      relics:[5], settings:{mute:false,noShake:false,reducedFlash:false}});
    const names = '体魄 火力 机簧 身法 铜铃 快带 火楔 护心镜 回响弹 行靴 药包 弹袋 护符'.split(' ');
    const route = '封街 巷口 灯市 闭坊 点兵 操场 鼓巷 夜鼓 瓮城 箭楼 闸前 西门'.split(' ');
    for (const [i, room] of route.entries()) {
      await show(Object.assign([...samples.Combat], {7:i+1}));
      assert.ok((await $('#objective').innerText()).includes(room));
    }
    const draft = i => Object.assign([...samples.Draft],
      {4:115, 7:11, 15:i, 16:i%13+1, 17:(i+1)%13+1});
    for (let id=1; id<=13; id++) {
      await show(draft(id));
      assert.equal(await $('#cards b').first().innerText(), names[id-1]);
      const effect = await $('#cards span').first().innerText();
      assert.ok(effect.length > 0);
      if (id <= 4) assert.ok(effect.includes(['115 → 130','14 → 16','15 → 13','72 → 63'][id-1]));
    }
    await show(samples.Loadout);
    assert.deepEqual(await $('#cards small').allTextContents(), ['已入牌池','3 关印','已装备']);
    await show(samples.Lost);
    assert.match(await $('#message').innerText(), /破阵.*\n.*反击 8.*1:11/);
    assert.match(await $('#record').innerText(), /关印 \+3.*12.*1:10/);
    await show(Object.assign([...samples.Lost], {14:0}));
    await $('#alternate').click();
    assert.equal((await read())[12], 2);
    assert.equal((await read())[12], 0);
    const danger = Object.assign([...samples.Boss], {2:12, 11:66, 9:111, 18:12});
    await show(danger);
    assert.equal(await $('#seals').getAttribute('data-gain'), '+12');
    assert.equal(await $('#counter i').evaluate(e => e.style.width), '100%');
    const animations = () => page.evaluate(() => [
      getComputedStyle(document.querySelector('#detail'),'::before').animationName,
      getComputedStyle(document.querySelector('#counter')).animationName,
      getComputedStyle(document.querySelector('#seals'),'::before').animationName
    ]);
    assert.deepEqual(await animations(), ['close-teeth','enter-gold','turn']);
    await meta({rev:4,settings:{noShake:true}});
    assert.deepEqual(await animations(), ['close-teeth','none','none']);
    await meta({rev:5,settings:{noShake:false,reducedFlash:true}});
    assert.deepEqual(await animations(), ['none','none','none']);
    await meta({rev:6, clearedTier:1, best:[4200,0,0], cause:6, bestRoom:12, result:{counters:18,timeTicks:46800,seals:2}});
    await show(samples.Draft);
    await page.evaluate(() => {
      window.picks = [];
      addEventListener('pointerdown', e => {
        const card = e.target.closest('[data-pick]');
        if (card) picks.push(card.dataset.pick);
      });
    });
    const viewports = [
      [640,360],[1024,768],[932,430],[812,375],[360,640],[768,1024],[1280,720],[1190,710],
      [480,320],[667,375],[1600,720],[1366,768],[568,320],[390,844],[320,568],[844,390]
    ];
    for (const [w,h] of viewports) {
      await resize(w,h);
      await show(samples.Draft);
      const field = await $('#field').boundingBox();
      const scale = Math.min(w/640,h/360);
      assert.ok(Math.abs(field.width - (scale >= 1 ? Math.floor(scale) : scale)*640) < .1);
      assert.ok(Math.abs(field.width*9/16 - field.height) < .1);
      assert.ok(Math.abs(field.x*2 + field.width - w) < .1 && Math.abs(field.y*2 + field.height - h) < .1);
      await page.evaluate(() => { picks.length = 0; });
      const hit = (x,y) => hasTouch ? page.touchscreen.tap(x,y) : page.mouse.click(x,y);
      if (field.x > 1 || field.y > 1) await hit(1,1);
      for (const card of await $('#cards button').all()) {
        const box = await card.boundingBox();
        assert.ok(box.width >= 44 && box.height >= 44 && box.y >= field.y && box.y + box.height <= field.y + field.height);
        await hit(box.x + box.width/2, box.y + box.height/2);
        assert.equal((await read())[12], Number(await card.getAttribute('data-pick')));
        assert.equal((await read())[12], 0);
      }
      assert.deepEqual(await page.evaluate(() => picks), ['1','2','3']);
      for (const data of [draft(1),draft(4),draft(7),draft(10),draft(13),danger,
          Object.assign([...samples.Lost], {14:1}), Object.assign([...samples.Title], {14:0})]) {
        await show(data);
        await checkLayout(page, hasTouch, w + ' ' + data.join(','));
      }
      for (const name of Object.keys(samples)) {
        await show(samples[name]);
        if (name === 'Loadout') assert.ok(await $('#chapter').isVisible(), 'missing balance');
        await checkLayout(page,hasTouch,name + ' ' + w + ' touch=' + hasTouch);
        if (hasTouch && (w === 320 || w === 568)) await capture(w + '-' + name);
      }
      if (!hasTouch && (field.x > 1 || field.y > 1)) {
        await hit(1,1);
        assert.equal(await page.evaluate(() => watch.read()[5]),0);
        await hit(w/2,h/2);
        assert.deepEqual(await page.evaluate(() => watch.read().slice(2,6).map(Math.round)), [320,180,1,1]);
      }
    }
    await show(Object.assign([...samples.ExitReady], {2:0}));
    assert.match(await $('#detail').innerText(),/走向右侧/);
    await show(Object.assign([...samples.Draft], {2:1}));
    assert.ok(await $('#menu').evaluate(el => el.inert) && await $('#paused').isVisible());
    assert.equal(await page.evaluate(() => document.activeElement.id), 'resume');
    await page.keyboard.press('Tab');
    assert.equal(await page.evaluate(() => document.activeElement.name), 'mute');
    await page.keyboard.press('Space');
    assert.deepEqual((await read()).slice(6,9), [0,0,0]);
    await show(Object.assign([...samples.Title], {0:3}));
    assert.ok(await $('#mismatch').isVisible());
    await show(samples.Combat);
    await show([2,1]);
    assert.ok(await $('#mismatch').isVisible());
    assert.ok(await $('#touch').isHidden());
    await show(samples.Title);
    assert.ok(await $('#mismatch').isHidden());
    assert.deepEqual(errors,[]);
    console.log('PASS', hasTouch ? 'touch' : 'mouse', viewports.length, 'viewports, 9 packets, 13 rewards, 12 rooms, picks, settings, heap reuse, idle DOM');
  } finally { await page.close(); }
}

(async () => {
  fs.mkdirSync(output, {recursive:true});
  const browser = await chromium.launch({executablePath:process.env.CHROMIUM || undefined});
  try { await run(browser,false); await run(browser,true); }
  finally { await browser.close(); }
})().catch(error => { console.error(error); process.exitCode = 1; });
