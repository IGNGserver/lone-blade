'use strict';
window.watch = (() => {
  const $ = id => document.getElementById(id);
  const canvas = $('game'), stick = $('stick');
  const held = new Set(), pointers = new Map(), pads = new Map(), blocked = new Set();
  const edges = new Set(), taps = new Set();
  let active = !document.hidden, interrupted = false, blurred = false, hiddenPage = false;
  let owner = null, sequence = 0, keyOrder = 0, pick = null, stickId = null;
  let previousKeys = 0, previousTouch = 0, rearmPads = false, rearmDom = false, badMeta = false;
  let syncHud = true, useHeld = false;
  const ui = createWatchHud(clear);
  // M8 opts in as a group. boot.js independently checks the staged rules.
  // Select the presenter once, without consuming a sample.
  const round3 = typeof ui.hudV4 === 'function';
  const round2 = round3 || typeof ui.hudV3 === 'function';
  if (round2 && (typeof ui.meta !== 'function' || !document.querySelector('[data-action="jump"]') ||
      !document.querySelector('[data-action="slide"]'))) return null;
  const [version, inputCount, hudCount] = round3 ? [4,17,36] : round2 ? [3,15,32] : [2,13,20];
  const actions = new Set(['move', 'fire', 'use', 'pause', ...(round2 ? ['jump', 'slide'] : ['roll'])]);
  const bindings = {
    KeyA: 'left', KeyD: 'right', KeyW: 'up', KeyS: 'down',
    ArrowLeft: round3 ? 'targetLeft' : 'left', ArrowRight: round3 ? 'targetRight' : 'right',
    ArrowUp: round3 ? 'targetUp' : 'up', ArrowDown: round3 ? 'targetDown' : 'down',
    KeyF: 'fire', KeyE: 'use', Enter: 'use', NumpadEnter: 'use', Escape: 'pause',
    ...(round2 ? {Space: 'jump', ShiftLeft: 'slide', ShiftRight: 'slide', KeyC: 'slide'} : {Space: 'roll'})
  };

  window.addEventListener('keydown', e => {
    const action = bindings[e.code];
    if (!active || !ui.ready || !action || e.altKey || e.ctrlKey || e.metaKey || e.target.closest?.('a')) return;
    e.preventDefault();
    if (e.repeat || held.has(e.code)) return;
    held.add(e.code);
    edges.add(action);
    keyOrder = ++sequence;
  }, true);
  window.addEventListener('keyup', e => held.delete(e.code), true);

  function move(e) {
    const p = pointers.get(e.pointerId);
    if (!p) return;
    if (e.pointerType === 'mouse' && !(e.buttons & 1)) return release(e);
    if (p.action === 'move') {
      const r = stick.getBoundingClientRect();
      let x = e.clientX - r.left - r.width / 2, y = e.clientY - r.top - r.height / 2;
      const radius = r.width * .32, scale = Math.max(radius, Math.hypot(x, y), 1);
      x /= scale;
      y /= scale;
      if (Math.hypot(x, y) < .13) x = y = 0;
      if (x !== p.x || y !== p.y) p.order = ++sequence;
      p.x = x;
      p.y = y;
      stick.firstElementChild.style.transform = 'translate(' + x * radius + 'px,' + y * radius + 'px)';
    } else if (p.action === 'aim') {
      const r = canvas.getBoundingClientRect();
      p.x = (e.clientX - r.left) * 640 / r.width;
      p.y = (e.clientY - r.top) * 360 / r.height;
      p.inside = p.x >= 0 && p.x < 640 && p.y >= 0 && p.y < 360;
      if (p.inside) p.order = ++sequence;
    }
  }
  window.addEventListener('pointerdown', e => {
    if (e.pointerType === 'touch') ui.enableTouch();
    if (!active || !ui.ready || e.button !== 0 || pointers.has(e.pointerId)) return;
    const element = e.target.closest?.('[data-pick], [data-action], canvas');
    if (!element || element.disabled) return;
    const action = element.hasAttribute('data-pick') ? 'pick' :
      element === canvas ? 'aim' : element.dataset.action;
    if (action !== 'aim' && action !== 'pick' && !actions.has(action)) return;
    if (action === 'aim' && (ui.inMenu || e.pointerType === 'touch')) return;
    if (action === 'move' && stickId !== null) return;
    e.preventDefault();
    // A canceled pointer can disappear while the page is resizing.
    try { element.setPointerCapture(e.pointerId); } catch { return; }
    if (action === 'move') stickId = e.pointerId;
    const source = e.pointerType === 'touch' ? 'touch' : 'keys';
    const duplicate = round2 && [...pointers.values()].some(p => p.source === source && p.action === action);
    const p = {action, element, source, order: ++sequence};
    pointers.set(e.pointerId, p);
    element.classList.add('down');
    move(e);
    if (!duplicate && action !== 'move' && action !== 'pick') taps.add(p);
  }, true);

  function release(e) {
    const p = pointers.get(e.pointerId);
    if (!p) return;
    pointers.delete(e.pointerId);
    if (stickId === e.pointerId) {
      stickId = null;
      stick.firstElementChild.style.transform = '';
    }
    if (![...pointers.values()].some(other => other.element === p.element))
      p.element.classList.remove('down');
    if (e.type !== 'pointerup') {
      taps.delete(p);
      // A sampled use is committed on release. Cancellation must abort it,
      // not manufacture a release in the next packet.
      if (round2 && p.action === 'use' && useHeld && owner === p.source &&
          ![...pointers.values()].some(other => other.source === p.source && other.action === 'use'))
        interrupted = true;
    } else if (p.action === 'pick' && p.element.contains(document.elementFromPoint(e.clientX, e.clientY)))
      choose(p.element, p.source);
    if (p.element.hasPointerCapture(e.pointerId)) p.element.releasePointerCapture(e.pointerId);
  }
  function choose(element, source) {
    if (!pick && active && ui.ready && !element.disabled && /^[123]$/.test(element.dataset.pick))
      pick = {source, value: Number(element.dataset.pick), order: ++sequence};
  }
  window.addEventListener('click', e => {
    const card = e.target.closest?.('[data-pick]');
    if (card && e.detail === 0) choose(card, 'keys');
  }, true);
  window.addEventListener('pointermove', move, true);
  for (const event of ['pointerup', 'pointercancel', 'lostpointercapture'])
    window.addEventListener(event, release, true);

  // The HUD refits independently. Never reuse a contact from the old coordinate space.
  function cancelPointers() {
    taps.clear();
    pick = null;
    previousTouch = 0;
    for (const pointerId of pointers.keys()) release({pointerId});
  }
  function refit() {
    if (!round2) return cancelPointers();
    if (useHeld) interrupted = true;
    clear();
  }
  window.addEventListener('resize', refit);
  window.addEventListener('orientationchange', refit);
  window.screen.orientation?.addEventListener('change', refit);
  window.visualViewport?.addEventListener('resize', refit);
  window.visualViewport?.addEventListener('scroll', refit);

  function clear() {
    // Overlay transitions already reset the latch. No synthetic interrupt.
    useHeld = false;
    cancelPointers();
    held.clear();
    edges.clear();
    keyOrder = previousKeys = 0;
    owner = null;
    for (const index of pads.keys()) blocked.add(index);
    pads.clear();
  }
  function visibility() {
    const next = !blurred && !hiddenPage && !document.hidden;
    if (active && !next) {
      interrupted = true;
      rearmDom = rearmPads = true;
      clear();
    }
    active = next;
  }
  window.addEventListener('blur', () => { blurred = true; visibility(); });
  window.addEventListener('focus', () => { blurred = hiddenPage = false; visibility(); });
  window.addEventListener('pagehide', () => { hiddenPage = true; visibility(); });
  window.addEventListener('pageshow', () => { hiddenPage = false; visibility(); });
  document.addEventListener('visibilitychange', visibility);

  function detach(index) {
    pads.delete(index);
    blocked.add(index);
    if (owner === index) {
      if (round2 && useHeld) interrupted = true;
      owner = null;
    }
  }
  window.addEventListener('gamepaddisconnected', e => detach(e.gamepad.index));
  window.addEventListener('gamepadconnected', e => {
    if (pads.has(e.gamepad.index)) detach(e.gamepad.index);
  });
  const axis = value => Number.isFinite(value) && Math.abs(value) > .2 ? Math.sign(value) * Math.min(1, Math.abs(value)) : 0;
  const direction = x => Math.abs(x) >= .5 ? Math.sign(x) : 0;

  // V4 digital edges are independent of movement and right-stick aim.
  // In overlays only the menu consumes them, one step per press.
  function navigate(s, x, y) {
    if (ui.inMenu) {
      s.nav = y || x || s.nav;
      s.use ||= s.jump;
      s.jump = s.jumpHeld = false;
    } else {
      s.nav = 0;
      s.targetX = x;
      s.targetY = y;
    }
  }

  function samplePads(samples) {
    let devices;
    try { devices = navigator.getGamepads?.() || []; }
    catch { devices = []; rearmPads = true; }
    const seen = new Set();
    for (const pad of devices) {
      if (!pad?.connected || pad.mapping !== 'standard') continue;
      const id = pad.index;
      seen.add(id);
      const down = i => !!pad.buttons[i]?.pressed;
      const left = axis(pad.axes[0]), vertical = axis(pad.axes[1]), aim = axis(pad.axes[2]);
      const x = round3 ? left : left + down(15) - down(14);
      const y = round3 ? vertical : vertical + down(13) - down(12);
      const fire = down(7) || down(2), useHeld = down(3) || down(5), pause = down(9);
      const roll = !round2 && down(0), jumpHeld = round2 && down(0), slide = round2 && down(1);
      const engaged = left || vertical || aim || down(15) || down(14) || down(13) || down(12) ||
        fire || useHeld || roll || jumpHeld || slide || pause;
      const prev = pads.get(id);
      if (rearmPads || (prev && prev.name !== pad.id)) detach(id);
      if (blocked.has(id)) {
        if (engaged) continue;
        blocked.delete(id);
      }
      const dir = direction(round3 && Math.abs(y) > Math.abs(x) ? y : x);
      const state = {name: pad.id, useHeld, roll, jumpHeld, slide, pause, fire, dir, engaged,
        moving: !!(x || y), aim, up: down(12), down: down(13), left: down(14), right: down(15)};
      pads.set(id, state);
      const sample = {source:id, x, y, aimX:aim, fire, useHeld, use:useHeld && !prev?.useHeld,
        jumpHeld, jump:jumpHeld && !prev?.jumpHeld, slide:slide && !prev?.slide,
        roll:roll && !prev?.roll, pause:pause && !prev?.pause, nav:dir && dir !== prev?.dir ? dir : 0};
      if (round3) {
        const edge = key => state[key] && !prev?.[key];
        navigate(sample, edge('right') - edge('left'), edge('down') - edge('up'));
        if (ui.inMenu) {
          sample.pause ||= sample.slide;
          sample.slide = false;
        }
      }
      // Polled edges lose ties to timestamped DOM presses. Stick drift never steals a held action.
      if (engaged && (!prev?.engaged || sample.nav || sample.use || sample.roll || sample.pause ||
          sample.jump || sample.slide || sample.targetX || sample.targetY ||
          (fire && !prev.fire) || (state.moving && !prev.moving) || (aim && (!prev.aim || aim * prev.aim < 0)) ||
          (state.up && !prev.up) || (state.down && !prev.down))) sample.order = 1;
      samples.push(sample);
    }
    for (const id of pads.keys()) if (!seen.has(id)) detach(id);
    if (!seen.size) ui.forgetPad();
    if (seen.size) rearmPads = false;
  }

  function sampleDom() {
    const keys = {source:'keys', order:keyOrder, x:0, y:0, fire:edges.has('fire'),
      use:edges.has('use'), pause:edges.has('pause'), roll:edges.has('roll'),
      jump:edges.has('jump'), slide:edges.has('slide')};
    const touch = {source:'touch', order:0, x:0, y:0};
    for (const code of held) {
      const action = bindings[code];
      if (action === 'fire') keys.fire = true;
      if (action === 'use') keys.useHeld = true;
      if (action === 'jump') keys.jumpHeld = true;
      keys.x += (action === 'right') - (action === 'left');
      keys.y += (action === 'down') - (action === 'up');
    }
    function apply(p, pressed) {
      const s = p.source === 'touch' ? touch : keys;
      if (p.action === 'pick' || (p.action === 'aim' && !p.inside)) return;
      s.order = Math.max(s.order, p.order);
      if (p.action === 'move') { s.x += p.x; s.y += p.y; }
      else if (p.action === 'aim') {
        s.aimX = p.x;
        s.aimY = p.y;
        s.point = s.fire = true;
      } else if (pressed || p.action === 'fire') s[p.action] = true;
      else if (p.action === 'use') s.useHeld = true;
      else if (p.action === 'jump') s.jumpHeld = true;
    }
    for (const p of taps) apply(p, true);
    for (const p of pointers.values()) { apply(p, false); p.order = 0; }
    if (pick) {
      const s = pick.source === 'touch' ? touch : keys;
      s.pick = pick.value;
      s.order = pick.order;
    }
    const kd = direction(keys.x), td = direction(touch.x);
    keys.nav = kd ? (kd !== previousKeys ? kd : 0) : edges.has('right') - edges.has('left');
    touch.nav = td !== previousTouch ? td : 0;
    if (round3) {
      keys.nav = (edges.has('down') - edges.has('up')) || (edges.has('right') - edges.has('left'));
      navigate(keys, edges.has('targetRight') - edges.has('targetLeft'),
        edges.has('targetDown') - edges.has('targetUp'));
      navigate(touch, 0, 0);
    }
    previousKeys = kd;
    previousTouch = td;
    edges.clear();
    taps.clear();
    keyOrder = 0;
    pick = null;
    return [keys, touch];
  }

  function interruptPacket() {
    interrupted = false;
    clear();
    const empty = Array(inputCount).fill(0);
    empty[9] = 1;
    return empty;
  }

  function read(legacy = false) {
    if (interrupted) return interruptPacket();
    if (!active || !ui.ready || badMeta) return Array(inputCount).fill(0);
    const samples = sampleDom();
    // Keyup may be lost while backgrounded. Discard repeats and require one
    // foreground neutral sample before accepting new keyboard or pointer holds.
    const waiting = rearmDom;
    if (waiting) rearmDom = !!(held.size || pointers.size || samples.some(s => s.order));
    if (legacy) rearmPads = false;
    samplePads(samples);
    if (interrupted) return interruptPacket();
    if (waiting) return Array(inputCount).fill(0);
    // Pause wins globally. Otherwise the latest fresh action owns the entire packet.
    // Inactive sources still advance their edge history, so old holds cannot replay.
    let chosen;
    for (const s of samples) {
      if (!s.order) continue;
      if (!chosen || (s.pause && !chosen.pause) ||
          (!!s.pause === !!chosen.pause && s.order > chosen.order)) chosen = s;
    }
    if (chosen) {
      owner = chosen.source;
      ui.hint(typeof owner === 'number' ? 'pad' : owner);
    }
    const s = legacy ? legacyMix(samples) : samples.find(value => value.source === owner);
    if (!s) return Array(inputCount).fill(0);
    useHeld = !!s.useHeld;
    const scale = Math.max(1, Math.hypot(s.x, s.y));
    const packet = [s.x / scale, s.y / scale, s.aimX || 0, s.aimY || 0, +!!s.point, +!!s.fire,
      +!!s.use, +!!(round2 ? s.slide : s.roll), +!!s.pause, 0, +!!s.useHeld, s.nav || 0, s.pick || 0];
    if (round2) packet.push(+!!s.jump, +!!s.jumpHeld);
    if (round3) packet.push(s.targetX || 0, s.targetY || 0);
    return packet;
  }

  // The V1 compatibility adapter alone combines multiple devices.
  function legacyMix(samples) {
    const result = {x:0, y:0, aimX:0};
    for (const s of samples) {
      result.x += s.x;
      result.y += s.y;
      if (s.point) { result.point = true; result.aimX = s.aimX; result.aimY = s.aimY; }
      else if (!result.point) result.aimX += s.aimX || 0;
      for (const key of ['fire','use','roll','pause']) result[key] ||= s[key];
      if (typeof s.source === 'number' && s.order) ui.hint('pad');
    }
    if (!result.point) result.aimX = Math.max(-1, Math.min(1, result.aimX));
    return result;
  }

  function mismatch(kind) {
    if (kind === 'meta') badMeta = true;
    syncHud = true;
    clear();
    if (round3) ui.hudV4(null, true);
    else if (round2) ui.hudV3(null, true);
    else ui.hud(null);
    return false;
  }
  function hud(slots, ...legacy) {
    if (!round2 && legacy.length === 6 && validInts([slots, ...legacy]) &&
        slots >= 0 && slots <= 7 && !(legacy[0] & ~127) && legacy[2] >= 0 && legacy[2] <= 5) {
      ui.hud(slots, ...legacy);
      return true;
    }
    if (badMeta || legacy.length || !(slots instanceof Int32Array || Array.isArray(slots)) ||
        slots.length !== hudCount || slots[0] !== version ||
        (Array.isArray(slots) && !validInts(slots)) ||
        slots[1] < 0 || slots[1] > (round3 ? 8 : 6) || (slots[2] & ~15) || slots[6] < 0 || slots[6] > 64 ||
        (round2 && !validRound2(slots)) || (round3 && !validRound3(slots))) return mismatch('hud');
    const accepted = round3 ? ui.hudV4(slots, syncHud) :
      round2 ? ui.hudV3(slots, syncHud) : (ui.hudV2 || ui.hud)(slots);
    if (accepted === false) return mismatch('hud');
    syncHud = false;
    return true;
  }
  function validRound2(s) {
    // Enum and flag domains come from EncounterContracts and HudContracts.
    for (let i = 20; i < 32; ++i) if (s[i] < 0) return false;
    return s[8] >= 0 && s[10] >= 0 && s[20] <= 6 && !(s[24] & ~31) &&
      s[25] <= (round3 ? 7 : 6) && !(s[26] & ~3) && !(s[30] & ~63);
  }
  function validRound3(s) {
    // HudSlotsV4 packs 16-bit actor/cooldown values and two/one flags.
    // StatusBits has three buff and five debuff bits. Stacks are metadata.
    return !(s[32] & ~0x3ffff) && (!s[32] || (s[32] & 0xffff) !== 0) &&
      !(s[33] & ~0x1ffff) && !(s[34] & ~7) && !(s[35] & ~31);
  }
  function validInts(slots) {
    for (let i = 0; i < slots.length; i++)
      if (slots[i] !== (slots[i] | 0)) return false;
    return true;
  }
  function meta(json) {
    // rev is a data revision (including boot's -1), independent of the wire version.
    try {
      const value = JSON.parse(json);
      if (!value || value.rev !== (value.rev | 0) || value.rev < -1 ||
          (value.version !== undefined && value.version !== version) ||
          (value.protocol !== undefined && value.protocol !== version))
        return mismatch('meta');
      if (ui.meta(json) === false) return mismatch('meta');
      badMeta = false;
      return true;
    } catch { return mismatch('meta'); }
  }
  const host = {version, inputCount, hudCount, read: () => read(), hud, meta, mismatch};
  if (!round2) host.readLegacy = () => read(true).slice(0, 10);
  return host;
})();
