#!/usr/bin/env node
'use strict';

/**
 * SupCraft 缓存升级本机回归测试。
 *
 * 用法：
 *   node cache-upgrade.cjs <本机服务入口URL> <legacy目录> <输出目录> <broken|fixed>
 *
 * 说明：
 * - 只启动 headless Microsoft Edge；不启动/管理任何服务。
 * - 在全新临时浏览器上下文中拦截同源旧资源 /app/supcraft/style.css 与
 *   /app/supcraft/app.js（忽略查询参数），返回 legacy 目录中的 0.8 旧资源。
 * - 其它请求（包括新的带哈希文件名）原样交给指定的本机服务。
 * - 通过同源本地包装页 iframe 打开入口，依次测 1644x880、390x844。
 */

const fs = require('node:fs');
const path = require('node:path');
const { chromium } = require('playwright');

const MODES = new Set(['broken', 'fixed']);
const VIEWPORTS = [
  { name: 'desktop', width: 1644, height: 880 },
  { name: 'mobile', width: 390, height: 844 },
];
const ICON_MIN_PX = 16;
const ICON_MAX_PX = 24;
const BROKEN_ICON_GT_PX = 100;
const HORIZONTAL_OVERFLOW_TOLERANCE_PX = 1;
const NAV_TIMEOUT_MS = 5000;
const SETTLE_MS = 600;

const USAGE = [
  '用法: node cache-upgrade.cjs <本机服务入口URL> <legacy目录> <输出目录> <broken|fixed>',
  '示例: node cache-upgrade.cjs http://127.0.0.1:8080/app/supcraft/ ./legacy ./out broken',
].join('\n');

const LEGACY_FILES = {
  style: {
    kind: 'css',
    file: 'style.css',
    contentType: 'text/css; charset=utf-8',
  },
  app: {
    kind: 'js',
    file: 'app.js',
    contentType: 'application/javascript; charset=utf-8',
  },
};

function addFailure(list, message) {
  if (!list.includes(message)) list.push(message);
}

function errorText(error) {
  const raw = error && error.message ? String(error.message) : String(error);
  return raw.split('\n').find((line) => line.trim()) || raw;
}

function escapeHtml(value) {
  return String(value).replace(/[&<>"']/g, (ch) => ({
    '&': '&amp;',
    '<': '&lt;',
    '>': '&gt;',
    '"': '&quot;',
    "'": '&#39;',
  }[ch]));
}

function parseArgs(argv) {
  if (argv.length !== 4) {
    throw new Error(`参数数量不正确（需要 4 个，实际 ${argv.length} 个）\n${USAGE}`);
  }
  const [entryArg, legacyArg, outputArg, mode] = argv;
  if (!MODES.has(mode)) {
    throw new Error(`mode 必须是 broken 或 fixed，实际为: ${mode}\n${USAGE}`);
  }

  let entry;
  try {
    entry = new URL(entryArg);
  } catch {
    throw new Error(`入口 URL 无法解析: ${entryArg}\n${USAGE}`);
  }
  if (entry.protocol !== 'http:' && entry.protocol !== 'https:') {
    throw new Error(`入口 URL 必须是 http(s): ${entryArg}`);
  }

  const legacyDir = path.resolve(legacyArg);
  const outputDir = path.resolve(outputArg);

  return { entry, legacyDir, outputDir, mode };
}

function loadLegacyAssets(legacyDir) {
  const assets = {};
  for (const [key, meta] of Object.entries(LEGACY_FILES)) {
    const filePath = path.resolve(legacyDir, meta.file);
    let stat;
    try {
      stat = fs.statSync(filePath);
    } catch (error) {
      throw new Error(`无法读取 legacy 资源 ${filePath}: ${errorText(error)}`);
    }
    if (!stat.isFile()) throw new Error(`legacy 资源不是文件: ${filePath}`);
    const body = fs.readFileSync(filePath);
    if (!body.length) throw new Error(`legacy 资源为空: ${filePath}`);
    assets[key] = { ...meta, filePath, body };
  }
  return assets;
}

