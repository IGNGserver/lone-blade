'use strict';
// Projected from Round2Text.cs by tests/ui/words.py.
const watchWords = {
  Districts: ["城墙", "集市", "瓮城"],
  Rooms: ["点灯", "断锁", "守门", "夺钥", "取令", "粮车", "燃灯", "追将", "烽火台", "守门", "夺钥", "西门"],
  Causes: ["铳击", "斧击", "盾击", "破阵", "督将铳击", "落火", "火盆", "火药桶", "低突进", "抛弹", "滚木", "飞箭", "落砖", "失足跌落"],
  Actions: ["", "装填", "拉杆", "点灯", "拾取", "出门", "射击机关"],
  Pressure: ["", "喘气窗口", "增援将至", "换相休整"],
  Boss: ["西门督将", "西门督将 · 一阶段", "西门督将 · 二阶段"],
  Objectives: ["", "守住城门", "毁掉烽火台", "收集令牌", "点亮灯火", "击败信使", "击败西门督将"],
  Special: ["毁掉锁具", "毁掉粮车", "击败队长", "捡起钥匙", "目标完成", "走到门前", "确认", "机关区", "前后移步躲开红线", "跳过滚木", "跳跃", "滑铲", "开火", "暂停", "进入守区"],
  DistrictsEn: ["City Wall", "Market", "Barbican"],
  RoomsEn: ["Lanterns", "Locks", "Hold", "Courier", "Tokens", "Carts", "Lanterns", "Captain", "Beacons", "Hold", "Key", "West Gate"],
  CausesEn: ["Gunshot", "Axe", "Shield", "Bayonet", "Commander", "Firefall", "Brazier", "Barrel", "Low charge", "Lob", "Rolling log", "Arrow", "Falling brick", "Pit"],
  ActionsEn: ["", "Reload", "Lever", "Light", "Pick up", "Exit", "Shoot prop"],
  PressureEn: ["", "Breather", "Reinforcements", "Phase break"],
  BossEn: ["Gate Commander", "Commander · Phase 1", "Commander · Phase 2"],
  ObjectivesEn: ["", "Hold the gate", "Destroy beacons", "Collect tokens", "Light lanterns", "Defeat the courier", "Defeat the commander"],
  SpecialEn: ["Break locks", "Destroy carts", "Defeat the captain", "Pick up the key", "Objective complete", "Approach the gate", "Confirm", "Hazard zone", "Sidestep the red line", "Jump over logs", "Jump", "Slide", "Fire", "Pause", "Enter the zone"],
  Title: ["新游戏", "继续游戏", "整备", "设置"],
  TitleEn: ["New game", "Continue", "Loadout", "Settings"],
  Pause: ["继续", "保存进度", "读取存档", "设置", "返回主菜单"],
  PauseEn: ["Resume", "Save", "Load", "Settings", "Main menu"],
  Options: ["静音", "减少闪烁", "关闭震屏", "界面语言", "新手教程", "返回"],
  OptionsEn: ["Mute", "Less flash", "No shake", "Language", "Tutorial", "Back"],
  Weapons: ["火铳", "短铳", "陌刀重铳"],
  WeaponsEn: ["Musket", "Pistol", "Blade gun"],
  Effects: ["疾步", "剑意", "锋芒", "破甲", "流血", "散逸", "沉重", "过热"],
  EffectsEn: ["Haste", "Flow", "Edge", "Break", "Bleed", "Spread", "Heavy", "Heat"],
  Guide: ["靠近灯火，按 E / Y 点亮", "按住空格 / A 高跳，空中再按二段跳", "F 开火 · 方向键切换锁定 · 靠近点灯", "门锁已解，向右走到门前按 E / Y", "按住 E + F 或左键击碎锁具", "击碎剩下的锁具"],
  GuideEn: ["Move to lantern · E / Y to light", "Hold Space / A · Tap again in air", "F fire · Arrows switch · Light lantern", "Unlocked · Go right · E / Y to exit", "Hold E + F or click locks", "Break remaining locks"],
};

