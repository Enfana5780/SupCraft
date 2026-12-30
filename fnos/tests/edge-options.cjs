'use strict';

const fs = require('fs');
const path = require('path');
const { chromium } = require('playwright');

const assert = (condition, message) => { if (!condition) throw new Error(message); };
const readJson = (request) => {
  try {
    const raw = request.postData();
    return raw ? JSON.parse(raw) : null;
  } catch { return null; }
};
const waitFor = async (predicate, message, timeout = 15000) => {
  const start = Date.now();
  while (Date.now() - start < timeout) {
    if (predicate()) return;
    await new Promise((resolve) => setTimeout(resolve, 50));
  }
  throw new Error(message);
};
const waitDialog = (page, open) => page.waitForFunction(
  (want) => document.querySelector('#confirmDialog')?.open === want,
  open,
  { timeout: 10000 }
);
async function shot(page, shotDir, name, fullPage = true) {
  const file = path.join(shotDir, name);
  await page.screenshot({ path: file, fullPage, animations: 'disabled' });
  console.log(`截图 ${file}`);
}
async function assertOverwriteConfirmPaths(page, expectedPaths) {
  const actualPaths = await page.locator('#confirmDialogBody .confirm-paths li').evaluateAll((items) => items.map((item) => item.textContent));
  assert(actualPaths.length === expectedPaths.length, `覆盖确认路径数量 ${actualPaths.length} 与已勾选 ${expectedPaths.length} 不一致`);
  for (const videoPath of expectedPaths) {
    assert(actualPaths.includes(videoPath), `覆盖确认缺少已勾选路径：${videoPath}`);
  }
}