function buildLegacyRouteTable(entry, assets) {
  const table = new Map([
    ['/app/supcraft/style.css', assets.style],
    ['/app/supcraft/app.js', assets.app],
  ]);

  // 兼容入口直接挂在站点根路径（无 /app/supcraft 前缀）的本机测试方式；
  // /app/supcraft 入口下不会额外拦截根路径资源。
  if (entry.pathname === '/' || entry.pathname === '' || entry.pathname === '/index.html') {
    table.set('/style.css', assets.style);
    table.set('/app.js', assets.app);
  }
  return table;
}

function buildWrapperHtml(entryHref) {
  return `<!doctype html>
<html lang="zh-CN">
<head>
  <meta charset="utf-8">
  <meta name="viewport" content="width=device-width, initial-scale=1">
  <title>SupCraft cache-upgrade probe wrapper</title>
  <style>
    html, body { margin: 0; padding: 0; width: 100%; height: 100%; overflow: hidden; background: #fff; }
    #app { display: block; width: 100vw; height: 100vh; border: 0; }
  </style>
</head>
<body>
  <iframe id="app" name="app" title="SupCraft test target" src="${escapeHtml(entryHref)}"></iframe>
</body>
</html>`;
}

async function collectMetrics(frame) {
  const metrics = await frame.evaluate(() => {
    const round = (n) => Math.round(n * 1000) / 1000;

    const isVisible = (el) => {
      if (!el) return false;
      const cs = window.getComputedStyle(el);
      if (cs.display === 'none' || cs.visibility === 'hidden' || cs.visibility === 'collapse') return false;
      const rect = el.getBoundingClientRect();
      return rect.width > 0 && rect.height > 0;
    };

    const boxOf = (el) => {
      if (!el) return null;
      const rect = el.getBoundingClientRect();
      const cs = window.getComputedStyle(el);
      const box = {
        left: round(rect.left),
        top: round(rect.top),
        right: round(rect.right),
        bottom: round(rect.bottom),
        width: round(rect.width),
        height: round(rect.height),
        display: cs.display,
        visibility: cs.visibility,
        position: cs.position,
        visible: isVisible(el),
      };
      if (cs.display.includes('grid')) {
        const cols = cs.gridTemplateColumns && cs.gridTemplateColumns !== 'none'
          ? cs.gridTemplateColumns.split(/\s+/).filter(Boolean)
          : [];
        box.gridTemplateColumns = cs.gridTemplateColumns;
        box.gridColumnCount = cols.length || null;
      }
      return box;
    };

    const iconOf = (selector) => {
      const el = document.querySelector(selector);
      const box = boxOf(el);
      if (!box) return null;
      const cs = window.getComputedStyle(el);
      box.computedWidth = cs.width;
      box.computedHeight = cs.height;
      return box;
    };

    const root = document.documentElement;
    const body = document.body;
    const innerWidth = window.innerWidth;
    const innerHeight = window.innerHeight;
    const docClientWidth = root.clientWidth;
    const docScrollWidth = root.scrollWidth;
    const bodyClientWidth = body ? body.clientWidth : 0;
    const bodyScrollWidth = body ? body.scrollWidth : 0;
    const viewWorkbench = document.getElementById('view-workbench');
    const viewJobs = document.getElementById('view-jobs');
    const navWorkbenchEl = document.getElementById('navWorkbench');
    const navJobsEl = document.getElementById('navJobs');

    return {
      title: document.title,
      readyState: document.readyState,
      viewport: {
        width: innerWidth,
        height: innerHeight,
        devicePixelRatio: window.devicePixelRatio,
        screenWidth: window.screen ? window.screen.width : null,
        screenHeight: window.screen ? window.screen.height : null,
      },
      overflow: {
        docClientWidth,
        docScrollWidth,
        bodyClientWidth,
        bodyScrollWidth,
        horizontalOverflowPx: Math.max(0, docScrollWidth - docClientWidth, bodyScrollWidth - docClientWidth),
        verticalOverflowPx: Math.max(0, root.scrollHeight - root.clientHeight),
      },
      icons: {
        navWorkbench: iconOf('#navWorkbench .icon'),
        navJobs: iconOf('#navJobs .icon'),
      },
      nav: {
        navWorkbench: boxOf(navWorkbenchEl),
        navJobs: boxOf(navJobsEl),
        navWorkbenchAriaCurrent: navWorkbenchEl ? navWorkbenchEl.getAttribute('aria-current') : null,
        navJobsAriaCurrent: navJobsEl ? navJobsEl.getAttribute('aria-current') : null,
      },
      views: {
        workbenchVisible: isVisible(viewWorkbench),
        jobsVisible: isVisible(viewJobs),
        workbenchHiddenAttr: viewWorkbench ? viewWorkbench.hasAttribute('hidden') : null,
        jobsHiddenAttr: viewJobs ? viewJobs.hasAttribute('hidden') : null,
      },
      layout: {
        workbench: boxOf(document.querySelector('.workbench')),
        filesPanel: boxOf(document.querySelector('.files-panel')),
        settingsPanel: boxOf(document.querySelector('.settings-panel')),
        jobsLayout: boxOf(document.querySelector('.jobs-layout')),
        jobsPanel: boxOf(document.querySelector('.jobs-panel')),
        detailPanel: boxOf(document.querySelector('.detail-panel')),
      },
    };
  });
  metrics.url = frame.url();
  return metrics;
}

