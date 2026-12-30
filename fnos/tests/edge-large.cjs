'use strict';

const fs = require('fs');
const path = require('path');

const SEG_HEADER = 13;
const SRC_BYTES = 68382;
const SRC_SEGMENTS = 57;
const SRC_ROWS = 7;
const ROUNDS = 2050;
const TOTAL_ROWS = SRC_ROWS * ROUNDS;
const STEP_TICKS = 20 * 90000;
const MIN_BYTES = 128 * 1024 * 1024;
const WAIT_MS = 120000;

const assert = (condition, message) => { if (!condition) throw new Error(message); };
const firstLine = (error) => String((error && error.message) || error).split('\n')[0];

function parseSegments(buf) {
  const segments = [];
  let off = 0;
  while (off < buf.length) {
    assert(off + SEG_HEADER <= buf.length, `show.sup 偏移 ${off} 处段头不完整`);
    assert(buf[off] === 0x50 && buf[off + 1] === 0x47, `show.sup 偏移 ${off} 处缺少 PG 标记`);
    const size = buf.readUInt16BE(off + 11);
    const end = off + SEG_HEADER + size;
    assert(end <= buf.length, `show.sup 偏移 ${off} 处段长度越界`);
    segments.push({ off, size });
    off = end;
  }
  assert(segments.length > 0, 'show.sup 中没有 PGS 段');
  return segments;
}

function writeAll(fd, buf) {
  let written = 0;
  while (written < buf.length) {
    written += fs.writeSync(fd, buf, written, buf.length - written);
  }
}

function generate(srcPath, outPath) {
  const src = fs.readFileSync(srcPath);
  assert(src.length === SRC_BYTES, `show.sup 大小不符：期望 ${SRC_BYTES}，实际 ${src.length}`);
  const segments = parseSegments(src);
  assert(segments.length === SRC_SEGMENTS, `show.sup 段数不符：期望 ${SRC_SEGMENTS}，实际 ${segments.length}`);
  const displayRows = segments.filter((seg) => src[seg.off + 10] === 0x16 && src[seg.off + 13 + 10] > 0).length;
  assert(displayRows === SRC_ROWS, `show.sup 非空 PCS 显示行数不符：期望 ${SRC_ROWS}，实际 ${displayRows}`);

  let fd;
  let done = false;
  try {
    fd = fs.openSync(outPath, 'wx');
    for (let round = 0; round < ROUNDS; round += 1) {
      const shift = round * STEP_TICKS;
      const buf = Buffer.from(src);
      for (const seg of segments) {
        buf.writeUInt32BE((src.readUInt32BE(seg.off + 2) + shift) >>> 0, seg.off + 2);
        buf.writeUInt32BE((src.readUInt32BE(seg.off + 6) + shift) >>> 0, seg.off + 6);
      }
      writeAll(fd, buf);
    }
    done = true;
  } finally {
    if (fd !== undefined) fs.closeSync(fd);
    if (!done && fd !== undefined) { try { fs.unlinkSync(outPath); } catch { /* ignore */ } }
  }

  const bytes = fs.statSync(outPath).size;
  const rows = displayRows * ROUNDS;
  assert(rows === TOTAL_ROWS, `生成行数不符：期望 ${TOTAL_ROWS}，实际 ${rows}`);
  assert(bytes === SRC_BYTES * ROUNDS, `输出大小不符：${bytes}`);
  assert(bytes > MIN_BYTES, `输出未超过 128 MiB：${bytes} 字节`);
  console.log(`已生成 ${outPath}：${ROUNDS} 轮 × ${segments.length} 段（每轮 ${displayRows} 行显示）= ${rows} 行，${bytes} 字节（${(bytes / 1048576).toFixed(2)} MiB > 128 MiB）`);
}

