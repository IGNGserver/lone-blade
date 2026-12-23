'use strict';
// Own presentation only. watch.js routes data-action and data-pick to the input latch.
function createWatchHud(clear) {
  const $ = id => document.getElementById(id);
  const main = document.querySelector('main'), header = document.querySelector('header');
  const cards = [...document.querySelectorAll('#cards [data-pick]')];
  const options = [...document.querySelectorAll('#settings input')];
  const slots = new Int32Array(20), previousLegacy = new Int32Array(7);
  const TITLE = 0, COMBAT = 1, EXIT = 2, DRAFT = 3, WON = 4, LOST = 5, LOADOUT = 6;
  const PAUSED = 1, NEAR = 2, RELOAD = 4, LOCK = 8;
  const tiers = ['初更', '二更', '三更'];
  const districts = ['内城', '军营', '西门'];
  // Contract AttackKind order, including GunLine = 0. Missing cause stays blank.
  const causes = ['铳击','斧击','盾击','破阵','督将铳击','落火','火盆','火药桶'];
  let touch = navigator.maxTouchPoints > 0;
  let inMenu = true, ready = false, hintDevice = touch ? 'touch' : 'keys';
  let screen = '', metadata = {}, lastMeta = null;

  function text(node, value) {
    if (node.textContent !== value) node.textContent = value;
  }
  function show(node, visible) {
    if (node.hidden === !!visible) node.hidden = !visible;
  }
  function bar(node, hp, max) {
    const width = Math.max(0, Math.min(100, 100 * hp / Math.max(1, max))) + '%';
    if (node.style.width !== width) node.style.width = width;
  }

  // Match WatchViewport.Field; reserve the actual touch bounds before choosing a scale.
  function fit() {
    const box = main.getBoundingClientRect();
    const stacked = box.width < 1.32 * box.height;
    // On tall phones let menu panels use the empty bars. The game stays 16:9.
    main.classList.toggle('portrait', box.height >= 480 && box.width < 560);
    main.classList.toggle('compact', box.height < 480 && box.width < 560);
    $('field').style.setProperty('--panel', Math.min(580, box.height - 8) + 'px');
    main.classList.toggle('stacked', stacked);
    let margin = 0, top = 0, width = box.width;
    if (touch && !inMenu) {
      const buttons = $('actions').getBoundingClientRect();
      if (stacked) {
        margin = box.bottom - buttons.top + 8;
        top = 96;
      } else {
        const stick = $('stick').getBoundingClientRect();
        width -= 2 * (Math.max(stick.right - box.left, box.right - buttons.left) + 6);
      }
    }
    const scale = Math.max(0, Math.min(width / 640, (box.height - margin - top) / 360));
    $('field').style.marginTop = top + 'px';
    $('field').style.marginBottom = margin + 'px';
    $('field').style.width = 640 * (scale >= 1 ? Math.floor(scale) : scale) + 'px';
  }
  new ResizeObserver(fit).observe(main);
  function prompts() {
    show($('keys'), !inMenu && hintDevice === 'keys' && slots[7] <= 1);
    show($('pad'), !inMenu && hintDevice === 'pad' && slots[7] <= 1);
    text($('hint'), hintDevice === 'touch' ? (screen === '3' ? '轻触一张牌带走' : '轻触确认') :
      (screen === '3' || screen === '6' || (['4','5'].includes(screen) && slots[14] >= 0) ? '左右选择　·　' : '') +
      (hintDevice === 'pad' ? 'Y / RB 确认' : 'E / Enter 确认'));
  }
  function layout() {
    document.body.classList.toggle('touch', touch);
    const pauseParent = touch ? $('touch') : header;
    if ($('pause').parentNode !== pauseParent) pauseParent.append($('pause'));
    show($('touch'), touch && !inMenu);
    fit();
    prompts();
  }
  function hint(device) {
    if (device === hintDevice) return;
    hintDevice = device;
    prompts();
  }

  // Profile and Unity effects can subscribe without giving the HUD a second store.
  function settings() {
    return Object.fromEntries(options.map(input => [input.name, input.checked]));
  }
  function applySettings(value) {
    for (const input of options) {
      if (typeof value[input.name] === 'boolean') input.checked = value[input.name];
    }
    const state = settings();
    document.body.classList.toggle('reduced-flash', state.reducedFlash);
    document.body.classList.toggle('no-shake', state.noShake);
    document.body.classList.toggle('muted', state.mute);
    for (const media of document.querySelectorAll('audio,video')) media.muted = state.mute;
  }
  $('settings').addEventListener('change', () => {
    applySettings(settings());
    window.dispatchEvent(new CustomEvent('watch:settings', {detail: settings()}));
  });
  // Keep keyboard activation of a checkbox from also confirming a menu.
  window.addEventListener('keydown', event => {
    if (event.altKey || event.ctrlKey || event.metaKey) return;
    const option = options.includes(event.target);
    const card = cards.includes(event.target) || event.target === $('alternate');
    if ((!option && !card) || !['Space', 'Enter', 'NumpadEnter', 'KeyE'].includes(event.code)) return;
    // Use the host's normal confirmation edge for its cursor. A tabbed card
    // instead goes through M4's accessible click path, never both paths.
    if (card && event.target.matches('[aria-pressed=true]') && event.code !== 'Space') return;
    event.stopImmediatePropagation();
    event.preventDefault();
    if (!event.repeat) event.target.click();
  }, true);

  function meta(json) {
    if (typeof json !== 'string' || json === lastMeta) return;
    let value;
    try { value = JSON.parse(json); } catch { return; }
    if (!Number.isInteger(value?.rev)) return;
    if (value.rev === -1) { // boot restores settings independently of the run revision
      if (value.settings) applySettings(value.settings);
      return;
    }
    if (value.rev === metadata.rev) return;
    metadata = value;
    lastMeta = json;
    if (value.settings) applySettings(value.settings);
    if (ready && slots[0] === 2) {
      if (!$('menu').hidden) menu();
      else play();
    }
  }
  const rooms = ['封街','巷口','灯市','闭坊','点兵','操场','鼓巷','夜鼓','瓮城','箭楼','闸前','西门'];
  const difficulty = [
    '初更出关后开启二更',
    '第 3 至 11 关末波多一名斧手，出关后开启三更',
    '沿用二更加兵，普通敌人收招缩短 15%，每 7 秒落火'
  ];
  function roomName(room) {
    const n = Math.min(12, Math.max(1, room));
    return districts[Math.floor((n - 1) / 4)] + ' ' + ((n - 1) % 4 + 1) + '/4 · ' + rooms[n - 1];
  }
  function clock(ticks) {
    const seconds = Math.floor(ticks / 60);
    return Math.floor(seconds / 60) + ':' + String(seconds % 60).padStart(2, '0');
  }
  function transition(next, menuVisible, playVisible, paused = false) {
    if (next === screen) return;
    if (inMenu || menuVisible || paused || !ready) clear();
    screen = next;
    inMenu = menuVisible || paused || !ready;
    $('field').dataset.phase = slots[1];
    show($('mismatch'), !ready);
    show($('menu'), menuVisible);
    show(header, playVisible);
    show($('paused'), paused);
    $('menu').inert = header.inert = paused;
    (paused ? $('paused') : $('menu')).append($('settings'));
    show($('settings'), paused || next === '0');
    layout();
  }

  // RewardEffect IDs are stable. Weapon 2 belongs to the separate profile shop.
  const rewards = [
    null, ['体魄'], ['火力'], ['机簧'], ['身法'],
    ['铜铃','反击时限\n0.8 → 1.1 秒'],
    ['快带','反击命中补 2 发\n满 5 发即停装填'],
    ['火楔','亲手引燃桶或火盆\n对敌伤害 +10'],
    ['护心镜','每关首次受伤 -8\n至少受 1 点伤害'],
    ['回响弹','反击弹射一人\n可见且横距 ≤90\n受一半基础伤害'],
    ['行靴','走步完美闪避\n翻滚冷却 -0.4 秒'],
    ['药包','立即恢复 20 体力'],
    ['弹袋','下关首次装填\n立即完成'],
    ['护符','下次受伤 -5\n仅生效一次']
  ];
  const gear = [[9,2],[10,3],[2,5]];
  function describe(id) {
    const rank = metadata.ranks?.[id - 1] || 0;
    const change = (base, delta) => (base + rank * delta) + ' → ' + (base + (rank + 1) * delta);
    switch (id) {
      case 1: return '体力上限\n' + slots[4] + ' → ' + (slots[4] + 15) + '\n当前体力 +15';
      case 2: return '每发基础伤害\n' + change(10, 2);
      case 3: return '射击间隔 ' + change(19, -2) + ' 帧\n主动装填 -6 帧\n空仓装填 -9 帧';
      case 4: return '翻滚冷却\n' + change(81, -9) + ' 帧\n横移 +8 纵移 +4';
      default: return rewards[id]?.[1] || '';
    }
  }
  function renderCards(loadout) {
    cards.forEach((card, index) => {
      const id = slots[15 + index];
      let badge = id <= 4 ? '修习' : id <= 10 ? '信物' : '补给';
      let name = rewards[id]?.[0], effect = describe(id);
      if (loadout) {
        const [item, price] = gear[index];
        const owned = metadata.unlocked?.includes(item);
        const cost = price + ' 关印';
        badge = owned ? '已入牌池' : slots[18] >= price ? cost : cost + ' · 不足';
        if (item === 2) {
          name = '短铳';
          effect = '横距 100 内 +3\n远处 -2，装 5 发\n先计距离再翻倍';
          if (owned) badge = metadata.weapon === 2 ? '已装备' : '可装备';
        } else [name, effect] = rewards[item];
      }
      card.disabled = !name;
      card.setAttribute('aria-pressed', String(index === slots[14]));
      text(card.children[0], name ? badge : '空');
      text(card.children[1], name || '');
      text(card.children[2], effect);
    });
  }
  function menu() {
    const phase = slots[1], draft = phase === DRAFT, loadout = phase === LOADOUT;
    const result = phase === WON || phase === LOST;
    const tier = slots[19], balance = '关印 ' + slots[18], room = roomName(slots[7]);
    const choices = draft || loadout;
    $('menu').classList.toggle('choices', choices);
    show($('cards'), choices);
    show($('go'), !draft);
    show($('hint'), !loadout);
    show(document.querySelector('#menu a'), phase === TITLE);
    if (choices) renderCards(loadout);
    const weapon = metadata.weapon === 2 ? '短铳' : '火铳';
    text($('chapter'), draft ? room + '　·　' + balance : [tiers[tier],weapon,balance].join('　·　'));
    text($('heading'), ['孤锋出关','','','三选一','破晓出关','止步长街','出关整备'][phase]);
    let message = '宵禁封城。天亮前，杀出西门。', record = '';
    const best = metadata.best?.[tier];
    if (draft) {
      const next = slots[7] + 1;
      message = '下一站　' + roomName(next) + '　·　体力至少 ' + ([5,9,12].includes(next) ? 60 : 40) + '%';
    } else if (loadout) {
      message = difficulty[tier];
      record = '闭坊、夜鼓各得 1 印，出关得 3 印';
    } else if (result) {
      const report = metadata.result || {};
      const ticks = report.timeTicks ?? metadata.runTicks;
      const stats = ['击退 ' + slots[9], '体力 ' + slots[3] + '/' + slots[4]];
      if (Number.isInteger(report.counters)) stats.push('反击 ' + report.counters);
      if (Number.isInteger(ticks)) stats.push('用时 ' + clock(ticks));
      const cause = causes[metadata.cause];
      message = room + (phase === LOST && cause ? '　·　死于' + cause : '') + '\n' + stats.join('　');
      const notes = [];
      if (Number.isInteger(report.seals)) notes.push('本局关印 +' + report.seals);
      if (metadata.bestRoom) notes.push('最远第 ' + metadata.bestRoom + ' 关');
      if (best) notes.push(tiers[tier] + '最佳 ' + clock(best));
      record = notes.join('　');
    } else if (best) record = tiers[tier] + '最佳 ' + clock(best);
    text($('message'), message);
    text($('record'), record);
    show($('record'), !!record);
    const prepare = slots[14] === 1;
    const selectable = slots[14] >= 0 && (result || phase === TITLE);
    text($('go'), selectable && prepare ? '整备' : result ? '再来' :
      loadout && slots[14] >= 0 ? '确认' : '出关');

    const alternate = $('alternate');
    const cycle = loadout && metadata.clearedTier >= 0;
    show(alternate, selectable || cycle);
    if (cycle) {
      alternate.removeAttribute('data-pick');
      alternate.dataset.action = 'pause';
      text(alternate, tiers[(tier + 1) % Math.min(3, metadata.clearedTier + 2)]);
    } else {
      alternate.removeAttribute('data-action');
      if (selectable) {
        alternate.dataset.pick = prepare ? '1' : '2';
        text(alternate, prepare ? (result ? '再来' : '出关') : '整备');
      } else alternate.removeAttribute('data-pick');
    }
  }
  function play() {
    const flags = slots[2], exit = slots[1] === EXIT, locked = !!(flags & LOCK);
    const ammo = Math.min(slots[6], Math.max(0, slots[5]));
    const near = exit && (flags & NEAR);
    text($('hp'), slots[3] + ' / ' + slots[4]);
    bar($('life').firstElementChild, slots[3], slots[4]);
    const ammoLabel = (flags & RELOAD ? '装填中，' : '') + '剩余 ' + ammo + ' 发';
    if ($('ammo').getAttribute('aria-label') !== ammoLabel) $('ammo').setAttribute('aria-label', ammoLabel);
    text($('ammo'), (flags & RELOAD ? '装填 ' : '') + '●'.repeat(ammo) + '○'.repeat(slots[6] - ammo));
    text($('objective'), roomName(slots[7]) + (exit ? ' · 通行' : slots[7] === 12 ? ' · 决战' : ' · 清街'));
    text($('detail'), exit ? (near ? '确认出门 →' : '走向右侧城门 →') :
      '余敌 ' + slots[8] + (locked ? ' · 锁定机关' : ''));
    $('detail').classList.toggle('locked', locked);
    text($('kills'), '击退 ' + slots[9]);
    text($('use'), near ? (slots[7] === 12 ? '出关' : '出门') : '装填');
    text($('seals'), '关印 ' + slots[18]);
    show($('seals'), true);
    $('roll').classList.toggle('cooling', slots[10] > 0);
    text($('rollState'), slots[10] ? '翻滚 ' + (Math.ceil(slots[10] / 6) / 10).toFixed(1) : '翻滚就绪');
    show($('counter'), slots[11] > 0);
    if (slots[11]) {
      text($('counter').firstElementChild, '◇ 反击 ×2　' + (Math.ceil(slots[11] / 6) / 10).toFixed(1) + ' 秒');
      bar($('counter').lastElementChild, slots[11], metadata.relics?.includes(5) ? 66 : 48);
    }
    show($('boss'), slots[13] > 0);
    if (slots[13]) {
      text($('boss').firstElementChild, '西门督将　' + slots[12] + ' / ' + slots[13]);
      bar($('boss').lastElementChild, slots[12], slots[13]);
    }
  }

  // cs:11 still sends seven scalar arguments, including unrelated phase and flag values.
  function legacy(phase, flags, hp, ammo, seconds, kills, enemies) {
    let changed = !ready || slots[0] !== 1;
    for (let i = 0; i < previousLegacy.length; i++) {
      if (previousLegacy[i] !== arguments[i]) changed = true;
      previousLegacy[i] = arguments[i];
    }
    if (!changed) return;
    const paused = flags & 1, near = flags & 2, supply = flags & 4;
    const menuVisible = !!paused || phase === 0 || phase >= 6;
    ready = true;
    slots[0] = 1;
    slots[1] = slots[7] = 0;
    transition(paused ? 'v1-pause' : 'v1-' + phase, menuVisible, !menuVisible);
    show($('cards'), false);
    for (const id of ['seals','record','alternate']) show($(id), false);
    $('menu').classList.remove('choices');
    show($('boss'), false);
    show($('counter'), false);
    $('detail').classList.remove('locked');
    text($('rollState'), flags & 16 ? '翻滚冷却' : '翻滚就绪');
    text($('kills'), '击退 ' + kills);
    if (menuVisible) {
      text($('chapter'), '城门夜战');
      text($('heading'), paused ? '暂时歇脚' : phase === 6 ? '并肩出城' : phase === 7 ? '防线失守' : '孤锋出关');
      text($('message'), paused ? '按暂停键或确认，继续这一程。' :
        phase >= 6 ? '击退 ' + kills + ' 人　·　剩余体力 ' + hp : '穿过长街，在城门为小满争取四十五秒。');
      show($('go'), true);
      show($('hint'), true);
      show(document.querySelector('#menu a'), true);
      text($('go'), paused ? '继续守望' : phase >= 6 ? '重新出发' : '开始护送');
      return;
    }
    text($('hp'), String(hp));
    bar($('life').firstElementChild, hp, 100);
    text($('ammo'), flags & 8 ? '装填中…' : '火铳　' + '●'.repeat(ammo) + '○'.repeat(5 - ammo));
    const action = supply ? '补给' : near ? ['','牵手','入城','启动','','撤离'][phase] : '装填';
    text($('use'), action);
    $('roll').classList.toggle('cooling', !!(flags & 16));
    text($('objective'), ['', '接应小满', enemies ? '清除追兵' : '前往城门', '启动绞盘',
      '坚守　' + seconds + ' 秒', '带小满出城'][phase]);
    text($('detail'), flags & 64 ? '落火！离开红色区域' : near || supply ? '交互 · ' + action :
      phase === 4 ? (flags & 32 ? '红光亮起时翻滚' : '右侧药包可补给一次') :
      enemies ? '按住开火　·　红光时翻滚' : '向金色标记靠近');
  }

  function hud(packet) {
    if (arguments.length === 7 && typeof packet === 'number') return legacy.apply(null, arguments);
    if (packet?.length !== 20 || packet[0] !== 2 || !Number.isInteger(packet[1]) ||
        packet[1] < TITLE || packet[1] > LOADOUT ||
        (packet[2] & ~15) || packet[6] < 0 || packet[6] > 64) {
      ready = false;
      transition('error', false, false);
      return;
    }
    // Never hold a view into the WebAssembly heap, even until the next paint.
    const oldSelection = slots[14], oldScreen = screen;
    const gain = ready && slots[0] === 2 && slots[1] !== TITLE && slots[1] !== LOADOUT ?
      packet[18] - slots[18] : 0;
    let changed = !ready;
    const firstRoom = slots[7] <= 1;
    for (let i = 0; i < slots.length; i++) {
      if (slots[i] !== packet[i]) changed = true;
      slots[i] = packet[i];
    }
    if (!changed) return;
    ready = true;
    const phase = slots[1], paused = !!(slots[2] & PAUSED);
    const playing = phase === COMBAT || phase === EXIT;
    transition(String(phase) + (paused ? '-paused' : ''), !playing, playing, paused);
    if (firstRoom !== (slots[7] <= 1)) prompts();
    if (playing) play();
    else menu();
    if (paused) {
      text($('pauseRoom'), roomName(slots[7]) + '　·　' + tiers[slots[19]]);
      text($('pauseGuide'), slots[7] === 12 ? '点名、连铳要上下避让，破阵要绕后，封路要躲落火' :
        '收齿前移出条纹，亮金时开火反击。按住交互再开火可瞄准机关。');
      text($('pauseHint'), '体力 ' + slots[3] + '/' + slots[4] + '　·　击退 ' + slots[9] + '　·　关印 ' + slots[18]);
    }
    if (screen !== oldScreen) {
      $('seals').classList.remove('earned');
      $('chapter').classList.remove('earned');
    }
    if (screen !== oldScreen || oldSelection !== slots[14]) {
      const selected = (phase === DRAFT || phase === LOADOUT) && cards[slots[14]];
      const target = paused ? $('resume') : playing ? $('game') : selected || $('go');
      target.focus({preventScroll:true});
    }
    if (gain > 0 && !paused) {
      const node = playing ? $('seals') : $('chapter');
      node.dataset.gain = '+' + gain;
      // Restart the one-shot effect only on a new award, never on timer ticks.
      if (node.classList.contains('earned')) {
        node.classList.remove('earned');
        void node.offsetWidth;
      }
      node.classList.add('earned');
    }
  }
  layout();
  return {
    hud, meta, hint,
    get settings() { return settings(); },
    get ready() { return ready; },
    get inMenu() { return inMenu; },
    enableTouch() {
      if (touch) return;
      touch = true;
      layout();
    },
    forgetPad() {
      if (hintDevice === 'pad') hint(touch ? 'touch' : 'keys');
    }
  };
}
