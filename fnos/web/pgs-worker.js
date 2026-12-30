/* PGS subtitle parser/renderer for a classic browser Worker. */
(function () {
  'use strict';

  var WORKER = typeof self !== 'undefined' ? self : globalThis;
  var MAX_ROWS = 30000;
  var MAX_OBJECTS = 4096;
  var MAX_OBJECT_PIXELS = 8 * 1024 * 1024;
  var MAX_RENDER_PIXELS = 8 * 1024 * 1024;
  var MAX_TOTAL_RLE_BYTES = 512 * 1024 * 1024;
  var MAX_TOTAL_FRAGMENTS = 600000;
  var PTS_WRAP = 4294967296;
  var BLOB_WINDOW_BYTES = 2 * 1024 * 1024;
  var BLOB_FALLBACK_MAX_BYTES = 128 * 1024 * 1024;
  var EMPTY_BYTES = new Uint8Array(0);

  var session = null;
  var openSeq = 0;

  function PgsError(message) {
    this.name = 'PgsError';
    this.message = message;
    if (Error.captureStackTrace) Error.captureStackTrace(this, PgsError);
  }
  PgsError.prototype = Object.create(Error.prototype);
  PgsError.prototype.constructor = PgsError;

  function fail(message) {
    throw new PgsError(message);
  }

  function hasChinese(text) {
    return /[\u3400-\u9fff]/.test(text);
  }

  function errorText(err, fallback) {
    var text = err && err.message ? String(err.message) : '';
    if (!text || !hasChinese(text)) {
      return text ? fallback + '：' + text : fallback;
    }
    return text;
  }

  function post(message, transfer) {
    if (typeof WORKER.postMessage !== 'function') return;
    if (transfer && transfer.length) WORKER.postMessage(message, transfer);
    else WORKER.postMessage(message);
  }

  function postError(err, index, hasIndex) {
    var fallback = hasIndex ? 'PGS 字幕渲染失败' : 'PGS 文件解析失败';
    var message = { type: 'error', message: errorText(err, fallback) };
    if (hasIndex) message.index = index;
    try { post(message); } catch (_) { /* the worker may already be closing */ }
  }

  function u16(bytes, offset) {
    return (bytes[offset] << 8) | bytes[offset + 1];
  }

  function u24(bytes, offset) {
    return (bytes[offset] << 16) | (bytes[offset + 1] << 8) | bytes[offset + 2];
  }

  function u32(bytes, offset) {
    return ((bytes[offset] * 16777216) +
      (bytes[offset + 1] << 16) +
      (bytes[offset + 2] << 8) +
      bytes[offset + 3]) >>> 0;
  }

  function toBytes(input) {
    if (input === null || input === undefined) fail('open 消息缺少 buffer');
    try {
      if (typeof ArrayBuffer !== 'undefined' && input instanceof ArrayBuffer) {
        return new Uint8Array(input);
      }
      if (typeof ArrayBuffer !== 'undefined' && ArrayBuffer.isView && ArrayBuffer.isView(input)) {
        return new Uint8Array(input.buffer, input.byteOffset, input.byteLength);
      }
      if (typeof input.byteLength === 'number') return new Uint8Array(input);
    } catch (_) {
      fail('open 消息的 buffer 必须是 ArrayBuffer');
    }
    fail('open 消息的 buffer 必须是 ArrayBuffer');
  }

  function isBlob(input) {
    if (!input || typeof input !== 'object') return false;
    if (typeof Blob !== 'undefined') {
      try { if (input instanceof Blob) return true; } catch (_) { /* cross-realm Blob */ }
    }
    var tag = Object.prototype.toString.call(input);
    if (tag === '[object Blob]' || tag === '[object File]') return true;
    return typeof input.size === 'number' && typeof input.slice === 'function';
  }

  function getFileReaderSyncCtor() {
    if (typeof FileReaderSync !== 'undefined' && typeof FileReaderSync === 'function') {
      return FileReaderSync;
    }
    if (WORKER && typeof WORKER.FileReaderSync === 'function') return WORKER.FileReaderSync;
    return null;
  }

  function readResultToBytes(result) {
    if (result === null || result === undefined) {
      fail('读取 SUP 文件失败：返回的数据为空');
    }
    if (typeof result.byteLength === 'number') {
      if (result.buffer && typeof result.byteOffset === 'number') {
        try {
          return new Uint8Array(result.buffer, result.byteOffset, result.byteLength);
        } catch (_) { /* fall through */ }
      }
      if (Object.prototype.toString.call(result) === '[object ArrayBuffer]') {
        try { return new Uint8Array(result); } catch (_) { /* fall through */ }
      }
      try { return new Uint8Array(result); } catch (_) { /* fall through */ }
    }
    fail('读取 SUP 文件失败：返回的数据格式无效');
  }

  function readSyncSlice(reader, blob, offset, length) {
    var result;
    try {
      result = reader.readAsArrayBuffer(blob.slice(offset, offset + length));
    } catch (err) {
      var detail = err && err.message ? String(err.message) : '未知错误';
      fail('读取 SUP 文件失败：' + detail);
    }
    return readResultToBytes(result);
  }

  function BlobWindowReader(blob, reader) {
    this.blob = blob;
    this.reader = reader;
    this.size = blob.size;
    this.start = 0;
    this.end = 0;
    this.bytes = null;
  }

  BlobWindowReader.prototype._load = function (offset, minLength) {
    var length = Math.min(BLOB_WINDOW_BYTES, this.size - offset);
    if (length < minLength) fail('PGS 文件被截断');
    this.bytes = null;
    this.start = offset;
    this.end = offset;
    var bytes = readSyncSlice(this.reader, this.blob, offset, length);
    if (bytes.length < minLength) fail('PGS 文件被截断');
    this.bytes = bytes;
    this.end = offset + bytes.length;
  };

  BlobWindowReader.prototype.view = function (offset, length) {
    if (length === 0) return EMPTY_BYTES;
    if (offset < 0 || length < 0 || offset + length > this.size) fail('PGS 文件被截断');
    if (this.bytes === null || offset < this.start || offset + length > this.end) {
      this._load(offset, length);
    }
    var rel = offset - this.start;
    return this.bytes.subarray(rel, rel + length);
  };

  BlobWindowReader.prototype.release = function () {
    this.bytes = null;
    this.blob = null;
    this.reader = null;
    this.start = 0;
    this.end = 0;
  };

  function newPalette() {
    return {
      present: new Uint8Array(256),
      data: new Uint8Array(256 * 4) // Y, Cr, Cb, A
    };
  }

  function createParseContext(blobMode) {
    return {
      blobMode: blobMode === true,
      rows: [],
      activeRow: null,
      objects: new Map(),
      palettes: new Map(),
      windows: new Map(),
      pendingOds: new Map(),
      totalRleBytes: 0,
      totalFragments: 0,
      totalPlacements: 0,
      videoWidth: 0,
      videoHeight: 0,
      lastRawPts: null,
      wrapOffset: 0,
      lastDisplayMs: 0,
      lastComposition: null,
      pcs: null,
      sawPcs: false
    };
  }

  function finalizeParse(ctx) {
    if (ctx.pendingOds.size !== 0) fail('PGS 文件被截断：ODS 对象数据不完整');
    if (ctx.pcs !== null) fail('PGS 文件被截断：显示集缺少 END 段');
    if (!ctx.sawPcs) fail('无效的 PGS 文件：未找到 PCS 段');

    if (ctx.activeRow !== null) {
      // The stream never sent an explicit clear. Keep the last frame visible
      // until the final known display time, always leaving a positive span.
      ctx.activeRow.endMs = ctx.lastDisplayMs > ctx.activeRow.startMs
        ? ctx.lastDisplayMs : ctx.activeRow.startMs + 1;
      ctx.activeRow = null;
    }

    return { rows: ctx.rows, videoWidth: ctx.videoWidth, videoHeight: ctx.videoHeight };
  }

  function parsePgs(input) {
    var bytes = toBytes(input);
    var length = bytes.length;
    if (length === 0) fail('PGS 文件为空');

    var ctx = createParseContext(false);
    var offset = 0;
    while (offset < length) {
      if (length - offset < 13) fail('PGS 文件被截断：段头不完整');
      if (bytes[offset] !== 0x50 || bytes[offset + 1] !== 0x47) {
        fail('无效的 PGS 文件：缺少 PG 段标识');
      }
      var pts = u32(bytes, offset + 2);
      var type = bytes[offset + 10];
      var size = u16(bytes, offset + 11);
      offset += 13;
      if (size > length - offset) {
        fail('PGS 文件被截断：0x' + type.toString(16).toUpperCase() + ' 段数据不完整');
      }
      var payload = bytes.subarray(offset, offset + size);
      offset += size;

      if (type === 0x16) {
        handlePcs(ctx, pts, payload);
      } else if (type === 0x17) {
        handleWds(ctx, payload);
      } else if (type === 0x14) {
        handlePds(ctx, payload);
      } else if (type === 0x15) {
        handleOds(ctx, payload, 0);
      } else if (type === 0x80) {
        handleEnd(ctx);
      } else {
        fail('无效的 PGS 文件：未知段类型 0x' + type.toString(16).toUpperCase());
      }
    }

    return finalizeParse(ctx);
  }

  function parsePgsBlob(blob, reader) {
    if (blob.size === 0) fail('PGS 文件为空');
    var windowReader = new BlobWindowReader(blob, reader);
    var length = blob.size;
    var ctx = createParseContext(true);
    var offset = 0;
    try {
      while (offset < length) {
        if (length - offset < 13) fail('PGS 文件被截断：段头不完整');
        var head = windowReader.view(offset, 13);
        if (head[0] !== 0x50 || head[1] !== 0x47) {
          fail('无效的 PGS 文件：缺少 PG 段标识');
        }
        var pts = u32(head, 2);
        var type = head[10];
        var size = u16(head, 11);
        var payloadStart = offset + 13;
        if (size > length - payloadStart) {
          fail('PGS 文件被截断：0x' + type.toString(16).toUpperCase() + ' 段数据不完整');
        }
        head = null;
        var payload = windowReader.view(payloadStart, size);
        offset = payloadStart + size;

        if (type === 0x16) {
          handlePcs(ctx, pts, payload);
        } else if (type === 0x17) {
          handleWds(ctx, payload);
        } else if (type === 0x14) {
          handlePds(ctx, payload);
        } else if (type === 0x15) {
          handleOds(ctx, payload, payloadStart);
        } else if (type === 0x80) {
          handleEnd(ctx);
        } else {
          fail('无效的 PGS 文件：未知段类型 0x' + type.toString(16).toUpperCase());
        }
        payload = null;
      }
      return finalizeParse(ctx);
    } finally {
      windowReader.release();
    }
  }

  function unwrapPts(ctx, raw) {
    if (ctx.lastRawPts === null) {
      ctx.lastRawPts = raw;
      return raw;
    }
    var diff = raw - ctx.lastRawPts;
    if (diff < -2147483648) ctx.wrapOffset += PTS_WRAP;
    else if (diff > 2147483648) ctx.wrapOffset -= PTS_WRAP;
    ctx.lastRawPts = raw;
    return raw + ctx.wrapOffset;
  }

  function handlePcs(ctx, pts, payload) {
    if (ctx.pcs !== null) fail('PGS 数据损坏：上一个显示集缺少 END 段');
    if (payload.length < 11) fail('PCS 段损坏：数据长度不足 11 字节');

    var videoWidth = u16(payload, 0);
    var videoHeight = u16(payload, 2);
    var state = payload[7];
    var paletteId = payload[9];
    var count = payload[10];

    if (state !== 0x00 && state !== 0x40 && state !== 0x80) {
      fail('PCS 段损坏：未知的组合状态 0x' + state.toString(16).toUpperCase());
    }
    if (state === 0x80) {
      // Epoch start: old definitions are no longer reusable.
      ctx.objects.clear();
      ctx.windows.clear();
      ctx.palettes.clear();
      ctx.pendingOds.clear();
      ctx.lastComposition = null;
    }

    var pos = 11;
    var objects = [];
    for (var i = 0; i < count; i++) {
      if (pos + 8 > payload.length) fail('PCS 段损坏：组合对象数据不完整');
      var objectId = u16(payload, pos);
      var windowId = payload[pos + 2];
      var flags = payload[pos + 3];
      var x = u16(payload, pos + 4);
      var y = u16(payload, pos + 6);
      pos += 8;
      var crop = null;
      if ((flags & 0x80) !== 0) {
        if (pos + 8 > payload.length) fail('PCS 段损坏：对象裁剪数据不完整');
        crop = {
          x: u16(payload, pos),
          y: u16(payload, pos + 2),
          width: u16(payload, pos + 4),
          height: u16(payload, pos + 6)
        };
        pos += 8;
      }
      objects.push({
        objectId: objectId,
        windowId: windowId,
        flags: flags,
        x: x,
        y: y,
        crop: crop
      });
    }
    if (pos !== payload.length) fail('PCS 段损坏：数据长度与对象数量不匹配');

    var extended = unwrapPts(ctx, pts);
    ctx.sawPcs = true;
    ctx.videoWidth = videoWidth;
    ctx.videoHeight = videoHeight;
    ctx.pcs = {
      startMs: Math.round(extended / 90),
      width: videoWidth,
      height: videoHeight,
      state: state,
      paletteUpdateFlag: payload[8],
      paletteId: paletteId,
      objects: objects
    };
  }

  function handleWds(ctx, payload) {
    if (payload.length < 1) fail('WDS 段损坏：数据长度不足');
    var count = payload[0];
    if (payload.length !== 1 + count * 9) fail('WDS 段损坏：窗口数据长度与数量不匹配');
    var pos = 1;
    for (var i = 0; i < count; i++) {
      var id = payload[pos];
      var window = {
        id: id,
        x: u16(payload, pos + 1),
        y: u16(payload, pos + 3),
        width: u16(payload, pos + 5),
        height: u16(payload, pos + 7)
      };
      if (window.width === 0 || window.height === 0) fail('WDS 段损坏：窗口尺寸为零');
      ctx.windows.set(id, window);
      pos += 9;
    }
  }

  function handlePds(ctx, payload) {
    if (payload.length < 2) fail('PDS 段损坏：数据长度不足 2 字节');
    if ((payload.length - 2) % 5 !== 0) fail('PDS 段损坏：调色板项数据不完整');
    var paletteId = payload[0];
    // A PDS carries a complete palette. Entry numbers absent from this
    // segment (including 255) are transparent, even after a palette update.
    var palette = newPalette();
    var pos = 2;
    while (pos < payload.length) {
      var entry = payload[pos];
      palette.present[entry] = 1;
      palette.data[entry * 4] = payload[pos + 1];     // Y
      palette.data[entry * 4 + 1] = payload[pos + 2]; // Cr
      palette.data[entry * 4 + 2] = payload[pos + 3]; // Cb
      palette.data[entry * 4 + 3] = payload[pos + 4]; // A
      pos += 5;
    }
    // Replacing the map entry leaves older rows pointing at their own palette.
    ctx.palettes.set(paletteId, palette);
  }

  function handleOds(ctx, payload, payloadOffset) {
    if (payload.length < 4) fail('ODS 段损坏：数据长度不足 4 字节');
    var objectId = u16(payload, 0);
    var version = payload[2];
    var flags = payload[3];
    var first = (flags & 0x80) !== 0;
    var last = (flags & 0x40) !== 0;
    var record;

    if (first) {
      if (ctx.pendingOds.has(objectId)) fail('ODS 段损坏：对象尚未结束就出现新的首片');
      if (payload.length < 11) fail('ODS 段损坏：首片数据长度不足 11 字节');
      var declared = u24(payload, 4);
      var width = u16(payload, 7);
      var height = u16(payload, 9);
      if (declared < 4) fail('ODS 段损坏：对象数据长度无效');
      if (width === 0 || height === 0) fail('ODS 段损坏：对象尺寸为零');
      var pixels = width * height;
      if (!Number.isSafeInteger(pixels) || pixels > MAX_OBJECT_PIXELS) {
        fail('ODS 对象过大：超过 ' + MAX_OBJECT_PIXELS + ' 像素内存上限');
      }
      var rleLength = declared - 4;
      var firstLength = payload.length - 11;
      if (firstLength > rleLength) fail('ODS 段损坏：对象数据超出声明长度');
      accountRleBytes(ctx, firstLength);
      accountFragment(ctx);
      if (ctx.blobMode) {
        record = {
          id: objectId,
          version: version,
          width: width,
          height: height,
          rleLength: rleLength,
          fragments: firstLength > 0 ? [{ offset: payloadOffset + 11, length: firstLength }] : [],
          received: firstLength
        };
      } else {
        var firstData = payload.subarray(11);
        record = {
          id: objectId,
          version: version,
          width: width,
          height: height,
          rleLength: rleLength,
          chunks: [firstData],
          received: firstData.length
        };
      }
      if (last) {
        finishOds(ctx, record);
      } else {
        ctx.pendingOds.set(objectId, record);
      }
    } else {
      record = ctx.pendingOds.get(objectId);
      if (!record) fail('ODS 段损坏：续片缺少对应的首片');
      var nextLength = payload.length - 4;
      if (record.received + nextLength > record.rleLength) {
        fail('ODS 段损坏：对象数据超出声明长度');
      }
      accountRleBytes(ctx, nextLength);
      accountFragment(ctx);
      if (ctx.blobMode) {
        if (nextLength > 0) record.fragments.push({ offset: payloadOffset + 4, length: nextLength });
        record.received += nextLength;
      } else {
        var data = payload.subarray(4);
        record.chunks.push(data);
        record.received += data.length;
      }
      if (last) {
        ctx.pendingOds.delete(objectId);
        finishOds(ctx, record);
      }
    }
  }

  function accountRleBytes(ctx, count) {
    if (count <= 0) return;
    if (ctx.totalRleBytes + count > MAX_TOTAL_RLE_BYTES) {
      fail('PGS 内存占用超过上限：RLE 数据总量超过 ' + MAX_TOTAL_RLE_BYTES + ' 字节');
    }
    ctx.totalRleBytes += count;
  }

  function accountFragment(ctx) {
    if (ctx.totalFragments + 1 > MAX_TOTAL_FRAGMENTS) {
      fail('PGS 内存占用超过上限：ODS 分段总数超过 ' + MAX_TOTAL_FRAGMENTS);
    }
    ctx.totalFragments++;
  }

  function finishOds(ctx, record) {
    if (record.received !== record.rleLength) {
      fail('ODS 段损坏：对象数据长度与声明长度不符');
    }
    if (ctx.blobMode) {
      if (!ctx.objects.has(record.id) && ctx.objects.size >= MAX_OBJECTS) {
        fail('PGS 对象数量超过上限（' + MAX_OBJECTS + '）');
      }
      ctx.objects.set(record.id, {
        id: record.id,
        version: record.version,
        width: record.width,
        height: record.height,
        blob: true,
        fragments: record.fragments,
        rleLength: record.rleLength
      });
      return;
    }
    var rleData = record.chunks[0];
    if (record.chunks.length !== 1) {
      rleData = new Uint8Array(record.received);
      var at = 0;
      for (var i = 0; i < record.chunks.length; i++) {
        rleData.set(record.chunks[i], at);
        at += record.chunks[i].length;
      }
    }
    if (!ctx.objects.has(record.id) && ctx.objects.size >= MAX_OBJECTS) {
      fail('PGS 对象数量超过上限（' + MAX_OBJECTS + '）');
    }
    ctx.objects.set(record.id, {
      id: record.id,
      version: record.version,
      width: record.width,
      height: record.height,
      rle: rleData
    });
  }

  function handleEnd(ctx) {
    if (ctx.pcs === null) fail('PGS 数据损坏：END 段之前缺少 PCS 段');
    if (ctx.pendingOds.size !== 0) fail('PGS 文件被截断：ODS 对象数据不完整');
    commitDisplaySet(ctx, ctx.pcs);
    ctx.pcs = null;
  }

  function commitDisplaySet(ctx, pcs) {
    // Any new display set (including an empty one) terminates the previous row.
    if (ctx.activeRow !== null) {
      ctx.activeRow.endMs = Math.max(ctx.activeRow.startMs, pcs.startMs);
      ctx.activeRow = null;
    }
    ctx.lastDisplayMs = pcs.startMs;

    var palette = ctx.palettes.get(pcs.paletteId);
    if (pcs.objects.length === 0) {
      // A palette-only display set may omit the composition objects and reuse
      // the currently displayed composition with the newly supplied palette.
      if (pcs.paletteUpdateFlag !== 0 && ctx.lastComposition !== null) {
        if (!palette) fail('PCS 段引用了未定义的调色板 ' + pcs.paletteId);
        addRow(ctx, pcs.startMs, ctx.lastComposition, palette);
        return;
      }
      // Otherwise an empty object list clears the previous subtitle.
      ctx.lastComposition = null;
      return;
    }

    if (!palette) fail('PCS 段引用了未定义的调色板 ' + pcs.paletteId);

    var forced = false;
    var placements = [];
    var minX = Infinity;
    var minY = Infinity;
    var maxX = -Infinity;
    var maxY = -Infinity;

    for (var i = 0; i < pcs.objects.length; i++) {
      var composition = pcs.objects[i];
      if ((composition.flags & 0x40) !== 0) forced = true;

      var window = ctx.windows.get(composition.windowId);
      if (!window) fail('PCS 段引用了未定义的窗口 ' + composition.windowId);
      var object = ctx.objects.get(composition.objectId);
      if (!object) fail('PCS 段引用了未定义的对象 ' + composition.objectId);

      var srcX = 0;
      var srcY = 0;
      var drawWidth = object.width;
      var drawHeight = object.height;
      if (composition.crop) {
        srcX = composition.crop.x;
        srcY = composition.crop.y;
        drawWidth = composition.crop.width;
        drawHeight = composition.crop.height;
        if (srcX + drawWidth > object.width || srcY + drawHeight > object.height) {
          fail('PCS 段损坏：对象 ' + object.id + ' 的裁剪区域超出对象范围');
        }
      }
      if (drawWidth === 0 || drawHeight === 0) continue;

      // PCS object coordinates are absolute video coordinates. The window only
      // clips the object; cropping offsets address the source object, so the
      // visible piece stays at x+cropX, y+cropY.
      var left = composition.x + srcX;
      var top = composition.y + srcY;
      var right = left + drawWidth;
      var bottom = top + drawHeight;

      var windowRight = window.x + window.width;
      var windowBottom = window.y + window.height;
      var clipLeft = Math.max(left, window.x);
      var clipTop = Math.max(top, window.y);
      var clipRight = Math.min(right, windowRight);
      var clipBottom = Math.min(bottom, windowBottom);
      if (clipRight <= clipLeft || clipBottom <= clipTop) continue;

      var dxSource = clipLeft - left;
      var dySource = clipTop - top;
      var sw = clipRight - clipLeft;
      var sh = clipBottom - clipTop;
      placements.push({
        obj: object,
        sx: srcX + dxSource,
        sy: srcY + dySource,
        sw: sw,
        sh: sh,
        left: clipLeft,
        top: clipTop
      });
      if (clipLeft < minX) minX = clipLeft;
      if (clipTop < minY) minY = clipTop;
      if (clipRight > maxX) maxX = clipRight;
      if (clipBottom > maxY) maxY = clipBottom;
    }

    // A composition with no visible area behaves like an empty composition.
    if (placements.length === 0) {
      ctx.lastComposition = null;
      return;
    }


    var width = maxX - minX;
    var height = maxY - minY;
    var outputPixels = width * height;
    if (!Number.isSafeInteger(outputPixels) || outputPixels > MAX_RENDER_PIXELS) {
      fail('字幕渲染尺寸过大：超过 ' + MAX_RENDER_PIXELS + ' 像素内存上限');
    }

    var recipe = [];
    for (var j = 0; j < placements.length; j++) {
      var placement = placements[j];
      recipe.push({
        obj: placement.obj,
        sx: placement.sx,
        sy: placement.sy,
        sw: placement.sw,
        sh: placement.sh,
        dx: placement.left - minX,
        dy: placement.top - minY
      });
    }

    ctx.lastComposition = {
      width: width,
      height: height,
      forced: forced,
      placements: recipe
    };
    addRow(ctx, pcs.startMs, ctx.lastComposition, palette);
  }

  function addRow(ctx, startMs, composition, palette) {
    if (ctx.rows.length >= MAX_ROWS) fail('字幕条目数超过上限（' + MAX_ROWS + '）');
    ctx.totalPlacements += composition.placements.length;
    if (ctx.totalPlacements > 1000000) fail('PGS 对象布局数量超过内存上限');
    var row = {
      startMs: startMs,
      endMs: null,
      width: composition.width,
      height: composition.height,
      forced: composition.forced,
      palette: palette,
      placements: composition.placements
    };
    ctx.rows.push(row);
    ctx.activeRow = row;
  }

  function clampByte(value) {
    return value < 0 ? 0 : (value > 255 ? 255 : value);
  }

  function makePaletteRgba(palette) {
    var r = new Uint8Array(256);
    var g = new Uint8Array(256);
    var b = new Uint8Array(256);
    var a = new Uint8Array(256);
    var present = palette.present;
    var data = palette.data;
    for (var i = 0; i < 256; i++) {
      if (present[i] === 0) continue; // Missing entries, including 255, stay transparent.
      var alpha = data[i * 4 + 3];
      if (alpha === 0) continue;
      var y = data[i * 4];
      var cr = data[i * 4 + 1] - 128;
      var cb = data[i * 4 + 2] - 128;
      var luma = 1.1643835616 * (y - 16);
      // BT.709 limited-range YCbCr (the PGS/Blu-ray color space).
      r[i] = clampByte(Math.round(luma + 1.7927410714 * cr));
      g[i] = clampByte(Math.round(luma - 0.2132486142 * cb - 0.5329093286 * cr));
      b[i] = clampByte(Math.round(luma + 2.1124020441 * cb));
      a[i] = alpha;
    }
    return { r: r, g: g, b: b, a: a };
  }

  function blendPixel(out, offset, palette, color) {
    var sa = palette.a[color];
    if (sa === 0) return;
    var sr = palette.r[color];
    var sg = palette.g[color];
    var sb = palette.b[color];
    var da = out[offset + 3];

    if (da === 0 || sa === 255) {
      out[offset] = sr;
      out[offset + 1] = sg;
      out[offset + 2] = sb;
      out[offset + 3] = sa;
      return;
    }

    if (da === 255) {
      var inv = 255 - sa;
      out[offset] = Math.round((sr * sa + out[offset] * inv) / 255);
      out[offset + 1] = Math.round((sg * sa + out[offset + 1] * inv) / 255);
      out[offset + 2] = Math.round((sb * sa + out[offset + 2] * inv) / 255);
      out[offset + 3] = 255;
      return;
    }

    var srcA = sa / 255;
    var dstA = da / 255;
    var outA = srcA + dstA * (1 - srcA);
    if (outA <= 0) return;
    var srcWeight = srcA / outA;
    var dstWeight = (dstA * (1 - srcA)) / outA;
    out[offset] = Math.round(sr * srcWeight + out[offset] * dstWeight);
    out[offset + 1] = Math.round(sg * srcWeight + out[offset + 1] * dstWeight);
    out[offset + 2] = Math.round(sb * srcWeight + out[offset + 2] * dstWeight);
    out[offset + 3] = Math.round(outA * 255);
  }

  function decodePlacement(placement, out, outWidth, palette) {
    var object = placement.obj;
    var data = object.rle;
    var objectWidth = object.width;
    var objectHeight = object.height;
    var sx0 = placement.sx;
    var sy0 = placement.sy;
    var sx1 = sx0 + placement.sw;
    var sy1 = sy0 + placement.sh;
    var x = 0;
    var y = 0;
    var pos = 0;
    var dataLength = data.length;

    while (pos < dataLength && y < objectHeight) {
      var code = data[pos++];
      if (code !== 0) {
        if (x >= objectWidth) fail('RLE 数据损坏：行内像素超出对象宽度');
        if (y >= sy0 && y < sy1 && x >= sx0 && x < sx1) {
          var singleOffset = ((placement.dy + (y - sy0)) * outWidth +
            placement.dx + (x - sx0)) * 4;
          blendPixel(out, singleOffset, palette, code);
        }
        x++;
        continue;
      }

      if (pos >= dataLength) fail('RLE 数据损坏：转义码后缺少控制字节');
      var flags = data[pos++];
      if (flags === 0) {
        // 00 00 is the end-of-line marker.
        x = 0;
        y++;
        continue;
      }

      var runLength = flags & 0x3f;
      if ((flags & 0x40) !== 0) {
        if (pos >= dataLength) fail('RLE 数据损坏：长游程缺少长度字节');
        runLength = (runLength << 8) | data[pos++];
      }
      var color = 0;
      if ((flags & 0x80) !== 0) {
        if (pos >= dataLength) fail('RLE 数据损坏：长游程缺少颜色字节');
        color = data[pos++];
      }
      if (runLength === 0) continue;
      if (x + runLength > objectWidth) fail('RLE 数据损坏：游程超出对象行宽');

      if (y >= sy0 && y < sy1 && palette.a[color] !== 0) {
        var from = Math.max(x, sx0);
        var to = Math.min(x + runLength, sx1);
        if (from < to) {
          var destY = placement.dy + (y - sy0);
          var start = from - sx0;
          var end = to - sx0;
          for (var px = start; px < end; px++) {
            blendPixel(out, (destY * outWidth + placement.dx + px) * 4, palette, color);
          }
        }
      }
      x += runLength;
    }
  }

  function BlobObjectReader(blob, reader, object) {
    if (!blob || !reader) fail('无法读取 SUP 文件：缺少 Blob 数据源');
    this.blob = blob;
    this.reader = reader;
    this.fragments = object.fragments || [];
    this.fragIndex = 0;
    this.bytes = null;
    this.pos = 0;
    this.remaining = object.rleLength || 0;
  }

  BlobObjectReader.prototype._loadNext = function () {
    this.bytes = null;
    this.pos = 0;
    while (this.fragIndex < this.fragments.length) {
      var fragment = this.fragments[this.fragIndex++];
      if (!fragment || fragment.length <= 0) continue;
      var bytes = readSyncSlice(this.reader, this.blob, fragment.offset, fragment.length);
      if (bytes.length !== fragment.length) {
        fail('PGS 文件被截断：ODS 对象数据不完整');
      }
      this.bytes = bytes;
      this.pos = 0;
      return true;
    }
    return false;
  };

  BlobObjectReader.prototype.readByte = function () {
    if (this.bytes === null || this.pos >= this.bytes.length) {
      if (!this._loadNext()) fail('PGS 文件被截断：ODS 对象数据不完整');
    }
    var value = this.bytes[this.pos++];
    if (this.remaining > 0) this.remaining--;
    return value;
  };

  BlobObjectReader.prototype.drain = function () {
    if (this.remaining <= 0) return;
    if (this.bytes !== null && this.pos < this.bytes.length) {
      var skip = Math.min(this.remaining, this.bytes.length - this.pos);
      this.pos += skip;
      this.remaining -= skip;
    }
    while (this.remaining > 0 && this._loadNext()) {
      this.remaining -= Math.min(this.remaining, this.bytes.length);
    }
    this.remaining = 0;
  };

  BlobObjectReader.prototype.release = function () {
    this.bytes = null;
    this.fragments = null;
    this.blob = null;
    this.reader = null;
    this.remaining = 0;
  };

  function decodePlacementBlob(placement, out, outWidth, palette, reader) {
    var object = placement.obj;
    var objectWidth = object.width;
    var objectHeight = object.height;
    var sx0 = placement.sx;
    var sy0 = placement.sy;
    var sx1 = sx0 + placement.sw;
    var sy1 = sy0 + placement.sh;
    var x = 0;
    var y = 0;

    while (reader.remaining > 0 && y < objectHeight) {
      var code = reader.readByte();
      if (code !== 0) {
        if (x >= objectWidth) fail('RLE 数据损坏：行内像素超出对象宽度');
        if (y >= sy0 && y < sy1 && x >= sx0 && x < sx1) {
          var singleOffset = ((placement.dy + (y - sy0)) * outWidth +
            placement.dx + (x - sx0)) * 4;
          blendPixel(out, singleOffset, palette, code);
        }
        x++;
        continue;
      }

      if (reader.remaining <= 0) fail('RLE 数据损坏：转义码后缺少控制字节');
      var flags = reader.readByte();
      if (flags === 0) {
        // 00 00 is the end-of-line marker.
        x = 0;
        y++;
        continue;
      }

      var runLength = flags & 0x3f;
      if ((flags & 0x40) !== 0) {
        if (reader.remaining <= 0) fail('RLE 数据损坏：长游程缺少长度字节');
        runLength = (runLength << 8) | reader.readByte();
      }
      var color = 0;
      if ((flags & 0x80) !== 0) {
        if (reader.remaining <= 0) fail('RLE 数据损坏：长游程缺少颜色字节');
        color = reader.readByte();
      }
      if (runLength === 0) continue;
      if (x + runLength > objectWidth) fail('RLE 数据损坏：游程超出对象行宽');

      if (y >= sy0 && y < sy1 && palette.a[color] !== 0) {
        var from = Math.max(x, sx0);
        var to = Math.min(x + runLength, sx1);
        if (from < to) {
          var destY = placement.dy + (y - sy0);
          var start = from - sx0;
          var end = to - sx0;
          for (var px = start; px < end; px++) {
            blendPixel(out, (destY * outWidth + placement.dx + px) * 4, palette, color);
          }
        }
      }
      x += runLength;
    }
  }

  function renderRow(row, index, sessionState) {
    var width = row.width;
    var height = row.height;
    var out = new Uint8Array(width * height * 4);
    var palette = makePaletteRgba(row.palette);
    for (var i = 0; i < row.placements.length; i++) {
      var placement = row.placements[i];
      if (placement.obj.blob) {
        var reader = new BlobObjectReader(sessionState.blob, sessionState.readerSync, placement.obj);
        try {
          decodePlacementBlob(placement, out, width, palette, reader);
          reader.drain();
        } finally {
          reader.release();
        }
      } else {
        decodePlacement(placement, out, width, palette);
      }
    }
    return {
      type: 'image',
      index: index,
      width: width,
      height: height,
      rgba: out.buffer
    };
  }

  function postReady(parsed) {
    var publicRows = [];
    for (var i = 0; i < parsed.rows.length; i++) {
      var row = parsed.rows[i];
      publicRows.push({
        startMs: row.startMs,
        endMs: row.endMs,
        width: row.width,
        height: row.height,
        forced: row.forced
      });
    }
    post({
      type: 'ready',
      rows: publicRows,
      videoWidth: parsed.videoWidth,
      videoHeight: parsed.videoHeight
    });
  }

  function setSession(parsed, blob, readerSync) {
    session = {
      rows: parsed.rows,
      videoWidth: parsed.videoWidth,
      videoHeight: parsed.videoHeight,
      blob: blob || null,
      readerSync: readerSync || null
    };
  }

  function openBlobSource(blob, token) {
    if (blob.size === 0) fail('PGS 文件为空');
    var Ctor = getFileReaderSyncCtor();
    if (!Ctor) {
      if (blob.size > BLOB_FALLBACK_MAX_BYTES) {
        fail('当前浏览器不支持 FileReaderSync 分块读取，无法解析超过 128 MiB 的 SUP 文件，请更换为支持 FileReaderSync 的新版浏览器（Chrome、Edge 或 Firefox）。');
      }
      if (typeof blob.arrayBuffer !== 'function') {
        fail('当前浏览器不支持读取 Blob 数据，请更换为支持 FileReaderSync 或 Blob.arrayBuffer 的新版浏览器。');
      }
      return blob.arrayBuffer().then(function (buffer) {
        if (token !== openSeq) return;
        var parsed = parsePgs(buffer);
        if (token !== openSeq) return;
        setSession(parsed, null, null);
        postReady(parsed);
      }, function (err) {
        var detail = err && err.message ? String(err.message) : '未知错误';
        fail('读取 SUP 文件失败：' + detail);
      }).catch(function (err) {
        if (token !== openSeq) return;
        session = null;
        postError(err, undefined, false);
      });
    }
    var reader = new Ctor();
    var parsed = parsePgsBlob(blob, reader);
    setSession(parsed, blob, reader);
    postReady(parsed);
    return null;
  }

  function handleOpen(message) {
    var token = ++openSeq;
    try {
      if (message.blob !== undefined && message.blob !== null) {
        if (!isBlob(message.blob)) fail('open 消息的 blob 必须是 Blob');
        return openBlobSource(message.blob, token);
      }
      var parsed = parsePgs(message.buffer);
      if (token !== openSeq) return null;
      setSession(parsed, null, null);
      postReady(parsed);
      return null;
    } catch (err) {
      if (token === openSeq) {
        session = null;
        postError(err, undefined, false);
      }
      return null;
    }
  }

  function handleRender(message) {
    var hasIndex = Object.prototype.hasOwnProperty.call(message, 'index') && message.index !== undefined;
    var index = message.index;
    try {
      if (session === null) fail('尚未打开 PGS 文件');
      if (!Number.isInteger(index) || index < 0 || index >= session.rows.length) {
        fail('字幕索引无效：' + String(index));
      }
      var image = renderRow(session.rows[index], index, session);
      post(image, [image.rgba]);
    } catch (err) {
      postError(err, index, hasIndex);
    }
  }

  WORKER.onmessage = function (event) {
    var message = event && event.data;
    if (!message || typeof message !== 'object') {
      postError(new PgsError('无效的 Worker 消息'), undefined, false);
      return;
    }
    if (message.type === 'open') {
      var pending = handleOpen(message);
      if (pending && typeof pending.catch === 'function') pending.catch(function () {});
    } else if (message.type === 'render') {
      handleRender(message);
    } else {
      postError(new PgsError('未知的消息类型：' + String(message.type)), undefined, false);
    }
  };
})();