async function waitPixels(page, index, label) {
  let result;
  try {
    result = await (await page.waitForFunction((idx) => {
      const thumb = document.querySelector(`#viewerBody .pv-row[data-index="${idx}"] .pv-thumb`);
      if (!thumb) return false;
      if (thumb.classList.contains('is-error')) {
        return { ok: false, error: (thumb.textContent || '').trim() || '位图渲染失败' };
      }
      if (!thumb.classList.contains('is-ready')) return false;
      const canvas = thumb.querySelector('canvas.pv-canvas');
      if (!canvas) return { ok: false, error: '未找到 canvas.pv-canvas' };
      const ctx = canvas.getContext('2d');
      if (!ctx) return { ok: false, error: 'canvas 2d 上下文不可用' };
      const data = ctx.getImageData(0, 0, canvas.width, canvas.height).data;
      let nonEmpty = 0;
      for (let i = 3; i < data.length; i += 4) {
        if (data[i] !== 0) nonEmpty += 1;
      }
      return { ok: true, width: canvas.width, height: canvas.height, nonEmpty, total: canvas.width * canvas.height };
    }, index, { timeout: WAIT_MS })).jsonValue();
  } catch (error) {
    throw new Error(`${label}等待超时（${WAIT_MS / 1000}s）：${firstLine(error)}`);
  }
  assert(result.ok, `${label}位图渲染失败：${result.error || '未知错误'}`);
  assert(result.width > 0 && result.height > 0 && result.nonEmpty > 0, `${label}位图无非透明像素（${result.width}x${result.height}）`);
  return result;
}

async function saveShot(page, shotDir, name) {
  const file = path.join(shotDir, name);
  await page.evaluate(() => window.scrollTo(0, 0));
  await page.screenshot({ path: file, fullPage: true, animations: 'disabled' });
  console.log(`截图：${file}`);
}

