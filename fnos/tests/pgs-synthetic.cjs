'use strict';

/*
 * Runs pgs-worker.js inside Node's vm as a classic worker and exercises the
 * message protocol with the two real samples, bad files, and optional
 * synthetic PGS streams.
 *
 * Usage:
 *   node pgs-test.cjs [sample.sup] [hd.sup]
 *   node pgs-test.cjs --sample=path/to/sample.sup --hd=path/to/hd.sup
 * Options:
 *   --no-synthetic   skip the synthetic PGS tests
 *   --no-samples     skip the real sample tests
 */

const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const HERE = __dirname;
const WORKER_SOURCE = fs.readFileSync(path.join(HERE, '..', 'web', 'pgs-worker.js'), 'utf8');
const SAMPLE_W = 531;
const SAMPLE_H = 51;
const HD_W = 355;
const HD_H = 36;
const MAX_ROWS = 30000;
const CHINESE_RE = /[\u3400-\u9fff]/;

// ---------------------------------------------------------------------------
// Small test harness
// ---------------------------------------------------------------------------

const tests = [];
function test(name, fn) {
  tests.push({ name, fn });
}
function assert(condition, message) {
  if (!condition) throw new Error(message || '断言失败');
}
function hasChinese(text) {
  return typeof text === 'string' && CHINESE_RE.test(text);
}
function arrayBufferFromBuffer(buffer) {
  return buffer.buffer.slice(buffer.byteOffset, buffer.byteOffset + buffer.byteLength);
}
function bufferFromArrayBuffer(arrayBuffer) {
  return Buffer.from(new Uint8Array(arrayBuffer));
}
function pixelAt(rgba, width, x, y) {
  const offset = (y * width + x) * 4;
  return [rgba[offset], rgba[offset + 1], rgba[offset + 2], rgba[offset + 3]];
}
function expectPixelsEqual(actual, expected, label) {
  const a = Array.from(actual);
  assert(a.length === expected.length && a.every((v, i) => v === expected[i]),
    `${label}：期望 [${expected.join(',')}]，实际 [${a.join(',')}]`);
}

// ---------------------------------------------------------------------------
// Classic worker host (vm context with a postMessage capture)
// ---------------------------------------------------------------------------

function createWorker() {
  const delivered = [];
  let terminated = false;
  const sandbox = {
    console,
    postMessage(message, transfer) {
      delivered.push({
        message,
        transfer: transfer ? Array.from(transfer) : []
      });
    }
  };
  sandbox.self = sandbox;
  vm.createContext(sandbox);
  vm.runInContext(WORKER_SOURCE, sandbox, { filename: 'pgs-worker.js' });

  return {
    post(message) {
      if (terminated) throw new Error('worker 已销毁');
      const start = delivered.length;
      sandbox.onmessage({ data: message });
      return delivered.slice(start);
    },
    terminate() {
      terminated = true;
      sandbox.onmessage = null;
      delivered.length = 0;
    }
  };
}

function openWith(worker, buffer) {
  const responses = worker.post({ type: 'open', buffer: arrayBufferFromBuffer(buffer) });
  assert(responses.length === 1, `open 应只返回一条消息，实际 ${responses.length} 条`);
  return responses[0];
}

function openReady(worker, buffer) {
  const response = openWith(worker, buffer);
  assert(response.message.type === 'ready',
    `open 应返回 ready，实际为 ${response.message.type}: ${response.message.message || ''}`);
  return response.message;
}

function renderImage(worker, index) {
  const responses = worker.post({ type: 'render', index });
  assert(responses.length === 1, `render 应只返回一条消息，实际 ${responses.length} 条`);
  const event = responses[0];
  assert(event.message.type === 'image',
    `render(${index}) 应返回 image，实际为 ${event.message.type}: ${event.message.message || ''}`);
  return event;
}

function renderError(worker, index) {
  const responses = worker.post({ type: 'render', index });
  assert(responses.length === 1, `render 应只返回一条消息，实际 ${responses.length} 条`);
  const message = responses[0].message;
  assert(message.type === 'error', `render(${index}) 应返回 error，实际为 ${message.type}`);
  assert(hasChinese(message.message), `render(${index}) 错误消息应为中文：${message.message}`);
  if (index !== undefined) {
    assert(message.index === index, `render(${index}) 错误应携带 index=${index}，实际为 ${message.index}`);
  }
  return message;
}

function expectOpenError(buffer, label, mustContain) {
  const worker = createWorker();
  try {
    const response = openWith(worker, buffer);
    const message = response.message;
    assert(message.type === 'error', `${label}：应返回 error，实际为 ${message.type}`);
    assert(hasChinese(message.message), `${label}：错误消息应为中文，实际为“${message.message}”`);
    if (mustContain) {
      assert(String(message.message).includes(mustContain),
        `${label}：错误消息应包含“${mustContain}”，实际为“${message.message}”`);
    }
    // A failed open must not leave a half-loaded session behind.
    const after = worker.post({ type: 'render', index: 0 });
    assert(after.length === 1 && after[0].message.type === 'error' && hasChinese(after[0].message.message),
      `${label}：失败后 render 仍应得到中文 error`);
    return message;
  } finally {
    worker.terminate();
  }
}

