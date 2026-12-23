'use strict';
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
    if (!instance || !window.gufengProfile) return;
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
if (window.watch?.version === 2 && typeof window.watch.meta === 'function') {
  document.body.appendChild(loader);
} else {
  document.querySelector('#mismatch').hidden = false;
  document.querySelector('#menu').hidden = true;
  document.querySelector('#touch').hidden = true;
}