function checkOldAssets(oldRequests, mode, failures) {
  const css = oldRequests.filter((request) => request.kind === 'css');
  const js = oldRequests.filter((request) => request.kind === 'js');
  if (mode === 'broken') {
    if (!css.length) {
      addFailure(failures, '未观察到旧 CSS 请求（应命中 /app/supcraft/style.css，忽略查询参数）');
    }
    return;
  }
  if (css.length) {
    addFailure(failures, `fixed 模式仍访问了旧 CSS：${[...new Set(css.map((r) => r.url))].join(', ')}`);
  }
  if (js.length) {
    addFailure(failures, `fixed 模式仍访问了旧 JS：${[...new Set(js.map((r) => r.url))].join(', ')}`);
  }
}

function checkIconSize(metrics, stage, mode, failures) {
  const icons = metrics.icons || {};
  if (mode === 'broken') {
    const icon = icons.navWorkbench;
    if (!icon || !icon.visible) {
      addFailure(failures, `${stage}：未找到可见的 #navWorkbench .icon`);
    } else if (!(icon.width > BROKEN_ICON_GT_PX)) {
      addFailure(
        failures,
        `${stage}：broken 模式预期 #navWorkbench .icon 实际宽度 > ${BROKEN_ICON_GT_PX}px，实测 ${icon.width}px`,
      );
    }
    return;
  }

  for (const [label, key] of [['#navWorkbench .icon', 'navWorkbench'], ['#navJobs .icon', 'navJobs']]) {
    const icon = icons[key];
    if (!icon || !icon.visible) {
      addFailure(failures, `${stage}：未找到可见的 ${label}`);
      continue;
    }
    const inRange = (v) => v >= ICON_MIN_PX - 0.01 && v <= ICON_MAX_PX + 0.01;
    if (!inRange(icon.width) || !inRange(icon.height)) {
      addFailure(
        failures,
        `${stage}：预期 ${label} 为 ${ICON_MIN_PX}-${ICON_MAX_PX}px，实测宽高 ${icon.width}x${icon.height}px`,
      );
    }
  }
}

