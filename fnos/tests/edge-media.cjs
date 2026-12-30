'use strict';

const fs = require('fs');
const path = require('path');
const { chromium } = require('playwright');

const VIEWPORTS = [
  { width: 1440, height: 840 },
  { width: 390, height: 844 }
];

const baseName = (value) => String(value).split(/[\\/]/).pop();
const stem = (value) => baseName(value).replace(/\.(mkv|sup)$/i, '').trim().toLowerCase();
const assert = (condition, message) => { if (!condition) throw new Error(message); };

async function checkOverflow(page, tag, stage, issues) {
  const info = await page.evaluate(() => {
    const doc = document.documentElement;
    const vw = doc.clientWidth;
    const sw = Math.max(doc.scrollWidth, document.body ? document.body.scrollWidth : 0);
    const offenders = [];
    if (sw > vw + 1) {
      for (const el of document.querySelectorAll('body *')) {
        const style = getComputedStyle(el);
        if (style.display === 'none' || style.visibility === 'hidden') continue;
        const rect = el.getBoundingClientRect();
        if (rect.width <= 0 || rect.height <= 0 || rect.right <= vw + 1) continue;
        const cls = typeof el.className === 'string' && el.className.trim()
          ? '.' + el.className.trim().split(/\s+/).slice(0, 2).join('.')
          : '';
        offenders.push(`${el.tagName.toLowerCase()}${el.id ? '#' + el.id : ''}${cls} right=${Math.round(rect.right)}`);
        if (offenders.length >= 5) break;
      }
    }
    return { vw, sw, overflow: sw - vw, offenders };
  });
  const summary = info.overflow > 1
    ? `横向溢出 ${info.overflow}px（scrollWidth ${info.sw} > viewport ${info.vw}）${info.offenders.length ? '；' + info.offenders.join(', ') : ''}`
    : `无横向溢出（scrollWidth ${info.sw} / viewport ${info.vw}）`;
  console.log(`[${tag}] ${stage} ${summary}`);
  if (info.overflow > 1) issues.push(`${stage}: ${summary}`);
}

async function saveShot(page, shotDir, tag, name) {
  const file = path.join(shotDir, `${name}-${tag}.png`);
  await page.evaluate(() => window.scrollTo(0, 0));
  await page.screenshot({ path: file, fullPage: true, animations: 'disabled' });
  console.log(`[${tag}] 截图 ${file}`);
}