async function runTest(url, shotDirArg) {
  assert(/^https?:\/\//i.test(url), 'URL 需以 http:// 或 https:// 开头');
  const shotDir = path.resolve(shotDirArg);
  fs.mkdirSync(shotDir, { recursive: true });
  const { chromium } = require('playwright');

  const browser = await chromium.launch({ channel: 'msedge', headless: true });
  try {
    const context = await browser.newContext({ viewport: { width: 1440, height: 840 } });
    const page = await context.newPage();
    page.setDefaultTimeout(WAIT_MS);

    await page.goto(url, { waitUntil: 'load', timeout: WAIT_MS });
    await page.waitForFunction(() => (document.querySelector('#outputDirectory')?.value || '').trim().length > 0, null, { timeout: WAIT_MS });
    const outputDir = (await page.locator('#outputDirectory').inputValue()).trim();

    await page.locator('#navPreview').click();
    await page.locator('#view-preview').waitFor({ state: 'visible' });
    await page.waitForFunction(() => {
      if (document.querySelectorAll('#supList .sup-row').length) return true;
      const empty = document.querySelector('#supEmpty');
      if (!empty || empty.hidden) return false;
      const title = (document.querySelector('#supEmptyTitle')?.textContent || '').trim();
      return !!title && !title.includes('正在读取');
    }, null, { timeout: WAIT_MS });

    const rows = page.locator('#supList .sup-row');
    const names = (await rows.locator('.sup-row-name').allTextContents()).map((name) => name.trim());
    const rowIndex = names.indexOf('Big.sup');
    if (rowIndex < 0) {
      const title = names.length ? '' : ((await page.locator('#supEmptyTitle').textContent().catch(() => '')) || '').trim();
      const desc = names.length ? '' : ((await page.locator('#supEmptyDesc').textContent().catch(() => '')) || '').trim();
      throw new Error(`SUP 列表未找到 Big.sup${title ? `：${title} ${desc}`.trimEnd() : ''}`);
    }
    const previewDir = (await page.locator('#supDirPath').textContent() || '').trim();
    assert(previewDir === outputDir, `SUP 预览目录（${previewDir}）未跟随输出目录（${outputDir}）`);

    const bigRow = rows.nth(rowIndex);
    if (!(await bigRow.evaluate((el) => el.classList.contains('selected')))) await bigRow.click();

    let state;
    try {
      state = await (await page.waitForFunction(() => {
        const count = document.querySelectorAll('#viewerBody .pv-tbody .pv-row').length;
        if (count > 0) return { ok: true, count };
        const title = (document.querySelector('#viewerBody .pv-state h3')?.textContent || '').trim();
        if (title && title !== '正在解析 SUP…') {
          return { ok: false, title, desc: (document.querySelector('#viewerBody .pv-state p')?.textContent || '').trim() };
        }
        return false;
      }, null, { timeout: WAIT_MS })).jsonValue();
    } catch (error) {
      throw new Error(`Big.sup 加载超时（${WAIT_MS / 1000}s）：${firstLine(error)}`);
    }
    assert(state.ok, `Big.sup 预览失败：${state.title}${state.desc ? '：' + state.desc : ''}`);

    const title = (await page.locator('#viewerTitle').textContent() || '').trim();
    assert(title === 'Big.sup', `当前预览不是 Big.sup：${title}`);

    const stats = (await page.locator('#viewerStats').textContent() || '').trim();
    const totalMatch = stats.match(/共\s*(\d+)\s*条/);
    const total = totalMatch ? Number(totalMatch[1]) : NaN;
    assert(total === TOTAL_ROWS, `总条数不符：期望 ${TOTAL_ROWS}，实际 ${Number.isInteger(total) ? total : '未解析'}（${stats}）`);

    const pageInfo = (await page.locator('#viewerPageInfo').textContent() || '').trim();
    const pageMatch = pageInfo.match(/^第\s*1\s*\/\s*(\d+)\s*页$/);
    assert(pageMatch, `首页分页信息异常：${pageInfo}`);
    const totalPages = Number(pageMatch[1]);

    const first = await waitPixels(page, 0, '首行');
    await saveShot(page, shotDir, 'big-sup-first.png');

    const lastIndex = TOTAL_ROWS - 1;
    const lastButton = page.locator('#viewerLastButton');
    assert(await lastButton.isEnabled(), '末页按钮不可用');
    await lastButton.click();
    try {
      await page.waitForFunction(({ pages, lastIdx }) => {
        const info = (document.querySelector('#viewerPageInfo')?.textContent || '').trim();
        const match = info.match(/^第\s*(\d+)\s*\/\s*(\d+)\s*页$/);
        if (!match || Number(match[1]) !== pages || Number(match[2]) !== pages) return false;
        return !!document.querySelector(`#viewerBody .pv-row[data-index="${lastIdx}"]`);
      }, { pages: totalPages, lastIdx: lastIndex }, { timeout: WAIT_MS });
    } catch (error) {
      throw new Error(`跳转末页超时（${WAIT_MS / 1000}s）：${firstLine(error)}`);
    }

    const last = await waitPixels(page, lastIndex, '末页最后一行');
    await saveShot(page, shotDir, 'big-sup-last.png');

    console.log(`Big.sup 共 ${total} 条（${totalPages} 页）；首行 ${first.width}x${first.height} 非透明像素 ${first.nonEmpty}/${first.total}；末页第 ${lastIndex + 1} 行 ${last.width}x${last.height} 非透明像素 ${last.nonEmpty}/${last.total}`);
  } finally {
    await browser.close().catch(() => {});
  }
}

async function main() {
  const [command, a, b] = process.argv.slice(2);
  if (command === 'generate' && a && b) return generate(a, b);
  if (command === 'test' && a && b) return runTest(a, b);
  console.error('用法: node edge-large.cjs generate <show.sup 路径> <输出文件路径>');
  console.error('      node edge-large.cjs test <本机URL> <截图目录>');
  process.exitCode = 2;
}

main().catch((error) => {
  if (error && error.code === 'EEXIST') console.error(`输出文件已存在，拒绝覆盖：${error.path || ''}`);
  else console.error(`失败：${firstLine(error)}`);
  process.exitCode = 1;
});
