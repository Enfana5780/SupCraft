'use strict';

const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const ROOT = path.resolve(__dirname, '..');
const TIMEOUT_MS = 30000;

function normalizeError(err) {
  if (err && typeof err.message === 'string') {
    const out = new Error(err.message);
    if (err.stack) out.stack = err.stack;
    return out;
  }
  return new Error(String(err));
}

// Classic-worker sandbox: `self` is the global, postMessage delivers to the fake main thread.
class WorkerSim {
  constructor(file) {
    this.terminated = false;
    this.closed = false;
    this.failure = null;
    this.queue = [];
    this.waiters = [];
    this.messageListeners = [];
    this.timers = new Set();

    const timers = this.timers;
    const schedule = (fn, ms, args, repeat) => {
      let id;
      const run = () => {
        if (this.terminated) return;
        try {
          fn(...args);
        } catch (err) {
          this._fail(err);
        }
      };
      if (repeat) id = setInterval(run, ms);
      else id = setTimeout(() => { timers.delete(id); run(); }, ms);
      timers.add(id);
      return id;
    };

    const sandbox = {
      console,
      TextDecoder,
      TextEncoder,
      URL,
      URLSearchParams,
      atob: globalThis.atob,
      btoa: globalThis.btoa,
      performance: globalThis.performance,
      setTimeout: (fn, ms, ...args) => schedule(fn, ms, args, false),
      setInterval: (fn, ms, ...args) => schedule(fn, ms, args, true),
      clearTimeout: (id) => { timers.delete(id); clearTimeout(id); },
      clearInterval: (id) => { timers.delete(id); clearInterval(id); },
      queueMicrotask: (fn) => queueMicrotask(() => {
        if (this.terminated) return;
        try { fn(); } catch (err) { this._fail(err); }
      }),
      onmessage: null,
      postMessage: (message, transfer) => this._post(message, transfer),
      addEventListener: (type, fn) => {
        if (type === 'message' && fn) this.messageListeners.push(fn);
      },
      removeEventListener: (type, fn) => {
        if (type !== 'message') return;
        const at = this.messageListeners.indexOf(fn);
        if (at >= 0) this.messageListeners.splice(at, 1);
      },
      close: () => { this.closed = true; },
      importScripts: () => {
        throw new Error('importScripts is not allowed: worker must be standalone');
      },
    };
    sandbox.self = sandbox;
    this.sandbox = sandbox;
    this.ctx = vm.createContext(sandbox);

    // Objects crossing into the worker are created inside its realm, as structured clone would do.
    this.helpers = vm.runInContext(`({
      buffer(bytes) {
        const ab = new ArrayBuffer(bytes.length);
        new Uint8Array(ab).set(bytes);
        return ab;
      },
      open(buffer) { return { type: 'open', buffer }; },
      render(index) { return { type: 'render', index }; },
      event(data) { return { type: 'message', data, target: self, currentTarget: self }; },
    })`, this.ctx);

    const source = fs.readFileSync(file, 'utf8');
    vm.runInContext(source, this.ctx, { filename: file });
  }

  _post(message, transferArg) {
    if (this.terminated) return;
    const transfer = Array.isArray(transferArg)
      ? transferArg
      : transferArg && Array.isArray(transferArg.transfer)
        ? transferArg.transfer
        : [];
    const transferred = !!(message && message.rgba && transfer.includes(message.rgba));
    let copy;
    try {
      copy = structuredClone(message, { transfer });
    } catch (err) {
      this._fail(new Error(`worker postMessage failed: ${normalizeError(err).message}`));
      return;
    }
    this._deliver({ msg: copy, transferred });
  }

  _deliver(entry) {
    const i = this.waiters.findIndex((w) => w.pred(entry.msg));
    if (i < 0) {
      this.queue.push(entry);
      return;
    }
    const [waiter] = this.waiters.splice(i, 1);
    clearTimeout(waiter.timer);
    waiter.resolve(entry);
  }

  _fail(err) {
    if (!this.failure) this.failure = normalizeError(err);
    for (const waiter of this.waiters.splice(0)) {
      clearTimeout(waiter.timer);
      waiter.reject(this.failure);
    }
  }

  _dispatch(data) {
    if (this.terminated || this.closed || this.failure) return;
    const event = this.helpers.event(data);
    const handlers = [];
    if (typeof this.sandbox.onmessage === 'function') handlers.push(this.sandbox.onmessage);
    handlers.push(...this.messageListeners);
    for (const handler of handlers) {
      try {
        const ret = typeof handler === 'function'
          ? handler.call(this.sandbox, event)
          : handler && typeof handler.handleEvent === 'function'
            ? handler.handleEvent(event)
            : undefined;
        if (ret && typeof ret.then === 'function') ret.catch((err) => this._fail(err));
      } catch (err) {
        this._fail(err);
        break;
      }
    }
  }