async function runViewport(browser, url, videoDir, shotDir, viewport) {
  const tag = `${viewport.width}x${viewport.height}`;
  const issues = [];
  let stage = '初始化';
  let closing = false;
  const note = (kind, text) => { if (!closing) issues.push(`${stage}: ${kind}: ${text}`); };

  const context = await browser.newContext({ viewport });
  const page = await context.newPage();
  page.setDefaultTimeout(30000);
  page.on('pageerror', (error) => note('pageerror', error.message || String(error)));
  page.on('console', (message) => { if (message.type() === 'error') note('console.error', message.text()); });
  page.on('requestfailed', (request) => note('requestfailed', `${request.method()} ${request.url()} ${request.failure()?.errorText || ''}`.trim()));
  page.on('response', (response) => { if (response.status() >= 400) note('http', `${response.status()} ${response.url()}`); });
  page.on('request', (request) => {
    if (request.method() !== 'POST') return;
    let pathname = '';
    try { pathname = new URL(request.url()).pathname; } catch { /* ignore */ }
    if (/\/mux\/jobs\/?$/.test(pathname)) note('submit', `意外提交封装请求 ${pathname}`);
  });

  try {
    stage = '打开页面';
    await page.goto(url, { waitUntil: 'load', timeout: 45000 });
    await page.waitForFunction(() => (document.querySelector('#outputDirectory')?.value || '').trim().length > 0, null, { timeout: 30000 });
    const outputDir = (await page.locator('#outputDirectory').inputValue()).trim();

    stage = 'SUP 预览';
    await page.locator('#navPreview').click();
    await page.locator('#view-preview').waitFor({ state: 'visible' });
    await page.waitForFunction(() => {
      if (document.querySelectorAll('#supList .sup-row').length) return true;
      const empty = document.querySelector('#supEmpty');
      if (!empty || empty.hidden) return false;
      const title = (document.querySelector('#supEmptyTitle')?.textContent || '').trim();
      return !!title && !title.includes('正在读取');
    }, null, { timeout: 45000 });

    const supCount = await page.locator('#supList .sup-row').count();
    if (!supCount) {
      const title = (await page.locator('#supEmptyTitle').textContent() || '').trim();
      const desc = (await page.locator('#supEmptyDesc').textContent() || '').trim();
      throw new Error(`SUP 列表不可用：${title} ${desc}`.trim());
    }
    const previewDir = (await page.locator('#supDirPath').textContent() || '').trim();
    assert(previewDir === outputDir, `SUP 预览目录（${previewDir}）未跟随输出目录（${outputDir}）`);
    assert(supCount >= 3, `输出目录 SUP 数量不足 3（实际 ${supCount}）`);

    const firstRow = page.locator('#supList .sup-row').first();
    const firstName = (await firstRow.locator('.sup-row-name').textContent() || '').trim();
    if (!(await firstRow.evaluate((el) => el.classList.contains('selected')))) await firstRow.click();

    const docState = await (await page.waitForFunction(() => {
      const rows = document.querySelectorAll('#viewerBody .pv-tbody .pv-row').length;
      if (rows > 0) return { ok: true, rows };
      const heading = document.querySelector('#viewerBody .pv-state h3');
      const title = (heading?.textContent || '').trim();
      if (title && title !== '正在解析 SUP…') {
        return { ok: false, title, desc: (document.querySelector('#viewerBody .pv-state p')?.textContent || '').trim() };
      }
      return false;
    }, null, { timeout: 45000 })).jsonValue();
    assert(docState.ok, `SUP 预览失败：${docState.title} ${docState.desc || ''}`.trim());

    const rowCount = await page.locator('#viewerBody .pv-tbody .pv-row').count();
    const stats = (await page.locator('#viewerStats').textContent() || '').trim();
    const totalRows = Number((stats.match(/共\s*(\d+)\s*条/) || [])[1] || rowCount);
    assert(rowCount >= 2 && totalRows >= 2, `首项 SUP 不是多行（当前渲染 ${rowCount} 行，统计 ${totalRows} 条）`);

    const imageState = await (await page.waitForFunction(() => {
      const thumb = document.querySelector('#viewerBody .pv-row[data-index="0"] .pv-thumb');
      if (!thumb) return false;
      if (thumb.classList.contains('is-ready')) return { ok: true };
      if (thumb.classList.contains('is-error')) return { ok: false, error: (thumb.textContent || '').trim() };
      return false;
    }, null, { timeout: 30000 })).jsonValue();
    assert(imageState.ok, `首行位图渲染失败：${imageState.error || ''}`);

    const pixels = await page.evaluate(() => {
      const canvas = document.querySelector('#viewerBody .pv-row[data-index="0"] .pv-thumb canvas.pv-canvas');
      if (!canvas) return { error: '未找到 canvas.pv-canvas' };
      const ctx = canvas.getContext('2d');
      if (!ctx) return { error: 'canvas 2d 上下文不可用' };
      const data = ctx.getImageData(0, 0, canvas.width, canvas.height).data;
      let nonEmpty = 0;
      for (let i = 3; i < data.length; i += 4) {
        if (data[i] !== 0) nonEmpty += 1;
      }
      return { width: canvas.width, height: canvas.height, nonEmpty, total: canvas.width * canvas.height };
    });
    assert(!pixels.error, pixels.error);
    assert(pixels.width > 0 && pixels.height > 0 && pixels.nonEmpty > 0, `首行 canvas 像素为空（${pixels.width}x${pixels.height}）`);
    console.log(`[${tag}] 首项 ${firstName}：${totalRows} 条，当前页 ${rowCount} 行；首行 canvas ${pixels.width}x${pixels.height}，非空像素 ${pixels.nonEmpty}/${pixels.total}`);

    await checkOverflow(page, tag, 'SUP 预览', issues);
    await saveShot(page, shotDir, tag, 'sup-preview');

    stage = 'MKV 封装';
    await page.locator('#navMux').click();
    await page.locator('#view-mux').waitFor({ state: 'visible' });
    await page.waitForFunction((expected) => ((document.querySelector('#muxSupDir')?.value) || '').trim() === expected, outputDir, { timeout: 10000 });
    const defaultSupDir = (await page.locator('#muxSupDir').inputValue()).trim();
    assert(defaultSupDir === outputDir, `默认字幕目录（${defaultSupDir}）不是输出目录（${outputDir}）`);

    const videoInput = page.locator('#muxVideoDir');
    await videoInput.fill(videoDir);
    await videoInput.evaluate((el) => el.blur());
    await page.waitForFunction(({ video, sup }) => {
      return ((document.querySelector('#muxVideoDir')?.value) || '').trim() === video
        && ((document.querySelector('#muxSupDir')?.value) || '').trim() === sup;
    }, { video: videoDir, sup: outputDir }, { timeout: 10000 });

    await page.waitForFunction(() => {
      const button = document.querySelector('#muxScanButton');
      return !!button && !button.disabled;
    }, null, { timeout: 90000 });
    await page.locator('#muxScanButton').click();
    await page.waitForFunction(() => {
      const button = document.querySelector('#muxScanButton');
      const status = document.querySelector('#muxScanStatus');
      return !!button && !button.disabled && !!status
        && (status.classList.contains('ok') || status.classList.contains('err'));
    }, null, { timeout: 90000 });

    const scanText = (await page.locator('#muxScanStatus').innerText() || '').trim();
    const scanFailed = await page.locator('#muxScanStatus').evaluate((el) => el.classList.contains('err'));
    if (scanFailed) {
      const detail = (await page.locator('#muxPairsBody').innerText() || '').split('\n').map((s) => s.trim()).filter(Boolean).slice(0, 3).join(' / ');
      throw new Error(`扫描配对失败：${scanText}${detail ? '；' + detail : ''}`);
    }
    const muxRowCount = await page.locator('#muxPairsBody .mux-row').count();
    assert(muxRowCount > 0, `扫描配对没有结果：${scanText}`);

    const pairs = await page.locator('#muxPairsBody .mux-row').evaluateAll((rows) => rows.map((row) => {
      const select = row.querySelector('select[data-mux-select]');
      return {
        video: (row.querySelector('.mux-vname')?.textContent || '').trim(),
        subtitlePath: select ? select.value : ''
      };
    }));
    const sameName = pairs.filter((pair) => pair.subtitlePath && stem(pair.video) === stem(pair.subtitlePath));
    assert(sameName.length >= 1, `未找到同名配对（共 ${muxRowCount} 个 MKV）`);
    const sample = sameName[0];
    console.log(`[${tag}] 扫描配对：${muxRowCount} 个 MKV，${sameName.length} 个同名（如 ${sample.video} ↔ ${baseName(sample.subtitlePath)}）`);

    const submitStatus = (await page.locator('#muxSubmitStatus').textContent() || '').trim();
    assert(!/正在提交|已提交/.test(submitStatus), `检测到封装已被提交：${submitStatus}`);
    await checkOverflow(page, tag, 'MKV 封装', issues);
    await saveShot(page, shotDir, tag, 'mkv-mux');
  } catch (error) {
    const message = String(error?.message || error).split('\n')[0];
    issues.push(`${stage}: ${message}`);
    console.error(`[${tag}] 失败（${stage}）：${message}`);
  } finally {
    closing = true;
    await context.close().catch(() => {});
  }
  return { tag, issues: [...new Set(issues)] };
}

