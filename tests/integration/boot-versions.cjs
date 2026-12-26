'use strict';
// Run the shipped loader against protocol doubles. A handshake must never consume a sample.
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const script = fs.readFileSync(path.join(__dirname, '../../Web/boot.js'), 'utf8');
const marker = 'const requiredBridge = 4;';
assert.equal(script.split(marker).length, 2);
const hosts = [
  {version: 1, read() {}, hud() {}},
  {version: 2, read() {}, hud() {}, meta() {}},
  {version: 3, inputCount: 15, hudCount: 32, read() {}, hud() {}, meta() {}},
  {version: 4, inputCount: 17, hudCount: 36, read() {}, hud() {}, meta() {}}
];
let cases = 0;
function check(required, host, compatible) {
  let loaded = 0;
  const nodes = {'#mismatch': {hidden:true}, '#menu': {}, '#touch': {}};
  const document = {
    querySelector: id => nodes[id],
    createElement: () => ({}),
    body: {appendChild() { loaded++; }}
  };
  if (host && typeof host.read === 'function') {
    const fail = () => assert.fail('boot sampled input');
    host = {...host, read:fail, readLegacy:host.readLegacy && fail};
  }
  const code = script.replace(marker, 'const requiredBridge = ' + required + ';');
  vm.runInNewContext(code, {window:{watch:host}, document}, {filename:'boot.js'});
  assert.equal(loaded, Number(compatible), 'required ' + required + ', got ' + host?.version);
  assert.equal(nodes['#mismatch'].hidden, compatible);
  if (!compatible) assert.ok(nodes['#menu'].hidden && nodes['#touch'].hidden);
  cases++;
}
for (const version of [1, 2, 3, 4]) {
  for (const host of hosts) check(version, host, version === host.version);
  check(version, null, false);
  const host = hosts[version - 1];
  for (const field of ['read', 'hud']) check(version, {...host, [field]:undefined}, false);
  for (const field of ['inputCount', 'hudCount']) check(version, {...host, [field]:-1}, false);
  if (version !== 1) check(version, {...host, meta:null}, false);
}
check(1, {...hosts[1], readLegacy() {}}, true);
for (const broken of [{meta:null}, {hudCount:7}, {inputCount:10}, {inputCount:null}])
  check(1, {...hosts[1], readLegacy() {}, ...broken}, false);
check(3, {...hosts[2], inputCount:13}, false);
check(3, {...hosts[2], hudCount:20}, false);
check(3, {...hosts[2], inputCount:undefined}, false);
check(3, {...hosts[2], hudCount:undefined}, false);
check(4, {...hosts[2], version:4}, false);
console.log('PASS boot versions:', cases, 'host cases, no speculative reads');
