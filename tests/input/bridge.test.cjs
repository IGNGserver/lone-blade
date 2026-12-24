'use strict';
// Exercise the linked helper names as well as the raw-library path used in Chromium.
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const source = fs.readFileSync(path.join(__dirname, '../../Unity/Assets/Plugins/WebGL/Watch.jslib'), 'utf8');
const frames = [null, require('./input-v1-10.json'), require('../contracts/fixtures/input-v2-13.json'),
  require('../contracts/fixtures/v3/input-jump-slide.json').Samples];

for (const [version, inputs, hudCount] of [[1,10,7], [2,13,20], [3,15,32]]) {
  const library = {};
  const heap = new ArrayBuffer(512), HEAP32 = new Int32Array(heap),
    HEAPF32 = new Float32Array(heap), HEAPU8 = new Uint8Array(heap);
  let sample, reads = 0, hud, meta, errors = 0;
  const host = {version, inputCount:inputs, hudCount,
    read() { ++reads; return sample; },
    hud(...args) { hud = version === 1 ? args : args[0]; },
    meta(text) { meta = text; },
    mismatch() { ++errors; }};
  const window = {watch:host};
  const context = vm.createContext({window, HEAP32, HEAPF32, HEAPU8, TextDecoder, Float32Array,
    LibraryManager:{library}, mergeInto:Object.assign});
  vm.runInContext(source, context);
  const suffix = version === 1 ? '' : 'V' + version;
  function link(name) {
    name += suffix;
    for (const dep of library[name + '__deps']) context[dep.slice(1)] = library[dep];
    return vm.runInContext('(' + library[name].toString() + ')', context);
  }
  const read = link('WatchRead'), send = link('WatchHud');
  delete context.LibraryManager;
  const tail = heap.byteLength - inputs * 4;
  function reject(ptr, calls) {
    HEAPF32.fill(-77);
    const before = reads;
    assert.equal(read(ptr), 0);
    assert.equal(reads - before, calls, 'unexpected extra read or premature sampling');
    assert.ok(HEAPF32.every(v => v === -77), 'partial heap write');
  }
  for (const row of frames[version]) {
    sample = row.Raw;
    HEAPF32.fill(-77);
    reads = 0;
    assert.equal(read(tail), 1);
    assert.equal(reads, 1);
    assert.deepEqual(Array.from(HEAPF32.slice(tail/4)), row.Raw.map(Math.fround));
    assert.ok(HEAPF32.slice(0,tail/4).every(v => v === -77));
  }
  for (const ptr of [0, -4, 1, 4.5, NaN, Infinity, tail + 4, 2**32 + 4]) reject(ptr, 0);
  for (const [field, value] of [['version',0],['inputCount',inputs+1],['hudCount',hudCount-1],
    ['read',null],['hud',null],...(version === 1 ? [] : [['meta',null]]),
    ...(version === 3 ? [['inputCount',undefined],['hudCount',undefined]] : [])]) {
    window.watch = {...host, [field]:value};
    reject(4,0);
  }
  window.watch = null;
  reject(4,0);
  window.watch = host;
  for (sample of [null, {}, Array(inputs), new Float32Array(inputs-1), new Int32Array(inputs),
    ...[10,13,15,inputs+1].filter(n => n !== inputs).map(n => Array(n).fill(0))]) reject(4,1);
  for (let i=0; i<inputs; ++i) {
    for (const bad of [NaN, -Infinity, Infinity, i < 2 ? 1.01 : i === 2 ? 2 : i === 3 ? 1 : .25,
      i === 12 ? 4 : 2]) {
      sample = Array(inputs).fill(0);
      sample[5] = 1;
      sample[i] = bad;
      reject(4,1);
    }
  }
  for (const [x,y] of [[-1,0],[0,-1],[641,360],[640,361]]) {
    sample = Array(inputs).fill(0);
    sample.splice(2,3,x,y,1);
    reject(4,1);
  }
  sample = new Float32Array(inputs);
  sample.set([0,0,640,360,1]);
  assert.equal(read(4),1);
  let accesses = 0;
  sample = Array(inputs).fill(0);
  Object.defineProperty(sample, 5, {get() {
    if (++accesses > 1) throw Error('re-read slot');
    return 1;
  }});
  assert.equal(read(4),1);
  assert.equal(HEAPF32[6],1);
  assert.equal(accesses,1);
  sample = new Float32Array(inputs);
  // A replaced live host must invalidate the sender's revision before the first new sample.
  window.watch = {...host};
  reject(4,0);
  window.watch = {...host, read() { ++reads; throw Error('stale'); }, mismatch() { throw Error('broken'); }};
  reject(4,1);
  window.watch = host;
  assert.equal(read(4),1);

  window.watch = null;
  assert.equal(version === 1 ? send(1,0,100,5,0,0,0) : send(4,hudCount),0);
  window.watch = host;
  reject(4,0); // lost exactly between read and HUD, back before next read
  assert.equal(read(4),1);

  if (version === 1) {
    const values = [1,2,85,4,35,3,1];
    assert.equal(send(...values),1);
    assert.deepEqual(hud,values);
    hud = null;
    for (const args of [values.slice(1), [...values,0], [1,2,3,4,5,6,NaN]]) {
      assert.equal(send(...args),0);
      assert.equal(hud,null);
    }
    reject(4,0);
    // Only the explicit legacy adapter may serve V1 on a V2 host.
    window.watch = {...host,version:2,inputCount:13,hudCount:20};
    reject(4,0);
    window.watch.readLegacy = () => sample;
    assert.equal(read(4),1);
    window.watch.version = 3;
    reject(4,0);
  } else {
    const at = HEAP32.length - hudCount;
    HEAP32.fill(0);
    HEAP32[at] = version;
    assert.equal(send(at*4,hudCount),1);
    HEAP32.fill(-1);
    assert.equal(hud[0],version);
    assert.equal(hud.length,hudCount);
    hud = null;
    for (const [ptr,n] of [[0,hudCount], ['4',hudCount], [5,hudCount], [at*4+4,hudCount],
      [at*4,hudCount-1], [4,hudCount+1], [at*4,hudCount]]) {
      assert.equal(send(ptr,n),0);
      assert.equal(hud,null);
    }
    reject(4,0);
    assert.equal(read(4),1);
    const sendMeta = link('WatchMeta');
    const text = JSON.stringify({rev:7,version,roomKey:'孤锋出关'});
    const bytes = new TextEncoder().encode(text);
    const offset = HEAPU8.length - bytes.length;
    HEAPU8.set(bytes,offset);
    assert.equal(sendMeta(offset,bytes.length),1);
    assert.equal(meta,text);
    meta = null;
    for (const [ptr,len] of [[0,1],[offset,0],[offset,bytes.length+1],[offset,1.1],[offset+.5,1]]) {
      assert.equal(sendMeta(ptr,len),0);
      assert.equal(meta,null);
    }
    for (const bad of [Uint8Array.of(0xc3), ...['{','{}','{"rev":1.5}','{"rev":-2}','{"rev":4294967296}','{"rev":1,"protocol":0}']
      .map(value => new TextEncoder().encode(value))]) {
      HEAPU8.set(bad,5);
      assert.equal(sendMeta(5,bad.length),0);
      assert.equal(meta,null);
    }
    reject(4,0);
    assert.equal(read(4),1);
  }
  console.log('PASS V' + version, inputs + '/' + hudCount, 'heap, golden packets, mixed hosts, faults:', errors);
}