// ---------------------------------------------------------------------------
// Synthetic PGS stream builder
// ---------------------------------------------------------------------------

const SEG = { PCS: 0x16, WDS: 0x17, PDS: 0x14, ODS: 0x15, END: 0x80 };
const ms = (value) => Math.round(value * 90); // 90 kHz PTS

function segment(type, pts, payload) {
  const body = Buffer.isBuffer(payload) ? payload : Buffer.from(payload || []);
  const out = Buffer.alloc(13 + body.length);
  out.write('PG', 0, 2, 'ascii');
  out.writeUInt32BE(pts >>> 0, 2);
  out.writeUInt32BE(pts >>> 0, 6);
  out[10] = type;
  out.writeUInt16BE(body.length, 11);
  body.copy(out, 13);
  return out;
}

function pcsSeg(pts, options) {
  const o = options || {};
  const objects = o.objects || [];
  let payloadSize = 11;
  for (const object of objects) payloadSize += object.crop ? 16 : 8;
  const payload = Buffer.alloc(payloadSize);
  payload.writeUInt16BE(o.videoWidth === undefined ? 1920 : o.videoWidth, 0);
  payload.writeUInt16BE(o.videoHeight === undefined ? 1080 : o.videoHeight, 2);
  payload[4] = 0x10;
  payload.writeUInt16BE((o.compositionNumber || 0) & 0xffff, 5);
  payload[7] = o.state === undefined ? 0x00 : o.state;
  payload[8] = o.paletteUpdate ? 1 : 0;
  payload[9] = o.paletteId || 0;
  payload[10] = objects.length;
  let pos = 11;
  for (const object of objects) {
    let flags = object.flags || 0;
    if (object.crop) flags |= 0x80;
    if (object.forced) flags |= 0x40;
    payload.writeUInt16BE(object.id, pos);
    payload[pos + 2] = object.windowId || 0;
    payload[pos + 3] = flags;
    payload.writeUInt16BE(object.x || 0, pos + 4);
    payload.writeUInt16BE(object.y || 0, pos + 6);
    pos += 8;
    if (object.crop) {
      payload.writeUInt16BE(object.crop.x || 0, pos);
      payload.writeUInt16BE(object.crop.y || 0, pos + 2);
      payload.writeUInt16BE(object.crop.width, pos + 4);
      payload.writeUInt16BE(object.crop.height, pos + 6);
      pos += 8;
    }
  }
  return segment(SEG.PCS, pts, payload);
}

function wdsSeg(pts, windows) {
  const payload = Buffer.alloc(1 + windows.length * 9);
  payload[0] = windows.length;
  let pos = 1;
  for (const window of windows) {
    payload[pos] = window.id;
    payload.writeUInt16BE(window.x, pos + 1);
    payload.writeUInt16BE(window.y, pos + 3);
    payload.writeUInt16BE(window.width, pos + 5);
    payload.writeUInt16BE(window.height, pos + 7);
    pos += 9;
  }
  return segment(SEG.WDS, pts, payload);
}

function pdsSeg(pts, paletteId, version, entries) {
  const payload = Buffer.alloc(2 + entries.length * 5);
  payload[0] = paletteId;
  payload[1] = version & 0xff;
  let pos = 2;
  for (const entry of entries) {
    payload[pos] = entry.id;
    payload[pos + 1] = entry.y;
    payload[pos + 2] = entry.cr;
    payload[pos + 3] = entry.cb;
    payload[pos + 4] = entry.a;
    pos += 5;
  }
  return segment(SEG.PDS, pts, payload);
}

function odsSingleSeg(pts, objectId, version, width, height, rle, declaredLength) {
  const data = Buffer.isBuffer(rle) ? rle : Buffer.from(rle);
  const declared = declaredLength === undefined ? data.length + 4 : declaredLength;
  const payload = Buffer.alloc(11 + data.length);
  payload.writeUInt16BE(objectId, 0);
  payload[2] = version & 0xff;
  payload[3] = 0xC0; // first + last fragment
  payload[4] = (declared >>> 16) & 0xff;
  payload[5] = (declared >>> 8) & 0xff;
  payload[6] = declared & 0xff;
  payload.writeUInt16BE(width, 7);
  payload.writeUInt16BE(height, 9);
  data.copy(payload, 11);
  return segment(SEG.ODS, pts, payload);
}