  next(pred, label, timeout = TIMEOUT_MS) {
    if (this.failure) return Promise.reject(this.failure);
    const i = this.queue.findIndex((e) => pred(e.msg));
    if (i >= 0) return Promise.resolve(this.queue.splice(i, 1)[0]);
    if (this.terminated || this.closed) {
      return Promise.reject(new Error(`worker stopped while waiting for ${label}`));
    }
    return new Promise((resolve, reject) => {
      const waiter = { pred, resolve, reject, timer: null };
      waiter.timer = setTimeout(() => {
        const at = this.waiters.indexOf(waiter);
        if (at >= 0) this.waiters.splice(at, 1);
        reject(new Error(`timeout after ${timeout}ms waiting for ${label}`));
      }, timeout);
      this.waiters.push(waiter);
    });
  }

  openBytes(bytes) {
    const pending = this.next((m) => m.type === 'ready' || m.type === 'error', 'open reply');
    this._dispatch(this.helpers.open(this.helpers.buffer(bytes)));
    return pending;
  }

  requestRender(index) {
    const pending = this.next((m) => m.type === 'image' || m.type === 'error', `render(${index})`);
    this._dispatch(this.helpers.render(index));
    return pending;
  }

  throwIfFailed() {
    if (this.failure) throw this.failure;
  }

  terminate() {
    if (this.terminated) return;
    this.terminated = true;
    this.queue.length = 0;
    for (const id of this.timers) {
      clearTimeout(id);
      clearInterval(id);
    }
    this.timers.clear();
    for (const waiter of this.waiters.splice(0)) {
      clearTimeout(waiter.timer);
      waiter.reject(new Error('worker terminated'));
    }
    try { this.sandbox.close(); } catch {}
    this.closed = true;
  }
}

async function withWorker(file, fn) {
  const worker = new WorkerSim(file);
  try {
    const result = await fn(worker);
    worker.throwIfFailed();
    return result;
  } finally {
    worker.terminate(); // switching files destroys the old worker
  }
}

function isArrayBuffer(value) {
  return value instanceof ArrayBuffer || Object.prototype.toString.call(value) === '[object ArrayBuffer]';
}

function checkError(msg, label, expectedIndex) {
  assert.equal(msg.type, 'error', `${label}: expected error`);
  assert.equal(typeof msg.message, 'string', `${label}: error.message must be a string`);
  assert.ok(msg.message.trim().length > 0, `${label}: error.message must not be empty`);
  if (expectedIndex !== undefined && msg.index !== undefined) {
    assert.equal(msg.index, expectedIndex, `${label}: error.index mismatch`);
  }
}

function checkReady(ready, spec) {
  const label = spec.label;
  assert.equal(ready.type, 'ready', `${label}: open must produce ready`);
  assert.ok(Number.isInteger(ready.videoWidth) && ready.videoWidth > 0, `${label}: invalid videoWidth`);
  assert.ok(Number.isInteger(ready.videoHeight) && ready.videoHeight > 0, `${label}: invalid videoHeight`);
  if (spec.videoWidth !== undefined) assert.equal(ready.videoWidth, spec.videoWidth, `${label}: videoWidth`);
  if (spec.videoHeight !== undefined) assert.equal(ready.videoHeight, spec.videoHeight, `${label}: videoHeight`);
  assert.ok(Array.isArray(ready.rows), `${label}: rows must be an array`);
  if (spec.rowCount !== undefined) assert.equal(ready.rows.length, spec.rowCount, `${label}: row count`);
  assert.ok(ready.rows.length > 0, `${label}: rows must not be empty`);

  let previousStart = -Infinity;
  for (let i = 0; i < ready.rows.length; i++) {
    const row = ready.rows[i];
    const tag = `${label} row[${i}]`;
    assert.ok(Number.isFinite(row.startMs) && row.startMs >= 0, `${tag}: invalid startMs`);
    assert.ok(Number.isFinite(row.endMs) && row.endMs > row.startMs, `${tag}: endMs must be after startMs`);
    assert.ok(row.startMs >= previousStart, `${tag}: rows are not in time order`);
    previousStart = row.startMs;
    assert.ok(Number.isInteger(row.width) && row.width > 0, `${tag}: invalid width`);
    assert.ok(Number.isInteger(row.height) && row.height > 0, `${tag}: invalid height`);
    assert.equal(typeof row.forced, 'boolean', `${tag}: forced must be boolean`);
    if (spec.width !== undefined) assert.equal(row.width, spec.width, `${tag}: width`);
    if (spec.height !== undefined) assert.equal(row.height, spec.height, `${tag}: height`);
    if (spec.durationMs !== undefined) {
      const duration = row.endMs - row.startMs;
      assert.ok(
        Math.abs(duration - spec.durationMs) <= spec.durationTolerance,
        `${tag}: expected duration ~${spec.durationMs}ms, got ${duration}ms`,
      );
    }
  }
}