function checkViewState(metrics, expected, stage, failures) {
  if (!metrics || !metrics.views) {
    addFailure(failures, `${stage}：无法读取视图状态`);
    return;
  }
  const actual = metrics.views;
  if (actual.workbenchVisible !== expected.workbench) {
    addFailure(
      failures,
      `${stage}：预期 #view-workbench ${expected.workbench ? '可见' : '隐藏'}，实测${actual.workbenchVisible ? '可见' : '隐藏'}`,
    );
  }
  if (actual.jobsVisible !== expected.jobs) {
    addFailure(
      failures,
      `${stage}：预期 #view-jobs ${expected.jobs ? '可见' : '隐藏'}，实测${actual.jobsVisible ? '可见' : '隐藏'}`,
    );
  }
}

function checkNoHorizontalOverflow(metrics, stage, failures) {
  const overflow = metrics.overflow || {};
  if (overflow.horizontalOverflowPx > HORIZONTAL_OVERFLOW_TOLERANCE_PX) {
    addFailure(
      failures,
      `${stage}：出现横向溢出 ${overflow.horizontalOverflowPx}px（documentElement scrollWidth=${overflow.docScrollWidth}, clientWidth=${overflow.docClientWidth}；body scrollWidth=${overflow.bodyScrollWidth}）`,
    );
  }
}

function checkNavGeometry(metrics, stage, failures) {
  const vw = metrics.viewport.width;
  const vh = metrics.viewport.height;
  const wb = metrics.nav && metrics.nav.navWorkbench;
  const jobs = metrics.nav && metrics.nav.navJobs;

  for (const [label, box] of [['#navWorkbench', wb], ['#navJobs', jobs]]) {
    if (!box || !box.visible) {
      addFailure(failures, `${stage}：${label} 不可见`);
      continue;
    }
    if (box.left < -1 || box.right > vw + 1 || box.top < -1 || box.bottom > vh + 1) {
      addFailure(
        failures,
        `${stage}：${label} 超出视口 (${box.left},${box.top})-(${box.right},${box.bottom})，视口 ${vw}x${vh}`,
      );
    }
  }

  if (wb && jobs && wb.visible && jobs.visible) {
    const overlapX = Math.min(wb.right, jobs.right) - Math.max(wb.left, jobs.left);
    const overlapY = Math.min(wb.bottom, jobs.bottom) - Math.max(wb.top, jobs.top);
    if (overlapX > 1 && overlapY > 1) {
      addFailure(failures, `${stage}：#navWorkbench 与 #navJobs 发生重叠`);
    }
  }

  const icon = metrics.icons && metrics.icons.navWorkbench;
  if (icon && icon.visible && wb && wb.visible) {
    if (icon.left < wb.left - 1 || icon.right > wb.right + 1 || icon.top < wb.top - 1 || icon.bottom > wb.bottom + 1) {
      addFailure(failures, `${stage}：#navWorkbench .icon 超出 #navWorkbench 边界`);
    }
  }
}

function checkWorkbenchLayout(metrics, vp, stage, failures) {
  const vw = metrics.viewport.width;
  const wb = metrics.layout && metrics.layout.workbench;
  if (wb) {
    if (!wb.visible) {
      addFailure(failures, `${stage}：.workbench 不可见`);
    } else {
      if (wb.left < -1 || wb.right > vw + 1) {
        addFailure(failures, `${stage}：.workbench 横向超出视口 (${wb.left}-${wb.right})`);
      }
      if (wb.gridColumnCount != null) {
        const expectedCols = vp.width > 760 ? 2 : 1;
        if (wb.gridColumnCount !== expectedCols) {
          addFailure(
            failures,
            `${stage}：.workbench 应为 ${expectedCols} 列，实测 ${wb.gridColumnCount} 列（${wb.gridTemplateColumns}）`,
          );
        }
      }
    }
  }

  const files = metrics.layout && metrics.layout.filesPanel;
  const settings = metrics.layout && metrics.layout.settingsPanel;
  if (files && settings && files.visible && settings.visible) {
    if (files.left < -1 || files.right > vw + 1) {
      addFailure(failures, `${stage}：.files-panel 横向超出视口 (${files.left}-${files.right})`);
    }
    if (settings.left < -1 || settings.right > vw + 1) {
      addFailure(failures, `${stage}：.settings-panel 横向超出视口 (${settings.left}-${settings.right})`);
    }
    if (vp.width > 760) {
      if (settings.left + 1 < files.right) {
        addFailure(failures, `${stage}：桌面布局下 .settings-panel 未位于 .files-panel 右侧（可能未保持双栏）`);
      }
    } else if (settings.top + 1 < files.bottom) {
      addFailure(failures, `${stage}：窄屏布局下 .settings-panel 未堆叠在 .files-panel 下方`);
    }
  }
}