function odsFirstSeg(pts, objectId, version, width, height, rle, rleLength, declaredLength) {
  const declared = declaredLength === undefined ? rleLength + 4 : declaredLength;
  const payload = Buffer.alloc(11 + rle.length);
  payload.writeUInt16BE(objectId, 0);
  payload[2] = version & 0xff;
  payload[3] = 0x80; // first fragment only
  payload[4] = (declared >>> 16) & 0xff;
  payload[5] = (declared >>> 8) & 0xff;
  payload[6] = declared & 0xff;
  payload.writeUInt16BE(width, 7);
  payload.writeUInt16BE(height, 9);
  rle.copy(payload, 11);
  return segment(SEG.ODS, pts, payload);
}

function odsNextSeg(pts, objectId, version, rle, last) {
  const payload = Buffer.alloc(4 + rle.length);
  payload.writeUInt16BE(objectId, 0);
  payload[2] = version & 0xff;
  payload[3] = last ? 0x40 : 0x00; // continuation is read from payload[4]
  rle.copy(payload, 4);
  return segment(SEG.ODS, pts, payload);
}

function endSeg(pts) {
  return segment(SEG.END, pts || 0, []);
}

function runBytes(color, length) {
  const out = [];
  let left = length;
  while (left > 0) {
    const part = Math.min(left, 16383);
    if (color !== 0 && part === 1) {
      out.push(color); // literal palette entry
    } else if (part <= 63) {
      let flags = part;
      if (color !== 0) flags |= 0x80;
      out.push(0, flags);
      if (color !== 0) out.push(color);
    } else {
      let flags = 0x40 | ((part >>> 8) & 0x3f);
      if (color !== 0) flags |= 0x80;
      out.push(0, flags, part & 0xff);
      if (color !== 0) out.push(color);
    }
    left -= part;
  }
  return out;
}

function encodeRle(rows) {
  const bytes = [];
  for (const row of rows) {
    let x = 0;
    while (x < row.length) {
      let end = x + 1;
      while (end < row.length && row[end] === row[x]) end++;
      bytes.push(...runBytes(row[x], end - x));
      x = end;
    }
    bytes.push(0, 0); // end of line
  }
  return Buffer.from(bytes);
}

function miniTrack(startPts, endPts) {
  return Buffer.concat([
    pcsSeg(startPts, { state: 0x80, videoWidth: 64, videoHeight: 32, objects: [{ id: 1, windowId: 0, x: 0, y: 0 }] }),
    wdsSeg(startPts, [{ id: 0, x: 0, y: 0, width: 1, height: 1 }]),
    pdsSeg(startPts, 0, 0, [{ id: 1, y: 235, cr: 128, cb: 128, a: 255 }]),
    odsSingleSeg(startPts, 1, 0, 1, 1, encodeRle([[1]])),
    endSeg(startPts),
    pcsSeg(endPts, { objects: [] }),
    endSeg(endPts)
  ]);
}

// ---------------------------------------------------------------------------
// CLI
// ---------------------------------------------------------------------------

function parseArgs(argv) {
  const result = {
    sample: null,
    hd: null,
    sampleExplicit: false,
    hdExplicit: false,
    synthetic: true,
    samples: true,
    help: false
  };
  const positional = [];
  for (const arg of argv) {
    if (arg === '--help' || arg === '-h') result.help = true;
    else if (arg === '--no-synthetic') result.synthetic = false;
    else if (arg === '--no-samples') result.samples = false;
    else if (arg.startsWith('--sample=')) {
      result.sample = path.resolve(arg.slice('--sample='.length));
      result.sampleExplicit = true;
    } else if (arg.startsWith('--hd=')) {
      result.hd = path.resolve(arg.slice('--hd='.length));
      result.hdExplicit = true;
    } else if (arg.startsWith('-')) {
      throw new Error(`未知参数：${arg}`);
    } else {
      positional.push(arg);
    }
  }
  if (positional[0] && result.sample === null) {
    result.sample = path.resolve(positional[0]);
    result.sampleExplicit = true;
  }
  if (positional[1] && result.hd === null) {
    result.hd = path.resolve(positional[1]);
    result.hdExplicit = true;
  }
  if (positional.length > 2) throw new Error('最多接受两个样本路径（sample、hd）');
  if (result.sample === null) result.sample = path.join(HERE, 'sample.sup');
  if (result.hd === null) result.hd = path.join(HERE, 'hd.sup');
  return result;
}

function printHelp() {
  console.log([
    '用法: node pgs-test.cjs [sample.sup] [hd.sup]',
    '      node pgs-test.cjs --sample=<path> --hd=<path>',
    '选项: --no-synthetic 跳过合成用例；--no-samples 跳过真实样本用例'
  ].join('\n'));
}

let cli;
try {
  cli = parseArgs(process.argv.slice(2));
} catch (error) {
  console.error(error.message);
  printHelp();
  process.exit(2);
}
if (cli.help) {
  printHelp();
  process.exit(0);
}

// ---------------------------------------------------------------------------
// Real samples
// ---------------------------------------------------------------------------

function sampleEntry(label, file, explicit, expected) {
  return {
    label,
    file,
    explicit,
    expected,
    exists: fs.existsSync(file)
  };
}