function checkImage(entry, index, width, height, label) {
  const msg = entry.msg;
  assert.equal(msg.type, 'image', `${label}: render(${index}) must produce image`);
  assert.equal(msg.index, index, `${label}: image.index`);
  assert.equal(msg.width, width, `${label}: image.width`);
  assert.equal(msg.height, height, `${label}: image.height`);
  assert.ok(entry.transferred, `${label}: rgba must be sent in the transfer list`);
  assert.ok(isArrayBuffer(msg.rgba), `${label}: rgba must be an ArrayBuffer`);
  assert.equal(msg.rgba.byteLength, width * height * 4, `${label}: rgba byteLength`);

  const pixels = new Uint8Array(msg.rgba);
  let transparent = 0;
  let solid = 0;
  for (let p = 3; p < pixels.length; p += 4) {
    if (pixels[p] === 0) transparent++;
    else if (pixels[p] === 255) solid++;
  }
  assert.ok(transparent > 0, `${label}: missing transparent pixels (alpha=0)`);
  assert.ok(solid > 0, `${label}: missing solid pixels (alpha=255)`);
  return { transparent, solid };
}

async function runSup(workerFile, spec) {
  const bytes = fs.readFileSync(spec.file);
  return withWorker(workerFile, async (worker) => {
    const opened = await worker.openBytes(bytes);
    if (opened.msg.type === 'error') assert.fail(`${spec.label}: open failed: ${opened.msg.message}`);
    const ready = opened.msg;
    checkReady(ready, spec);

    let transparent = 0;
    let solid = 0;
    for (let i = 0; i < ready.rows.length; i++) {
      const row = ready.rows[i];
      const reply = await worker.requestRender(i);
      if (reply.msg.type === 'error') assert.fail(`${spec.label} row[${i}]: render failed: ${reply.msg.message}`);
      const counts = checkImage(reply, i, row.width, row.height, `${spec.label} row[${i}]`);
      transparent += counts.transparent;
      solid += counts.solid;
    }

    if (spec.testInvalidIndex) {
      for (const bad of [-1, ready.rows.length, 0.5]) {
        const reply = await worker.requestRender(bad);
        assert.equal(reply.msg.type, 'error', `${spec.label}: render(${bad}) must return error`);
        checkError(reply.msg, `${spec.label} render(${bad})`, bad);
      }
    }
    return { rows: ready.rows.length, transparent, solid };
  });
}

async function runCorrupt(workerFile) {
  const badMagic = Uint8Array.from(Buffer.from('this is not a valid PGS stream', 'ascii'));
  // Valid "PG" segment header for a PCS declaring 10 payload bytes, with the payload missing.
  const truncated = new Uint8Array(13);
  truncated[0] = 0x50;
  truncated[1] = 0x47;
  truncated[10] = 0x16;
  truncated[11] = 0x00;
  truncated[12] = 0x0a;

  const cases = [['bad magic', badMagic], ['truncated segment', truncated]];
  for (const [label, bytes] of cases) {
    await withWorker(workerFile, async (worker) => {
      const reply = await worker.openBytes(bytes);
      assert.equal(reply.msg.type, 'error', `corrupt (${label}): expected error reply`);
      checkError(reply.msg, `corrupt (${label})`);
    });
  }
  return cases.length;
}

function fileArg(arg, fallbackName, label) {
  const file = arg ? path.resolve(arg) : path.join(ROOT, fallbackName);
  if (!fs.existsSync(file)) throw new Error(`${label} not found: ${file}`);
  return file;
}

async function main() {
  const workerFile = fileArg(process.argv[2], 'pgs-worker.js', 'worker file');
  const sampleFile = fileArg(process.argv[3], 'sample.sup', 'sample.sup');
  const hdFile = fileArg(process.argv[4], 'hd.sup', 'hd.sup');

  const showArg = process.argv[5];
  let showFile = showArg ? path.resolve(showArg) : path.join(ROOT, 'show.sup');
  if (!fs.existsSync(showFile)) {
    if (showArg) throw new Error(`show.sup not found: ${showFile}`);
    showFile = null;
  }

  const specs = [
    {
      label: 'sample',
      file: sampleFile,
      videoWidth: 1920,
      videoHeight: 1080,
      rowCount: 1,
      width: 531,
      height: 51,
      durationMs: 1500,
      durationTolerance: 250,
      testInvalidIndex: true,
    },
    {
      label: 'hd',
      file: hdFile,
      videoWidth: 1280,
      videoHeight: 720,
      rowCount: 1,
      width: 355,
      height: 36,
      durationMs: 1500,
      durationTolerance: 250,
    },
  ];
  if (showFile) specs.push({ label: 'show', file: showFile, rowCount: 7 });

  for (const spec of specs) {
    const result = await runSup(workerFile, spec);
    console.log(
      `ok ${spec.label}: ${result.rows} row(s)/image(s), alpha0=${result.transparent}, alpha255=${result.solid}`,
    );
  }
  if (!showFile) console.log('skip show: show.sup not found');

  const corruptCount = await runCorrupt(workerFile);
  console.log(`ok corrupt: ${corruptCount} invalid inputs rejected`);
  console.log('PGS worker tests passed');
}

main().catch((err) => {
  console.error(err && err.stack ? err.stack : String(err));
  process.exitCode = 1;
});