function checkJobsLayout(metrics, vp, stage, failures) {
  const vw = metrics.viewport.width;
  const layout = metrics.layout && metrics.layout.jobsLayout;
  if (!layout) return;
  if (!layout.visible) {
    addFailure(failures, `${stage}：.jobs-layout 不可见`);
    return;
  }
  if (layout.left < -1 || layout.right > vw + 1) {
    addFailure(failures, `${stage}：.jobs-layout 横向超出视口 (${layout.left}-${layout.right})`);
  }
  if (layout.gridColumnCount != null) {
    const expectedCols = vp.width > 760 ? 2 : 1;
    if (layout.gridColumnCount !== expectedCols) {
      addFailure(
        failures,
        `${stage}：.jobs-layout 应为 ${expectedCols} 列，实测 ${layout.gridColumnCount} 列（${layout.gridTemplateColumns}）`,
      );
    }
  }
}

async function waitForViewState(frame, expected, timeout = NAV_TIMEOUT_MS) {
  await frame.waitForFunction(({ workbench, jobs }) => {
    const visible = (id) => {
      const el = document.getElementById(id);
      if (!el) return false;
      const cs = window.getComputedStyle(el);
      if (cs.display === 'none' || cs.visibility === 'hidden' || cs.visibility === 'collapse') return false;
      const rect = el.getBoundingClientRect();
      return rect.width > 0 && rect.height > 0;
    };
    return visible('view-workbench') === workbench && visible('view-jobs') === jobs;
  }, { workbench: expected.workbench, jobs: expected.jobs }, { timeout, polling: 100 });
}

async function clickNavAndWait(frame, selector, expected, label, failures) {
  try {
    await frame.locator(selector).click({ timeout: NAV_TIMEOUT_MS });
    await waitForViewState(frame, expected, NAV_TIMEOUT_MS);
    return true;
  } catch (error) {
    addFailure(failures, `${label}失败：${errorText(error)}`);
    return false;
  }
}

async function takeScreenshot(page, filePath, screenshots, failures, label) {
  try {
    await page.screenshot({
      path: filePath,
      fullPage: false,
      animations: 'disabled',
      caret: 'hide',
      timeout: 15000,
    });
    screenshots.push(filePath);
  } catch (error) {
    addFailure(failures, `${label}截图失败：${errorText(error)}`);
  }
}