async function main() {
  const [url, videoDirArg, shotDirArg] = process.argv.slice(2);
  if (!url || !videoDirArg || !shotDirArg) {
    console.error('用法: node edge-options.cjs <url> <绝对路径视频目录> <截图目录>');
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

  const MOCK_JOB_ID = 'mock-overwrite-mux-1';
  const mockQueue = [];
  const muxSubmissions = [];
  const clearPosts = [];
  const unexpected = [];
  let jobsListGets = 0;
  let jobsGetsAfterClear = 0;
  let detailGets = 0;
  let logGets = 0;

  const makeMockJob = (payload, status = 'completed', progress = 100) => {
    const first = Array.isArray(payload?.pairs) ? payload.pairs[0] || {} : {};
    const sourcePath = typeof first.videoPath === 'string' && first.videoPath
      ? first.videoPath
      : path.join(videoDir, 'mock-overwrite.mkv');
    const subtitlePath = typeof first.subtitlePath === 'string' && first.subtitlePath
      ? first.subtitlePath
      : path.join(videoDir, 'mock-overwrite.sup');
    return {
      id: MOCK_JOB_ID,
      kind: 'mux',
      status,
      progress,
      sourcePath,
      subtitlePath,
      muxLanguage: typeof payload?.muxLanguage === 'string' && payload.muxLanguage ? payload.muxLanguage : 'en',
      overwriteOriginal: payload ? payload.overwriteOriginal === true : true,
      outputDirectory: '',
      outputs: status === 'completed' ? [sourcePath] : [],
      options: {},
      fontReplacements: {},
      error: null,
      createdAt: '2026-12-29T12:00:00.000Z',
      updatedAt: '2026-12-29T12:01:00.000Z'
    };
  };
  mockQueue.push(makeMockJob(null));

  let browser;
  let context;
  const issues = [];
  let stage = '初始化';
  try {
    browser = await chromium.launch({ channel: 'msedge', headless: true });
    context = await browser.newContext({ viewport: { width: 1440, height: 840 } });
    const page = await context.newPage();
    page.setDefaultTimeout(30000);
    page.on('pageerror', (error) => issues.push(`pageerror: ${error.message || String(error)}`));
    page.on('console', (message) => { if (message.type() === 'error') issues.push(`console.error: ${message.text()}`); });
    page.on('requestfailed', (request) => issues.push(`requestfailed: ${request.method()} ${request.url()} ${request.failure()?.errorText || ''}`.trim()));
    page.on('response', (response) => { if (response.status() >= 400) issues.push(`http ${response.status()}: ${response.url()}`); });

    // 所有封装提交只返回模拟任务，绝不触达真实后端。
    await page.route(/\/api\/mux\/jobs(?:\?.*)?$/, async (route) => {
      const request = route.request();
      if (request.method() !== 'POST') {
        unexpected.push(`${request.method()} ${request.url()}`);
        await route.fulfill({ status: 405, contentType: 'application/json', body: JSON.stringify({ message: '仅模拟 POST' }) });
        return;
      }
      const payload = readJson(request);
      muxSubmissions.push(payload);
      mockQueue.splice(0, mockQueue.length, makeMockJob(payload, 'completed', 100));
      const created = makeMockJob(payload, 'queued', 0);
      await route.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify([created]) });
    });

    // 拦截任务列表、详情、日志与清空接口。
    await page.route(/\/api\/jobs(?:\/[^?#]*)?(?:\?.*)?$/, async (route) => {
      const request = route.request();
      const method = request.method();
      const { pathname } = new URL(request.url());
      const sub = pathname.slice(pathname.indexOf('/api/jobs') + '/api/jobs'.length);
      if (method === 'GET' && sub === '') {
        jobsListGets += 1;
        if (clearPosts.length) jobsGetsAfterClear += 1;
        await route.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify(mockQueue) });
        return;
      }
      if (method === 'POST' && sub === '/clear') {
        const body = readJson(request);
        clearPosts.push(body);
        if (body?.confirm !== true) {
          await route.fulfill({ status: 400, contentType: 'application/json', body: JSON.stringify({ message: '缺少 confirm:true' }) });
          return;
        }
        const removed = mockQueue.length;
        mockQueue.splice(0, mockQueue.length);
        await route.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify({ removed, logFailures: 0 }) });
        return;
      }
      const logMatch = sub.match(/^\/([^/]+)\/log$/);
      if (method === 'GET' && logMatch) {
        logGets += 1;
        const job = mockQueue.find((item) => item.id === decodeURIComponent(logMatch[1]));
        if (!job) {
          await route.fulfill({ status: 404, contentType: 'application/json', body: JSON.stringify({ message: '任务不存在', code: 'job_not_found' }) });
          return;
        }
        await route.fulfill({ status: 200, contentType: 'text/plain; charset=utf-8', body: `[mock] 覆盖封装完成：${job.sourcePath}\n` });
        return;
      }
      const detailMatch = sub.match(/^\/([^/]+)$/);
      if (method === 'GET' && detailMatch) {
        detailGets += 1;
        const job = mockQueue.find((item) => item.id === decodeURIComponent(detailMatch[1]));
        if (!job) {
          await route.fulfill({ status: 404, contentType: 'application/json', body: JSON.stringify({ message: '任务不存在', code: 'job_not_found' }) });
          return;
        }
        await route.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify(job) });
        return;
      }
      unexpected.push(`${method} ${pathname}`);
      await route.fulfill({ status: 404, contentType: 'application/json', body: JSON.stringify({ message: '未模拟的接口' }) });
    });

    stage = '打开页面';
    await page.goto(url, { waitUntil: 'load', timeout: 45000 });
    await page.waitForFunction(() => (document.querySelector('#outputDirectory')?.value || '').trim().length > 0, null, { timeout: 30000 });
    const outputDir = (await page.locator('#outputDirectory').inputValue()).trim();

    stage = '检查工作台';
    if (!(await page.locator('#advancedPanel').evaluate((el) => el.open))) {
      await page.locator('#advancedPanel summary').click();
    }
    for (const selector of ['#formatHint', '#fontModeHint', '#paletteDesc', '#fileFoot']) {
      assert(await page.locator(selector).count() === 0, `精简版不应存在 ${selector}`);
    }
    await shot(page, shotDir, '00-workbench.png');

    stage = '初始封装设置';
    await page.locator('#navMux').click();
    await page.locator('#view-mux').waitFor({ state: 'visible' });
    await page.waitForFunction((expected) => ((document.querySelector('#muxSupDir')?.value) || '').trim() === expected, outputDir, { timeout: 15000 });
    assert((await page.locator('#muxLanguage').inputValue()) === 'zh-Hans', '初始字幕轨语言不是 zh-Hans');
    assert(!(await page.locator('#muxOverwrite').isChecked()), '初始覆盖源视频不应勾选');
    assert(await page.locator('#muxOverwriteWarn').evaluate((el) => el.hidden), '初始覆盖警告不应显示');
    assert(await page.locator('.mux-policy').count() === 0, '精简版不应存在 .mux-policy 节点');

    stage = '手动填写视频目录并扫描';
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
    const scanText = ((await page.locator('#muxScanStatus').innerText()) || '').trim();
    if (await page.locator('#muxScanStatus').evaluate((el) => el.classList.contains('err'))) {
      throw new Error(`扫描配对失败：${scanText}`);
    }
    const rowCount = await page.locator('#muxPairsBody .mux-row').count();
    assert(rowCount > 0, `扫描配对没有结果：${scanText}`);
    const checkedPairs = await page.locator('#muxPairsBody .mux-row').evaluateAll((rows) => rows.flatMap((row) => {
      const checkbox = row.querySelector('input[data-mux-check]');
      const select = row.querySelector('select[data-mux-select]');
      if (!checkbox || !checkbox.checked || !select || !select.value) return [];
      return [{ videoPath: row.dataset.key || '', subtitlePath: select.value }];
    }));
    assert(checkedPairs.length > 0, `扫描后没有默认勾选的有效配对（共 ${rowCount} 个视频）`);
    const checkedPaths = checkedPairs.map((pair) => pair.videoPath);
    await shot(page, shotDir, '01-mux-original.png');

    stage = '验证 pt-BR 自定义语言';
    await page.locator('#muxLanguage').selectOption('__custom__');
    await page.locator('#muxLanguageCustomWrap').waitFor({ state: 'visible' });
    await page.locator('#muxLanguageCustom').fill('pt-BR');
    await page.locator('#muxLanguageCustom').evaluate((el) => el.blur());
    assert((await page.locator('#muxLanguageCustom').inputValue()) === 'pt-BR', 'pt-BR 未保持为规范化语言代码');
    assert(await page.locator('#muxLanguageError').evaluate((el) => el.hidden), 'pt-BR 不应显示语言错误');
    assert(await page.locator('#muxSubmitButton').isEnabled(), '填写 pt-BR 后提交按钮仍被禁用');

    stage = '选择 en 与覆盖确认取消';
    await page.locator('#muxLanguage').selectOption('en');
    assert((await page.locator('#muxLanguage').inputValue()) === 'en', '字幕轨语言未切换为 en');
    await page.locator('label[for=muxOverwrite] .check-ui').click();
    await page.locator('#muxOverwriteWarn').waitFor({ state: 'visible' });
    assert(((await page.locator('#muxOverwriteWarn').textContent()) || '').trim() === '覆盖后，原文件无法恢复。', '覆盖警告文案不正确');
    assert(await page.locator('#muxOutPreview').evaluate((el) => el.hidden), '覆盖模式不应显示输出目录预览');
    await shot(page, shotDir, '01-mux-overwrite.png');
    await page.waitForFunction(() => document.querySelector('#muxOverwrite')?.checked === true, null, { timeout: 10000 });
    assert(await page.locator('#muxOverwrite').isChecked(), '覆盖源视频未勾选');

    await page.locator('#muxSubmitButton').click();
    await waitDialog(page, true);
    assert(((await page.locator('#confirmDialogTitle').textContent()) || '').trim() === '确认覆盖源视频', '覆盖确认弹窗标题不正确');
    await assertOverwriteConfirmPaths(page, checkedPaths);
    await page.locator('#confirmDialogCancel').click();
    await waitDialog(page, false);
    await page.waitForTimeout(250);
    assert(muxSubmissions.length === 0, '取消覆盖确认后仍发出了 /api/mux/jobs 请求');
    assert(!((await page.locator('#muxSubmitStatus').textContent()) || '').includes('已提交'), '取消后不应显示已提交');
    assert(await page.locator('#muxOverwrite').isChecked(), '取消覆盖确认后覆盖选项不应被复位');

    stage = '确认覆盖并核对模拟提交';
    await page.locator('#muxSubmitButton').click();
    await waitDialog(page, true);
    assert(((await page.locator('#confirmDialogTitle').textContent()) || '').trim() === '确认覆盖源视频', '覆盖确认弹窗标题不正确');
    await assertOverwriteConfirmPaths(page, checkedPaths);
    const overwriteMessage = ((await page.locator('#confirmDialogBody .confirm-message').textContent()) || '').trim();
    assert(overwriteMessage === `将用封装后的 MKV 替换以下 ${checkedPaths.length} 个源视频。此操作不创建备份。`, `覆盖确认提示不正确：${overwriteMessage}`);
    const overwriteWarning = ((await page.locator('#confirmDialogBody .confirm-warning').innerText()) || '');
    assert(overwriteWarning.trim() === '覆盖后，原文件无法恢复。', `覆盖确认警告不正确：${overwriteWarning}`);
    await shot(page, shotDir, '02-overwrite-confirm.png', false);
    await page.locator('#confirmDialogOk').click();
    await waitDialog(page, false);
    await waitFor(() => muxSubmissions.length === 1, '确认后未捕获到 /api/mux/jobs 提交');
    const payload = muxSubmissions[0];
    assert(payload && typeof payload === 'object', '封装提交 payload 不是合法 JSON');
    assert(payload.muxLanguage === 'en', `payload.muxLanguage 应为 en，实际 ${JSON.stringify(payload.muxLanguage)}`);
    assert(payload.overwriteOriginal === true, `payload.overwriteOriginal 应为 true，实际 ${JSON.stringify(payload.overwriteOriginal)}`);
    assert(payload.outputDirectory === '', `覆盖模式 payload.outputDirectory 应为空，实际 ${JSON.stringify(payload.outputDirectory)}`);
    assert(Array.isArray(payload.pairs) && payload.pairs.length === checkedPairs.length, `payload 配对数 ${payload.pairs?.length} 与已勾选 ${checkedPairs.length} 不一致`);
    const sentPairs = new Set(payload.pairs.map((pair) => `${pair.videoPath}\u0000${pair.subtitlePath}`));
    for (const pair of checkedPairs) {
      assert(sentPairs.has(`${pair.videoPath}\u0000${pair.subtitlePath}`), `payload 缺少已勾选配对：${pair.videoPath}`);
    }
    await page.waitForFunction(() => ((document.querySelector('#muxSubmitStatus')?.textContent) || '').includes('已提交'), null, { timeout: 10000 });
    await page.waitForFunction(() => {
      const box = document.querySelector('#muxOverwrite');
      const warn = document.querySelector('#muxOverwriteWarn');
      return !!box && !box.checked && !!warn && warn.hidden;
    }, null, { timeout: 10000 });
    await page.waitForTimeout(200);
    assert(muxSubmissions.length === 1, `应只提交一次，实际捕获 ${muxSubmissions.length} 次 /api/mux/jobs`);
    console.log('封装提交 payload 通过：en / 覆盖，并已复位覆盖选项');

    stage = '进入任务队列核对覆盖完成态';
    await page.locator('#navJobs').click();
    await page.locator('#view-jobs').waitFor({ state: 'visible' });
    await page.waitForFunction((jobId) => {
      const cards = document.querySelectorAll('#jobList .job-card');
      const detail = document.querySelector('#jobDetail')?.textContent || '';
      const log = document.querySelector('#jobLogView')?.textContent || '';
      return cards.length === 1 && cards[0].dataset.jobId === jobId
        && detail.includes('覆盖任务已完成') && log.includes('[mock]');
    }, MOCK_JOB_ID, { timeout: 15000 });
    const card = page.locator('#jobList .job-card').first();
    const cardMeta = ((await card.locator('.job-meta').textContent()) || '').trim();
    const detailText = ((await page.locator('#jobDetail').innerText()) || '');
    const logText = ((await page.locator('#jobLogView').textContent()) || '');
    assert(cardMeta.includes('英语') && cardMeta.includes('覆盖'), `任务卡片元信息未显示英语/覆盖：${cardMeta}`);
    assert(detailText.includes('英语（en）'), '任务详情未显示轨道语言英语（en）');
    assert(detailText.includes('覆盖源视频') && detailText.includes('不可重试'), '任务详情未显示覆盖完成且不可重试提示');
    assert(logText.includes('[mock] 覆盖封装完成'), '任务日志未加载模拟完成日志');
    assert(await page.locator('#jobList [data-job-action="retry"]').count() === 0, '已完成覆盖任务不应出现列表重试按钮');
    assert(await page.locator('#jobDetail [data-detail-action="retry"]').count() === 0, '已完成覆盖任务不应出现详情重试按钮');
    assert(detailGets >= 1 && logGets >= 1, `详情/日志未通过拦截加载（详情 ${detailGets}，日志 ${logGets}）`);

    stage = '任务清空取消';
    assert(((await page.locator('#jobsClearLabel').textContent()) || '').trim() === '清空列表', '清空列表按钮不应附带数量');
    const clearButtonTitle = ((await page.locator('#jobsClearButton').getAttribute('title')) || '');
    for (const text of ['所有管理员', '未显示', '200', '等待', '运行', '源文件', '成品']) {
      assert(clearButtonTitle.includes(text), `清空列表按钮提示缺少作用范围：${text}`);
    }
    await page.locator('#jobsClearButton').click();
    await waitDialog(page, true);
    assert(((await page.locator('#confirmDialogTitle').textContent()) || '').trim() === '清空已结束任务', '清空确认弹窗标题不正确');
    assert(((await page.locator('#confirmDialogOk').textContent()) || '').trim() === '确认清空', '清空确认按钮不应附带数量');
    const clearBody = ((await page.locator('#confirmDialogBody').innerText()) || '');
    for (const text of ['所有管理员', '未显示', '200', '等待', '运行', '源文件', '成品']) {
      assert(clearBody.includes(text), `清空确认正文缺少作用范围提示：${text}`);
    }
    assert(!clearBody.includes('当前管理员账号'), '清空确认正文不应限定为当前管理员账号');
    await page.locator('#confirmDialogCancel').click();
    await waitDialog(page, false);
    await page.waitForTimeout(250);
    assert(clearPosts.length === 0, '取消清空后仍发出了 /api/jobs/clear 请求');
    assert(await page.locator('#jobList .job-card').count() === 1, '取消清空后任务列表不应变化');

    stage = '确认清空并检查重载空列表';
    await page.locator('#jobsClearButton').click();
    await waitDialog(page, true);
    assert(((await page.locator('#confirmDialogTitle').textContent()) || '').trim() === '清空已结束任务', '清空确认弹窗标题不正确');
    assert(((await page.locator('#confirmDialogOk').textContent()) || '').trim() === '确认清空', '清空确认按钮不应附带数量');
    await shot(page, shotDir, '03-jobs-clear-confirm.png', false);
    await page.locator('#confirmDialogOk').click();
    await waitDialog(page, false);
    await waitFor(() => clearPosts.length === 1, '确认清空后未捕获到 /api/jobs/clear 请求');
    assert(clearPosts[0] && clearPosts[0].confirm === true && Object.keys(clearPosts[0]).length === 1, `清空 payload 应仅为 {confirm:true}，实际 ${JSON.stringify(clearPosts[0])}`);
    await waitFor(() => jobsGetsAfterClear >= 1, '清空后未重新 GET /api/jobs');
    await page.waitForFunction(() => {
      const list = document.querySelector('#jobList');
      const button = document.querySelector('#jobsClearButton');
      return document.querySelectorAll('#jobList .job-card').length === 0
        && ((list?.querySelector('.job-empty h3')?.textContent) || '').trim() === '还没有任务'
        && ((document.querySelector('#jobsSummary')?.textContent) || '').trim() === '暂无任务'
        && !!button && button.disabled;
    }, null, { timeout: 10000 });
    assert(mockQueue.length === 0, '模拟任务队列清理后仍有任务');
    assert(jobsListGets >= 2, `任务列表 GET 次数不足（${jobsListGets}）`);
    assert(unexpected.length === 0, `捕获到未模拟/意外请求：${unexpected.join(', ')}`);
    assert(issues.length === 0, `页面错误：${issues.join('；')}`);
    console.log('验收通过：初始选项、pt-BR、覆盖确认与复位、不可重试、清空确认与空列表重载');
  } catch (error) {
    const message = String(error?.message || error).split('\n')[0];
    console.error(`失败（${stage}）：${message}`);
    if (issues.length) console.error(`页面问题：${issues.join('；')}`);
    process.exitCode = 1;
  } finally {
    if (context) await context.close().catch(() => {});
    if (browser) await browser.close().catch(() => {});
  }
}

main();