const sampleSpecs = [];
if (cli.samples) {
  sampleSpecs.push(sampleEntry('sample.sup', cli.sample, cli.sampleExplicit, { width: SAMPLE_W, height: SAMPLE_H }));
  sampleSpecs.push(sampleEntry('hd.sup', cli.hd, cli.hdExplicit, { width: HD_W, height: HD_H }));
}

for (const spec of sampleSpecs) {
  if (!spec.exists) {
    if (spec.explicit) {
      test(`真实样本 ${spec.label} 存在`, () => {
        assert(false, `找不到样本文件：${spec.file}`);
      });
    }
    continue;
  }
  test(`真实样本 ${spec.label}：ready/render/透明裁剪/重复按需渲染`, () => {
    const original = fs.readFileSync(spec.file);
    const worker = createWorker();
    try {
      const ready = openReady(worker, original);
      assert(Array.isArray(ready.rows), 'ready.rows 应为数组');
      assert(Number.isInteger(ready.videoWidth) && ready.videoWidth > 0, `videoWidth 无效：${ready.videoWidth}`);
      assert(Number.isInteger(ready.videoHeight) && ready.videoHeight > 0, `videoHeight 无效：${ready.videoHeight}`);
      assert(ready.rows.length === 1, `${spec.label} 应有 1 条字幕，实际 ${ready.rows.length} 条`);

      const row = ready.rows[0];
      assert(Number.isFinite(row.startMs) && Number.isFinite(row.endMs), '时间戳应为有限数字');
      assert(row.endMs > row.startMs, `endMs 应大于 startMs：${row.startMs}..${row.endMs}`);
      assert(Number.isInteger(row.startMs) && Number.isInteger(row.endMs), '毫秒时间戳应为整数');
      const duration = row.endMs - row.startMs;
      assert(duration >= 450 && duration <= 2100,
        `${spec.label} 时长应约为 0.50 至 2 秒，实际 ${duration}ms`);
      assert(row.width === spec.expected.width && row.height === spec.expected.height,
        `${spec.label} 裁剪尺寸应为 ${spec.expected.width}x${spec.expected.height}，实际 ${row.width}x${row.height}`);
      assert(typeof row.forced === 'boolean', 'forced 应为布尔值');

      const first = renderImage(worker, 0);
      const image = first.message;
      assert(image.index === 0, `image.index 应为 0，实际 ${image.index}`);
      assert(image.width === row.width && image.height === row.height,
        `image 尺寸应与 row 一致：${image.width}x${image.height} vs ${row.width}x${row.height}`);
      assert(Object.prototype.toString.call(image.rgba) === '[object ArrayBuffer]',
        'image.rgba 应为 ArrayBuffer');
      assert(image.rgba.byteLength === image.width * image.height * 4,
        `RGBA 字节数应为 ${image.width * image.height * 4}，实际 ${image.rgba.byteLength}`);
      assert(first.transfer.length === 1 && first.transfer[0] === image.rgba,
        'image 消息应以 transfer 发送 rgba ArrayBuffer');

      const bytes = bufferFromArrayBuffer(image.rgba);
      let transparent = 0;
      let opaque = 0;
      let semi = 0;
      let coloredOpaque = 0;
      for (let i = 0; i < bytes.length; i += 4) {
        const alpha = bytes[i + 3];
        if (alpha === 0) transparent++;
        else if (alpha === 255) {
          opaque++;
          if (bytes[i] !== 0 || bytes[i + 1] !== 0 || bytes[i + 2] !== 0) coloredOpaque++;
        } else semi++;
      }
      assert(transparent > 0, `${spec.label} 应包含透明背景像素`);
      assert(opaque > 0, `${spec.label} 应包含不透明字幕像素`);
      assert(coloredOpaque > 0, `${spec.label} 应包含非黑色不透明像素`);
      assert(opaque + semi + transparent === image.width * image.height, 'alpha 统计与像素数不一致');

      // Rendering is on demand: a second request must rebuild (not reuse) RGBA.
      const second = renderImage(worker, 0);
      assert(second.message.rgba !== image.rgba, '每次按需渲染应返回独立的 RGBA ArrayBuffer');
      assert(Buffer.compare(bytes, bufferFromArrayBuffer(second.message.rgba)) === 0,
        '同一字幕重复渲染结果应完全一致');
    } finally {
      worker.terminate();
    }
  });
}

// ---------------------------------------------------------------------------
// Bad files and protocol failures
// ---------------------------------------------------------------------------

let loadedBaseBuffer = null;
for (const spec of sampleSpecs) {
  if (spec.exists) {
    loadedBaseBuffer = fs.readFileSync(spec.file);
    break;
  }
}
const truncationBase = loadedBaseBuffer || miniTrack(ms(500), ms(1500));