async function runViewport(browser, config) {
  const { entry, outputDir, mode, vp, legacyRouteTable } = config;
  const failures = [];
  const screenshots = [];
  const oldAssetRequests = [];
  const assetRequests = [];
  const pageErrors = [];
  const consoleErrors = [];
  const metricsByStage = { initial: null, afterJobs: null, afterWorkbench: null };

  const nonce = `${process.pid}-${Date.now()}-${Math.random().toString(36).slice(2, 8)}`;
  const wrapperPath = `/__supcraft_cache_upgrade_probe__/${nonce}.html`;
  const wrapperUrl = new URL(wrapperPath, entry.origin).href;
  const wrapperHtml = buildWrapperHtml(entry.href);

  let context = null;
  let page = null;
  let frame = null;
  let pageUrlFinal = null;
  let frameUrlFinal = null;

  try {
    context = await browser.newContext({
      viewport: { width: vp.width, height: vp.height },
      screen: { width: vp.width, height: vp.height },
      deviceScaleFactor: 1,
      isMobile: false,
      hasTouch: false,
      colorScheme: 'light',
      locale: 'zh-CN',
      ignoreHTTPSErrors: true,
      serviceWorkers: 'block',
    });
    page = await context.newPage();
    page.setDefaultTimeout(NAV_TIMEOUT_MS);
    page.setDefaultNavigationTimeout(30000);

    page.on('pageerror', (error) => {
      if (pageErrors.length < 20) pageErrors.push(errorText(error));
    });
    page.on('console', (message) => {
      if (message.type() === 'error' && consoleErrors.length < 20) {
        consoleErrors.push(message.text());
      }
    });

    await context.route('**/*', async (route) => {
      const request = route.request();
      let url;
      try {
        url = new URL(request.url());
      } catch {
        await route.continue();
        return;
      }

      // 同源本地包装页：只由拦截层提供，不访问服务的该路径。
      if (url.origin === entry.origin && url.pathname === wrapperPath) {
        await route.fulfill({
          status: 200,
          headers: {
            'content-type': 'text/html; charset=utf-8',
            'cache-control': 'no-store',
            'x-cache-upgrade-wrapper': '1',
          },
          body: wrapperHtml,
        });
        return;
      }

      const legacyAsset = url.origin === entry.origin ? legacyRouteTable.get(url.pathname) : null;
      if (legacyAsset) {
        const record = {
          url: request.url(),
          pathname: url.pathname,
          query: url.search,
          kind: legacyAsset.kind,
          method: request.method(),
          resourceType: request.resourceType(),
          legacyFile: legacyAsset.file,
          fulfilledStatus: 200,
          at: new Date().toISOString(),
        };
        try {
          record.frameUrl = request.frame().url();
        } catch {
          record.frameUrl = null;
        }
        oldAssetRequests.push(record);
        await route.fulfill({
          status: 200,
          headers: {
            'content-type': legacyAsset.contentType,
            'cache-control': 'public, max-age=31536000, immutable',
            'x-cache-probe': 'legacy-0.8',
          },
          body: legacyAsset.body,
        });
        return;
      }

      const resourceType = request.resourceType();
      if (resourceType === 'stylesheet' || resourceType === 'script') {
        assetRequests.push({
          url: request.url(),
          resourceType,
          handledBy: 'service',
        });
      }
      await route.continue();
    });

    // 打开同源包装页；父页 load 会等待 iframe 内文档和静态资源加载完成。
    await page.goto(wrapperUrl, { waitUntil: 'load', timeout: 30000 });
    const iframeElement = await page.waitForSelector('#app', { state: 'attached', timeout: 10000 });
    frame = await iframeElement.contentFrame();
    if (!frame) throw new Error('无法获取同源包装页中的 #app iframe');
    await frame.waitForLoadState('load', { timeout: 30000 });
    await Promise.all([
      frame.waitForSelector('#navWorkbench', { state: 'attached', timeout: 15000 }),
      frame.waitForSelector('#navJobs', { state: 'attached', timeout: 15000 }),
      frame.waitForSelector('#navWorkbench .icon', { state: 'attached', timeout: 15000 }),
    ]);
    await page.waitForTimeout(SETTLE_MS);

    const initial = await collectMetrics(frame);
    metricsByStage.initial = initial;
    checkOldAssets(oldAssetRequests, mode, failures);

    if (mode === 'broken') {
      checkIconSize(initial, '初始工作台', 'broken', failures);
      const shot = path.join(outputDir, `broken-${vp.width}x${vp.height}.png`);
      await takeScreenshot(page, shot, screenshots, failures, 'broken 模式');
    } else {
      checkIconSize(initial, '初始工作台', 'fixed', failures);
      checkViewState(initial, { workbench: true, jobs: false }, '初始工作台', failures);
      checkNoHorizontalOverflow(initial, '初始工作台', failures);
      checkNavGeometry(initial, '初始工作台', failures);
      checkWorkbenchLayout(initial, vp, '初始工作台', failures);

      const workbenchShot = path.join(outputDir, `fixed-${vp.width}x${vp.height}-workbench.png`);
      await takeScreenshot(page, workbenchShot, screenshots, failures, 'fixed 初始工作台');

      await clickNavAndWait(
        frame,
        '#navJobs',
        { workbench: false, jobs: true },
        '点击 #navJobs 切换任务队列',
        failures,
      );
      await page.waitForTimeout(150);
      const afterJobs = await collectMetrics(frame);
      metricsByStage.afterJobs = afterJobs;
      checkOldAssets(oldAssetRequests, mode, failures);
      checkViewState(afterJobs, { workbench: false, jobs: true }, '点击 #navJobs 后', failures);
      checkNoHorizontalOverflow(afterJobs, '点击 #navJobs 后', failures);
      checkNavGeometry(afterJobs, '点击 #navJobs 后', failures);
      checkJobsLayout(afterJobs, vp, '点击 #navJobs 后', failures);

      const jobsShot = path.join(outputDir, `fixed-${vp.width}x${vp.height}-jobs.png`);
      await takeScreenshot(page, jobsShot, screenshots, failures, 'fixed 任务队列');

      await clickNavAndWait(
        frame,
        '#navWorkbench',
        { workbench: true, jobs: false },
        '点击 #navWorkbench 切回工作台',
        failures,
      );
      await page.waitForTimeout(150);
      const afterWorkbench = await collectMetrics(frame);
      metricsByStage.afterWorkbench = afterWorkbench;
      checkOldAssets(oldAssetRequests, mode, failures);
      checkViewState(afterWorkbench, { workbench: true, jobs: false }, '点击 #navWorkbench 后', failures);
      checkNoHorizontalOverflow(afterWorkbench, '点击 #navWorkbench 后', failures);
      checkNavGeometry(afterWorkbench, '点击 #navWorkbench 后', failures);
      checkWorkbenchLayout(afterWorkbench, vp, '点击 #navWorkbench 后', failures);
      checkIconSize(afterWorkbench, '切回工作台后', 'fixed', failures);

      const backShot = path.join(outputDir, `fixed-${vp.width}x${vp.height}-back-workbench.png`);
      await takeScreenshot(page, backShot, screenshots, failures, 'fixed 切回工作台');

      // 截图后再次确认，防止交互/延迟加载期间又触发旧资源。
      checkOldAssets(oldAssetRequests, mode, failures);
    }
  } catch (error) {
    addFailure(failures, `执行中断：${errorText(error)}`);
    if (page && !page.isClosed()) {
      const failureShot = path.join(outputDir, `failure-${mode}-${vp.width}x${vp.height}.png`);
      try {
        await page.screenshot({
          path: failureShot,
          fullPage: false,
          animations: 'disabled',
          timeout: 10000,
        });
        screenshots.push(failureShot);
      } catch {
        // 失败现场截图不是必需，忽略二次截图失败。
      }
    }
  } finally {
    try {
      if (page && !page.isClosed()) pageUrlFinal = page.url();
    } catch {
      pageUrlFinal = null;
    }
    try {
      if (frame) frameUrlFinal = frame.url();
    } catch {
      frameUrlFinal = null;
    }
    if (context) {
      await context.close().catch(() => {});
    }
  }

  return {
    mode,
    viewport: { name: vp.name, width: vp.width, height: vp.height },
    entryUrl: entry.href,
    wrapperUrl,
    pageUrl: pageUrlFinal,
    frameUrl: frameUrlFinal,
    legacyInterceptPaths: [...legacyRouteTable.keys()],
    oldCssRequested: oldAssetRequests.some((request) => request.kind === 'css'),
    oldJsRequested: oldAssetRequests.some((request) => request.kind === 'js'),
    oldAssetRequests,
    assetRequests,
    metrics: metricsByStage,
    screenshots,
    pageErrors,
    consoleErrors,
    failures: [...new Set(failures)],
  };
}