// Own presentation only. watch.js routes data-action and data-pick to the input latch.
function createWatchHud(clear, bridge = document.documentElement.dataset.bridge) {
  const $ = id => document.getElementById(id);
  const v4 = Number(bridge) === 4;
  const v3 = v4 || Number(bridge) === 3;
  let en = v3 && new URLSearchParams(location.search).get('lang') === 'en';
  const t = (zh, english) => en && english ? english : zh;
  const table = name => t(watchWords[name], watchWords[name + 'En']);
  let action = table('Actions'), special = table('Special');
  const main = document.querySelector('main'), header = document.querySelector('header');
  const cards = [...document.querySelectorAll('#cards [data-pick]')];
  const options = [...document.querySelectorAll('#settings input')];
  const slots = new Int32Array(v4 ? 36 : v3 ? 32 : 20), previousLegacy = new Int32Array(7);
  const TITLE = 0, COMBAT = 1, EXIT = 2, DRAFT = 3, WON = 4, LOST = 5, LOADOUT = 6;
  const PAUSED = 1, NEAR = 2, RELOAD = 4, LOCK = 8;
  let tiers = t(['初更', '二更', '三更'], ['Watch I','Watch II','Watch III']);
  let districts = v3 ? table('Districts') : ['内城', '军营', '西门'];
  // Contract AttackKind order, including GunLine = 0. Missing cause stays blank.
  let causes = table('Causes');
  let touch = navigator.maxTouchPoints > 0;
  let inMenu = true, ready = false, hintDevice = touch ? 'touch' : 'keys';
  let screen = '', metadata = {}, lastMeta = null;
  let feedbackSeq = 0;
  const expire = new Map();

  function text(node, value) {
    if (node.textContent !== value) node.textContent = value;
  }
  function label(node, value) {
    if (node.getAttribute('aria-label') !== value) node.setAttribute('aria-label', value);
  }
  function show(node, visible) {
    if (node.hidden === !!visible) node.hidden = !visible;
  }
  function bar(node, hp, max) {
    const width = Math.max(0, Math.min(100, 100 * hp / Math.max(1, max))) + '%';
    if (node.style.width !== width) node.style.width = width;
  }

  function round2Controls() {
    document.documentElement.lang = en ? 'en' : 'zh-CN';
    main.classList.add('round2');
    show($('roll'), false);
    for (const id of ['jump','slide','route','defenses','loss']) show($(id), true);
    text($('jump'), special[10]);
    text($('slide').firstElementChild, special[11]);
    text($('fire'), special[12]);
    $('pause').setAttribute('aria-label', special[13]);
    $('jump').setAttribute('aria-label', t('跳跃，按住高跳','Jump, hold for height'));
    text($('keys'), t('WASD 移动　空格跳跃　Shift/C 滑铲　左键/F 开火　E 交互　Esc 暂停',
      'WASD Move   Space Jump   Shift/C Slide   Mouse/F Fire   E Use   Esc Pause'));
    text($('pad'), t('左杆移动　右杆选向　南键跳跃　东键滑铲　RT 开火　北键交互　Start 暂停',
      'Left Move   Right Aim   A Jump   B Slide   RT Fire   Y Use   Start Pause'));
    if (v4) {
      text($('keys'), t('WASD 移动 · 空格二段跳 · 方向键锁定 · F 开火 · E 交互',
        'WASD Move · Space Jump twice · Arrows Lock · F Fire · E Use'));
      text($('pad'), t('左杆移动 · A 二段跳 · 方向键锁定 · B 滑铲 · RT 开火 · Y 交互',
        'Stick Move · A Jump twice · D-pad Lock · B Slide · RT Fire · Y Use'));
      document.title = t('孤锋出关','Lone Blade');
      label($('game'), document.title);
      text($('healthLabel'), t('体力','HP'));
      text($('mirror'), t('护心镜','Mirror'));
      text($('ward'), t('护符','Ward'));
      label($('stick'), t('虚拟摇杆','Movement'));
      label($('counter'), t('反击就绪，开火造成双倍伤害','Counter ready, fire for double damage'));
      label($('cards'), t('选择一张','Pick one'));
      text($('mismatch'), t('界面版本不匹配，请刷新页面。','Version mismatch. Refresh this page.'));
      return;
    }
    if (!en) return;
    document.title = 'Lone Blade';
    $('game').setAttribute('aria-label', document.title);
    $('stick').setAttribute('aria-label', 'Movement');
    $('counter').setAttribute('aria-label', 'Counter ready, fire for double damage');
    $('cards').setAttribute('aria-label', 'Pick one');
    $('settings').setAttribute('aria-label', 'Options');
    for (const [i, input] of options.entries())
      input.nextSibling.textContent = ['Mute','Less flash','No shake'][i];
    text(document.querySelector('#menu a'), 'Credits');
    text($('healthLabel'), 'HP');
    text($('mirror'), 'Mirror');
    text($('ward'), 'Ward');
    text($('chapter'), 'West Gate');
    text($('heading'), document.title);
    text($('message'), 'Loading...');
    text($('pauseTitle'), 'Paused');
    text($('resume'), 'Resume');
    text($('mismatch'), 'Version mismatch. Refresh this page.');
  }

  // Match WatchViewport.Field; reserve the actual touch bounds before choosing a scale.
  function fit() {
    const box = main.getBoundingClientRect();
    const stacked = box.width < 1.32 * box.height || (v3 && box.width < 460 && box.height > 315);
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
        top = v3 ? 0 : 96;
      } else {
        const stick = $('stick').getBoundingClientRect();
        const left = stick.right - box.left + 6, right = box.right - buttons.left + 6;
        width -= v3 ? left + right : 2 * Math.max(left, right);
        if (v3) $('field').style.marginLeft = (left - right) + 'px';
      }
    }
    if (v3) {
      if (!touch || inMenu || stacked) $('field').style.marginLeft = '0px';
      // Spend the portrait letterbox on larger labels before shrinking the game.
      if (touch && !inMenu && stacked && box.height - margin >= width * .92)
        top = Math.min(196, width * .35);
      main.classList.toggle('above', top > 0);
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
    text($('hint'), hintDevice === 'touch' ? (screen === '3' ? t('轻触一张牌带走','Tap a card') : t('轻触确认','Tap to confirm')) :
      (screen === '3' || screen === '6' || (['4','5'].includes(screen) && slots[14] >= 0) ? t('左右选择　·　','Left / Right · ') : '') +
      (hintDevice === 'pad' ? 'Y / RB ' : 'E / Enter ') + special[6]);
    if (v3 && !inMenu) round2Prompt();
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
    if (v3 && !$('paused').hidden) text($('pauseGuide'), pauseHelp());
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
    const option = options.includes(event.target) || (v4 && event.target.closest?.('#round3-menu button'));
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
    if (typeof json !== 'string') return false;
    if (json === lastMeta) return;
    let value;
    try { value = JSON.parse(json); } catch { return false; }
    if (!Number.isInteger(value?.rev) || value.rev < -1) return false;
    if (value.rev === -1) { // boot restores settings independently of the run revision
      if (value.settings) applySettings(value.settings);
      return;
    }
    if (v3) {
      for (const [key, max] of Object.entries({pressure:3,bossPhase:2,mirrorSaved:8,wardSaved:5,teach:3}))
        if (key in value && (!Number.isInteger(value[key]) || value[key] < 0 || value[key] > max)) return false;
      for (const key of ['ranks','relics','unlocked','best'])
        if (value[key] != null && !Array.isArray(value[key])) return false;
    } else if (value.rev === metadata.rev) return;
    if (v4) {
      if (!validMeta(value)) return false;
      if (value.lang && en !== (value.lang === 'en')) {
        en = value.lang === 'en';
        action = table('Actions');
        special = table('Special');
        rooms = table('Rooms');
        districts = table('Districts');
        causes = table('Causes');
        tiers = t(['初更','二更','三更'], ['Watch I','Watch II','Watch III']);
        rewards = en ? rewardsEn : rewardsZh;
        round2Controls();
      }
    }
    metadata = value;
    lastMeta = json;
    if (value.settings) applySettings(value.settings);
    if (ready && slots[0] >= 2) {
      if (v4 && !$('round3-menu').hidden) pageV4();
      else if (!$('menu').hidden) menu();
      else play();
    }
  }
  let rooms = v3 ? table('Rooms') : ['封街','巷口','灯市','闭坊','点兵','操场','鼓巷','夜鼓','瓮城','箭楼','闸前','西门'];
  const difficulty = v3 ? t([
    '初更出关后开启二更','第 3 至 11 关增援更快，出关后开启三更','增援更快，普通敌人收招缩短 15%，每 7 秒落火'
  ], ['Escape to unlock Watch II','Faster reinforcements in rooms 3–11. Escape to unlock Watch III.',
    'Faster reinforcements, 15% less recovery, fire every 7s']) : [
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
    const custom = v4 && ready && (paused || [TITLE,LOADOUT,7,8].includes(slots[1]));
    if (v4) show($('round3-menu'), custom);
    show($('menu'), menuVisible && !custom);
    show(header, playVisible);
    show($('paused'), paused && !custom);
    $('menu').inert = header.inert = paused;
    (paused ? $('paused') : $('menu')).append($('settings'));
    show($('settings'), !v4 && (paused || next === '0'));
    layout();
  }

  // RewardEffect IDs are stable. Weapon 2 belongs to the separate profile shop.
  const rewardsEn = [
    null,['Vigor'],['Power'],['Tempo'],['Agility'],['Bell','Counter window\n0.8 → 1.1s'],
    ['Belt','Counter hit +2\nFull ends reload'],['Wedge','Your barrels and\nbraziers deal +10'],
    ['Mirror','First hit per room\n-8 damage, min 1'],['Echo','Counter echoes\nhalf base damage\nwithin 90'],
    ['Boots','Perfect sidestep\nSlide wait -0.4s'],['Salve','Heal 20 HP'],
    ['Pouch','Next room: first\nreload is instant'],['Ward','Next hit\n-5 damage']
  ];
  const rewardsZh = [
    null, ['体魄'], ['火力'], ['机簧'], ['身法'],
    ['铜铃','反击时限\n0.8 → 1.1 秒'],
    ['快带','反击命中补 2 发\n满 5 发即停装填'],
    ['火楔','亲手引燃桶或火盆\n对敌伤害 +10'],
    ['护心镜','每关首次受伤 -8\n至少受 1 点伤害'],
    ['回响弹','反击弹射一人\n可见且横距 ≤90\n受一半基础伤害'],
    ['行靴','走步完美闪避\n' + (v3 ? '滑铲' : '翻滚') + '冷却 -0.4 秒'],
    ['药包','立即恢复 20 体力'],
    ['弹袋','下关首次装填\n立即完成'],
    ['护符','下次受伤 -5\n仅生效一次']
  ];
  let rewards = en ? rewardsEn : rewardsZh;
  const gear = [[9,2],[10,3],[2,5]];
  function describe(id) {
    const rank = metadata.ranks?.[id - 1] || 0;
    const change = (base, delta) => (base + rank * delta) + ' → ' + (base + (rank + 1) * delta);
    if (en && id >= 1 && id <= 4) return [
      'Max HP\n' + slots[4] + ' → ' + (slots[4] + 15) + '\nHeal 15 HP',
      'Damage\n' + change(10,2), 'Fire ' + change(19,-2) + '\nReload -6 ticks\nEmpty -9 ticks',
      'Slide ticks\n' + change(81,-9) + '\nMove +8 / +4'][id-1];
    switch (id) {
      case 1: return '体力上限\n' + slots[4] + ' → ' + (slots[4] + 15) + '\n当前体力 +15';
      case 2: return '每发基础伤害\n' + change(10, 2);
      case 3: return '射击间隔 ' + change(19, -2) + ' 帧\n主动装填 -6 帧\n空仓装填 -9 帧';
      case 4: return (v3 ? '滑铲' : '翻滚') + '冷却\n' + change(81, -9) + ' 帧\n横移 +8 纵移 +4';
      default: return rewards[id]?.[1] || '';
    }
  }
  function renderCards(loadout) {
    cards.forEach((card, index) => {
      const id = slots[15 + index];
      let badge = id <= 4 ? t('修习','Skill') : id <= 10 ? t('信物','Relic') : t('补给','Supply');
      let name = rewards[id]?.[0], effect = describe(id);
      if (loadout) {
        const [item, price] = gear[index];
        const owned = metadata.unlocked?.includes(item);
        const cost = price + t(' 关印',' seals');
        badge = owned ? t('已入牌池','Owned') : slots[18] >= price ? cost : cost + t(' · 不足',' · Low');
        if (item === 2) {
          name = t('短铳','Pistol');
          effect = t('横距 100 内 +3\n远处 -2，装 5 发\n先计距离再翻倍','+3 within 100\n-2 beyond 100\nBefore counter');
          if (owned) badge = metadata.weapon === 2 ? t('已装备','Equipped') : t('可装备','Equip');
        } else [name, effect] = rewards[item];
      }
      card.disabled = !name;
      card.setAttribute('aria-pressed', String(index === slots[14]));
      text(card.children[0], name ? badge : t('空','Empty'));
      text(card.children[1], name || '');
      text(card.children[2], effect);
    });
  }
  function menu() {
    const phase = slots[1], draft = phase === DRAFT, loadout = phase === LOADOUT;
    const result = phase === WON || phase === LOST;
    const tier = slots[19], balance = t('关印 ','Seals ') + slots[18], room = roomName(slots[7]);
    const choices = draft || loadout;
    $('menu').classList.toggle('choices', choices);
    show($('cards'), choices);
    show($('go'), !draft);
    show($('hint'), !loadout);
    show(document.querySelector('#menu a'), phase === TITLE);
    if (choices) renderCards(loadout);
    const weapon = v4 ? weaponName(metadata.weapon) : metadata.weapon === 2 ? t('短铳','Pistol') : t('火铳','Musket');
    text($('chapter'), draft ? room + '　·　' + balance : [tiers[tier],weapon,balance].join('　·　'));
    text($('heading'), t(['孤锋出关','','','三选一','破晓出关','止步长街','出关整备'],
      ['Lone Blade','','','Pick one','Daybreak','Defeat','Loadout'])[phase]);
    let message = t('宵禁封城。天亮前，杀出西门。','Reach the west gate before dawn.'), record = '';
    const best = metadata.best?.[tier];
    if (draft) {
      const next = slots[7] + 1;
      message = t('下一站　','Next: ') + roomName(next) + t('　·　体力至少 ',' · HP ≥ ') + ([5,9,12].includes(next) ? 60 : 40) + '%';
    } else if (loadout) {
      message = difficulty[tier];
      record = v3 ? t('第 4、8 关各得 1 印，出关得 3 印','1 seal in rooms 4 and 8, 3 on escape') : '闭坊、夜鼓各得 1 印，出关得 3 印';
    } else if (result) {
      const report = metadata.result || {};
      const ticks = report.timeTicks ?? metadata.runTicks;
      const stats = [t('击退 ','Kills ') + slots[9], t('体力 ','HP ') + slots[3] + '/' + slots[4]];
      if (Number.isInteger(report.counters)) stats.push(t('反击 ','Counters ') + report.counters);
      if (Number.isInteger(ticks)) stats.push(t('用时 ','Time ') + clock(ticks));
      const cause = causes[metadata.cause];
      message = room + (phase === LOST && cause ? t('　·　死于',' · Fell to: ') + cause : '') + '\n' + stats.join('　');
      const notes = [];
      if (Number.isInteger(report.seals)) notes.push(t('本局关印 +','Seals +') + report.seals);
      if (metadata.bestRoom) notes.push(t('最远第 ','Best room ') + metadata.bestRoom + t(' 关',' '));
      if (best) notes.push(tiers[tier] + t('最佳 ',' best ') + clock(best));
      record = notes.join('　');
    } else if (best) record = tiers[tier] + t('最佳 ',' best ') + clock(best);
    text($('message'), message);
    text($('record'), record);
    show($('record'), !!record);
    const prepare = slots[14] === 1;
    const selectable = slots[14] >= 0 && (result || phase === TITLE);
    const start = t('出关','Start'), retry = t('再来','Retry'), equip = t('整备','Loadout');
    text($('go'), selectable && prepare ? equip : result ? retry :
      loadout && slots[14] >= 0 ? special[6] : start);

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
        text(alternate, prepare ? (result ? retry : start) : equip);
      } else alternate.removeAttribute('data-pick');
    }
  }
  // Objective progress, never the number of enemies, controls the gate.
  function goal() {
    const kind = slots[20], flags = slots[24], room = slots[7];
    if (slots[1] === EXIT || (flags & 8)) return slots[25] === 5 ? action[5] : special[4];
    const label = table('Objectives')[kind];
    if (!label) return roomName(room);
    if (kind === 1) return label + ' ' + Math.max(1, Math.ceil(slots[23] / 60)) + t(' 秒','s');
    if (kind === 5) return (flags & 2) ? special[3] : room === 8 ? special[2] : label;
    if (kind === 6) return label;
    const target = kind === 2 && room === 2 ? special[0] : kind === 2 && room === 6 ? special[1] : label;
    return target + ' ' + slots[21] + '/' + slots[22];
  }

  function roomMeta() {
    return metadata.run === slots[31] && metadata.room === slots[7] ? metadata : {};
  }
  function round2Prompt() {
    const candidate = slots[25], pad = hintDevice === 'pad', direct = hintDevice === 'touch';
    const key = direct ? '' : pad ? 'Y / RB ' : 'E ';
    const state = roomMeta();
    let hint = '';
    if (slots[1] === EXIT || (slots[24] & 8))
      hint = (candidate === 5 ? key + special[6] : special[5]) + ' →';
    else if (state.teach && (slots[2] & LOCK)) hint = special[6 + state.teach];
    else if (candidate === 6)
      hint = (direct ? t('交互 + 开火','Use + Fire') : pad ? 'Y + RT' : 'E + F') + ' · ' + action[6];
    else if (candidate >= 2 && candidate <= 4) hint = (candidate === 4 ? '' : key) + action[candidate];
    else if (slots[20] === 1 && !(slots[24] & 1)) hint = special[14];
    else if (state.teach) hint = special[6 + state.teach];
    else if (slots[7] === 1) hint = special[8];
    else if (slots[7] === 9 || (slots[2] & LOCK)) hint = special[7];
    else if (candidate === 1) hint = key + action[1];
    else hint = t('在场 ','Enemies ') + slots[8];
    if (v4) hint = guideV4(state, hint);
    text($('detail'), hint);
    text($('use'), candidate === 6 ? t('交互','Use') : action[candidate] || t('交互','Use'));
  }
  function progress() {
    const state = roomMeta(), room = slots[7];
    text($('district'), districts[Math.floor((room - 1) / 4)] + ' · ' + room + '/12');
    text($('pressure'), slots[1] === EXIT ? '' : table('Pressure')[state.pressure || 0]);
    text($('objective'), goal());
    round2Prompt();
    const slide = $('slide'), wait = slots[10];
    slide.classList.toggle('cooling', wait > 0);
    const total = 81 - 9 * (metadata.ranks?.[3] || 0) +
      (v4 && metadata.weapon === 3 ? 12 : 0) - (v4 && (slots[34] & 1) ? 10 : 0);
    slide.style.setProperty('--ready', Math.max(0, 1 - wait / Math.max(1,total)) + 'turn');
    const cooldown = special[11] + (wait ? ' ' + (Math.ceil(wait / 6) / 10).toFixed(1) + t(' 秒','s') : t('就绪',' ready'));
    text($('rollState'), cooldown);
    label(slide, cooldown);
    for (const [index, id] of ['mirror','ward'].entries()) {
      const active = !!(slots[26] & (1 << index));
      $(id).classList.toggle('empty', !active);
      label($(id), $(id).textContent + (active ? t('可用',' ready') : t('空',' empty')));
    }
    show($('combo'), slots[27] > 1 && slots[28] > 0);
    text($('combo').firstElementChild, t('连杀 ','Chain ') + slots[27]);
    bar($('combo').lastElementChild, slots[28], 150);
  }
  function resetEffects() {
    for (const [node, timer] of expire) {
      clearTimeout(timer);
      node.classList.remove('pulse');
    }
    expire.clear();
    show($('hit'), false);
    $('seals').classList.remove('earned');
    $('chapter').classList.remove('earned');
  }
  function pulse(id, ms = 220) {
    const node = $(id);
    if (expire.has(node)) {
      clearTimeout(expire.get(node));
      node.classList.remove('pulse');
      void node.offsetWidth;
    }
    node.classList.add('pulse');
    expire.set(node, setTimeout(() => {
      node.classList.remove('pulse');
      if (id === 'hit') show(node, false);
      expire.delete(node);
    }, ms));
  }
  function feedback(flags, spent) {
    if (flags & 1) pulse('life');
    if (flags & 2) {
      for (const [index, id] of ['mirror','ward'].entries()) {
        if (!(spent & (1 << index))) continue;
        const saved = roomMeta()[id + 'Saved'];
        $(id).dataset.saved = Number.isInteger(saved) ? '-' + saved : '×';
        pulse(id, 900);
      }
    }
    if (flags & 4) pulse('ammo');
    if (flags & 8) pulse('combo');
    if (flags & 16) {
      text($('hit'), t('金反击命中','Counter hit'));
      show($('hit'), true);
      pulse('hit', 500);
    }
    if (flags & 32) pulse('objective', 1050);
  }

  function play() {
    const flags = slots[2], exit = slots[1] === EXIT, locked = !!(flags & LOCK);
    const ammo = Math.min(slots[6], Math.max(0, slots[5]));
    const near = exit && (flags & NEAR);
    text($('hp'), slots[3] + (v3 ? '/' : ' / ') + slots[4]);
    bar($('life').firstElementChild, slots[3], slots[4]);
    const ammoLabel = (flags & RELOAD ? t('装填中，','Reloading, ') : '') + t('剩余 ','Ammo ') + ammo + t(' 发',' remaining');
    label($('ammo'), ammoLabel);
    text($('ammo'), (flags & RELOAD ? t('装填 ','Load ') : '') + '●'.repeat(ammo) + '○'.repeat(slots[6] - ammo));
    if (v3) {
      bar($('loss'), slots[3], slots[4]);
      progress();
      if (v4) stateV4();
    } else {
      text($('objective'), roomName(slots[7]) + (exit ? ' · 通行' : slots[7] === 12 ? ' · 决战' : ' · 清街'));
      text($('detail'), exit ? (near ? '确认出门 →' : '走向右侧城门 →') :
        '余敌 ' + slots[8] + (locked ? ' · 锁定机关' : ''));
      text($('use'), near ? (slots[7] === 12 ? '出关' : '出门') : '装填');
      $('roll').classList.toggle('cooling', slots[10] > 0);
      text($('rollState'), slots[10] ? '翻滚 ' + (Math.ceil(slots[10] / 6) / 10).toFixed(1) : '翻滚就绪');
    }
    $('detail').classList.toggle('locked', locked || (v4 && slots[25] === 7));
    text($('kills'), t('击退 ','Kills ') + slots[9]);
    text($('seals'), t('关印 ','Seals ') + slots[18]);
    show($('seals'), true);
    show($('counter'), slots[11] > 0);
    if (slots[11]) {
      text($('counter').firstElementChild, t('◇ 反击 ×2　','◇ Counter ×2 ') + (Math.ceil(slots[11] / 6) / 10).toFixed(1) + t(' 秒','s'));
      bar($('counter').lastElementChild, slots[11], metadata.relics?.includes(5) ? 66 : 48);
    }
    show($('boss'), slots[13] > 0 && (!v3 || slots[12] > 0));
    if (slots[13]) {
      const boss = v3 ? table('Boss')[roomMeta().bossPhase || 0] : '西门督将';
      text($('boss').firstElementChild, boss + '　' + slots[12] + (v3 ? '/' : ' / ') + slots[13]);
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

  function hud(packet, sync = false) {
    if (!v3 && arguments.length === 7 && typeof packet === 'number') return legacy.apply(null, arguments);
    if (packet?.length !== slots.length || packet[0] !== (v4 ? 4 : v3 ? 3 : 2) || !Number.isInteger(packet[1]) ||
        packet[1] < TITLE || packet[1] > (v4 ? 8 : LOADOUT) || (v4 && !validV4(packet)) ||
        (packet[2] & ~15) || packet[6] < 0 || packet[6] > 64 ||
        (v3 && (packet[19] < 0 || packet[19] > 2 || packet[7] > 12 ||
          ((packet[1] === COMBAT || packet[1] === EXIT) && packet[7] < 1)))) {
      ready = false;
      lastMeta = null;
      resetEffects();
      transition('error', false, false);
      return false;
    }
    // Never hold a view into the WebAssembly heap, even until the next paint.
    const oldSelection = slots[14], oldScreen = screen;
    const baseline = !ready || sync || (v3 && packet[31] !== slots[31]);
    const roomChanged = slots[7] !== packet[7];
    const spent = v3 ? slots[26] & ~packet[26] : 0;
    const gain = !baseline && slots[0] === packet[0] && slots[1] !== TITLE && slots[1] !== LOADOUT ?
      packet[18] - slots[18] : 0;
    let changed = baseline;
    const firstRoom = slots[7] <= 1;
    for (let i = 0; i < slots.length; i++) {
      if (slots[i] !== packet[i]) changed = true;
      slots[i] = packet[i];
    }
    if (!changed) return;
    ready = true;
    const phase = slots[1], paused = !!(slots[2] & PAUSED) && (!v4 || phase < 7);
    const playing = phase === COMBAT || phase === EXIT;
    transition(String(phase) + (paused ? '-paused' : ''), !playing, playing, paused);
    if (v3) {
      const field = $('field').dataset;
      if (field.room !== String(slots[7])) field.room = slots[7];
      if (field.done !== String(slots[21])) field.done = slots[21];
      if (field.interaction !== String(slots[25])) field.interaction = slots[25];
    }
    if (firstRoom !== (slots[7] <= 1)) prompts();
    const custom = v4 && !$('round3-menu').hidden;
    if (custom) pageV4();
    else if (playing) play();
    else menu();
    if (paused && !custom) {
      text($('pauseRoom'), roomName(slots[7]) + '　·　' + tiers[slots[19]]);
      text($('pauseGuide'), v3 ? pauseHelp() : slots[7] === 12 ? '点名、连铳要上下避让，破阵要绕后，封路要躲落火' :
        '收齿前移出条纹，亮金时开火反击。按住交互再开火可瞄准机关。');
      text($('pauseHint'), t('体力 ','HP ') + slots[3] + '/' + slots[4] + t('　·　击退 ',' · Kills ') + slots[9] + t('　·　关印 ',' · Seals ') + slots[18]);
    }
    if (screen !== oldScreen || baseline || roomChanged) resetEffects();
    if (v3) {
      if (!baseline && !paused && playing && !roomChanged && slots[29] > feedbackSeq)
        feedback(slots[30], spent);
      feedbackSeq = baseline ? slots[29] : Math.max(feedbackSeq, slots[29]);
    }
    if (screen !== oldScreen || oldSelection !== slots[14]) {
      const selected = (phase === DRAFT || phase === LOADOUT) && cards[slots[14]];
      const target = paused ? $('resume') : playing ? $('game') : selected || $('go');
      if (!custom) target.focus({preventScroll:true});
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
  function pauseHelp() {
    const controls = hintDevice === 'touch' ?
      t('左杆移动　按住跳跃可高跳　滑铲闪避　交互 + 开火瞄准机关','Move with stick · Hold jump · Slide · Use + Fire targets props') :
      $(hintDevice).textContent;
    return controls + '\n' + (slots[7] === 12 ?
      t('跳过低刺，连铳每次都要换道，避开落火。','Jump low thrusts. Dodge both shots and falling fire.') :
      t('前后移步躲开红线，跳过滚木。按住交互再开火瞄准机关。','Sidestep red lines. Jump logs. Hold Use and fire at props.'));
  }
  // V4 menu buttons address the session's Round3Menu, independently of
  // WatchRead's three draft picks. Only the session can confirm a mutation.
  const pages = ['title-actions','pause-actions','settings-panel','save-panel','gear-panel'];
  if (v4) {
    main.classList.add('round3');
    for (const [panel, count] of [['pause-actions',5],['settings-panel',6],['save-panel',13],['gear-panel',7]]) {
      for (let i = 0; i < count; i++) {
        if (panel === 'save-panel' && i < 12 && i % 3 === 0) $(panel).append(document.createElement('span'));
        const button = document.createElement('button');
        if (panel === 'gear-panel' && i < 4) {
          for (const tag of ['b','span','span','small']) button.append(document.createElement(tag));
        }
        $(panel).append(button);
      }
    }
    $('settings-panel').lastElementChild.id = 'settings-back';
    for (const panel of pages) {
      $(panel).querySelectorAll('button').forEach((button, i) => {
        button.addEventListener('click', () => {
          if (!ready || !inMenu || button.disabled || button.closest('[hidden]')) return;
          window.dispatchEvent(new CustomEvent('watch:menu', {
            detail:{phase:slots[1], paused:!!(slots[2] & PAUSED), index:i}
          }));
        });
      });
    }
  }

  function validV4(p) {
    return p.every(n => n === (n | 0)) && p[20] >= 0 && p[20] <= 6 && p[25] >= 0 && p[25] <= 7 &&
      !(p[32] & ~0x3ffff) && (!p[32] || !!(p[32] & 65535)) && !(p[33] & ~0x1ffff) &&
      !(p[34] & ~7) && !(p[35] & ~31);
  }

  function validMeta(m) {
    const validList = (values, lo, hi) => values == null || (Array.isArray(values) &&
      values.every(s => Number.isInteger(s?.kind) && s.kind >= lo && s.kind <= hi &&
        Number.isInteger(s.stacks) && s.stacks >= 0 && Number.isInteger(s.remainingTicks) && s.remainingTicks >= 0));
    return [undefined,'zh','en'].includes(m.lang) &&
      (m.tutorialStep == null || (Number.isInteger(m.tutorialStep) && m.tutorialStep >= 0 && m.tutorialStep <= 6)) &&
      validList(m.buffs, 1, 3) && validList(m.debuffs, 4, 8) &&
      (m.saveSlots == null || (Array.isArray(m.saveSlots) && [0,4].includes(m.saveSlots.length) &&
        m.saveSlots.every((s,i) => s?.slotId === i && typeof s.occupied === 'boolean' &&
          (!s.occupied || (s.room >= 1 && s.room <= 12 && s.hp > 0 && s.hp <= s.maxHp &&
            [1,2,3].includes(s.weaponId) && [0,1,2].includes(s.tier) && Number.isInteger(s.elapsedTicks))))));
  }

  function weaponName(id) { return table('Weapons')[id - 1] || table('Weapons')[0]; }

  function pageV4() {
    const phase = slots[1];
    const selected = phase === TITLE && slots[14] < 0 ? metadata.titleCursor ?? 0 : slots[14] % 16;
    const panel = phase === 7 ? 'settings-panel' : phase === 8 ? 'save-panel' :
      phase === LOADOUT ? 'gear-panel' : phase === TITLE ? 'title-actions' : 'pause-actions';
    for (const id of pages) show($(id), id === panel);
    const titles = [t('孤锋出关','Lone Blade'), table('Special')[13], table('Title')[3],
      t('存档','Save slots'), table('Title')[2]];
    text($('page-title'), titles[pages.indexOf(panel)]);
    text($('page-context'), [tiers[slots[19]],weaponName(metadata.weapon),slots[18] + t(' 关印',' seals')].join(' · '));
    show($('page-credits'), phase === TITLE);
    text($('page-credits'), t('署名与源码','Credits'));
    const back = table('Options')[5], settings = metadata.settings || {};
    const toggles = [settings.mute, settings.reducedFlash, settings.noShake, false, metadata.tutorialEnabled !== false];
    let note = t('方向键选择 · E / Y 确认 · Esc / B 返回','Arrows · E / Y confirm · Esc / B back');
    if (phase === TITLE && !metadata.hasSave) note = t('暂无可用存档','No saves available');
    if (phase === LOADOUT) note = t(['初更出关后开启二更','增援更快，出关后开启三更','增援更快，收招缩短，留意落火'][slots[19]],
      ['Escape to unlock Watch II','Faster reinforcements','Faster recovery · Watch for fire'][slots[19]]);
    if (phase === LOADOUT && selected === 2)
      note = t('近战击杀加速 · 连续远射两次，装填变慢','Close kills boost speed · Two long shots slow reload');
    if (phase === LOADOUT && selected === 3)
      note = t('剑击回弹 · 移速降低 · 连击四次过热，滑铲散热','Slash restores ammo · Slower movement · Four attacks heat up · Slide to cool');
    if (phase === 8 && slots[14] >= 16) note = t('再次确认或按返回取消','Confirm again or go back to cancel');
    text($('page-note'), note);
    const buttons = $(panel).querySelectorAll('button');
    buttons.forEach((button, i) => {
      let name, enabled = true;
      if (phase === TITLE) {
        name = table('Title')[i];
        enabled = i !== 1 || metadata.hasSave === true;
      } else if (phase === 7) {
        name = table('Options')[i];
        if (i === 3) name += t(' · 简体中文',' · English');
        else if (i !== 5) name += toggles[i] ? t(' · 开',' · On') : t(' · 关',' · Off');
      } else if (phase === 8) {
        if (i === 12) name = back;
        else {
          const id = Math.floor(i / 3), save = metadata.saveSlots?.[id], confirm = slots[14] === i + 16;
          const title = id ? t('存档 ','Slot ') + id : t('自动存档','Auto');
          if (i % 3 === 0) {
            const info = save?.occupied ?
              title + ' · ' + save.room + ' ' + rooms[save.room-1] + ' · ' + tiers[save.tier] + '\n' +
              weaponName(save.weaponId) + ' · HP ' + save.hp + '/' + save.maxHp + ' · ' + clock(save.elapsedTicks) :
              title + t(' · 空存档',' · Empty');
            text(button.previousElementSibling, info);
            name = t('读取','Load');
          } else if (i % 3 === 1) name = confirm ? t('确认覆盖','Replace?') :
            save?.occupied ? t('覆盖保存','Replace') : t('保存','Save');
          else name = confirm ? t('确认删除','Delete?') : t('删除','Delete');
          enabled = i % 3 === 1 ? !!save && id > 0 && [COMBAT,DRAFT].includes(metadata.settingsReturnPhase) : !!save?.occupied;
          label(button, title + ' · ' + name);
        }
      } else if (phase === LOADOUT) {
        if (i < 4) {
          const id = [9,10,2,3][i], price = [2,3,5,6][i], owned = metadata.unlocked?.includes(id);
          const [heading,positive,negative,state] = button.children;
          text(heading, i < 2 ? rewards[id][0] : weaponName(id));
          text(positive, [t('反击弹射','Ricochet'), t('闪避减冷却','Dodge bonus'),
            t('+ 疾步','+ Haste'), t('+ 破甲 · 剑意','+ Break · Flow')][i]);
          text(negative, ['', '', t('- 远射散逸','- Spread'), t('- 沉重 · 过热','- Heavy · Heat')][i]);
          text(state, !owned ? price + t(' 关印',' seals') + (slots[18] < price ? t(' · 不足',' · Low') : '') :
            i < 2 ? t('已入牌池','Owned') : metadata.weapon === id ? t('已装备','Equipped') : t('可装备','Equip'));
        } else name = [tiers[slots[19]], table('Title')[0], back][i-4];
      } else {
        name = table('Pause')[i];
        enabled = phase !== EXIT || i !== 1;
      }
      if (name) text(button, name);
      button.disabled = !enabled;
      button.setAttribute('aria-pressed', String(enabled && selected === i));
    });
    if (buttons[selected] && !buttons[selected].disabled) buttons[selected].focus({preventScroll:true});
  }

  function guideV4(state, fallback) {
    const use = hintDevice === 'touch' ? t('交互','Use') : hintDevice === 'pad' ? 'Y' : 'E';
    const fire = hintDevice === 'touch' ? t('开火','Fire') : hintDevice === 'pad' ? 'RT' : 'F';
    if (slots[25] === 7) {
      const left = Math.max(0, slots[22] - slots[21]);
      const task = slots[20] === 4 ? use + t(' 点灯，还差 ',' Light · ') + left :
        slots[20] === 2 ? use + '+' + fire + t(' 射击，还差 ',' Shoot · ') + left : goal();
      return t('门已上锁 · ','Locked · ') + task;
    }
    if (state.tutorialEnabled !== false && state.tutorialStep) {
      if (hintDevice === 'touch') return t(['靠近灯火 · 轻触交互','按住跳跃 · 空中再按二段跳','开火迎敌 · 靠近点灯',
        '门锁已解 · 向右走到门前交互','按住交互 + 开火击碎锁具','击碎剩下的锁具'],
        ['Approach lantern · Use','Hold Jump · Tap again in air','Fire · Approach lantern',
          'Unlocked · Go right · Use','Hold Use + Fire at locks','Break remaining locks'])[state.tutorialStep - 1];
      return table('Guide')[state.tutorialStep - 1].replace('E + F', use + ' + ' + fire)
        .replace('F ', fire + ' ').replace('空格 / A', hintDevice === 'pad' ? 'A' : '空格');
    }
    if (slots[1] === EXIT) return t('门锁已解 · ','Unlocked · ') + fallback;
    return fallback;
  }

  function stateV4() {
    const aim = slots[32], melee = slots[33], target = aim & 65535, cooldown = melee & 65535;
    let mode = target ? (aim & 65536 ? t('手动','Manual') : t('自动','Auto')) + ' #' + target : '';
    if (melee & 65536) mode += cooldown ? ' ' + (Math.ceil(cooldown / 6) / 10) + 's' : t(' 近身剑攻就绪',' Slash ready');
    const state = roomMeta();
    for (const [id, bits, offset] of [['buffs', slots[34], 0], ['debuffs', slots[35], 3]]) {
      const list = [];
      for (let i = 0; bits >> i; i++) {
        if (!(bits & (1 << i))) continue;
        const status = state[id]?.find(item => item.kind === i + offset + 1);
        list.push(table('Effects')[offset + i] + (status?.stacks > 1 ? '×' + status.stacks : ''));
      }
      text($(id), list.join(' '));
    }
    text($('target'), mode);
    show($('battle-state'), mode || slots[34] || slots[35]);
  }

  if (v3) round2Controls();
  layout();
  return {
    ...(v4 ? {hudV4:hud} : v3 ? {hudV3:hud} : {hud}), meta, hint,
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