test('坏文件：空 buffer / 非 PGS 文本 / 仅 PG 头 / 截断的真实或合成流', () => {
  expectOpenError(Buffer.alloc(0), '空文件', '为空');
  expectOpenError(Buffer.from('this is definitely not a PGS subtitle stream at all'),
    '非 PGS 文本', 'PG');
  expectOpenError(Buffer.from('PG\0\0\0\0\0\0\0\0\x80\0\0', 'latin1'),
    '只有 END 段的流', 'PCS');

  const length = truncationBase.length;
  const cuts = Array.from(new Set([
    1, 2, 5, 12, 13, 20,
    Math.floor(length / 2),
    length - 1, length - 5, length - 12, length - 13
  ])).filter((cut) => cut > 0 && cut < length).sort((a, b) => a - b);
  assert(cuts.length >= 4, '测试样本太短，无法选择截断点');
  for (const cut of cuts) {
    expectOpenError(truncationBase.subarray(0, cut), `截断到 ${cut}/${length} 字节`, '截断');
  }
});

test('坏文件：PCS 过短 / WDS 长度错误 / PDS 项不完整 / ODS 首片过短', () => {
  expectOpenError(segment(SEG.PCS, 0, Buffer.alloc(5)), 'PCS 过短', 'PCS');
  expectOpenError(Buffer.concat([
    pcsSeg(0, { objects: [] }),
    segment(SEG.WDS, 0, Buffer.from([1, 0])),
    endSeg(0)
  ]), 'WDS 长度错误', 'WDS');
  expectOpenError(Buffer.concat([
    pcsSeg(0, { objects: [] }),
    segment(SEG.PDS, 0, Buffer.from([0, 0, 1, 2, 3])),
    endSeg(0)
  ]), 'PDS 项不完整', 'PDS');
  expectOpenError(Buffer.concat([
    pcsSeg(0, { objects: [] }),
    segment(SEG.ODS, 0, Buffer.alloc(7)),
    endSeg(0)
  ]), 'ODS 首片过短', 'ODS');
});

test('协议：open 前 render、越界 index、未知消息类型均返回中文 error', () => {
  const worker = createWorker();
  try {
    let responses = worker.post({ type: 'render', index: 0 });
    assert(responses.length === 1 && responses[0].message.type === 'error', 'open 前 render 应返回 error');
    assert(hasChinese(responses[0].message.message), 'open 前 render 错误应为中文');
    assert(responses[0].message.index === 0, 'open 前 render 的 error 应带 index=0');

    const ready = openReady(worker, miniTrack(ms(500), ms(1000)));
    assert(ready.rows.length === 1, '合成迷你流应有 1 条字幕');

    renderError(worker, -1);
    renderError(worker, 1);
    renderError(worker, 1.5);
    renderError(worker, '0');

    responses = worker.post({ type: 'bogus' });
    assert(responses.length === 1 && responses[0].message.type === 'error', '未知消息应返回 error');
    assert(hasChinese(responses[0].message.message), '未知消息错误应为中文');

    // The worker must still work after rejected requests.
    const image = renderImage(worker, 0);
    expectPixelsEqual(pixelAt(bufferFromArrayBuffer(image.message.rgba), 1, 0, 0),
      [255, 255, 255, 255], '出错请求后的正常 render');
  } finally {
    worker.terminate();
  }
});

// ---------------------------------------------------------------------------
// Optional synthetic feature tests
// ---------------------------------------------------------------------------