async function main() {
  const [url, videoDirArg, shotDirArg] = process.argv.slice(2);
  if (!url || !videoDirArg || !shotDirArg) {
    console.error('用法: node edge-media.cjs <url> <绝对路径视频目录> <截图目录>');
    process.exitCode = 2;
    return;
  }
  const videoDir = videoDirArg.trim();
  if (!/^https?:\/\//i.test(url)) {
    console.error('url 需以 http:// 或 https:// 开头');
    process.exitCode = 2;
    return;
  }
  if (!path.isAbsolute(videoDir)) {
    console.error('视频目录必须为绝对路径');
    process.exitCode = 2;
    return;
  }
  const shotDir = path.resolve(shotDirArg);
  fs.mkdirSync(shotDir, { recursive: true });

  let browser;
  const results = [];
  try {
    browser = await chromium.launch({ channel: 'msedge', headless: true });
    for (const viewport of VIEWPORTS) {
      results.push(await runViewport(browser, url, videoDir, shotDir, viewport));
    }
  } catch (error) {
    console.error(`执行失败：${String(error?.message || error).split('\n')[0]}`);
    process.exitCode = 1;
  } finally {
    if (browser) await browser.close().catch(() => {});
  }

  if (results.length) {
    console.log('\n验收汇总：');
    let failed = results.some((result) => result.issues.length > 0);
    for (const result of results) {
      if (!result.issues.length) {
        console.log(`  ${result.tag}: 通过`);
        continue;
      }
      failed = true;
      console.log(`  ${result.tag}: 未通过（${result.issues.length} 项）`);
      for (const issue of result.issues) console.log(`    - ${issue}`);
    }
    if (failed) process.exitCode = 1;
  }
}

main();
