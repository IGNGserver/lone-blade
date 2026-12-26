'use strict';
// web.py stamps this from the staged scene and rules, never from the cached host.
const requiredBridge = 4;
function matchesBridge(host, version) {
  if (!host || typeof host.read !== 'function' || typeof host.hud !== 'function') return false;
  // The shipped V2 host has an explicit legacy reader and a positional HUD overload.
  if (version === 1 && host.version === 2) return typeof host.readLegacy === 'function' && matchesBridge(host, 2);
  if (version !== host.version) return false;
  if (version === 1) return (host.inputCount === undefined || host.inputCount === 10) &&
    (host.hudCount === undefined || host.hudCount === 7);
  if (typeof host.meta !== 'function') return false;
  if (version === 2) return (host.inputCount === undefined || host.inputCount === 13) &&
    (host.hudCount === undefined || host.hudCount === 20);
  if (version === 4) return host.inputCount === 17 && host.hudCount === 36;
  return version === 3 && host.inputCount === 15 && host.hudCount === 32;
}
const statusLine = document.querySelector('#message');
function failed(error) {
  console.error(error);
  statusLine.textContent = '加载失败，请检查网络及 WebGL 2 支持后刷新。';
}
const loader = document.createElement('script');
loader.src = 'Build/{{LOADER}}';
loader.onerror = failed;
loader.onload = () => {
  createUnityInstance(document.querySelector('canvas'), {
    dataUrl: 'Build/{{DATA}}',
    frameworkUrl: 'Build/{{FRAMEWORK}}',
    codeUrl: 'Build/{{WASM}}',
    streamingAssetsUrl: 'StreamingAssets',
    companyName: 'IGNGserver',
    productName: '孤锋出关',
    productVersion: '0.1',
    devicePixelRatio: Math.min(devicePixelRatio, 2)
  }, progress => {
    if (document.querySelector('#go').hidden)
      statusLine.textContent = '正在点灯　' + Math.floor(progress * 100) + '%';
  }).then(instance => {
    if (!instance || !window.gufengProfile || requiredBridge === 1) return;
    if (requiredBridge === 4) {
      // The V4 session owns settings and only accepts clicks for its current page.
      window.addEventListener('watch:menu', ({detail}) => {
        const {phase, paused, index} = detail || {};
        if (Number.isInteger(phase) && phase >= 0 && phase <= 8 && typeof paused === 'boolean' &&
            Number.isInteger(index) && index >= 0 && index <= 12)
          instance.SendMessage('GameController', 'MenuClick', phase * 32 + Number(paused) * 16 + index);
      });
      return;
    }
    const profile = window.gufengProfile;
    const settings = profile.read().settings;
    window.watch.meta(JSON.stringify({rev: -1, settings}));
    const mute = enabled => instance.SendMessage('GameController', 'SetMuted', enabled ? 1 : 0);
    const visuals = s => instance.SendMessage('GameController', 'SetVisuals',
      (s.reducedFlash ? 1 : 0) | (s.noShake ? 2 : 0));
    visuals(settings);
    mute(settings.mute);
    window.addEventListener('watch:settings', ({detail}) => {
      for (const name of ['mute', 'reducedFlash', 'noShake']) profile.setSetting(name, detail[name]);
      visuals(detail);
      mute(detail.mute);
    });
  }).catch(failed);
};
if (matchesBridge(window.watch, requiredBridge)) {
  document.body.appendChild(loader);
} else {
  document.querySelector('#mismatch').hidden = false;
  document.querySelector('#menu').hidden = true;
  document.querySelector('#touch').hidden = true;
}