if (cli.synthetic) {
  test('合成：缺失色号/alpha/RLE/调色板更新/空对象关闭/forced', () => {
    const t0 = ms(1000);
    const t1 = ms(1500);
    const t2 = ms(2000);
    const rle = encodeRle([
      [1, 2, 0, 0],
      [255, 255, 1, 0]
    ], 4, 2);
    const stream = Buffer.concat([
      pcsSeg(t0, {
        state: 0x80,
        videoWidth: 1920,
        videoHeight: 1080,
        objects: [{ id: 10, windowId: 0, x: 101, y: 202, forced: true }]
      }),
      wdsSeg(t0, [{ id: 0, x: 100, y: 200, width: 10, height: 10 }]),
      pdsSeg(t0, 0, 0, [
        { id: 1, y: 235, cr: 128, cb: 128, a: 255 }, // opaque white
        { id: 2, y: 235, cr: 128, cb: 128, a: 128 }  // semi-transparent white
      ]),
      odsSingleSeg(t0, 10, 0, 4, 2, rle),
      endSeg(t0),
      // Palette-only update: PCS has no composition objects and reuses the
      // displayed composition. The new PDS is a complete palette: entry 1
      // changes to opaque black and old entry 2 (not listed) becomes missing.
      pcsSeg(t1, { paletteUpdate: true, paletteId: 0, objects: [] }),
      pdsSeg(t1, 0, 1, [{ id: 1, y: 16, cr: 128, cb: 128, a: 255 }]),
      endSeg(t1),
      // A normal empty-object PCS closes the active subtitle.
      pcsSeg(t2, { objects: [] }),
      endSeg(t2)
    ]);

    const worker = createWorker();
    try {
      const ready = openReady(worker, stream);
      assert(ready.videoWidth === 1920 && ready.videoHeight === 1080, 'video 尺寸应为 1920x1080');
      assert(ready.rows.length === 2, `palette update 应产生 2 条，实际 ${ready.rows.length}`);
      assert(ready.rows[0].startMs === 1000 && ready.rows[0].endMs === 1500,
        `第一条时间错误：${ready.rows[0].startMs}..${ready.rows[0].endMs}`);
      assert(ready.rows[1].startMs === 1500 && ready.rows[1].endMs === 2000,
        `第二条时间错误：${ready.rows[1].startMs}..${ready.rows[1].endMs}`);
      for (const row of ready.rows) {
        assert(row.width === 4 && row.height === 2, `裁剪尺寸应为 4x2，实际 ${row.width}x${row.height}`);
        assert(row.forced === true, 'forced 应从 0x40 标志解析为 true');
      }

      const firstBytes = bufferFromArrayBuffer(renderImage(worker, 0).message.rgba);
      expectPixelsEqual(pixelAt(firstBytes, 4, 0, 0), [255, 255, 255, 255], '旧调色板白色(0,0)');
      expectPixelsEqual(pixelAt(firstBytes, 4, 1, 0), [255, 255, 255, 128], '半透明 alpha(1,0)');
      expectPixelsEqual(pixelAt(firstBytes, 4, 2, 0), [0, 0, 0, 0], '缺失色号0(2,0)');
      expectPixelsEqual(pixelAt(firstBytes, 4, 0, 1), [0, 0, 0, 0], '缺失色号255(0,1)');
      expectPixelsEqual(pixelAt(firstBytes, 4, 1, 1), [0, 0, 0, 0], '缺失色号255(1,1)');
      expectPixelsEqual(pixelAt(firstBytes, 4, 2, 1), [255, 255, 255, 255], '旧调色板白色(2,1)');
      expectPixelsEqual(pixelAt(firstBytes, 4, 3, 1), [0, 0, 0, 0], '行尾透明(3,1)');

      const updatedBytes = bufferFromArrayBuffer(renderImage(worker, 1).message.rgba);
      expectPixelsEqual(pixelAt(updatedBytes, 4, 0, 0), [0, 0, 0, 255], '新调色板黑色(0,0)');
      expectPixelsEqual(pixelAt(updatedBytes, 4, 1, 0), [0, 0, 0, 0], '更新后未列出的旧色号2应透明(1,0)');
      expectPixelsEqual(pixelAt(updatedBytes, 4, 2, 0), [0, 0, 0, 0], '更新后仍缺失色号0(2,0)');
      expectPixelsEqual(pixelAt(updatedBytes, 4, 0, 1), [0, 0, 0, 0], '更新后仍缺失色号255(0,1)');
      expectPixelsEqual(pixelAt(updatedBytes, 4, 2, 1), [0, 0, 0, 255], '新调色板黑色(2,1)');
      expectPixelsEqual(pixelAt(updatedBytes, 4, 3, 1), [0, 0, 0, 0], '更新后行尾透明(3,1)');

      // Row 0 must still use its immutable older palette snapshot.
      const oldAgain = bufferFromArrayBuffer(renderImage(worker, 0).message.rgba);
      assert(Buffer.compare(firstBytes, oldAgain) === 0, '调色板更新后旧条目渲染结果不应改变');
    } finally {
      worker.terminate();
    }
  });

  test('合成：多对象组合、PCS 裁剪、绝对坐标、对象/窗口/调色板复用', () => {
    const t0 = ms(100);
    const t1 = ms(300);
    const t2 = ms(500);
    const object1Rle = encodeRle([
      [1, 2, 0],
      [0, 1, 2]
    ], 3, 2);
    const object2Rle = encodeRle([[1], [1]], 1, 2);
    const stream = Buffer.concat([
      pcsSeg(t0, {
        state: 0x80,
        videoWidth: 100,
        videoHeight: 50,
        paletteId: 7,
        objects: [
          // PCS object positions are absolute video coordinates.
          { id: 1, windowId: 3, x: 12, y: 6, forced: true },
          // Crop row 1 of object 2: it is displayed at (15, 5 + 1) = (15, 6).
          { id: 2, windowId: 3, x: 15, y: 5, crop: { x: 0, y: 1, width: 1, height: 1 } }
        ]
      }),
      wdsSeg(t0, [{ id: 3, x: 10, y: 5, width: 20, height: 10 }]),
      pdsSeg(t0, 7, 0, [
        { id: 1, y: 235, cr: 128, cb: 128, a: 255 }, // white
        { id: 2, y: 128, cr: 128, cb: 128, a: 255 }  // gray
      ]),
      odsSingleSeg(t0, 1, 0, 3, 2, object1Rle),
      odsSingleSeg(t0, 2, 0, 1, 2, object2Rle),
      endSeg(t0),
      // Reuse object 2, window 3 and palette 7 without retransmitting them.
      pcsSeg(t1, { paletteId: 7, objects: [{ id: 2, windowId: 3, x: 10, y: 5 }] }),
      endSeg(t1),
      pcsSeg(t2, { objects: [] }),
      endSeg(t2)
    ]);

    const worker = createWorker();
    try {
      const ready = openReady(worker, stream);
      assert(ready.rows.length === 2, `应产生 2 条字幕，实际 ${ready.rows.length}`);
      assert(ready.rows[0].startMs === 100 && ready.rows[0].endMs === 300,
        `组合行时间错误：${ready.rows[0].startMs}..${ready.rows[0].endMs}`);
      assert(ready.rows[1].startMs === 300 && ready.rows[1].endMs === 500,
        `复用行时间错误：${ready.rows[1].startMs}..${ready.rows[1].endMs}`);
      assert(ready.rows[0].width === 4 && ready.rows[0].height === 2,
        `多对象组合裁剪应为 4x2，实际 ${ready.rows[0].width}x${ready.rows[0].height}`);
      assert(ready.rows[0].forced === true, '第一个 PCS 对象带 forced，应为 true');
      assert(ready.rows[1].width === 1 && ready.rows[1].height === 2,
        `复用对象裁剪应为 1x2，实际 ${ready.rows[1].width}x${ready.rows[1].height}`);
      assert(ready.rows[1].forced === false, '复用对象的新 PCS 未带 forced，应为 false');

      const white = [255, 255, 255, 255];
      const gray = [130, 130, 130, 255];
      const clear = [0, 0, 0, 0];
      const combined = bufferFromArrayBuffer(renderImage(worker, 0).message.rgba);
      // Global x = 12..15, y = 6..7. The cropped second object covers x=15, y=6.
      expectPixelsEqual(pixelAt(combined, 4, 0, 0), white, '组合(0,0)');
      expectPixelsEqual(pixelAt(combined, 4, 1, 0), gray, '组合(1,0)');
      expectPixelsEqual(pixelAt(combined, 4, 2, 0), clear, '组合透明间隙(2,0)');
      expectPixelsEqual(pixelAt(combined, 4, 3, 0), white, '裁剪对象右侧(3,0)');
      expectPixelsEqual(pixelAt(combined, 4, 0, 1), clear, '组合(0,1)透明');
      expectPixelsEqual(pixelAt(combined, 4, 1, 1), white, '组合(1,1)');
      expectPixelsEqual(pixelAt(combined, 4, 2, 1), gray, '组合(2,1)');
      expectPixelsEqual(pixelAt(combined, 4, 3, 1), clear, '裁剪对象只占一行(3,1)');

      const reused = bufferFromArrayBuffer(renderImage(worker, 1).message.rgba);
      expectPixelsEqual(pixelAt(reused, 1, 0, 0), white, '复用对象(0,0)');
      expectPixelsEqual(pixelAt(reused, 1, 0, 1), white, '复用对象(0,1)');
    } finally {
      worker.terminate();
    }
  });

  test('合成：ODS 分片解码与 32 位 PTS 回绕', () => {
    const rawStart = 0xffff0000;
    const rawEnd = 0x00010000;
    const expectedStart = Math.round(rawStart / 90);
    const expectedEnd = Math.round((0x100000000 + rawEnd) / 90);
    const rle = encodeRle([[1, 2]], 2, 1); // [1,2,0,0]
    const stream = Buffer.concat([
      pcsSeg(rawStart, {
        state: 0x80,
        videoWidth: 2,
        videoHeight: 1,
        objects: [{ id: 5, windowId: 0, x: 0, y: 0 }]
      }),
      wdsSeg(rawStart, [{ id: 0, x: 0, y: 0, width: 2, height: 1 }]),
      pdsSeg(rawStart, 0, 0, [
        { id: 1, y: 235, cr: 128, cb: 128, a: 255 }, // white
        { id: 2, y: 16, cr: 128, cb: 128, a: 255 }   // black
      ]),
      // First fragment: RLE bytes start at payload[11]; only [1,2] are sent.
      odsFirstSeg(rawStart, 5, 3, 2, 1, rle.subarray(0, 2), 2, rle.length + 4),
      // Continuation: header is 4 bytes and the rest of RLE starts at payload[4].
      odsNextSeg(rawStart, 5, 3, rle.subarray(2), true),
      endSeg(rawStart),
      pcsSeg(rawEnd, { objects: [] }),
      endSeg(rawEnd)
    ]);

    const worker = createWorker();
    try {
      const ready = openReady(worker, stream);
      assert(ready.rows.length === 1, `回绕流应有 1 条字幕，实际 ${ready.rows.length}`);
      const row = ready.rows[0];
      assert(row.startMs === expectedStart && row.endMs === expectedEnd,
        `回绕时间应为 ${expectedStart}..${expectedEnd}，实际 ${row.startMs}..${row.endMs}`);
      assert(row.endMs > row.startMs, '回绕后 endMs 必须大于 startMs');
      assert(row.endMs - row.startMs >= 1400 && row.endMs - row.startMs <= 1500,
        `回绕后时长异常：${row.endMs - row.startMs}ms`);
      assert(row.width === 2 && row.height === 1, `分片对象尺寸应为 2x1，实际 ${row.width}x${row.height}`);

      const bytes = bufferFromArrayBuffer(renderImage(worker, 0).message.rgba);
      expectPixelsEqual(pixelAt(bytes, 2, 0, 0), [255, 255, 255, 255], '分片 RLE 第一像素');
      expectPixelsEqual(pixelAt(bytes, 2, 1, 0), [0, 0, 0, 255], '分片 RLE 第二像素');
    } finally {
      worker.terminate();
    }
  });

  test('合成：仅按需解码（坏 RLE 在 open 成功、render 时才报错）', () => {
    const stream = Buffer.concat([
      pcsSeg(ms(500), {
        state: 0x80,
        videoWidth: 2,
        videoHeight: 1,
        objects: [{ id: 1, windowId: 0, x: 0, y: 0 }]
      }),
      wdsSeg(ms(500), [{ id: 0, x: 0, y: 0, width: 2, height: 1 }]),
      pdsSeg(ms(500), 0, 0, [{ id: 1, y: 235, cr: 128, cb: 128, a: 255 }]),
      // Escape byte 0x80 asks for a run color, but no color byte follows.
      odsSingleSeg(ms(500), 1, 0, 2, 1, Buffer.from([0, 0x80])),
      endSeg(ms(500)),
      pcsSeg(ms(1000), { objects: [] }),
      endSeg(ms(1000))
    ]);

    const worker = createWorker();
    try {
      const ready = openReady(worker, stream);
      assert(ready.rows.length === 1, '解析阶段不应解码 RLE，ready 应成功返回条目');
      const message = renderError(worker, 0);
      assert(message.message.includes('RLE'), `RLE 坏数据错误应说明 RLE：${message.message}`);
    } finally {
      worker.terminate();
    }
  });

  test('合成：内存上限（超大 ODS 对象）与行数上限', () => {
    // 5000 x 5000 = 25,000,000 pixels, above the 8,388,608 pixel cap.
    const huge = Buffer.concat([
      odsSingleSeg(0, 1, 0, 5000, 5000, Buffer.alloc(0)),
      endSeg(0)
    ]);
    const hugeError = expectOpenError(huge, '超大 ODS 对象');
    assert(hugeError.message.includes('过大') || hugeError.message.includes('上限'),
      `超大对象错误应说明内存上限：${hugeError.message}`);

    const firstPts = ms(100);
    const parts = [
      pcsSeg(firstPts, {
        state: 0x80,
        videoWidth: 1,
        videoHeight: 1,
        objects: [{ id: 1, windowId: 0, x: 0, y: 0 }]
      }),
      wdsSeg(firstPts, [{ id: 0, x: 0, y: 0, width: 1, height: 1 }]),
      pdsSeg(firstPts, 0, 0, [{ id: 1, y: 235, cr: 128, cb: 128, a: 255 }]),
      odsSingleSeg(firstPts, 1, 0, 1, 1, encodeRle([[1]])),
      endSeg(firstPts)
    ];
    for (let i = 1; i <= MAX_ROWS; i++) {
      const pts = firstPts + i * 90;
      parts.push(pcsSeg(pts, { objects: [{ id: 1, windowId: 0, x: 0, y: 0 }] }));
      parts.push(endSeg(pts));
    }
    const tooMany = Buffer.concat(parts);
    const rowsError = expectOpenError(tooMany, `超过 ${MAX_ROWS} 行`, '上限');
    assert(rowsError.message.includes('条目'), `行数错误应说明条目上限：${rowsError.message}`);
  });
}

// ---------------------------------------------------------------------------
// Run
// ---------------------------------------------------------------------------

if (tests.length === 0) {
  console.log('skip - 没有可执行的测试（请检查参数）');
  process.exit(0);
}

let failed = 0;
const started = Date.now();
for (const item of tests) {
  try {
    item.fn();
    console.log(`ok - ${item.name}`);
  } catch (error) {
    failed++;
    console.error(`not ok - ${item.name}`);
    console.error(String(error && error.stack ? error.stack : error).split('\n').map((line) => `  ${line}`).join('\n'));
  }
}

for (const spec of sampleSpecs) {
  if (!spec.exists && !spec.explicit) {
    console.log(`skip - 真实样本 ${spec.label} 不存在：${spec.file}（可用参数传入样本路径）`);
  }
}
if (!cli.samples) console.log('skip - 已通过 --no-samples 跳过真实样本');
if (!cli.synthetic) console.log('skip - 已通过 --no-synthetic 跳过合成用例');

if (failed > 0) {
  console.error(`FAILED ${failed}/${tests.length} (${Date.now() - started}ms)`);
  process.exit(1);
}
console.log(`PASS ${tests.length} tests (${Date.now() - started}ms)`);