async function main() {
  const { entry, legacyDir, outputDir, mode } = parseArgs(process.argv.slice(2));
  const legacyAssets = loadLegacyAssets(legacyDir);
  const legacyRouteTable = buildLegacyRouteTable(entry, legacyAssets);

  fs.mkdirSync(outputDir, { recursive: true });
  if (!fs.statSync(outputDir).isDirectory()) {
    throw new Error(`输出目录不是目录: ${outputDir}`);
  }

  console.log('=== SupCraft 缓存升级回归测试 ===');
  console.log(`入口 URL: ${entry.href}`);
  console.log(`legacy 目录: ${legacyDir}`);
  console.log(`旧资源拦截路径: ${[...legacyRouteTable.keys()].join(', ')}`);
  console.log(`输出目录: ${outputDir}`);
  console.log(`模式: ${mode}`);

  const allFailures = [];
  const viewportResults = [];
  let browser = null;

  try {
    browser = await chromium.launch({ channel: 'msedge', headless: true });
    console.log(`浏览器: Playwright Chromium channel=msedge (headless), version=${browser.version()}`);

    for (const vp of VIEWPORTS) {
      let result;
      try {
        result = await runViewport(browser, { entry, outputDir, mode, vp, legacyRouteTable });
      } catch (error) {
        result = {
          mode,
          viewport: { name: vp.name, width: vp.width, height: vp.height },
          entryUrl: entry.href,
          oldCssRequested: false,
          oldJsRequested: false,
          oldAssetRequests: [],
          assetRequests: [],
          metrics: { initial: null, afterJobs: null, afterWorkbench: null },
          screenshots: [],
          pageErrors: [],
          consoleErrors: [],
          failures: [`执行中断：${errorText(error)}`],
        };
      }
      viewportResults.push(result);
      for (const failure of result.failures) {
        allFailures.push(`[${vp.width}x${vp.height}] ${failure}`);
      }
      console.log(`\n--- ${vp.width}x${vp.height} (${vp.name}) 实测指标 ---`);
      console.log(JSON.stringify(result, null, 2));
    }
  } finally {
    if (browser) {
      await browser.close().catch(() => {});
    }
  }

  const oldCssRequests = viewportResults.flatMap((result) =>
    (result.oldAssetRequests || []).filter((request) => request.kind === 'css').map((request) => request.url));
  const oldJsRequests = viewportResults.flatMap((result) =>
    (result.oldAssetRequests || []).filter((request) => request.kind === 'js').map((request) => request.url));
  const uniqueFailures = [...new Set(allFailures)];
  const summary = {
    result: uniqueFailures.length ? 'FAIL' : 'PASS',
    mode,
    entryUrl: entry.href,
    legacyDir,
    outputDir,
    viewports: VIEWPORTS.map((vp) => `${vp.width}x${vp.height}`),
    oldCssRequestCountAcrossViewports: oldCssRequests.length,
    oldJsRequestCountAcrossViewports: oldJsRequests.length,
    oldCssRequests: [...new Set(oldCssRequests)],
    oldJsRequests: [...new Set(oldJsRequests)],
    screenshots: viewportResults.flatMap((result) => result.screenshots || []),
    failures: uniqueFailures,
  };

  console.log('\n=== 总结 ===');
  console.log(JSON.stringify(summary, null, 2));

  if (uniqueFailures.length) {
    console.error(`\nFAIL：共 ${uniqueFailures.length} 项检查失败`);
    for (const failure of uniqueFailures) console.error(` - ${failure}`);
    process.exitCode = 1;
  } else {
    console.log('\nPASS：全部检查通过');
    process.exitCode = 0;
  }
}

main().catch((error) => {
  console.error(`\nFATAL：${error && error.stack ? error.stack : error}`);
  process.exitCode = 1;
});
