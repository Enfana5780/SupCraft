'use strict';

/* ─────────────────────────────────────────────────────────────
 * SupCraft · fnOS web UI
 * 无构建步骤的原生脚本；接口前缀随当前部署路径（支持 /app/supcraft 网关前缀）。
 * ───────────────────────────────────────────────────────────── */

const APP_BASE = (() => {
  try { return new URL('./', document.baseURI).pathname.replace(/\/+$/, ''); }
  catch { return location.pathname.replace(/\/[^/]*$/, '').replace(/\/+$/, ''); }
})();
const API = APP_BASE + '/api';
const CALLBACK_PATH = (() => {
  try { return new URL('callback.html', document.baseURI).pathname; }
  catch { return APP_BASE + '/callback.html'; }
})();

const KEYS = {
  prefs: 'supcraft.prefs.v2',
  theme: 'supcraft.theme',
  auth: 'supcraft.auth.pending'
};
const AUTH_MAX_AGE = 10 * 60 * 1000;
const POLL_MS = 1800;
const PREVIEW_PAGE_SIZE = 20;
const PREVIEW_MAX_BYTES = 512 * 1024 * 1024;
const MATCH_TYPES = ['exact', 'keyword', 'ambiguous', 'none'];
const MATCH_LABELS = { exact: '精确匹配', keyword: '关键词匹配', ambiguous: '待确认', none: '无匹配' };
const MUX_SUBDIR = '已封装';
const MUX_CUSTOM_LANGUAGE = '__custom__';
const MUX_LANGUAGES = [
  ['zh-Hans', '简体中文'],
  ['zh-Hant', '繁體中文'],
  ['zh', '中文'],
  ['yue', '粤语'],
  ['en', '英语'],
  ['ja', '日语'],
  ['ko', '韩语'],
  ['fr', '法语'],
  ['de', '德语'],
  ['es', '西班牙语'],
  ['it', '意大利语'],
  ['ru', '俄语'],
  ['pt', '葡萄牙语'],
  ['th', '泰语'],
  ['ar', '阿拉伯语'],
  ['und', '未指定']
];
const MUX_LANGUAGE_MAP = new Map(MUX_LANGUAGES);

const FORMATS = ['sup', 'bdn', 'both'];
const RESOLUTIONS = [720, 1080, 1440, 2160];
const FRAME_RATES = [23.976, 24, 25, 29.97, 50, 59.94];
const JOB_FILTERS = [
  { id: 'all', label: '全部', test: () => true },
  { id: 'active', label: '进行中', test: (job) => isActiveStatus(job.status) },
  { id: 'completed', label: '已完成', test: (job) => job.status === 'completed' },
  { id: 'failed', label: '失败', test: (job) => job.status === 'failed' },
  { id: 'canceled', label: '已取消', test: (job) => job.status === 'canceled' }
];
const STATUS_LABELS = { queued: '排队中', running: '转换中', completed: '已完成', failed: '失败', canceled: '已取消' };
const STATUS_CLASSES = ['queued', 'running', 'completed', 'failed', 'canceled'];

const EMPTY_ILLUSTRATION = `
<svg viewBox="0 0 240 148" role="img" aria-label="字幕文件插画" xmlns="http://www.w3.org/2000/svg">
  <ellipse cx="120" cy="132" rx="84" ry="9" fill="var(--art-bg)" opacity=".75"/>
  <g transform="rotate(-7 100 72)">
    <rect x="62" y="22" width="78" height="94" rx="10" fill="var(--art-soft)"/>
  </g>
  <path d="M26 104c0-5 4-9 9-9h22l7 8h21c5 0 9 4 9 9v12c0 5-4 9-9 9H35c-5 0-9-4-9-9Z" fill="var(--art-soft)" opacity=".9"/>
  <g transform="rotate(2 140 70)">
    <rect x="97" y="15" width="88" height="105" rx="11" fill="var(--art-paper)" stroke="var(--art-ink)" stroke-width="2.2"/>
    <path d="M161 15.5v17.8a6 6 0 0 0 6 6h17.4" fill="var(--art-soft)" stroke="var(--art-ink)" stroke-width="2.2" stroke-linejoin="round"/>
    <rect x="111" y="33" width="40" height="17" rx="6" fill="var(--art-blue)"/>
    <text x="131" y="45.6" text-anchor="middle" font-size="10.5" font-weight="700" font-family="ui-monospace, Menlo, Consolas, monospace" fill="#ffffff" letter-spacing=".5">ASS</text>
    <rect x="111" y="61" width="60" height="30" rx="6" fill="none" stroke="var(--art-ink)" stroke-width="1.7" stroke-dasharray="4 4" opacity=".5"/>
    <rect x="119" y="69" width="35" height="5" rx="2.5" fill="var(--art-ink)" opacity=".85"/>
    <rect x="119" y="79" width="22" height="5" rx="2.5" fill="var(--art-ink)" opacity=".42"/>
    <line x1="111" y1="104" x2="171" y2="104" stroke="var(--art-ink)" stroke-width="2" stroke-linecap="round" opacity=".32"/>
    <rect x="125" y="100" width="23" height="8" rx="4" fill="var(--art-blue)"/>
    <circle cx="128" cy="104" r="2.1" fill="var(--art-paper)"/>
  </g>
  <g fill="var(--art-cyan)">
    <path d="M199 24c1.5 9 4.2 11.7 13.2 13.2-9 1.5-11.7 4.2-13.2 13.2-1.5-9-4.2-11.7-13.2-13.2 9-1.5 11.7-4.2 13.2-13.2Z"/>
    <path d="M50 42c.9 5.4 2.5 7 7.9 7.9-5.4.9-7 2.5-7.9 7.9-.9-5.4-2.5-7-7.9-7.9 5.4-.9 7-2.5 7.9-7.9Z" opacity=".7"/>
  </g>
  <circle cx="33" cy="82" r="4" fill="none" stroke="var(--art-blue)" stroke-width="2" opacity=".6"/>
  <circle cx="208" cy="80" r="2.6" fill="var(--art-blue)" opacity=".5"/>
  <path d="M74 129c12 3 24 3 36 0" fill="none" stroke="var(--art-ink)" stroke-width="1.6" stroke-linecap="round" opacity=".2" stroke-dasharray="2 5"/>
</svg>`;

const $ = (id) => document.getElementById(id);

class ApiError extends Error {
  constructor(message, code, field, status) {
    super(message);
    this.name = 'ApiError';
    this.code = code || '';
    this.field = field || null;
    this.status = status || 0;
  }
}

const state = {
  view: 'workbench',
  connection: 'connecting',
  connectionError: null,
  lastChecked: null,
  health: null,
  development: false,
  roots: [],
  builtinFontAvailable: true,
  builtinFontDirectory: '',
  settings: { sourceDirectories: [], outputDirectory: '', fontDirectory: '', useBuiltinFallback: true },
  prefs: null,
  themeMode: 'auto',
  noticeSource: null,
  noticeKind: 'warn',

  files: [],
  filesLoaded: false,
  filesError: null,
  selected: new Set(),
  scanning: false,
  scanQueued: null,
  search: '',
  fileFilter: 'all',

  submitting: false,
  jobs: [],
  jobsLoaded: false,
  jobsError: null,
  jobsEpoch: 0,
  jobsClearing: false,
  jobStatuses: {},
  selectedJobId: null,
  detailJob: null,
  detailSignature: '',
  jobActionBusy: new Set(),
  runFocusId: null,

  log: { jobId: null, text: '', error: null, loadedAt: 0 },
  logLoadingId: null,
  logPendingId: null,
  logAutoScroll: true,
  logScrollTop: 0,

  analysis: { status: 'idle', signature: '', result: null, keys: new Set(), error: null, at: 0 },
  analysisSeq: 0,
  replacements: new Map(),
  fontMissingOnly: false,

  dir: { kind: null, current: null, entries: [], loading: false, error: null, seq: 0, authBusy: false, message: null, messageKind: null },
  authApplying: false,
  pendingCheckAt: 0,
  sdk: undefined,
  sdkPromise: null,
  workspaceLoaded: false,
  workspacePromise: null,

  pollTimer: null,
  elapsedTimer: null,
  jobsFetching: null,

  preview: {
    directory: '',
    followOutput: true,
    files: [],
    loaded: false,
    loading: false,
    error: null,
    listSeq: 0,
    listAbort: null,
    search: '',
    selectedPath: null,
    page: 1,
    doc: { seq: 0, path: '', status: 'idle', error: null, rows: [], videoWidth: 0, videoHeight: 0 },
    worker: null,
    abort: null,
    images: new Map(),
    needed: new Set(),
    lightbox: null
  },

  mux: {
    videoDirectory: '',
    subtitleDirectory: '',
    outputParent: '',
    language: 'zh-Hans',
    customLanguage: '',
    languageError: '',
    overwriteOriginal: false,
    videoTouched: false,
    supTouched: false,
    outTouched: false,
    scanning: false,
    scanned: false,
    scanSeq: 0,
    scanError: null,
    lastAutoKey: '',
    rows: [],
    subtitles: [],
    filter: 'all',
    submitting: false,
    submitError: '',
    submitMessage: null
  }
};

let settingsSaveChain = Promise.resolve();
let reanalysisTimer = null;
let hostTheme = null;
let systemDark = null;
let confirmDialogResolve = null;

/* ── Small utilities ─────────────────────────────────────── */

const esc = (value) => String(value ?? '').replace(/[&<>"']/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
const clampPct = (value) => Math.max(0, Math.min(100, Math.round(Number(value) || 0)));
const icon = (name, extra = '') => `<svg class="icon${extra ? ' ' + extra : ''}" aria-hidden="true"><use href="#i-${name}"></use></svg>`;
const fontKey = (name) => String(name ?? '').trim().toLowerCase();
const isActiveStatus = (status) => status === 'queued' || status === 'running';

function normalizeMuxLanguageCode(raw) {
  const value = String(raw ?? '').trim();
  if (!value || /\s/.test(value)) return '';
  try {
    if (typeof Intl.getCanonicalLocales !== 'function') return '';
    const list = Intl.getCanonicalLocales(value);
    if (!Array.isArray(list) || list.length !== 1) return '';
    const canonical = list[0];
    return /^[A-Za-z]{2,3}(?:-[A-Za-z0-9]{1,8})*$/.test(canonical) ? canonical : '';
  } catch { return ''; }
}
function jobMuxLanguage(job) {
  const raw = typeof job?.muxLanguage === 'string' ? job.muxLanguage.trim() : '';
  return raw || 'zh-Hans';
}
function isOverwriteMuxJob(job) {
  return jobKind(job) === 'mux' && job?.overwriteOriginal === true;
}
function muxLanguageName(code) {
  const raw = String(code ?? '').trim() || 'zh-Hans';
  const canonical = normalizeMuxLanguageCode(raw) || raw;
  return MUX_LANGUAGE_MAP.get(canonical) || canonical;
}
function muxLanguageLabel(code) {
  const raw = String(code ?? '').trim() || 'zh-Hans';
  const canonical = normalizeMuxLanguageCode(raw);
  const key = canonical || raw;
  const name = MUX_LANGUAGE_MAP.get(key);
  return name ? `${name}（${key}）` : `${key}（自定义 BCP47）`;
}
function muxPolicyText(code) {
  return `新增字幕轨 ${muxLanguageLabel(code)}，设为默认（非强制）· 保留原视频/音频/字幕轨、附件与章节 · 旧字幕轨取消默认`;
}
function resolveMuxLanguage(m = state.mux) {
  if (m.language === MUX_CUSTOM_LANGUAGE) return normalizeMuxLanguageCode(m.customLanguage);
  return normalizeMuxLanguageCode(m.language);
}

function trimPath(value) {
  const s = String(value ?? '');
  const trimmed = s.replace(/[\\/]+$/g, '');
  return trimmed || (s ? s[0] : '');
}
function samePath(a, b) { return trimPath(a) === trimPath(b); }
function parentPath(value) {
  let s = String(value ?? '').replace(/[\\/]+$/g, '');
  if (!s) return null;
  if (/^[A-Za-z]:$/.test(s)) return s + '\\';
  const i = Math.max(s.lastIndexOf('/'), s.lastIndexOf('\\'));
  if (i < 0) return null;
  if (i === 0) return s[0];
  const parent = s.slice(0, i);
  if (/^[A-Za-z]:$/.test(parent)) return parent + '\\';
  return parent;
}
function baseName(value) {
  const s = String(value ?? '').replace(/[\\/]+$/g, '');
  if (!s) return String(value ?? '');
  const parts = s.split(/[\\/]/);
  return parts[parts.length - 1] || s;
}
function compactPathTail(value, maxLen = 30) {
  const full = String(value ?? '');
  if (full.length <= maxLen) return full;
  const parts = full.split(/[\\/]+/).filter(Boolean);
  if (!parts.length) return full;
  let tail = parts[parts.length - 1];
  let i = parts.length - 2;
  while (i >= 0) {
    const next = parts[i] + '/' + tail;
    if (next.length + 2 > maxLen) break;
    tail = next;
    i -= 1;
  }
  if (i < 0) {
    const lead = /^[\\/]/.test(full) ? '/' : '';
    return lead + tail;
  }
  if (tail.length > maxLen - 1) tail = tail.slice(-(maxLen - 1));
  return '…/' + tail;
}
function fileSubtitlePath(filePath, dirs) {
  const np = trimPath(filePath);
  let best = null;
  for (const dir of dirs || []) {
    if (isUnderRoot(np, dir) && (!best || trimPath(dir).length > trimPath(best).length)) best = dir;
  }
  if (!best) return filePath;
  const root = trimPath(best);
  const rest = np.slice(root.length).replace(/^[\\/]+/, '');
  const sep = Math.max(rest.lastIndexOf('/'), rest.lastIndexOf('\\'));
  const relDir = (sep > 0 ? rest.slice(0, sep) : '').replace(/\\/g, '/');
  const rootName = baseName(best) || best;
  if (!relDir) return rootName;
  return rootName === '/' ? '/' + relDir : rootName + '/' + relDir;
}
function isUnderRoot(path, root) {
  const np = trimPath(path);
  const nr = trimPath(root);
  if (!np || !nr) return false;
  if (np === nr) return true;
  if (nr === '/' || nr === '\\') return np.startsWith(nr);
  return np.startsWith(nr + '/') || np.startsWith(nr + '\\');
}
function matchedRoot(path) {
  let best = null;
  for (const root of state.roots) {
    if (isUnderRoot(path, root) && (!best || trimPath(root).length > trimPath(best).length)) best = root;
  }
  return best;
}
function isAbsolutePath(value) {
  return /^\//.test(value) || /^[A-Za-z]:[\\/]/.test(value) || /^\\\\/.test(value);
}

function pad2(n) { return String(n).padStart(2, '0'); }
function parseDate(value) {
  if (value instanceof Date) return Number.isNaN(value.getTime()) ? null : value;
  if (!value) return null;
  const d = new Date(value);
  return Number.isNaN(d.getTime()) ? null : d;
}
function formatSize(bytes) {
  const n = Number(bytes);
  if (!Number.isFinite(n) || n < 0) return '—';
  if (n < 1024) return `${Math.round(n)} B`;
  const kb = n / 1024;
  if (kb < 1024) return `${kb < 10 ? kb.toFixed(1) : Math.round(kb)} KB`;
  const mb = kb / 1024;
  if (mb < 1024) return `${mb.toFixed(mb < 100 ? 1 : 0)} MB`;
  return `${(mb / 1024).toFixed(2)} GB`;
}
function formatDate(value) {
  const d = parseDate(value);
  if (!d) return '—';
  const now = new Date();
  const prefix = d.getFullYear() === now.getFullYear() ? '' : `${d.getFullYear()}-`;
  return `${prefix}${pad2(d.getMonth() + 1)}-${pad2(d.getDate())} ${pad2(d.getHours())}:${pad2(d.getMinutes())}`;
}
function formatFullDate(value) {
  const d = parseDate(value);
  if (!d) return '';
  return `${d.getFullYear()}-${pad2(d.getMonth() + 1)}-${pad2(d.getDate())} ${pad2(d.getHours())}:${pad2(d.getMinutes())}:${pad2(d.getSeconds())}`;
}
function formatClock(value) {
  const d = parseDate(value);
  return d ? `${pad2(d.getHours())}:${pad2(d.getMinutes())}:${pad2(d.getSeconds())}` : '—';
}
function formatDuration(ms) {
  let total = Math.floor((Number.isFinite(ms) && ms > 0 ? ms : 0) / 1000);
  const h = Math.floor(total / 3600);
  total -= h * 3600;
  const m = Math.floor(total / 60);
  const s = total - m * 60;
  return `${pad2(h)}:${pad2(m)}:${pad2(s)}`;
}
function createdMs(job) { const d = parseDate(job?.createdAt); return d ? d.getTime() : Date.now(); }
function updatedMs(job) { const d = parseDate(job?.updatedAt); return d ? d.getTime() : Date.now(); }
function jobDurationMs(job) {
  if (!job) return 0;
  if (isActiveStatus(job.status)) return Math.max(0, Date.now() - createdMs(job));
  return Math.max(0, updatedMs(job) - createdMs(job));
}

/* ── API ─────────────────────────────────────────────────── */

async function api(path, options = {}) {
  const { method = 'GET', body, raw = false, signal } = options;
  const init = { method, headers: {}, signal, cache: 'no-store', credentials: 'same-origin' };
  if (body !== undefined) {
    init.headers['Content-Type'] = 'application/json';
    init.body = JSON.stringify(body);
  }
  let response;
  try {
    response = await fetch(API + path, init);
  } catch (error) {
    if (error && error.name === 'AbortError') throw error;
    throw new ApiError('无法连接 SupCraft 服务：' + (error?.message || '网络错误'), 'network_error');
  }
  let text = '';
  try { text = await response.text(); } catch { text = ''; }
  if (raw) {
    if (!response.ok) {
      let data = null;
      try { data = text ? JSON.parse(text) : null; } catch { data = null; }
      throw new ApiError(data?.message || text || `请求失败（${response.status}）`, data?.code, data?.field, response.status);
    }
    return text;
  }
  let data = null;
  if (text) { try { data = JSON.parse(text); } catch { data = null; } }
  if (!response.ok) {
    throw new ApiError((data && typeof data.message === 'string' && data.message) || text || `请求失败（${response.status}）`, data?.code, data?.field, response.status);
  }
  return data;
}

async function apiBinary(path, body, signal) {
  const init = {
    method: 'POST',
    headers: { 'Content-Type': 'application/json', 'Accept': 'application/octet-stream' },
    body: JSON.stringify(body ?? {}),
    signal,
    cache: 'no-store',
    credentials: 'same-origin'
  };
  let response;
  try {
    response = await fetch(API + path, init);
  } catch (error) {
    if (error && error.name === 'AbortError') throw error;
    throw new ApiError('无法连接 SupCraft 服务：' + (error?.message || '网络错误'), 'network_error');
  }
  if (!response.ok) {
    let text = '';
    try { text = await response.text(); } catch { text = ''; }
    let data = null;
    if (text) { try { data = JSON.parse(text); } catch { data = null; } }
    throw new ApiError((data && typeof data.message === 'string' && data.message) || text || `请求失败（${response.status}）`, data?.code, data?.field, response.status);
  }
  try {
    return await response.blob();
  } catch (error) {
    if (error && error.name === 'AbortError') throw error;
    throw new ApiError('读取 SUP 数据失败：' + (error?.message || '响应中断'), 'read_error', null, response.status);
  }
}

function normalizeSourceFiles(raw) {
  return (Array.isArray(raw) ? raw : [])
    .filter((file) => file && typeof file.path === 'string' && file.path)
    .map((file) => ({
      path: file.path,
      name: typeof file.name === 'string' && file.name ? file.name : baseName(file.path),
      size: Number(file.size) || 0,
      modified: file.modified || null
    }));
}

function jobKind(job) {
  return job && job.kind === 'mux' ? 'mux' : 'convert';
}

function formatPtsTime(ms) {
  const total = Math.max(0, Math.round(Number(ms) || 0));
  const h = Math.floor(total / 3600000);
  const m = Math.floor((total % 3600000) / 60000);
  const s = Math.floor((total % 60000) / 1000);
  const milli = total % 1000;
  return `${pad2(h)}:${pad2(m)}:${pad2(s)}.${String(milli).padStart(3, '0')}`;
}
function formatPtsDuration(ms) {
  const value = Math.max(0, Number(ms) || 0);
  return `${(value / 1000).toFixed(2)}s`;
}
function joinChildPath(parent, child) {
  const base = trimPath(String(parent ?? '').trim());
  if (!base) return '';
  const name = String(child ?? '');
  if (/^[A-Za-z]:$/.test(base)) return base + '\\' + name;
  const sep = base.includes('\\') && !base.includes('/') ? '\\' : '/';
  return base === '/' ? '/' + name : base + sep + name;
}

/* ── Theme ───────────────────────────────────────────────── */

function initTheme() {
  let mode = 'auto';
  try { mode = localStorage.getItem(KEYS.theme) || 'auto'; } catch { /* ignore */ }
  if (mode !== 'auto' && mode !== 'light' && mode !== 'dark') mode = 'auto';
  state.themeMode = mode;
  systemDark = window.matchMedia ? window.matchMedia('(prefers-color-scheme: dark)') : null;
  if (systemDark && systemDark.addEventListener) {
    systemDark.addEventListener('change', () => { if (state.themeMode === 'auto' && !hostTheme) applyTheme(); });
  }
  applyTheme();
}
function resolvedTheme() {
  if (state.themeMode === 'dark') return 'dark';
  if (state.themeMode === 'light') return 'light';
  if (hostTheme === 'dark' || hostTheme === 'light') return hostTheme;
  return systemDark && systemDark.matches ? 'dark' : 'light';
}
function themeModeLabel(mode = state.themeMode) {
  return mode === 'dark' ? '深色' : mode === 'light' ? '浅色' : '跟随系统';
}
function applyTheme() {
  const mode = state.themeMode;
  const theme = resolvedTheme();
  document.documentElement.dataset.theme = theme;
  document.documentElement.dataset.themeMode = mode;
  const iconName = mode === 'auto' ? 'monitor' : mode === 'light' ? 'sun' : 'moon';
  const use = $('themeIconUse');
  if (use) use.setAttribute('href', '#i-' + iconName);
  const button = $('themeButton');
  if (button) {
    const label = `主题：${themeModeLabel(mode)}（点击切换）`;
    button.title = label;
    button.setAttribute('aria-label', label);
  }
}
function cycleTheme() {
  state.themeMode = state.themeMode === 'auto' ? 'light' : state.themeMode === 'light' ? 'dark' : 'auto';
  try { localStorage.setItem(KEYS.theme, state.themeMode); } catch { /* ignore */ }
  applyTheme();
  toast('info', `主题已切换为${themeModeLabel()}`);
}
async function initHostTheme() {
  const sdk = await getSdk();
  if (!sdk) return;
  try {
    if (typeof sdk.getPlatformConfig === 'function') {
      const config = await sdk.getPlatformConfig();
      if (config && (config.theme === 'dark' || config.theme === 'light')) {
        hostTheme = config.theme;
        applyTheme();
      }
    }
  } catch { /* standalone or unsupported host */ }
  try {
    if (typeof sdk.$on === 'function') {
      await sdk.$on('os/theme', (theme) => {
        if (theme === 'dark' || theme === 'light') {
          hostTheme = theme;
          if (state.themeMode === 'auto') applyTheme();
        }
      });
    }
  } catch { /* host has no event bus */ }
}

/* ── Toasts, notice, status ──────────────────────────────── */

function toast(kind, text, opts = {}) {
  const container = $('toasts');
  if (!container) return () => {};
  const node = document.createElement('div');
  const variant = kind === 'error' ? 'error' : kind === 'success' ? 'success' : 'info';
  node.className = `toast ${variant}`;
  node.setAttribute('role', variant === 'error' ? 'alert' : 'status');
  const iconName = variant === 'success' ? 'check' : variant === 'error' ? 'alert' : 'info';
  node.innerHTML = `${icon(iconName)}<span class="toast-text"></span>${opts.action ? '<button class="toast-action" type="button"></button>' : ''}<button class="toast-close" type="button" aria-label="关闭提示">${icon('close')}</button>`;
  node.querySelector('.toast-text').textContent = String(text ?? '');
  const close = () => {
    if (!node.isConnected || node.classList.contains('leaving')) return;
    node.classList.add('leaving');
    setTimeout(() => node.remove(), 200);
  };
  if (opts.action && typeof opts.action.run === 'function') {
    const actionButton = node.querySelector('.toast-action');
    actionButton.textContent = opts.action.label || '查看';
    actionButton.addEventListener('click', () => { close(); try { opts.action.run(); } catch (error) { console.error(error); } });
  }
  node.querySelector('.toast-close').addEventListener('click', close);
  container.appendChild(node);
  while (container.children.length > 3) container.firstElementChild?.remove();
  setTimeout(close, opts.duration || (variant === 'error' ? 6500 : 4200));
  return close;
}

function showNotice(kind, text, source = 'general') {
  state.noticeSource = source;
  state.noticeKind = kind;
  const bar = $('noticeBar');
  bar.classList.toggle('danger', kind === 'danger');
  bar.classList.toggle('warn', kind !== 'danger');
  bar.querySelector('use').setAttribute('href', kind === 'danger' ? '#i-alert' : '#i-info');
  $('noticeText').textContent = text;
  bar.hidden = false;
}
function hideNotice() {
  state.noticeSource = null;
  $('noticeBar').hidden = true;
}

function openConfirmDialog(opts = {}) {
  const dialog = $('confirmDialog');
  if (!dialog) return Promise.resolve(false);
  if (confirmDialogResolve) {
    const previous = confirmDialogResolve;
    confirmDialogResolve = null;
    previous.resolve(false);
  }
  const title = $('confirmDialogTitle');
  const body = $('confirmDialogBody');
  const ok = $('confirmDialogOk');
  const cancel = $('confirmDialogCancel');
  if (title) title.textContent = opts.title || '请确认';
  if (ok) {
    ok.textContent = opts.confirmLabel || '确认';
    ok.classList.toggle('btn-danger', opts.danger !== false);
    ok.classList.toggle('btn-primary', opts.danger === false);
  }
  if (cancel) cancel.textContent = opts.cancelLabel || '取消';
  if (body) {
    body.textContent = '';
    if (opts.message) {
      const message = document.createElement('p');
      message.className = 'confirm-message';
      message.textContent = opts.message;
      body.appendChild(message);
    }
    const examples = Array.isArray(opts.examples) ? opts.examples.filter((item) => typeof item === 'string' && item) : [];
    if (examples.length) {
      const list = document.createElement('ul');
      list.className = 'confirm-paths';
      for (const text of examples) {
        const item = document.createElement('li');
        item.textContent = text;
        list.appendChild(item);
      }
      body.appendChild(list);
    }
    const notes = Array.isArray(opts.notes) ? opts.notes.filter((item) => typeof item === 'string' && item) : [];
    if (notes.length) {
      const list = document.createElement('ul');
      list.className = 'confirm-notes';
      for (const text of notes) {
        const item = document.createElement('li');
        item.textContent = text;
        list.appendChild(item);
      }
      body.appendChild(list);
    }
    if (opts.warning) {
      const warning = document.createElement('div');
      warning.className = 'confirm-warning';
      warning.innerHTML = icon('alert');
      const text = document.createElement('span');
      text.textContent = opts.warning;
      warning.appendChild(text);
      body.appendChild(warning);
    }
  }
  return new Promise((resolve) => {
    confirmDialogResolve = { resolve };
    try {
      if (!dialog.open) dialog.showModal();
    } catch {
      confirmDialogResolve = null;
      resolve(false);
      return;
    }
    cancel?.focus();
  });
}

function setConnection(status, error) {
  const wasOffline = state.connection === 'offline';
  state.connection = status;
  state.connectionError = error || null;
  state.lastChecked = new Date();
  const dot = $('navStatusDot');
  if (dot) dot.dataset.state = status === 'online' ? 'online' : status === 'offline' ? 'offline' : 'connecting';
  if (status === 'offline') showNotice('danger', '无法连接 SupCraft 服务：' + (error?.message || '请确认应用正在运行。'), 'connection');
  else if (status === 'online' && state.noticeSource === 'connection') hideNotice();
  renderStatusPopover();
  updateRunPanel();
  updateMuxSubmitBar();
  if (status === 'offline') ensurePolling();
  // 断线重连后补拉一次完整工作区（设置、字幕、任务）
  if (status === 'online' && wasOffline && !state.workspaceLoaded) ensureWorkspaceLoaded();
}

async function checkHealth() {
  try {
    const health = await api('/health');
    state.health = health && typeof health === 'object' ? health : null;
    setConnection('online');
    return state.health;
  } catch (error) {
    setConnection('offline', error);
    throw error;
  }
}

function renderStatusPopover() {
  const body = $('statusPopoverBody');
  if (!body) return;
  const health = state.health || {};
  const conn = state.connection;
  const connLabel = conn === 'online' ? '已连接' : conn === 'offline' ? '无法连接' : '连接中…';
  const dev = health.development === true || state.development === true;
  const rows = [
    ['服务状态', `<span class="st-dot-inline ${esc(conn)}"></span>${esc(connLabel)}`],
    ['运行模式', esc(dev ? '开发模式' : 'fnOS 应用')],
    ['服务版本', esc(health.version || '—')],
    ['授权根目录', `${state.roots.length} 个`],
    ['内置兜底字体', state.builtinFontAvailable ? '可用' : '不可用'],
    ['最近检查', state.lastChecked ? formatClock(state.lastChecked) : '—']
  ];
  let html = rows.map(([key, value]) => `<div class="stat-row"><span class="stat-key">${esc(key)}</span><span class="stat-val">${value}</span></div>`).join('');
  if (state.connectionError) {
    html += `<p class="pop-error">${icon('alert')}<span>${esc(state.connectionError.message || String(state.connectionError))}</span></p>`;
  }
  body.innerHTML = html;
}
function positionStatusPopover() {
  const pop = $('statusPopover');
  const button = $('statusButton');
  if (!pop || pop.hidden || !button) return;
  const rect = button.getBoundingClientRect();
  const width = Math.min(360, window.innerWidth - 24);
  pop.style.width = width + 'px';
  const left = Math.min(Math.max(12, rect.left + rect.width / 2 - width / 2), Math.max(12, window.innerWidth - width - 12));
  const top = Math.min(rect.bottom + 8, Math.max(12, window.innerHeight - 320));
  pop.style.left = Math.round(left) + 'px';
  pop.style.top = Math.round(top) + 'px';
}
async function openStatusPopover() {
  const pop = $('statusPopover');
  pop.hidden = false;
  $('statusButton').setAttribute('aria-expanded', 'true');
  renderStatusPopover();
  positionStatusPopover();
  try { await checkHealth(); } catch { /* error shown in popover */ }
  if (!pop.hidden) positionStatusPopover();
}
function closeStatusPopover() {
  const pop = $('statusPopover');
  if (!pop || pop.hidden) return;
  pop.hidden = true;
  $('statusButton').setAttribute('aria-expanded', 'false');
}
async function refreshStatusFromPopover() {
  const button = $('statusRefreshButton');
  if (button.disabled) return;
  const iconUse = button.querySelector('.icon');
  button.disabled = true;
  iconUse?.classList.add('spin');
  try {
    await checkHealth();
    await refreshAuth();
    renderStatusPopover();
    toast('success', '服务状态已更新');
  } catch (error) {
    toast('error', '检测服务状态失败：' + (error?.message || String(error)));
  } finally {
    button.disabled = false;
    iconUse?.classList.remove('spin');
  }
}

/* ── Preferences ─────────────────────────────────────────── */

function defaultPrefs() {
  return { format: 'sup', resolution: 1080, frameRate: 23.976, language: 'zho', hdr: false, dimPercent: 33, palettePng: true, useGpu: false, fastEffects: true, useBuiltinFallback: true, advancedOpen: false, jobFilter: 'all' };
}
function loadPrefs() {
  const base = defaultPrefs();
  try {
    const raw = JSON.parse(localStorage.getItem(KEYS.prefs) || 'null');
    if (!raw || typeof raw !== 'object') return base;
    return {
      format: FORMATS.includes(raw.format) ? raw.format : base.format,
      resolution: RESOLUTIONS.includes(Number(raw.resolution)) ? Number(raw.resolution) : base.resolution,
      frameRate: FRAME_RATES.includes(Number(raw.frameRate)) ? Number(raw.frameRate) : base.frameRate,
      language: (typeof raw.language === 'string' && /^[A-Za-z]{3}$/.test(raw.language)) ? raw.language : base.language,
      hdr: raw.hdr === true,
      dimPercent: Number.isFinite(Number(raw.dimPercent)) ? Math.min(100, Math.max(0, Math.round(Number(raw.dimPercent)))) : base.dimPercent,
      palettePng: raw.palettePng !== false,
      useGpu: raw.useGpu === true,
      fastEffects: raw.fastEffects !== false,
      useBuiltinFallback: raw.useBuiltinFallback !== false,
      advancedOpen: raw.advancedOpen === true,
      jobFilter: JOB_FILTERS.some((f) => f.id === raw.jobFilter) ? raw.jobFilter : base.jobFilter
    };
  } catch { return base; }
}
function savePrefs() {
  try { localStorage.setItem(KEYS.prefs, JSON.stringify(state.prefs)); } catch { /* ignore */ }
}

function syncPrefsToControls() {
  const p = state.prefs;
  $('resolution').value = String(p.resolution);
  $('frameRate').value = String(p.frameRate);
  $('language').value = p.language;
  $('hdr').checked = !!p.hdr;
  $('dimPercent').value = String(p.dimPercent);
  $('palettePng').checked = !!p.palettePng;
  $('useGpu').checked = !!p.useGpu;
  $('useBuiltinFallback').checked = !!p.useBuiltinFallback;
  $('advancedPanel').open = !!p.advancedOpen;
  updateOptionConstraints();
  updateFontUi();
  updateRunPanel();
}

function updateOptionConstraints() {
  const p = state.prefs;
  const high = p.resolution > 1080;
  if (high && p.format !== 'bdn') { p.format = 'bdn'; savePrefs(); }

  for (const button of $('formatSeg').querySelectorAll('.seg-btn')) {
    const format = button.dataset.format;
    button.disabled = high && format !== 'bdn';
    button.setAttribute('aria-checked', format === p.format ? 'true' : 'false');
    button.tabIndex = format === p.format ? 0 : -1;
    button.title = button.disabled ? `${p.resolution}p 仅支持 BDN 输出` : '';
  }
  const paletteUsable = p.format === 'bdn' && p.resolution <= 1080;
  $('palettePng').disabled = !paletteUsable;
  $('paletteRow').classList.toggle('disabled', !paletteUsable);

  const gpuUsable = p.format !== 'bdn';
  $('useGpu').disabled = !gpuUsable;
  $('gpuRow').classList.toggle('disabled', !gpuUsable);
  $('gpuDesc').textContent = gpuUsable ? 'OpenCL 编码，不可用时自动回退 CPU' : 'BDN 输出不使用 GPU 编码';

  const fastEffectsUsable = (p.format === 'sup' || p.format === 'both') && p.resolution <= 1080 && !p.hdr && !p.useGpu;
  $('fastEffects').checked = fastEffectsUsable && !!p.fastEffects;
  $('fastEffects').disabled = !fastEffectsUsable;
  $('fastEffectsRow').classList.toggle('disabled', !fastEffectsUsable);

  const dimUsable = !!p.hdr;
  $('dimPercent').disabled = !dimUsable;
  $('dimRow').classList.toggle('disabled', !dimUsable);

  const parts = [];
  if (p.language !== 'zho') parts.push(`语言 ${p.language}`);
  if (p.hdr) parts.push(`HDR · 缩减 ${p.dimPercent}%`);
  if (!p.palettePng && paletteUsable) parts.push('关闭调色板 PNG');
  if (p.useGpu && gpuUsable) parts.push('GPU 加速');
  if (!p.fastEffects && fastEffectsUsable) parts.push('关闭逐帧加速');
  if (!p.useBuiltinFallback) parts.push('不使用内置兜底');
  $('advancedSummary').textContent = parts.length ? parts.join(' · ') : '默认参数';
}

function updateFontUi() {
  const replaceCount = state.replacements.size;
  const badge = $('fontReplaceBadge');
  badge.hidden = replaceCount === 0;
  badge.textContent = replaceCount ? `${replaceCount} 项替换` : '';
}

function syncPathInputTitle(input) {
  if (!input) return;
  input.title = input.value.trim();
}

/* ── Field errors / form settings ────────────────────────── */

const FIELD_MAP = {
  outputDirectory: { input: 'outputDirectory', error: 'outputError' },
  fontDirectory: { input: 'fontDirectory', error: 'fontError' },
  language: { input: 'language', error: 'languageError' },
  dimPercent: { input: 'dimPercent', error: 'dimPercentError' },
  format: { input: null, error: 'formatError' }
};

function markInvalid(field, message = '') {
  const key = field === 'height' || field === 'frameRate' ? 'format' : field;
  const map = FIELD_MAP[key];
  if (!map) return;
  const input = map.input ? $(map.input) : null;
  const error = $(map.error);
  if (input) input.classList.toggle('invalid', Boolean(message));
  if (error) error.textContent = message || '';
}
function clearFieldError(field) { markInvalid(field, ''); }
function clearOptionErrors() {
  clearFieldError('outputDirectory');
  clearFieldError('fontDirectory');
  clearFieldError('format');
  clearFieldError('language');
  clearFieldError('dimPercent');
}
function setRunError(message) {
  const node = $('runError');
  node.textContent = message || '';
  node.hidden = !message;
}

function settingsErrorField(message, code) {
  if (code === 'font_invalid' || code === 'font_empty') return 'fontDirectory';
  if (code === 'output_not_writable' || code === 'output_required') return 'outputDirectory';
  const text = String(message || '');
  if (text.includes('字体目录') && !text.includes('输出目录')) return 'fontDirectory';
  if (text.includes('输出目录') && !text.includes('字体目录')) return 'outputDirectory';
  return null;
}

function collectFormSettings() {
  return {
    sourceDirectories: [...state.settings.sourceDirectories],
    outputDirectory: $('outputDirectory').value.trim(),
    fontDirectory: $('fontDirectory').value.trim(),
    useBuiltinFallback: !!state.prefs.useBuiltinFallback
  };
}

function applySettingsView(view, opts = {}) {
  if (!view || typeof view !== 'object') return;
  const s = view.settings && typeof view.settings === 'object' ? view.settings : {};
  state.settings = {
    sourceDirectories: Array.isArray(s.sourceDirectories) ? s.sourceDirectories.filter((item) => typeof item === 'string') : [],
    outputDirectory: typeof s.outputDirectory === 'string' ? s.outputDirectory : '',
    fontDirectory: typeof s.fontDirectory === 'string' ? s.fontDirectory : '',
    useBuiltinFallback: s.useBuiltinFallback !== false
  };
  if (Array.isArray(view.authorizedRoots)) state.roots = view.authorizedRoots.filter((item) => typeof item === 'string');
  if (typeof view.development === 'boolean') state.development = view.development;
  if (typeof view.builtinFontAvailable === 'boolean') state.builtinFontAvailable = view.builtinFontAvailable;
  if (typeof view.builtinFontDirectory === 'string') state.builtinFontDirectory = view.builtinFontDirectory;
  if (opts.syncInputs) {
    if (document.activeElement !== $('outputDirectory')) $('outputDirectory').value = state.settings.outputDirectory || '';
    if (document.activeElement !== $('fontDirectory')) $('fontDirectory').value = state.settings.fontDirectory || '';
    syncPathInputTitle($('outputDirectory'));
    syncPathInputTitle($('fontDirectory'));
  }
  if (opts.syncBuiltin) {
    state.prefs.useBuiltinFallback = state.settings.useBuiltinFallback;
    savePrefs();
    syncPrefsToControls();
  } else {
    updateFontUi();
    updateRunPanel();
  }
  renderSources();
  updateScanAvailability();
  syncDerivedDirsFromSettings();
}

function handleSettingsError(error, opts = {}) {
  const message = error?.message || String(error);
  if (error?.code === 'network_error') setConnection('offline', error);
  const field = error?.field || settingsErrorField(message, error?.code);
  let anyField = false;
  if (field) { markInvalid(field, message); anyField = true; }
  else {
    // 逐项标记提示中提到的目录字段
    const parts = message.split('；');
    for (const part of parts) {
      if (part.startsWith('输出目录')) { markInvalid('outputDirectory', part); anyField = true; }
      else if (part.startsWith('字体目录')) { markInvalid('fontDirectory', part); anyField = true; }
      else if (part.startsWith('字幕目录')) { anyField = true; }
    }
  }
  showNotice('danger', message, 'config');
  if (!opts.silent) toast('error', message);
  return anyField;
}

function persistSettings(opts = {}) {
  settingsSaveChain = settingsSaveChain.then(() => doPersistSettings(opts), () => doPersistSettings(opts));
  return settingsSaveChain;
}

async function doPersistSettings(opts = {}) {
  const payload = collectFormSettings();
  const prevFont = state.settings.fontDirectory || '';
  const prevBuiltin = !!state.settings.useBuiltinFallback;
  try {
    const view = await api('/settings', { method: 'POST', body: payload });
    if (state.connection !== 'online') setConnection('online');
    applySettingsView(view, { syncInputs: false, syncBuiltin: false });
    if (state.noticeSource === 'config') hideNotice();
    // 同步服务端规范化后的路径（不打断正在输入的字段）
    if (document.activeElement !== $('outputDirectory')) $('outputDirectory').value = state.settings.outputDirectory || '';
    if (document.activeElement !== $('fontDirectory')) $('fontDirectory').value = state.settings.fontDirectory || '';
    syncPathInputTitle($('outputDirectory'));
    syncPathInputTitle($('fontDirectory'));
    clearFieldError('outputDirectory');
    clearFieldError('fontDirectory');
    const fontChanged = (state.settings.fontDirectory || '') !== prevFont || !!state.settings.useBuiltinFallback !== prevBuiltin;
    if (fontChanged) onFontConfigChanged();
    return true;
  } catch (error) {
    handleSettingsError(error, opts);
    return false;
  }
}

async function refreshAuth() {
  const data = await api('/auth/refresh', { method: 'POST', body: {} });
  if (Array.isArray(data?.roots)) state.roots = data.roots.filter((item) => typeof item === 'string');
  if (typeof data?.development === 'boolean') state.development = data.development;
  return state.roots;
}

/* ── Source directories & files ──────────────────────────── */

function renderSources() {
  const strip = $('sourceStrip');
  strip.textContent = '';
  const dirs = state.settings.sourceDirectories;
  if (!dirs.length) { strip.hidden = true; return; }
  strip.hidden = false;
  for (const dir of dirs) {
    const chip = document.createElement('div');
    chip.className = 'source-chip';
    chip.innerHTML = `${icon('folder')}<span class="chip-path"></span><button class="chip-remove" type="button">${icon('close')}</button>`;
    const pathEl = chip.querySelector('.chip-path');
    pathEl.textContent = compactPathTail(dir);
    pathEl.title = dir;
    const remove = chip.querySelector('.chip-remove');
    remove.title = '移除此目录：' + dir;
    remove.setAttribute('aria-label', '移除目录 ' + dir);
    remove.addEventListener('click', () => removeSource(dir));
    strip.appendChild(chip);
  }
}

function updateScanAvailability() {
  const button = $('scanButton');
  if (!button) return;
  const hasDirs = state.settings.sourceDirectories.length > 0;
  button.disabled = state.scanning || !hasDirs;
  $('scanLabel').textContent = state.scanning ? '扫描中…' : '扫描';
  $('scanIcon').classList.toggle('spin', state.scanning);
}

function visibleFiles() {
  const query = state.search.trim().toLowerCase();
  const filter = state.fileFilter;
  return state.files.filter((file) => {
    if (filter === 'selected' && !state.selected.has(file.path)) return false;
    if (filter === 'unselected' && state.selected.has(file.path)) return false;
    if (query && !String(file.name).toLowerCase().includes(query) && !String(file.path).toLowerCase().includes(query)) return false;
    return true;
  });
}

function setEmptyState(variant, detail = '') {
  const art = $('fileEmptyArt');
  const title = $('fileEmptyTitle');
  const desc = $('fileEmptyDesc');
  const actions = $('fileEmptyActions');
  actions.textContent = '';
  const addAction = (label, cls, iconName, handler) => {
    const button = document.createElement('button');
    button.type = 'button';
    button.className = `btn ${cls}`;
    button.innerHTML = `${iconName ? icon(iconName) : ''}<span></span>`;
    button.querySelector('span').textContent = label;
    button.addEventListener('click', handler);
    actions.appendChild(button);
  };
  if (variant === 'no-match' || variant === 'scanning' || variant === 'loading') {
    art.innerHTML = `<div class="empty-badge">${icon(variant === 'no-match' ? 'search' : 'refresh', variant === 'scanning' ? 'spin' : '')}</div>`;
    art.classList.add('small');
  } else {
    art.innerHTML = EMPTY_ILLUSTRATION;
    art.classList.remove('small');
  }
  if (variant === 'no-sources') {
    title.textContent = '还没有字幕目录';
    desc.textContent = '添加已授权的字幕目录，扫描其中的 .ass 文件后即可开始转换。';
    addAction('添加字幕目录', 'btn-primary', 'folder-plus', () => openDirDialog('source'));
  } else if (variant === 'scanning' || variant === 'loading') {
    title.textContent = '正在扫描字幕目录…';
    desc.textContent = '正在查找已添加目录及其子目录中的 .ass 文件。';
  } else if (variant === 'error') {
    title.textContent = '扫描失败';
    desc.textContent = detail || '无法读取字幕目录，请稍后重试。';
    addAction('重新扫描', 'btn-primary', 'refresh', () => loadFiles({ mode: 'manual' }));
    addAction('添加目录', 'btn-ghost', 'folder-plus', () => openDirDialog('source'));
  } else if (variant === 'no-files') {
    title.textContent = '没有找到 .ass 字幕文件';
    desc.textContent = '请确认已添加目录及其子目录（最多 6 层）中包含 .ass 文件，也可以添加其他目录。';
    addAction('重新扫描', 'btn-primary', 'refresh', () => loadFiles({ mode: 'manual' }));
    addAction('添加目录', 'btn-ghost', 'folder-plus', () => openDirDialog('source'));
  } else if (variant === 'idle') {
    title.textContent = '可以开始扫描';
    desc.textContent = '点击扫描，查找已添加目录中的 .ass 字幕文件。';
    addAction('扫描目录', 'btn-primary', 'refresh', () => loadFiles({ mode: 'manual' }));
  } else if (variant === 'no-match') {
    title.textContent = '没有匹配的字幕文件';
    desc.textContent = '没有符合当前搜索或筛选条件的文件，请调整关键词或筛选条件。';
    addAction('清除搜索与筛选', 'btn-ghost', 'close', clearFileFilters);
  }
}

function renderFiles(opts = {}) {
  const listEl = $('fileList');
  const prevScroll = opts.keepScroll ? listEl.scrollTop : 0;
  const dirs = state.settings.sourceDirectories;
  const files = state.files;
  const hasDirs = dirs.length > 0;
  const hasFiles = files.length > 0;
  const visible = visibleFiles();

  $('searchClear').hidden = !state.search;
  if ($('fileFilter').value !== state.fileFilter) $('fileFilter').value = state.fileFilter;
  if (document.activeElement !== $('fileSearch') && $('fileSearch').value !== state.search) $('fileSearch').value = state.search;

  renderSources();
  updateScanAvailability();

  const totalSize = files.reduce((sum, file) => sum + (Number(file.size) || 0), 0);
  let selectedCount = 0;
  let selectedSize = 0;
  for (const file of files) {
    if (state.selected.has(file.path)) { selectedCount += 1; selectedSize += Number(file.size) || 0; }
  }

  let summary;
  if (!hasDirs) summary = '尚未添加字幕目录';
  else if (state.scanning && !state.filesLoaded) summary = '正在扫描字幕目录…';
  else if (!state.filesLoaded) summary = state.filesError ? '扫描失败' : '等待扫描';
  else if (!hasFiles) summary = '未发现 .ass 文件';
  else summary = `${files.length} 个字幕文件 · 已选 ${selectedCount} 个`;
  $('fileSummary').textContent = summary;

  const showTools = hasDirs && hasFiles;
  $('fileToolbar').hidden = !showTools;
  $('bulkBar').hidden = !showTools;

  // 全选当前结果
  const visibleSelected = visible.filter((file) => state.selected.has(file.path)).length;
  const selectAll = $('selectAll');
  selectAll.disabled = visible.length === 0;
  selectAll.checked = visible.length > 0 && visibleSelected === visible.length;
  selectAll.indeterminate = visibleSelected > 0 && visibleSelected < visible.length;
  $('selectAllWrap').classList.toggle('disabled', visible.length === 0);
  $('selectAllCount').textContent = visible.length ? `（${visible.length}）` : '';
  $('fileMeta').textContent = hasFiles
    ? `显示 ${visible.length} / ${files.length} 个 · 总大小 ${formatSize(totalSize)} · 已选 ${selectedCount} 个（${formatSize(selectedSize)}）`
    : '0 个文件';

  const tableWrap = $('fileTableWrap');
  const empty = $('fileEmpty');

  if (!hasDirs) {
    tableWrap.hidden = true;
    empty.hidden = false;
    setEmptyState('no-sources');
    return;
  }
  if (!state.filesLoaded && state.scanning) {
    tableWrap.hidden = true;
    empty.hidden = false;
    setEmptyState('scanning');
    return;
  }
  if (!state.filesLoaded) {
    tableWrap.hidden = true;
    empty.hidden = false;
    if (state.filesError) setEmptyState('error', state.filesError);
    else setEmptyState('idle');
    return;
  }
  if (!hasFiles) {
    tableWrap.hidden = true;
    empty.hidden = false;
    setEmptyState('no-files');
    return;
  }
  if (!visible.length) {
    tableWrap.hidden = true;
    empty.hidden = false;
    setEmptyState('no-match');
    return;
  }

  empty.hidden = true;
  tableWrap.hidden = false;

  // 行内容：仅在数据变化时重建（避免勾选时整表重建导致卡顿，保留滚动位置）
  const signature = opts.signature || `${JSON.stringify(dirs || [])}\u0004${state.search}\u0001${state.fileFilter}\u0001${files.map((file) => `${file.path}|${file.size}|${file.modified}`).join('\u0002')}\u0003${visible.map((file) => (state.selected.has(file.path) ? '1' : '0')).join('')}`;
  const wrap = $('fileTableWrap');
  if (wrap.dataset.signature !== signature) {
    wrap.dataset.signature = signature;
    const fragment = document.createDocumentFragment();
    for (const file of visible) {
      const selected = state.selected.has(file.path);
      const row = document.createElement('div');
      row.className = 'file-row' + (selected ? ' selected' : '');
      row.setAttribute('role', 'option');
      row.setAttribute('aria-selected', selected ? 'true' : 'false');
      row.tabIndex = 0;
      row.dataset.path = file.path;
      row.innerHTML = `<span class="row-check" aria-hidden="true">${icon('check')}</span>`
        + `<span class="file-cell"><span class="file-icon" aria-hidden="true">${icon('file-sub')}</span>`
        + `<span class="file-text"><span class="file-name"></span><span class="file-path"></span></span></span>`
        + `<span class="file-size"></span><span class="file-time"></span>`;
      const nameEl = row.querySelector('.file-name');
      nameEl.textContent = file.name;
      nameEl.title = file.name;
      const pathEl = row.querySelector('.file-path');
      pathEl.textContent = fileSubtitlePath(file.path, dirs);
      pathEl.title = file.path;
      row.querySelector('.file-size').textContent = formatSize(file.size);
      const timeEl = row.querySelector('.file-time');
      timeEl.textContent = formatDate(file.modified);
      timeEl.title = formatFullDate(file.modified);
      fragment.appendChild(row);
    }
    listEl.textContent = '';
    listEl.appendChild(fragment);
    listEl.scrollTop = prevScroll;
  } else if (opts.keepScroll) {
    listEl.scrollTop = prevScroll;
  }

  if (opts.focusPath) {
    const rows = listEl.querySelectorAll('.file-row');
    for (const row of rows) { if (row.dataset.path === opts.focusPath) { row.focus({ preventScroll: true }); break; } }
  }
}

function clearFileFilters() {
  state.search = '';
  state.fileFilter = 'all';
  $('fileSearch').value = '';
  $('fileFilter').value = 'all';
  renderFiles();
}

function toggleFile(path, checked) {
  if (checked) state.selected.add(path); else state.selected.delete(path);
  onSelectionChanged();
  renderFiles({ keepScroll: true, focusPath: path });
  updateRunPanel();
}

function selectAllVisible(checked) {
  for (const file of visibleFiles()) {
    if (checked) state.selected.add(file.path); else state.selected.delete(file.path);
  }
  onSelectionChanged();
  renderFiles({ keepScroll: true });
  updateRunPanel();
}

function selectionSignature() {
  return [...state.selected].sort().join('\n') + '||' + $('fontDirectory').value.trim() + '||' + (state.prefs.useBuiltinFallback ? '1' : '0');
}

function onSelectionChanged(opts = {}) {
  let removed = 0;
  if (!state.selected.size) {
    removed = state.replacements.size;
    if (removed) state.replacements.clear();
    state.analysis = { status: 'idle', signature: '', result: null, keys: new Set(), error: null, at: 0 };
    state.analysisSeq += 1;
  } else if (state.replacements.size) {
    // 选择变化后，若已有替换规则，后台按新选择重新检查，再清理失效项
    scheduleReanalysis();
  }
  if (removed && !opts.silent) toast('info', `已移除 ${removed} 条失效的字体替换规则`);
  updateFontUi();
}

async function scanFilesWithFeedback(mode = 'manual') {
  const result = await loadFiles({ mode });
  if (result && mode === 'manual') {
    const newly = result.newly || 0;
    toast('success', `扫描完成：共 ${result.count} 个 .ass 文件${newly ? `，新增 ${newly} 个并已勾选` : ''}`);
  }
}

async function loadFiles(opts = {}) {
  const mode = opts.mode || 'keep';
  if (!state.settings.sourceDirectories.length) {
    state.files = [];
    state.filesLoaded = false;
    state.filesError = null;
    state.selected.clear();
    onSelectionChanged();
    renderFiles();
    updateRunPanel();
    return null;
  }
  if (state.scanning) {
    state.scanQueued = opts;
    return null;
  }
  state.scanning = true;
  state.filesError = null;
  updateScanAvailability();
  renderFiles({ keepScroll: true });
  const prevKnown = new Set(opts.previousPaths ? [...opts.previousPaths] : state.files.map((file) => file.path));
  const oldSelected = new Set(state.selected);
  try {
    const raw = await api('/files');
    const list = (Array.isArray(raw) ? raw : [])
      .filter((file) => file && typeof file.path === 'string')
      .map((file) => ({ path: file.path, name: typeof file.name === 'string' ? file.name : baseName(file.path), size: Number(file.size) || 0, modified: file.modified || null }));
    const available = new Set(list.map((file) => file.path));
    let newly = 0;
    for (const file of list) if (!prevKnown.has(file.path)) newly += 1;
    const next = new Set();
    if (mode === 'all') {
      for (const file of list) next.add(file.path);
    } else {
      for (const path of oldSelected) if (available.has(path)) next.add(path);
      if (mode === 'add' || mode === 'manual') {
        for (const file of list) if (!prevKnown.has(file.path)) next.add(file.path);
      }
    }
    const selectionChanged = next.size !== oldSelected.size || [...next].some((path) => !oldSelected.has(path));
    state.files = list;
    state.selected = next;
    state.filesLoaded = true;
    state.filesError = null;
    state.scanning = false;
    if (selectionChanged) onSelectionChanged(); else updateFontUi();
    renderFiles();
    updateRunPanel();
    return { count: list.length, newly, files: list };
  } catch (error) {
    state.scanning = false;
    state.filesError = error?.code === 'network_error' ? '无法连接 SupCraft 服务。' : (error?.message || String(error));
    if (error?.code === 'network_error') setConnection('offline', error);
    if (!opts.silent) toast('error', '扫描失败：' + (error?.message || String(error)));
    renderFiles({ keepScroll: true });
    return null;
  } finally {
    state.scanning = false;
    updateScanAvailability();
    if (state.scanQueued) {
      const queued = state.scanQueued;
      state.scanQueued = null;
      loadFiles(queued);
    } else {
      renderFiles({ keepScroll: true });
    }
  }
}

async function removeSource(path) {
  const prevDirs = [...state.settings.sourceDirectories];
  state.settings.sourceDirectories = prevDirs.filter((dir) => !samePath(dir, path));
  renderSources();
  const ok = await persistSettings({ silent: true });
  if (!ok) {
    state.settings.sourceDirectories = prevDirs;
    renderSources();
    updateScanAvailability();
    return;
  }
  toast('success', '已移除目录：' + path);
  await loadFiles({ mode: 'keep', silent: true });
}

/* ── Font analysis & replacements ────────────────────────── */

function scheduleReanalysis() {
  if (reanalysisTimer) clearTimeout(reanalysisTimer);
  reanalysisTimer = setTimeout(() => {
    reanalysisTimer = null;
    if (state.replacements.size && state.selected.size) runFontAnalysis({ background: true });
  }, 350);
}

function onFontConfigChanged() {
  updateFontUi();
  if (state.replacements.size) scheduleReanalysis();
}

async function runFontAnalysis(opts = {}) {
  if (!state.selected.size) return;
  const background = opts.background === true;
  const seq = ++state.analysisSeq;
  const signature = selectionSignature();
  const sourcePaths = [...state.selected].sort();
  const fontDir = $('fontDirectory').value.trim() || null;
  const useBuiltin = !!state.prefs.useBuiltinFallback;
  if (!background) {
    state.analysis = { ...state.analysis, status: 'loading', error: null };
    if ($('fontDialog').open) renderFontDialog();
  }
  try {
    const response = await api('/fonts/analyze', {
      method: 'POST',
      body: { sourcePaths, fontDirectory: fontDir, useBuiltinFallback: useBuiltin }
    });
    if (seq !== state.analysisSeq) return;
    const fonts = (Array.isArray(response?.fonts) ? response.fonts : [])
      .filter((font) => font && typeof font.name === 'string')
      .map((font) => ({
        name: font.name,
        available: font.available === true,
        usages: (Array.isArray(font.usages) ? font.usages : [])
          .filter((use) => use && typeof use.path === 'string')
          .map((use) => ({ path: use.path, line: Number(use.line) || 0, style: typeof use.style === 'string' ? use.style : '', inline: use.inline === true }))
      }));
    const availableFonts = (Array.isArray(response?.availableFonts) ? response.availableFonts : []).filter((name) => typeof name === 'string');
    const errors = (Array.isArray(response?.errors) ? response.errors : []).filter((item) => typeof item === 'string');
    const keys = new Set(fonts.map((font) => fontKey(font.name)).filter(Boolean));
    state.analysis = {
      status: 'ready',
      signature,
      result: {
        fileCount: Number(response?.fileCount) || 0,
        fontCount: Number(response?.fontCount) || fonts.length,
        missingCount: Number(response?.missingCount) || fonts.filter((font) => !font.available).length,
        fonts,
        availableFonts,
        errors
      },
      keys,
      error: null,
      at: Date.now()
    };
    let removed = 0;
    for (const key of [...state.replacements.keys()]) {
      if (!keys.has(key)) { state.replacements.delete(key); removed += 1; }
    }
    if (removed) toast('info', `已移除 ${removed} 条失效的字体替换规则（对应字体已不在所选字幕中）`);
    updateFontUi();
    if ($('fontDialog').open) renderFontDialog();
  } catch (error) {
    if (seq !== state.analysisSeq) return;
    if (background) return;
    if (error?.code === 'network_error') setConnection('offline', error);
    state.analysis = { ...state.analysis, status: 'error', error: error?.message || String(error) };
    if ($('fontDialog').open) renderFontDialog();
  }
}

function openFontDialog() {
  if (!state.selected.size) {
    toast('info', '请先勾选要检查的字幕文件。');
    focusFileSelection();
    return;
  }
  state.fontMissingOnly = false;
  $('missingOnly').checked = false;
  const dialog = $('fontDialog');
  if (!dialog.open) dialog.showModal();
  const signature = selectionSignature();
  if (state.analysis.status === 'ready' && state.analysis.signature === signature && state.analysis.result) {
    renderFontDialog();
  } else {
    state.analysis = { ...state.analysis, status: 'idle', error: null };
    renderFontDialog();
    runFontAnalysis();
  }
}

function showFontDialogError(message) {
  const box = $('fontDialogError');
  box.hidden = !message;
  box.innerHTML = message ? `${icon('alert')}<span></span>` : '';
  if (message) box.querySelector('span').textContent = message;
}

function renderFontDialog() {
  const selectedCount = state.selected.size;
  const fontDir = $('fontDirectory').value.trim();
  const builtin = !!state.prefs.useBuiltinFallback;
  $('fontDialogContext').textContent = `已选 ${selectedCount} 个字幕文件 · ${fontDir ? `字体目录 ${fontDir}` : `未选择字体目录（系统字体${builtin ? ' + 内置 Noto 兜底' : ''}）`}`;

  const analysis = state.analysis;
  const loading = analysis.status === 'loading' || analysis.status === 'idle';
  const analyzeButton = $('analyzeFontsButton');
  analyzeButton.disabled = loading;
  $('analyzeFontsIcon').classList.toggle('spin', loading);
  $('missingOnlyWrap').classList.toggle('disabled', analysis.status !== 'ready' || !analysis.result || analysis.result.missingCount === 0);

  const summaryEl = $('fontDialogSummary');
  const table = $('fontTable');
  const choices = $('fontChoices');
  const warnBox = $('fontDialogWarn');
  table.textContent = '';
  choices.textContent = '';
  showFontDialogError('');
  warnBox.hidden = true;

  if (analysis.status === 'error') {
    summaryEl.textContent = '检查失败';
    showFontDialogError('字体检查失败：' + (analysis.error || '未知错误'));
    const empty = document.createElement('div');
    empty.className = 'font-empty';
    empty.textContent = '修正问题后点击“重新检查”。';
    table.appendChild(empty);
    return;
  }
  if (analysis.status === 'loading' || analysis.status === 'idle') {
    summaryEl.textContent = analysis.status === 'loading' ? '正在检查字体引用…' : '准备检查…';
    const empty = document.createElement('div');
    empty.className = 'font-empty';
    empty.innerHTML = `<span class="inline-loading">${icon('refresh', 'spin')}<span>${analysis.status === 'loading' ? '正在读取字幕中的字体引用…' : '点击“重新检查”开始。'}</span></span>`;
    table.appendChild(empty);
    return;
  }

  const result = analysis.result || { fileCount: 0, fontCount: 0, missingCount: 0, fonts: [], availableFonts: [], errors: [] };
  summaryEl.textContent = `${result.fileCount} 个文件 · ${result.fontCount} 种字体 · ${result.missingCount} 项缺失`;

  if (result.errors.length) {
    warnBox.hidden = false;
    warnBox.innerHTML = `${icon('alert')}<div><div>以下文件未能检查：</div><ul></ul></div>`;
    const ul = warnBox.querySelector('ul');
    for (const message of result.errors.slice(0, 6)) {
      const li = document.createElement('li');
      li.textContent = message;
      ul.appendChild(li);
    }
    if (result.errors.length > 6) {
      const li = document.createElement('li');
      li.textContent = `另有 ${result.errors.length - 6} 条错误`;
      ul.appendChild(li);
    }
  }

  for (const name of result.availableFonts) {
    const option = document.createElement('option');
    option.value = name;
    choices.appendChild(option);
  }

  const sortedFonts = [...result.fonts].sort((a, b) => (Number(a.available) - Number(b.available)) || a.name.localeCompare(b.name, 'zh-Hans-CN'));
  const fonts = state.fontMissingOnly ? sortedFonts.filter((font) => !font.available) : sortedFonts;
  if (!fonts.length) {
    const empty = document.createElement('div');
    empty.className = 'font-empty';
    if (!result.fonts.length) empty.textContent = '所选字幕没有引用字体。';
    else if (state.fontMissingOnly) empty.textContent = '所选字幕引用的字体均可用，没有缺失字体。';
    else empty.textContent = '没有可显示的字体。';
    table.appendChild(empty);
    return;
  }
  for (const font of fonts) {
    const key = fontKey(font.name);
    const row = document.createElement('div');
    row.className = 'font-row';
    const nameCell = document.createElement('div');
    nameCell.className = 'font-name-cell';
    const nameEl = document.createElement('div');
    nameEl.className = 'font-name';
    nameEl.textContent = font.name;
    nameEl.title = font.name;
    const stateEl = document.createElement('div');
    stateEl.className = 'font-state ' + (font.available ? 'available' : 'missing');
    stateEl.textContent = font.available ? '可用' : '缺失';
    nameCell.append(nameEl, stateEl);

    const usageEl = document.createElement('div');
    usageEl.className = 'font-usage';
    const first = font.usages[0];
    usageEl.textContent = first ? `${baseName(first.path)}${first.line ? ':' + first.line : ''}${font.usages.length > 1 ? ` 等 ${font.usages.length} 处` : ''}${first.inline ? '（内联）' : ''}` : '—';
    usageEl.title = font.usages.slice(0, 40).map((use) => `${use.path}:${use.line}${use.style ? ' · ' + use.style : ''}${use.inline ? ' · 内联' : ''}`).join('\n') + (font.usages.length > 40 ? `\n… 共 ${font.usages.length} 处` : '');

    const input = document.createElement('input');
    input.className = 'input';
    input.type = 'text';
    input.setAttribute('list', 'fontChoices');
    input.dataset.fontKey = key;
    input.value = state.replacements.get(key) || '';
    input.placeholder = result.availableFonts.length ? '留空不替换' : '无可用字体';
    input.autocomplete = 'off';
    input.spellcheck = false;
    input.setAttribute('aria-label', `替换字体 ${font.name}`);
    input.addEventListener('input', () => input.classList.remove('invalid'));

    row.append(nameCell, usageEl, input);
    table.appendChild(row);
  }
}

function applyFontChanges() {
  if (state.analysis.status !== 'ready' || !state.analysis.result) {
    showFontDialogError('请先完成字体检查，再应用替换。');
    return;
  }
  const availableMap = new Map();
  for (const name of state.analysis.result.availableFonts) {
    const key = fontKey(name);
    if (key && !availableMap.has(key)) availableMap.set(key, name);
  }
  const inputs = [...$('fontTable').querySelectorAll('input[data-font-key]')];
  const next = new Map();
  let invalid = null;
  for (const input of inputs) {
    input.classList.remove('invalid');
    const key = input.dataset.fontKey;
    const raw = input.value.trim();
    if (!raw) continue;
    const target = availableMap.get(fontKey(raw));
    if (!target) {
      input.classList.add('invalid');
      if (!invalid) invalid = { input, value: raw };
      continue;
    }
    if (fontKey(target) === key) continue;
    next.set(key, target);
  }
  if (invalid) {
    showFontDialogError(`“${invalid.value}” 不在当前可用字体列表中，请从列表中选择可用字体。`);
    invalid.input.focus();
    return;
  }
  state.replacements = next;
  updateFontUi();
  $('fontDialog').close();
  toast(next.size ? 'success' : 'info', next.size ? `已应用 ${next.size} 项字体替换（仅作用于转换副本）` : '已清除字体替换');
  updateRunPanel();
}

function clearFontDialogInputs() {
  for (const input of $('fontTable').querySelectorAll('input[data-font-key]')) {
    input.value = '';
    input.classList.remove('invalid');
  }
  showFontDialogError('');
}

/* ── Start conversion ────────────────────────────────────── */

function focusFileSelection() {
  if (!$('fileTableWrap').hidden) {
    const bulk = $('bulkBar');
    bulk.scrollIntoView({ block: 'nearest' });
    bulk.classList.add('flash');
    setTimeout(() => bulk.classList.remove('flash'), 1200);
    $('selectAll').focus({ preventScroll: true });
  } else if (state.settings.sourceDirectories.length) {
    $('scanButton').focus();
  } else {
    $('addSourceButton').focus();
  }
}

function handleRunError(error) {
  const message = error?.message || String(error);
  if (error?.code === 'network_error') setConnection('offline', error);
  const field = error?.field || '';
  if (field === 'outputDirectory' || (!field && message.includes('输出目录'))) {
    markInvalid('outputDirectory', message);
    $('outputDirectory').focus();
  } else if (field === 'fontDirectory' || (!field && message.includes('字体目录'))) {
    markInvalid('fontDirectory', message);
    $('fontDirectory').focus();
  } else if (field === 'language' || (!field && message.includes('语言代码'))) {
    openAdvanced();
    markInvalid('language', message);
    $('language').focus();
  } else if (field === 'dimPercent' || (!field && message.includes('亮度缩减'))) {
    openAdvanced();
    markInvalid('dimPercent', message);
    $('dimPercent').focus();
  } else if (field === 'format' || field === 'height' || field === 'frameRate') {
    markInvalid('format', message);
  }
  setRunError(message);
  toast('error', message);
}

function openAdvanced() {
  if (!$('advancedPanel').open) {
    $('advancedPanel').open = true;
    state.prefs.advancedOpen = true;
    savePrefs();
  }
}

async function start() {
  if (state.submitting) return;
  if (activeJobCount() > 0) { toast('info', '当前有任务正在进行，请等待完成或先取消。'); return; }
  clearOptionErrors();
  setRunError('');
  const p = state.prefs;
  const sources = [...state.selected];
  const output = $('outputDirectory').value.trim();
  const fontDir = $('fontDirectory').value.trim();

  if (!sources.length) {
    setRunError('请先勾选至少一个字幕文件。');
    toast('info', '请先勾选要转换的字幕文件。');
    focusFileSelection();
    return;
  }
  if (!output) {
    markInvalid('outputDirectory', '请选择输出目录。');
    setRunError('请选择输出目录。');
    $('outputDirectory').focus();
    return;
  }
  if (p.resolution > 1080 && p.format !== 'bdn') {
    p.format = 'bdn'; savePrefs(); updateOptionConstraints();
  }
  const language = $('language').value.trim();
  if (!/^[A-Za-z]{3}$/.test(language)) {
    openAdvanced();
    markInvalid('language', '语言代码须为 3 位字母，例如 zho。');
    setRunError('语言代码无效：请填写 3 位字母，例如 zho。');
    $('language').focus();
    return;
  }
  p.language = language; savePrefs();

  const dimText = String($('dimPercent').value).trim();
  const dimParsed = Number(dimText);
  const dim = dimText !== '' && Number.isFinite(dimParsed) ? Math.round(dimParsed) : NaN;
  if (!Number.isFinite(dim) || dim < 0 || dim > 100) {
    openAdvanced();
    markInvalid('dimPercent', '亮度缩减须为 0–100 的整数。');
    setRunError('亮度缩减无效：请填写 0–100 之间的整数。');
    $('dimPercent').focus();
    return;
  }
  p.dimPercent = dim; $('dimPercent').value = String(dim); savePrefs();

  const options = {
    height: p.resolution,
    frameRate: p.frameRate,
    format: p.format,
    language: p.language,
    hdr: !!p.hdr,
    dimPercent: p.dimPercent,
    palettePng: !!p.palettePng,
    useGpu: !!p.useGpu,
    fastEffects: !!p.fastEffects,
    useBuiltinFallback: !!p.useBuiltinFallback
  };

  state.submitting = true;
  updateRunPanel();
  try {
    const saved = await persistSettings({ silent: true });
    if (!saved) {
      setRunError('保存输出目录或字体目录失败，请检查标红的设置项。');
      return;
    }
    const replacements = {};
    const hasKeyReference = state.analysis.status === 'ready' && state.analysis.result;
    for (const [key, value] of state.replacements) {
      if (!hasKeyReference || state.analysis.keys.has(key)) replacements[key] = value;
    }
    const rawJobs = await api('/jobs', {
      method: 'POST',
      body: {
        sourcePaths: sources,
        outputDirectory: output,
        fontDirectory: fontDir || null,
        options,
        fontReplacements: replacements
      }
    });
    const created = (Array.isArray(rawJobs) ? rawJobs : []).filter((job) => job && typeof job.id === 'string');
    state.jobsLoaded = true;
    state.jobsError = null;
    const createdIds = new Set(created.map((job) => job.id));
    state.jobs = [...created, ...state.jobs.filter((job) => !createdIds.has(job.id))];
    for (const job of created) state.jobStatuses[job.id] = job.status;
    if (created.length && !['all', 'active'].includes(state.prefs.jobFilter)) {
      state.prefs.jobFilter = 'active';
      savePrefs();
    }
    if (created.length) {
      state.selectedJobId = created[0].id;
      state.detailJob = created[0];
      state.detailSignature = '';
      state.runFocusId = created[0].id;
      state.log = { jobId: null, text: '', error: null, loadedAt: 0 };
      state.logAutoScroll = true;
      state.logScrollTop = 0;
    }
    toast('success', `已提交 ${created.length} 个转换任务`, { action: created.length ? { label: '查看任务队列', run: () => setView('jobs') } : undefined });
    state.submitting = false;
    updateNavBadge();
    renderJobs();
    renderDetail(true);
    await refreshJobs({ forceDetail: state.view === 'jobs', withDetail: state.view === 'jobs' });
  } catch (error) {
    handleRunError(error);
  } finally {
    state.submitting = false;
    updateRunPanel();
    ensurePolling();
  }
}

function cancelRun() {
  const running = state.jobs.find((job) => job.status === 'running');
  const queued = state.jobs.find((job) => job.status === 'queued');
  const target = running || queued;
  if (target) cancelJob(target.id);
  else toast('info', '当前没有可取消的任务。');
}

/* ── Run panel / elapsed ─────────────────────────────────── */

function updateRunPanel() {
  const active = state.jobs.filter((job) => isActiveStatus(job.status));
  const running = active.find((job) => job.status === 'running');
  const queued = active.find((job) => job.status === 'queued');
  const offline = state.connection === 'offline';
  const selectedCount = state.selected.size;

  let label = '开始转换';
  let iconName = 'play';
  let spin = false;
  let statusText = '就绪';
  let dotClass = '';
  let pct = 0;
  let barClass = '';
  let elapsedMs = 0;

  if (state.submitting) {
    label = '正在提交…'; iconName = 'refresh'; spin = true;
    statusText = '正在保存设置并提交任务…'; dotClass = 'active';
  } else if (active.length) {
    const activeIsMux = active.some((job) => jobKind(job) === 'mux');
    label = activeIsMux ? '封装进行中…' : '转换进行中…'; iconName = 'refresh'; spin = true; dotClass = 'active';
    if (running) {
      const runningIsMux = jobKind(running) === 'mux';
      pct = clampPct(running.progress);
      statusText = `正在${runningIsMux ? '封装' : '转换'} ${baseName(running.sourcePath)} · ${pct}%`;
      elapsedMs = Math.max(0, Date.now() - createdMs(running));
    } else if (queued) {
      pct = 0;
      statusText = `排队中 · ${baseName(queued.sourcePath)}${active.length > 1 ? ` 等 ${active.length} 个任务` : ''}`;
      elapsedMs = Math.max(0, Date.now() - createdMs(queued));
    }
  } else {
    const focus = state.runFocusId ? state.jobs.find((job) => job.id === state.runFocusId) : null;
    if (focus) {
      elapsedMs = jobDurationMs(focus);
      const focusIsMux = jobKind(focus) === 'mux';
      if (focus.status === 'completed') {
        statusText = `${focusIsMux ? '封装' : '转换'}完成 · ${baseName(focus.sourcePath)}`;
        dotClass = 'ok'; pct = 100; barClass = 'done';
      } else if (focus.status === 'failed') {
        statusText = `${focusIsMux ? '封装' : '转换'}失败：${focus.error || baseName(focus.sourcePath)}`;
        dotClass = 'err'; pct = clampPct(focus.progress); barClass = 'err';
      } else if (focus.status === 'canceled') {
        statusText = `已取消 · ${baseName(focus.sourcePath)}`;
        dotClass = ''; pct = 0;
      }
    }
  }

  if (selectedCount > 0 && !active.length && !state.submitting) label = `开始转换（${selectedCount}）`;

  const startBtn = $('startButton');
  startBtn.disabled = state.submitting || active.length > 0 || offline;
  startBtn.title = offline ? '服务未连接' : active.length > 0 ? '当前有任务正在进行，完成或取消后可继续提交' : (!selectedCount ? '请先在左侧勾选字幕文件' : `提交 ${selectedCount} 个字幕文件的转换任务`);
  $('startLabel').textContent = label;
  const startIconUse = $('startIconUse');
  if (startIconUse) startIconUse.setAttribute('href', '#i-' + iconName);
  $('startIcon').classList.toggle('spin', spin);

  const runStatus = $('runStatus');
  runStatus.textContent = statusText;
  runStatus.title = statusText;
  $('runDot').className = 'run-dot' + (dotClass ? ' ' + dotClass : '');
  const bar = $('runProgressBar');
  bar.style.width = pct + '%';
  bar.className = 'progress-bar' + (barClass ? ' ' + barClass : '');
  $('runElapsed').textContent = formatDuration(elapsedMs);

  const cancelBtn = $('cancelRunButton');
  const cancelTarget = running || queued;
  cancelBtn.disabled = !cancelTarget || offline;
  cancelBtn.title = cancelTarget ? `取消：${baseName(cancelTarget.sourcePath)}` : '当前没有可取消的任务';
  cancelBtn.setAttribute('aria-label', cancelBtn.title);

  ensureElapsedTimer(active.length > 0);
}

function ensureElapsedTimer(active) {
  if (active && !state.elapsedTimer) {
    state.elapsedTimer = setInterval(() => {
      if (activeJobCount() > 0) updateRunPanel();
      else { clearInterval(state.elapsedTimer); state.elapsedTimer = null; }
      updateDetailElapsed();
    }, 1000);
  } else if (!active && state.elapsedTimer) {
    clearInterval(state.elapsedTimer);
    state.elapsedTimer = null;
  }
}

function updateDetailElapsed() {
  const el = $('detailElapsed');
  if (!el) return;
  const job = state.jobs.find((item) => item.id === state.selectedJobId) || state.detailJob;
  if (!job || job.id !== state.selectedJobId) return;
  el.textContent = formatDuration(jobDurationMs(job));
}

/* ── Jobs ────────────────────────────────────────────────── */

function activeJobCount(jobs = state.jobs) {
  let count = 0;
  for (const job of jobs) if (isActiveStatus(job.status)) count += 1;
  return count;
}
function endedJobCount(jobs = state.jobs) {
  let count = 0;
  for (const job of jobs) if (!isActiveStatus(job.status)) count += 1;
  return count;
}
function updateJobsClearButton() {
  const button = $('jobsClearButton');
  if (!button) return;
  const ended = endedJobCount();
  const clearing = state.jobsClearing === true;
  button.disabled = clearing || ended === 0;
  const label = $('jobsClearLabel');
  if (label) label.textContent = clearing ? '清理中…' : '清空列表';
  $('jobsClearIcon')?.classList.toggle('spin', clearing);
  button.title = clearing
    ? '正在清理所有管理员共享队列中的已结束任务及日志'
    : ended
      ? '清空所有管理员共享队列中的全部已结束任务及日志（包括列表未显示的历史，最多展示 200 条；保留等待和运行中的任务、源文件和成品）'
      : '当前列表没有可清理的已结束任务';
}
function updateNavBadge() {
  const count = activeJobCount();
  const badge = $('navJobBadge');
  badge.hidden = count === 0;
  badge.textContent = count > 99 ? '99+' : String(count);
  const base = 'SupCraft · 字幕转换';
  document.title = count > 0 ? `(${count}) ${base}` : base;
}
function jobMatchesFilter(job, filter = state.prefs.jobFilter) {
  const def = JOB_FILTERS.find((item) => item.id === filter) || JOB_FILTERS[0];
  return def.test(job);
}
function visibleJobs() {
  return state.jobs.filter((job) => jobMatchesFilter(job));
}
function statusClass(status) { return STATUS_CLASSES.includes(status) ? status : 'queued'; }
function statusLabel(status) { return STATUS_LABELS[status] || status || '未知'; }
function formatLabel(format) {
  return format === 'bdn' ? 'BDN XML + PNG' : format === 'both' ? 'SUP + BDN' : 'SUP';
}
function normalizeJobOptions(raw) {
  const o = raw && typeof raw === 'object' ? raw : {};
  return {
    height: Number(o.height) || 1080,
    frameRate: Number(o.frameRate) || 23.976,
    format: ['sup', 'bdn', 'both'].includes(String(o.format || '').toLowerCase()) ? String(o.format).toLowerCase() : 'sup',
    language: typeof o.language === 'string' && o.language ? o.language : 'zho',
    hdr: o.hdr === true,
    dimPercent: Number.isFinite(Number(o.dimPercent)) ? Number(o.dimPercent) : 33,
    palettePng: o.palettePng !== false,
    useGpu: o.useGpu === true,
    fastEffects: o.fastEffects !== false,
    useBuiltinFallback: o.useBuiltinFallback !== false
  };
}
function statusIcon(status) {
  const cls = statusClass(status);
  const name = cls === 'running' ? 'refresh' : cls === 'completed' ? 'check' : cls === 'failed' ? 'alert' : cls === 'canceled' ? 'stop' : 'clock';
  return `<span class="job-ic ${cls}">${icon(name, cls === 'running' ? 'spin' : '')}</span>`;
}

function renderJobs(opts = {}) {
  const activeCount = activeJobCount();
  const completedCount = state.jobs.filter((job) => job.status === 'completed').length;
  const failedCount = state.jobs.filter((job) => job.status === 'failed').length;
  let summary;
  if (!state.jobsLoaded && !state.jobsError) summary = '正在加载任务…';
  else if (state.jobsError && !state.jobs.length) summary = '任务加载失败';
  else if (!state.jobs.length) summary = '暂无任务';
  else summary = `${activeCount} 个进行中 · ${completedCount} 个已完成 · ${failedCount} 个失败`;
  $('jobsSummary').textContent = summary;
  updateJobsClearButton();

  const filterSig = JSON.stringify([state.prefs.jobFilter, state.jobs.length, activeCount, completedCount, failedCount, state.jobs.filter((job) => job.status === 'canceled').length]);
  const filtersEl = $('jobFilters');
  if (filtersEl.dataset.signature !== filterSig) {
    filtersEl.dataset.signature = filterSig;
    filtersEl.textContent = '';
    for (const def of JOB_FILTERS) {
      const count = state.jobs.filter((job) => def.test(job)).length;
      const chip = document.createElement('button');
      chip.type = 'button';
      chip.className = 'chip';
      chip.setAttribute('role', 'tab');
      chip.dataset.filter = def.id;
      chip.setAttribute('aria-selected', state.prefs.jobFilter === def.id ? 'true' : 'false');
      chip.innerHTML = `<span></span><span class="count"></span>`;
      chip.querySelector('span').textContent = def.label;
      chip.querySelector('.count').textContent = String(count);
      filtersEl.appendChild(chip);
    }
  } else {
    for (const chip of filtersEl.children) chip.setAttribute('aria-selected', chip.dataset.filter === state.prefs.jobFilter ? 'true' : 'false');
  }

  const listEl = $('jobList');
  const visible = visibleJobs();
  const signature = JSON.stringify({
    loaded: state.jobsLoaded,
    error: state.jobsError?.message || '',
    filter: state.prefs.jobFilter,
    selected: state.selectedJobId,
    busy: [...state.jobActionBusy],
    jobs: visible.map((job) => [job.id, job.status, job.progress, job.updatedAt, job.error || '', (job.outputs || []).length, jobKind(job), job.subtitlePath || '', job.muxLanguage || '', job.overwriteOriginal === true ? '1' : '0', job.sourcePath || ''])
  });
  if (!opts.force && listEl.dataset.signature === signature) return;
  listEl.dataset.signature = signature;
  listEl.textContent = '';

  if (!state.jobsLoaded && !state.jobsError) {
    const empty = document.createElement('div');
    empty.className = 'job-empty';
    empty.innerHTML = `<span class="inline-loading">${icon('refresh', 'spin')}<span>正在加载任务…</span></span>`;
    listEl.appendChild(empty);
    return;
  }
  if (state.jobsError && !state.jobs.length) {
    listEl.appendChild(buildJobEmpty('alert', '任务列表加载失败', state.jobsError.message || '请稍后重试。', '重新加载', 'refresh', () => manualRefreshJobs()));
    return;
  }
  if (!state.jobs.length) {
    listEl.appendChild(buildJobEmpty('inbox', '还没有任务', '在工作台转换字幕，或在 MKV 封装页提交封装后，任务会出现在这里。', '前往工作台', 'workbench', () => setView('workbench')));
    return;
  }
  if (!visible.length) {
    listEl.appendChild(buildJobEmpty('queue', '此状态下没有任务', '切换其他状态筛选，查看全部任务。', '查看全部任务', 'close', () => { setJobFilter('all'); }));
    return;
  }

  const fragment = document.createDocumentFragment();
  for (const job of visible) {
    const cls = statusClass(job.status);
    const active = isActiveStatus(job.status);
    const busy = state.jobActionBusy.has(job.id);
    const optsN = normalizeJobOptions(job.options);
    const kind = jobKind(job);
    const kindText = kind === 'mux' ? '封装' : '转换';
    const pct = clampPct(job.progress);
    const card = document.createElement('div');
    card.className = 'job-card kind-' + kind + (state.selectedJobId === job.id ? ' selected' : '');
    card.setAttribute('role', 'option');
    card.setAttribute('aria-selected', state.selectedJobId === job.id ? 'true' : 'false');
    card.tabIndex = 0;
    card.dataset.jobId = job.id;
    card.dataset.kind = kind;

    const isOverwrite = kind === 'mux' && job.overwriteOriginal === true;
    const canRetry = !(isOverwrite && job.status === 'completed');
    let actions = '';
    if (active) {
      actions += `<button class="btn btn-ghost btn-xs" type="button" data-job-action="cancel" data-id="${esc(job.id)}" ${busy ? 'disabled' : ''}>${busy ? icon('refresh', 'spin') : icon('stop')}<span>取消</span></button>`;
    } else if (canRetry) {
      actions += `<button class="btn btn-ghost btn-xs" type="button" data-job-action="retry" data-id="${esc(job.id)}" ${busy ? 'disabled' : ''}>${busy ? icon('refresh', 'spin') : icon('retry')}<span>重试</span></button>`;
    }
    const kindMeta = kind === 'mux' ? `MKV 封装 · ${muxLanguageName(jobMuxLanguage(job))}${isOverwrite ? ' · 覆盖' : ''}` : `${optsN.height}p · ${formatLabel(optsN.format)}`;
    const meta = active
      ? `${pct}% · ${kindMeta}`
      : `${kindMeta} · ${formatDate(job.updatedAt)}`;
    const subLine = kind === 'mux' && typeof job.subtitlePath === 'string' && job.subtitlePath
      ? `<div class="job-sub">${icon('file-sub')}<span class="job-sub-text"></span></div>`
      : '';
    card.innerHTML = `
      <div class="job-top">
        ${statusIcon(job.status)}
        <span class="job-name"></span>
        <span class="kind-pill kind-${kind}">${esc(kindText)}</span>
        <span class="status-pill st-${cls}">${esc(statusLabel(job.status))}</span>
      </div>
      ${subLine}
      ${active ? `<div class="job-progress"><div class="progress-bar" style="width:${pct}%"></div></div>` : ''}
      <div class="job-bottom">
        <span class="job-meta"></span>
        <span class="job-actions">${actions}</span>
      </div>`;
    const nameEl = card.querySelector('.job-name');
    nameEl.textContent = baseName(job.sourcePath);
    nameEl.title = `${kind === 'mux' ? '封装' : '转换'} · ${job.sourcePath || ''}`;
    if (subLine) {
      const subEl = card.querySelector('.job-sub-text');
      subEl.textContent = 'SUP：' + baseName(job.subtitlePath);
      subEl.title = job.subtitlePath;
    }
    const metaEl = card.querySelector('.job-meta');
    metaEl.textContent = meta;
    metaEl.title = job.error ? `${meta} · ${job.error}` : meta;
    fragment.appendChild(card);
  }
  listEl.appendChild(fragment);
}

function buildJobEmpty(iconName, title, desc, actionLabel, actionIcon, handler) {
  const empty = document.createElement('div');
  empty.className = 'job-empty';
  empty.innerHTML = `<div class="empty-badge">${icon(iconName)}</div><h3></h3><p></p>`;
  empty.querySelector('h3').textContent = title;
  empty.querySelector('p').textContent = desc;
  if (actionLabel && handler) {
    const button = document.createElement('button');
    button.type = 'button';
    button.className = 'btn btn-soft btn-sm';
    button.innerHTML = `${icon(actionIcon || 'refresh')}<span></span>`;
    button.querySelector('span').textContent = actionLabel;
    button.addEventListener('click', handler);
    empty.appendChild(button);
  }
  return empty;
}

function setJobFilter(filter) {
  if (!JOB_FILTERS.some((item) => item.id === filter)) filter = 'all';
  state.prefs.jobFilter = filter;
  savePrefs();
  // 当前选中项不在筛选结果中时，切换到第一个可见任务
  const visible = visibleJobs();
  if (state.selectedJobId && !visible.some((job) => job.id === state.selectedJobId)) {
    if (visible.length) {
      selectJob(visible[0].id);
    } else {
      state.selectedJobId = null;
      state.detailJob = null;
      resetLogState();
      renderDetail(true);
      renderLog();
    }
  }
  renderJobs();
  updateRunPanel();
}

function resetLogState() {
  state.log = { jobId: null, text: '', error: null, loadedAt: 0 };
  state.logLoadingId = null;
  state.logPendingId = null;
  state.logAutoScroll = true;
  state.logScrollTop = 0;
}

function selectJob(id) {
  const job = state.jobs.find((item) => item.id === id);
  if (!job) return;
  if (state.selectedJobId === id) {
    if (state.view === 'jobs') { fetchJobDetail(id); fetchJobLog(id); }
    return;
  }
  state.selectedJobId = id;
  state.detailJob = job;
  state.detailSignature = '';
  resetLogState();
  renderJobs();
  renderDetail(true);
  renderLog();
  fetchJobDetail(id);
  fetchJobLog(id);
}

function ensureJobSelection() {
  if (state.view !== 'jobs') return;
  const visible = visibleJobs();
  if (state.selectedJobId && visible.some((job) => job.id === state.selectedJobId)) return;
  if (visible.length) {
    state.selectedJobId = visible[0].id;
    state.detailJob = visible[0];
    state.detailSignature = '';
    resetLogState();
  } else {
    state.selectedJobId = null;
    state.detailJob = null;
    state.detailSignature = '';
    resetLogState();
  }
}

function renderDetail(force = false) {
  const panel = $('jobDetail');
  if (!panel) return;
  const job = state.selectedJobId
    ? (state.detailJob && state.detailJob.id === state.selectedJobId ? state.detailJob : null) || state.jobs.find((item) => item.id === state.selectedJobId) || null
    : null;

  if (!job) {
    const sig = 'empty|' + (state.jobsLoaded ? '1' : '0') + '|' + (state.jobsError?.message || '');
    if (!force && sig === state.detailSignature) return;
    state.detailSignature = sig;
    const loading = !state.jobsLoaded && !state.jobsError;
    panel.innerHTML = `
      <div class="detail-empty">
        <div class="empty-art small"><div class="empty-badge">${icon(loading ? 'refresh' : state.jobs.length ? 'queue' : 'inbox', loading ? 'spin' : '')}</div></div>
        <h3>${loading ? '正在加载任务…' : state.jobsLoaded && state.jobs.length ? '选择一个任务查看详情' : '还没有可查看的任务'}</h3>
        <p>${loading ? '请稍候。' : state.jobsLoaded && state.jobs.length ? '在左侧选择任务，查看输出结果明细与运行日志。' : '在工作台选择字幕文件并开始转换后，这里会显示输出结果和运行日志。'}</p>
        ${!loading && (!state.jobsLoaded || !state.jobs.length) ? `<button class="btn btn-soft" type="button" data-detail-action="go-workbench">${icon('workbench')}<span>前往工作台</span></button>` : ''}
      </div>`;
    return;
  }

  const sig = [job.id, job.status, job.progress, job.updatedAt, job.error || '', (job.outputs || []).join('\n'), job.outputDirectory || '', job.fontDirectory || '', jobKind(job), job.subtitlePath || '', job.muxLanguage || '', job.overwriteOriginal === true ? '1' : '0', job.sourcePath || '', JSON.stringify(job.fontReplacements || {}), JSON.stringify(job.options || {})].join('|');
  if (!force && sig === state.detailSignature) return;
  state.detailSignature = sig;

  const previousLog = $('jobLogView');
  if (previousLog && !state.logAutoScroll) state.logScrollTop = previousLog.scrollTop;

  const opts = normalizeJobOptions(job.options);
  const kind = jobKind(job);
  const isMux = kind === 'mux';
  const kindText = isMux ? '封装' : '转换';
  const cls = statusClass(job.status);
  const active = isActiveStatus(job.status);
  const busy = state.jobActionBusy.has(job.id);
  const pct = clampPct(job.progress);
  const outputs = (Array.isArray(job.outputs) ? job.outputs : []).filter((item) => typeof item === 'string');
  const replacements = isMux ? [] : Object.entries(job.fontReplacements && typeof job.fontReplacements === 'object' ? job.fontReplacements : {}).filter(([key, value]) => typeof key === 'string' && typeof value === 'string' && value);

  const overwriteMux = isMux && job.overwriteOriginal === true;
  const canRetry = !(overwriteMux && job.status === 'completed');
  const actions = [];
  if (active) {
    actions.push(`<button class="btn btn-danger btn-sm" type="button" data-detail-action="cancel" data-id="${esc(job.id)}" ${busy ? 'disabled' : ''}>${busy ? icon('refresh', 'spin') : icon('stop')}<span>取消任务</span></button>`);
  } else if (canRetry) {
    actions.push(`<button class="btn btn-soft btn-sm" type="button" data-detail-action="retry" data-id="${esc(job.id)}" ${busy ? 'disabled' : ''}>${busy ? icon('refresh', 'spin') : icon('retry')}<span>${isMux ? (overwriteMux ? '重新封装（覆盖）' : '重新封装') : '重新转换'}</span></button>`);
  }
  actions.push(`<button class="btn btn-ghost btn-sm" type="button" data-detail-action="open-output" data-id="${esc(job.id)}">${icon('folder-open')}<span>打开输出位置</span></button>`);

  const formatText = `${formatLabel(opts.format)} · ${opts.height}p · ${opts.frameRate} fps · 语言 ${opts.language}`;
  const extraOptionParts = [];
  if (opts.hdr) extraOptionParts.push(`HDR / BT.2020（亮度缩减 ${opts.dimPercent}%）`);
  else extraOptionParts.push('SDR / BT.709');
  if (opts.format === 'bdn' && opts.height <= 1080) extraOptionParts.push(`调色板 PNG ${opts.palettePng ? '开' : '关'}`);
  if (opts.format !== 'bdn') extraOptionParts.push(`GPU 加速 ${opts.useGpu ? '开' : '关'}`);
  if ((opts.format === 'sup' || opts.format === 'both') && opts.height <= 1080 && !opts.hdr && !opts.useGpu) extraOptionParts.push(`密集特效逐帧加速 ${opts.fastEffects ? '开' : '关'}`);
  extraOptionParts.push(`内置字体兜底 ${opts.useBuiltinFallback ? '开' : '关'}`);

  const fontDirHtml = job.fontDirectory
    ? `<span class="meta-val mono">${esc(job.fontDirectory)}</span>`
    : `<span class="meta-val">未设置（系统字体${opts.useBuiltinFallback ? ' + 内置 Noto 兜底' : ''}）</span>`;

  let errorBanner = '';
  if (job.error) {
    errorBanner = `<div class="detail-error ${cls === 'failed' ? 'danger' : 'neutral'}">${icon(cls === 'failed' ? 'alert' : 'info')}<span>${esc(job.error)}</span></div>`;
  }

  let outputsHtml;
  if (outputs.length) {
    const canPreview = job.status === 'completed';
    outputsHtml = `<div class="output-list">${outputs.map((output) => {
      const previewBtn = canPreview && /\.sup$/i.test(output)
        ? `<button class="btn btn-soft btn-xs output-preview-btn" type="button" data-detail-action="preview-sup" data-path="${esc(output)}" title="在 SUP 预览中打开">${icon('eye')}<span>预览 SUP</span></button>`
        : '';
      return `
      <div class="output-item">${icon('check')}
        <div class="output-info"><span class="output-name">${esc(baseName(output))}</span><span class="output-path">${esc(output)}</span></div>
        ${previewBtn}
      </div>`;
    }).join('')}</div>${!isMux && (opts.format === 'bdn' || opts.format === 'both') && ['completed'].includes(job.status) ? `<p class="field-hint" style="margin-top:6px">BDN 的 PNG 序列帧与 XML 保存在同一输出目录。</p>` : ''}${isMux && job.status === 'completed' ? (overwriteMux ? `<p class="field-hint" style="margin-top:6px">覆盖任务已完成：新 MKV 已替换源视频（不保留备份），该任务不可重试。</p>` : `<p class="field-hint" style="margin-top:6px">封装后的 MKV 保存在输出父目录下自动创建的「${esc(MUX_SUBDIR)}」子目录中。</p>`) : ''}`;
  } else {
    outputsHtml = `<p class="muted-line">${active ? '任务完成后将在此列出输出文件。' : '本次任务没有输出文件。'}</p>`;
  }

  const replaceHeader = icon('type');

  const replacementsHtml = replacements.length
    ? `<section>
        <h3 class="block-title">${replaceHeader} 字体替换（仅转换副本）</h3>
        <div class="replace-list">${replacements.map(([from, to]) => `<div class="replace-item"><span class="replace-from">${esc(from)}</span><span class="replace-arrow">→</span><span class="replace-to">${esc(to)}</span></div>`).join('')}</div>
      </section>`
    : '';

  const progressTitle = isMux ? '封装进度' : '转换进度';
  const convertMetaHtml = `
          <div class="meta-item wide"><span class="meta-key">转换参数</span><span class="meta-val">${esc(formatText)}<span class="sep">·</span>${esc(extraOptionParts.join(' · '))}</span></div>
          <div class="meta-item wide"><span class="meta-key">输出目录</span><span class="meta-val mono">${esc(job.outputDirectory || '—')}</span></div>
          <div class="meta-item wide"><span class="meta-key">字体目录</span>${fontDirHtml}</div>`;
  const muxLanguage = jobMuxLanguage(job);
  const overwritePath = job.sourcePath || outputs[0] || '—';
  const muxMetaHtml = `
          <div class="meta-item"><span class="meta-key">轨道语言</span><span class="meta-val">${esc(muxLanguageLabel(muxLanguage))}<span class="sep">·</span>默认（非强制）</span></div>
          <div class="meta-item"><span class="meta-key">封装模式</span><span class="meta-val">${overwriteMux ? '覆盖源视频' : `另存到「${esc(MUX_SUBDIR)}」`}</span></div>
          <div class="meta-item wide"><span class="meta-key">封装参数</span><span class="meta-val">${esc(muxPolicyText(muxLanguage))}</span></div>
          <div class="meta-item wide"><span class="meta-key">字幕来源</span><span class="meta-val mono">${esc(job.subtitlePath || '—')}</span></div>
          ${overwriteMux
            ? `<div class="meta-item wide"><span class="meta-key">覆盖路径</span><span class="meta-val mono">${esc(overwritePath)}<span class="sep">·</span>直接覆盖源视频（无备份）</span></div>`
            : `<div class="meta-item wide"><span class="meta-key">输出父目录</span><span class="meta-val mono">${esc(job.outputDirectory || '—')}<span class="sep">·</span>自动创建「${esc(MUX_SUBDIR)}」子目录</span></div>`}`;

  panel.innerHTML = `
    <div class="detail-head">
      <div class="detail-title-wrap">
        <div class="detail-title-line">
          <span class="job-ic ${cls}">${icon(cls === 'running' ? 'refresh' : cls === 'completed' ? 'check' : cls === 'failed' ? 'alert' : cls === 'canceled' ? 'stop' : 'clock', cls === 'running' ? 'spin' : '')}</span>
          <h2 class="detail-title">${esc(baseName(job.sourcePath))}</h2>
          <span class="kind-pill kind-${kind}">${esc(kindText)}</span>
          <span class="status-pill st-${cls}">${esc(statusLabel(job.status))}</span>
        </div>
        <p class="detail-sub" title="${esc(job.sourcePath)}">${esc(job.sourcePath)}</p>
      </div>
      <div class="detail-actions">${actions.join('')}</div>
    </div>
    <div class="detail-body">
      <div class="detail-progress">
        <div class="detail-progress-head"><span>${esc(progressTitle)}</span><strong>${pct}%</strong></div>
        <div class="progress lg"><div class="progress-bar ${cls === 'completed' ? 'done' : cls === 'failed' ? 'err' : ''}" style="width:${pct}%"></div></div>
        ${errorBanner}
      </div>

      <section>
        <h3 class="block-title">${icon('file')} 输出结果</h3>
        ${outputsHtml}
      </section>

      <section>
        <h3 class="block-title">${icon('info')} 任务明细</h3>
        <div class="meta-grid">
          ${isMux ? muxMetaHtml : convertMetaHtml}
          <div class="meta-item"><span class="meta-key">创建时间</span><span class="meta-val">${esc(formatFullDate(job.createdAt) || '—')}</span></div>
          <div class="meta-item"><span class="meta-key">更新时间</span><span class="meta-val">${esc(formatFullDate(job.updatedAt) || '—')}</span></div>
          <div class="meta-item"><span class="meta-key">耗时</span><span class="meta-val mono" id="detailElapsed">${formatDuration(jobDurationMs(job))}</span></div>
          <div class="meta-item"><span class="meta-key">任务 ID</span><span class="meta-val mono">${esc(job.id)}</span></div>
        </div>
      </section>

      ${replacementsHtml}

      <section class="log-block">
        <div class="log-head">
          <h3 class="block-title">${icon('terminal')} 运行日志</h3>
          <span class="log-meta" id="jobLogMeta"></span>
          <button class="btn btn-ghost btn-sm" type="button" data-detail-action="refresh-log">${icon('refresh')}<span>刷新日志</span></button>
          <button class="btn btn-ghost btn-sm" type="button" data-detail-action="copy-log">${icon('copy')}<span>复制</span></button>
        </div>
        <pre class="log-view" id="jobLogView" tabindex="0" aria-label="运行日志"></pre>
        <p class="field-error" id="jobLogError" hidden></p>
      </section>
    </div>`;

  renderLog();
}

function renderLog() {
  const view = $('jobLogView');
  if (!view) return;
  const id = state.selectedJobId;
  const hasLog = !!id && state.log.jobId === id;
  const loading = !!id && state.logLoadingId === id;
  const text = hasLog ? state.log.text : '';
  view.textContent = text || (loading ? '正在读取日志…' : '（暂无日志）');
  const errorEl = $('jobLogError');
  if (errorEl) {
    const message = hasLog ? state.log.error : '';
    errorEl.hidden = !message;
    errorEl.textContent = message ? '读取日志失败：' + message : '';
  }
  const meta = $('jobLogMeta');
  if (meta) {
    const job = state.jobs.find((item) => item.id === id);
    const parts = [];
    if (hasLog && state.log.loadedAt) parts.push('更新于 ' + formatClock(new Date(state.log.loadedAt)));
    if (job && isActiveStatus(job.status)) parts.push('自动刷新');
    if (loading) parts.push('读取中…');
    meta.textContent = parts.join(' · ');
  }
  if (state.logAutoScroll) view.scrollTop = view.scrollHeight;
  else view.scrollTop = state.logScrollTop;
}

function mergeJob(job) {
  if (!job || typeof job.id !== 'string') return;
  const index = state.jobs.findIndex((item) => item.id === job.id);
  if (index >= 0) state.jobs[index] = job; else state.jobs.unshift(job);
  state.jobStatuses[job.id] = job.status;
}

async function fetchJobDetail(id) {
  if (!id) return;
  const epoch = state.jobsEpoch;
  try {
    const job = await api(`/jobs/${encodeURIComponent(id)}`);
    if (epoch !== state.jobsEpoch) return;
    if (!job || typeof job.id !== 'string') return;
    mergeJob(job);
    if (state.selectedJobId === job.id) state.detailJob = job;
    renderJobs();
    renderDetail();
    updateRunPanel();
    updateNavBadge();
  } catch (error) {
    if (epoch !== state.jobsEpoch) return;
    if (error?.code === 'network_error') setConnection('offline', error);
    if (error?.code === 'job_not_found' && state.selectedJobId === id) {
      state.selectedJobId = null;
      state.detailJob = null;
      resetLogState();
      renderJobs();
      renderDetail(true);
      renderLog();
    }
  }
}

async function fetchJobLog(id) {
  if (!id) return;
  const epoch = state.jobsEpoch;
  if (state.logLoadingId === id) { state.logPendingId = id; return; }
  state.logLoadingId = id;
  renderLog();
  try {
    const text = await api(`/jobs/${encodeURIComponent(id)}/log?tail=600`, { raw: true });
    if (epoch !== state.jobsEpoch) return;
    if (state.selectedJobId === id) state.log = { jobId: id, text: text || '', error: null, loadedAt: Date.now() };
  } catch (error) {
    if (epoch !== state.jobsEpoch) return;
    if (error?.code === 'network_error') setConnection('offline', error);
    if (state.selectedJobId === id) {
      state.log = { jobId: id, text: state.log.jobId === id ? state.log.text : '', error: error?.message || String(error), loadedAt: Date.now() };
    }
  } finally {
    if (epoch === state.jobsEpoch) {
      if (state.logLoadingId === id) state.logLoadingId = null;
      renderLog();
      if (state.logPendingId === id) {
        state.logPendingId = null;
        if (state.selectedJobId === id) fetchJobLog(id);
      }
    }
  }
}

function applyJobs(rawJobs, opts = {}) {
  const list = (Array.isArray(rawJobs) ? rawJobs : []).filter((job) => job && typeof job.id === 'string');
  const prevStatuses = state.jobStatuses || {};
  const nextStatuses = {};
  for (const job of list) nextStatuses[job.id] = job.status;
  state.jobStatuses = nextStatuses;
  state.jobs = list;
  state.jobsLoaded = true;
  state.jobsError = null;

  const local = { needDetail: !!opts.forceDetail || !!opts.withDetail, needLog: !!opts.needLog || !!opts.withDetail };
  if (state.selectedJobId && !list.some((job) => job.id === state.selectedJobId)) {
    state.selectedJobId = null;
    state.detailJob = null;
    state.detailSignature = '';
    resetLogState();
  }
  if (state.view === 'jobs') {
    const visible = list.filter((job) => jobMatchesFilter(job));
    if (state.selectedJobId && !visible.some((job) => job.id === state.selectedJobId)) {
      state.selectedJobId = null;
      state.detailJob = null;
      state.detailSignature = '';
      resetLogState();
    }
    if (!state.selectedJobId && visible.length) {
      state.selectedJobId = visible[0].id;
      state.detailJob = visible[0];
      state.detailSignature = '';
      resetLogState();
      local.needDetail = true;
      local.needLog = true;
    }
  }
  let finalLogJobId = null;
  const selectedJob = state.selectedJobId ? list.find((job) => job.id === state.selectedJobId) : null;
  if (selectedJob) {
    state.detailJob = selectedJob;
    const becameInactive = isActiveStatus(prevStatuses[selectedJob.id]) && !isActiveStatus(selectedJob.status);
    if (becameInactive) { local.needDetail = true; local.needLog = true; finalLogJobId = selectedJob.id; }
    if (state.view === 'jobs' && isActiveStatus(selectedJob.status)) local.needLog = true;
    else if (state.view === 'jobs' && state.log.jobId !== selectedJob.id) local.needLog = true;
  }

  renderJobs();
  renderDetail();
  renderLog();
  updateRunPanel();
  updateNavBadge();

  if (state.view === 'jobs' && state.selectedJobId) {
    if (local.needDetail) fetchJobDetail(state.selectedJobId);
    if (local.needLog) fetchJobLog(state.selectedJobId);
    else if (state.log.jobId === state.selectedJobId) renderLog();
  }
  // 后端在写入终态后紧接着写“完成/失败”日志，稍后再取一次，避免漏掉最后一行
  if (finalLogJobId) {
    const epoch = state.jobsEpoch;
    setTimeout(() => {
      if (epoch === state.jobsEpoch && state.selectedJobId === finalLogJobId && state.view === 'jobs' && document.visibilityState !== 'hidden') fetchJobLog(finalLogJobId);
    }, 600);
  }
}

async function doRefreshJobs(opts = {}) {
  const background = opts.background === true;
  const epoch = state.jobsEpoch;
  try {
    const jobs = await api('/jobs');
    if (epoch !== state.jobsEpoch) return false;
    if (state.connection !== 'online') setConnection('online');
    applyJobs(jobs, opts);
    return true;
  } catch (error) {
    if (epoch !== state.jobsEpoch) return false;
    state.jobsError = error;
    if (error?.code === 'network_error') setConnection('offline', error);
    renderJobs();
    renderDetail();
    if (!background) toast('error', '刷新任务失败：' + (error?.message || String(error)));
    return false;
  }
}

function refreshJobs(opts = {}) {
  if (state.jobsFetching) {
    if (!opts.force) return state.jobsFetching;
    return state.jobsFetching.catch(() => {}).then(() => refreshJobs({ ...opts, force: false }));
  }
  const promise = doRefreshJobs(opts).finally(() => {
    if (state.jobsFetching === promise) state.jobsFetching = null;
    ensurePolling();
  });
  state.jobsFetching = promise;
  return promise;
}

function ensurePolling() {
  if (state.pollTimer) { clearTimeout(state.pollTimer); state.pollTimer = null; }
  if (state.jobsClearing) return;
  if (document.visibilityState === 'hidden') return;
  if (state.connection === 'offline') return;
  if (activeJobCount() <= 0) return;
  state.pollTimer = setTimeout(() => {
    state.pollTimer = null;
    refreshJobs({ background: true });
  }, POLL_MS);
}

async function manualRefreshJobs() {
  const button = $('jobsRefreshButton');
  if (button.disabled || state.jobsClearing) return;
  const iconEl = button.querySelector('.icon');
  button.disabled = true;
  iconEl?.classList.add('spin');
  try {
    await refreshJobs({ force: true, withDetail: true, forceDetail: true, needLog: true });
  } finally {
    button.disabled = false;
    iconEl?.classList.remove('spin');
  }
}

async function confirmAndClearJobs() {
  if (state.jobsClearing) return;
  const ended = endedJobCount();
  if (!ended) {
    toast('info', '没有可清理的已结束任务。');
    return;
  }
  const confirmed = await openConfirmDialog({
    title: '清空已结束任务',
    message: '将删除所有管理员共享的全部已结束任务及其日志。列表只显示最近 200 条，未显示的历史也会清空。',
    notes: [
      '等待和运行中的任务会保留。',
      '源文件和成品不会被删除。'
    ],
    confirmLabel: '确认清空',
    cancelLabel: '取消',
    danger: true
  });
  if (!confirmed || state.jobsClearing) return;
  await clearFinishedJobs();
}

async function clearFinishedJobs() {
  if (state.jobsClearing) return;
  state.jobsClearing = true;
  updateJobsClearButton();
  if (state.pollTimer) { clearTimeout(state.pollTimer); state.pollTimer = null; }
  state.jobsEpoch += 1;
  state.logLoadingId = null;
  state.logPendingId = null;
  try {
    const result = await api('/jobs/clear', { method: 'POST', body: { confirm: true } });
    const removed = Math.max(0, Number(result?.removed) || 0);
    const logFailures = Math.max(0, Number(result?.logFailures) || 0);
    state.jobsEpoch += 1;
    if (state.pollTimer) { clearTimeout(state.pollTimer); state.pollTimer = null; }
    const remaining = state.jobs.filter((job) => isActiveStatus(job.status));
    state.jobs = remaining;
    state.jobStatuses = {};
    for (const job of remaining) state.jobStatuses[job.id] = job.status;
    state.selectedJobId = null;
    state.detailJob = null;
    state.detailSignature = '';
    state.logLoadingId = null;
    state.logPendingId = null;
    resetLogState();
    state.jobsError = null;
    renderJobs();
    renderDetail(true);
    renderLog();
    updateRunPanel();
    updateNavBadge();
    if (logFailures > 0) {
      toast('error', `已清理 ${removed} 个已结束任务，但有 ${logFailures} 个日志清理失败，请检查日志目录权限。`, { duration: 8000 });
    } else {
      toast('success', `已清理 ${removed} 个已结束任务及其日志。`);
    }
    await refreshJobs({ force: true, withDetail: true, forceDetail: true, needLog: true });
  } catch (error) {
    if (error?.code === 'network_error') setConnection('offline', error);
    toast('error', '清空任务失败：' + (error?.message || String(error)));
    renderJobs();
    renderLog();
  } finally {
    state.jobsClearing = false;
    updateJobsClearButton();
    renderJobs();
    renderLog();
    ensurePolling();
  }
}

async function cancelJob(id) {
  if (!id || state.jobActionBusy.has(id)) return;
  state.jobActionBusy.add(id);
  renderJobs();
  renderDetail(true);
  try {
    await api(`/jobs/${encodeURIComponent(id)}/cancel`, { method: 'POST', body: {} });
    toast('info', '已请求取消任务');
    await refreshJobs({ force: true, withDetail: true, forceDetail: true, needLog: true });
  } catch (error) {
    if (error?.code === 'network_error') setConnection('offline', error);
    toast('error', '取消失败：' + (error?.message || String(error)));
  } finally {
    state.jobActionBusy.delete(id);
    renderJobs();
    renderDetail(true);
    ensurePolling();
  }
}

async function retryJob(id) {
  if (!id || state.jobActionBusy.has(id) || state.jobsClearing) return;
  const target = state.jobs.find((item) => item.id === id) || (state.detailJob && state.detailJob.id === id ? state.detailJob : null);
  if (!target) return;
  const overwrite = isOverwriteMuxJob(target);
  if (overwrite) {
    if (target.status === 'completed') {
      toast('info', '已完成的覆盖任务禁止重试。');
      return;
    }
    if (!['failed', 'canceled'].includes(target.status)) return;
    const example = target.sourcePath || (Array.isArray(target.outputs) && target.outputs[0]) || '—';
    const confirmed = await openConfirmDialog({
      title: '确认重试覆盖任务',
      message: `即将重试 1 个覆盖封装任务，完成后将再次直接覆盖以下源视频（不保留原文件，无备份）：`,
      examples: [example],
      warning: '覆盖后，原文件无法恢复。',
      confirmLabel: '确认重试覆盖',
      cancelLabel: '取消',
      danger: true
    });
    if (!confirmed || state.jobsClearing) return;
    const latest = state.jobs.find((item) => item.id === id);
    if (!latest) return;
    if (isOverwriteMuxJob(latest) && latest.status === 'completed') {
      toast('info', '已完成的覆盖任务禁止重试。');
      return;
    }
  }
  if (state.jobActionBusy.has(id)) return;
  const epoch = state.jobsEpoch;
  state.jobActionBusy.add(id);
  renderJobs();
  renderDetail(true);
  try {
    const job = await api(`/jobs/${encodeURIComponent(id)}/retry`, { method: 'POST', body: {} });
    if (!job || typeof job.id !== 'string') throw new ApiError('重试接口未返回任务信息。', 'retry_failed');
    if (epoch !== state.jobsEpoch) return;
    mergeJob(job);
    state.jobsLoaded = true;
    state.jobsError = null;
    state.runFocusId = job.id;
    if (!['all', 'active'].includes(state.prefs.jobFilter)) {
      state.prefs.jobFilter = 'active';
      savePrefs();
    }
    if (state.view === 'jobs') {
      state.selectedJobId = job.id;
      state.detailJob = job;
      state.detailSignature = '';
      resetLogState();
      renderDetail(true);
      fetchJobLog(job.id);
    }
    renderJobs();
    renderDetail();
    updateRunPanel();
    updateNavBadge();
    toast('success', '任务已重新加入队列');
    await refreshJobs({ force: true, withDetail: state.view === 'jobs', needLog: state.view === 'jobs' });
  } catch (error) {
    if (epoch !== state.jobsEpoch) return;
    if (error?.code === 'network_error') setConnection('offline', error);
    toast('error', '重试失败：' + (error?.message || String(error)));
  } finally {
    state.jobActionBusy.delete(id);
    renderJobs();
    renderDetail(true);
    ensurePolling();
  }
}

async function openOutputLocation(job) {
  if (!job) return;
  const parentDir = job.outputDirectory || '';
  const isMux = jobKind(job) === 'mux';
  const overwrite = isOverwriteMuxJob(job);
  const targetDir = isMux && job.status === 'completed'
    ? (overwrite ? (parentPath(job.sourcePath) || parentDir) : (parentDir ? joinChildPath(parentDir, MUX_SUBDIR) : ''))
    : parentDir;
  const showDir = targetDir || '—';
  const sdk = await getSdk();
  if (!sdk || typeof sdk.openFileManager !== 'function') {
    toast('info', '当前环境不支持打开飞牛文件管理器。输出目录：' + showDir, { duration: 6000 });
    return;
  }
  try {
    await sdk.ready();
    if (sdk.isStandaloneWeb) {
      toast('info', '当前为独立页面，无法调起飞牛文件管理器。输出目录：' + showDir, { duration: 6000 });
      return;
    }
    if (!targetDir) {
      toast('info', '该任务没有可打开的输出目录。');
      return;
    }
    await sdk.openFileManager(targetDir);
  } catch (error) {
    toast('error', '打开输出位置失败：' + (error?.message || String(error)));
  }
}

async function copyText(text) {
  if (!text) return false;
  try {
    if (navigator.clipboard && window.isSecureContext) { await navigator.clipboard.writeText(text); return true; }
  } catch { /* fall through */ }
  try {
    const area = document.createElement('textarea');
    area.value = text;
    area.setAttribute('readonly', '');
    area.style.position = 'fixed';
    area.style.top = '-1000px';
    area.style.opacity = '0';
    document.body.appendChild(area);
    area.select();
    const ok = document.execCommand('copy');
    area.remove();
    return ok;
  } catch { return false; }
}

function currentDetailJob() {
  if (!state.selectedJobId) return null;
  return (state.detailJob && state.detailJob.id === state.selectedJobId ? state.detailJob : null) || state.jobs.find((job) => job.id === state.selectedJobId) || null;
}

/* ── SUP preview (classic worker) ────────────────────────── */

function destroyPreviewWorker() {
  const p = state.preview;
  if (p.worker) {
    try { p.worker.terminate(); } catch { /* ignore */ }
    p.worker = null;
  }
}

function closePreviewLightbox() {
  const p = state.preview;
  p.lightbox = null;
  const dialog = $('supImageDialog');
  if (dialog && dialog.open) dialog.close();
}

function resetPreviewDoc() {
  const p = state.preview;
  closePreviewLightbox();
  p.doc.seq += 1;
  if (p.abort) { try { p.abort.abort(); } catch { /* ignore */ } p.abort = null; }
  destroyPreviewWorker();
  p.doc = { seq: p.doc.seq, path: '', status: 'idle', error: null, rows: [], videoWidth: 0, videoHeight: 0 };
  p.images.clear();
  p.needed.clear();
  p.page = 1;
}

function failPreviewDoc(seq, message) {
  const p = state.preview;
  if (seq !== p.doc.seq) return;
  p.abort = null;
  destroyPreviewWorker();
  closePreviewLightbox();
  p.doc.status = 'error';
  p.doc.error = message || '解析失败';
  p.doc.rows = [];
  p.images.clear();
  p.needed.clear();
  p.page = 1;
  renderPreviewViewer();
}

function previewPageCount() {
  return Math.max(1, Math.ceil(state.preview.doc.rows.length / PREVIEW_PAGE_SIZE));
}
function previewPageRange() {
  const rows = state.preview.doc.rows;
  const total = previewPageCount();
  const page = Math.min(Math.max(1, state.preview.page), total);
  const start = (page - 1) * PREVIEW_PAGE_SIZE;
  const end = Math.min(rows.length, start + PREVIEW_PAGE_SIZE);
  return [start, end];
}
function previewPageIndices() {
  const [start, end] = previewPageRange();
  const list = [];
  for (let i = start; i < end; i += 1) list.push(i);
  return list;
}

function requestPreviewImage(index, force = false) {
  const p = state.preview;
  if (p.doc.status !== 'ready' || !p.worker) return;
  if (!Number.isInteger(index) || index < 0 || index >= p.doc.rows.length) return;
  const existing = p.images.get(index);
  if (existing && (existing.status === 'loading' || existing.status === 'ready')) return;
  p.images.set(index, { status: 'loading', width: 0, height: 0, imageData: null, error: null });
  try {
    p.worker.postMessage({ type: 'render', index });
  } catch (error) {
    p.images.set(index, { status: 'error', width: 0, height: 0, imageData: null, error: error?.message || String(error) });
    updatePreviewThumb(index);
    if (p.lightbox && p.lightbox.index === index) renderLightbox();
  }
}

function syncNeededImages() {
  const p = state.preview;
  if (p.doc.status !== 'ready') return;
  const next = new Set(previewPageIndices());
  if (p.lightbox) next.add(p.lightbox.index);
  p.needed = next;
  for (const key of [...p.images.keys()]) {
    if (!next.has(key)) p.images.delete(key);
  }
  for (const index of next) requestPreviewImage(index);
}

function fillPreviewThumb(btn, index) {
  const p = state.preview;
  const row = p.doc.rows[index];
  const img = p.images.get(index);
  btn.classList.remove('is-loading', 'is-error', 'is-ready');
  btn.textContent = '';
  if (img && img.status === 'ready') {
    btn.classList.add('is-ready');
    const canvas = document.createElement('canvas');
    canvas.width = img.width;
    canvas.height = img.height;
    canvas.className = 'pv-canvas';
    try { canvas.getContext('2d').putImageData(img.imageData, 0, 0); } catch { /* ignore */ }
    btn.appendChild(canvas);
  } else if (img && img.status === 'error') {
    btn.classList.add('is-error');
    const ph = document.createElement('span');
    ph.className = 'pv-thumb-ph error';
    ph.innerHTML = `${icon('alert')}<span>位图渲染失败，点击重试</span>`;
    btn.appendChild(ph);
  } else {
    btn.classList.add('is-loading');
    const ph = document.createElement('span');
    ph.className = 'pv-thumb-ph';
    ph.innerHTML = `${icon('refresh', 'spin')}<span>渲染中…</span>`;
    btn.appendChild(ph);
  }
  if (row && row.forced) {
    const forced = document.createElement('span');
    forced.className = 'pv-forced';
    forced.textContent = '强制';
    btn.appendChild(forced);
  }
}

function updatePreviewThumb(index) {
  if (state.view !== 'preview') return;
  const btn = $('viewerBody').querySelector(`.pv-thumb[data-index="${index}"]`);
  if (btn) fillPreviewThumb(btn, index);
}

function buildLightboxState(iconName, text, retry = false, spin = false) {
  const wrap = document.createElement('div');
  wrap.className = 'pv-lightbox-state' + (!spin && iconName === 'alert' ? ' error' : '');
  wrap.innerHTML = `${icon(iconName, spin ? 'spin' : '')}<span></span>`;
  wrap.querySelector('span').textContent = text;
  if (retry) {
    const button = document.createElement('button');
    button.type = 'button';
    button.className = 'btn btn-soft btn-sm';
    button.dataset.pvAction = 'retry-image';
    button.innerHTML = `${icon('refresh')}<span>重试渲染</span>`;
    wrap.appendChild(button);
  }
  return wrap;
}

function layoutLightboxCanvas() {
  const p = state.preview;
  const lb = p.lightbox;
  const dialog = $('supImageDialog');
  if (!lb || !dialog || !dialog.open) return;
  const img = p.images.get(lb.index);
  const stage = $('supImageStage');
  const canvas = stage ? stage.querySelector('canvas.pv-lightbox-canvas') : null;
  if (!img || img.status !== 'ready' || !canvas) return;
  canvas.width = img.width;
  canvas.height = img.height;
  try { canvas.getContext('2d').putImageData(img.imageData, 0, 0); } catch { /* ignore */ }
  const availW = Math.max(120, stage.clientWidth - 34);
  const availH = Math.max(140, Math.min(window.innerHeight * 0.58, 640));
  const scale = Math.min(Math.min(availW / img.width, availH / img.height), 4);
  if (scale > 1.02) {
    canvas.style.width = Math.max(1, Math.round(img.width * scale)) + 'px';
    canvas.style.height = Math.max(1, Math.round(img.height * scale)) + 'px';
    canvas.style.maxWidth = 'none';
    canvas.style.maxHeight = 'none';
  } else {
    canvas.style.width = '';
    canvas.style.height = '';
    canvas.style.maxWidth = Math.round(availW) + 'px';
    canvas.style.maxHeight = Math.round(availH) + 'px';
  }
}

function renderLightbox() {
  const p = state.preview;
  const lb = p.lightbox;
  if (!lb) return;
  const dialog = $('supImageDialog');
  if (!dialog || !dialog.open) return;
  const idx = lb.index;
  const doc = p.doc;
  const row = doc.rows[idx];
  const [start, end] = previewPageRange();
  $('supImageTitle').textContent = row ? `第 ${idx + 1} 行 · 字幕位图` : '字幕位图';
  $('supImageSub').textContent = row
    ? `${formatPtsTime(row.startMs)} → ${formatPtsTime(row.endMs)} · 时长 ${formatPtsDuration(row.endMs - row.startMs)}`
    : '';
  $('supImagePrevButton').disabled = !row || idx <= start;
  $('supImageNextButton').disabled = !row || idx >= end - 1;
  const stage = $('supImageStage');
  const meta = $('supImageMeta');
  stage.textContent = '';
  meta.textContent = '';
  if (!row) {
    stage.appendChild(buildLightboxState('alert', '字幕行不存在。'));
    return;
  }
  const img = p.images.get(idx);
  const videoText = doc.videoWidth && doc.videoHeight ? `${doc.videoWidth}×${doc.videoHeight}` : '分辨率未知';
  if (img && img.status === 'ready') {
    const canvas = document.createElement('canvas');
    canvas.className = 'pv-lightbox-canvas';
    canvas.setAttribute('role', 'img');
    canvas.setAttribute('aria-label', `第 ${idx + 1} 行字幕位图，${img.width}×${img.height} 像素`);
    stage.appendChild(canvas);
    layoutLightboxCanvas();
    meta.textContent = `位图 ${img.width}×${img.height} px · 视频 ${videoText} · 第 ${idx + 1} 行${row.forced ? ' · 强制显示' : ''}`;
  } else if (img && img.status === 'error') {
    stage.appendChild(buildLightboxState('alert', `位图渲染失败：${img.error || '未知错误'}`, true));
    meta.textContent = `第 ${idx + 1} 行 · 视频 ${videoText}`;
  } else {
    stage.appendChild(buildLightboxState('refresh', `正在渲染第 ${idx + 1} 行位图…`, false, true));
    meta.textContent = `第 ${idx + 1} 行 · 位图 ${row.width}×${row.height} px · 视频 ${videoText}`;
  }
}

function openPreviewLightbox(index) {
  const p = state.preview;
  if (p.doc.status !== 'ready' || !p.doc.rows[index]) return;
  p.lightbox = { index };
  if (!p.needed.has(index)) p.needed.add(index);
  requestPreviewImage(index);
  const dialog = $('supImageDialog');
  if (!dialog.open) dialog.showModal();
  renderLightbox();
}

function stepPreviewLightbox(delta) {
  const p = state.preview;
  const lb = p.lightbox;
  if (!lb) return;
  const [start, end] = previewPageRange();
  const next = Math.min(end - 1, Math.max(start, lb.index + delta));
  if (next === lb.index) return;
  lb.index = next;
  requestPreviewImage(next);
  renderLightbox();
}

function onPreviewLightboxClosed() {
  const p = state.preview;
  const had = !!p.lightbox;
  p.lightbox = null;
  if (had && p.doc.status === 'ready') syncNeededImages();
}

function createPreviewWorker(seq) {
  let worker;
  try {
    worker = new Worker(new URL('./pgs-worker.js', document.baseURI));
  } catch (error) {
    failPreviewDoc(seq, '无法创建字幕解析 Worker：' + (error?.message || String(error)));
    return null;
  }
  const p = state.preview;
  p.worker = worker;
  worker.onmessage = (event) => onPreviewWorkerMessage(seq, event);
  worker.onerror = (event) => {
    if (event && typeof event.preventDefault === 'function') event.preventDefault();
    if (seq !== p.doc.seq) return;
    const message = event && event.message ? String(event.message) : '无法加载字幕解析 Worker（pgs-worker.js），请确认文件已部署。';
    if (p.doc.status !== 'ready') {
      failPreviewDoc(seq, message);
      return;
    }
    let affected = false;
    for (const [idx, img] of [...p.images.entries()]) {
      if (img.status === 'loading') {
        p.images.set(idx, { status: 'error', width: 0, height: 0, imageData: null, error: message });
        updatePreviewThumb(idx);
        affected = true;
      }
    }
    if (p.lightbox) renderLightbox();
    if (affected) toast('error', '字幕位图渲染失败：' + message);
  };
  worker.onmessageerror = () => {
    if (seq !== p.doc.seq) return;
    if (p.doc.status !== 'ready') failPreviewDoc(seq, '字幕 Worker 返回了无法读取的数据。');
  };
  return worker;
}

function onPreviewWorkerMessage(seq, event) {
  const p = state.preview;
  if (seq !== p.doc.seq) return;
  const msg = event ? event.data : null;
  if (!msg || typeof msg !== 'object' || typeof msg.type !== 'string') return;
  if (msg.type === 'ready') {
    const rows = (Array.isArray(msg.rows) ? msg.rows : []).map((row) => {
      const startMs = Math.max(0, Math.round(Number(row?.startMs) || 0));
      const endMs = Math.max(startMs, Math.round(Number(row?.endMs) || 0));
      return {
        startMs,
        endMs,
        width: Math.max(0, Math.round(Number(row?.width) || 0)),
        height: Math.max(0, Math.round(Number(row?.height) || 0)),
        forced: Boolean(row?.forced)
      };
    });
    p.doc.status = 'ready';
    p.doc.error = null;
    p.doc.rows = rows;
    p.doc.videoWidth = Math.max(0, Math.round(Number(msg.videoWidth) || 0));
    p.doc.videoHeight = Math.max(0, Math.round(Number(msg.videoHeight) || 0));
    p.page = 1;
    p.images.clear();
    p.needed.clear();
    const jump = $('viewerJumpInput');
    if (jump) { jump.classList.remove('invalid'); jump.value = ''; }
    renderPreviewViewer();
    return;
  }
  if (msg.type === 'image') {
    const index = Number(msg.index);
    const width = Number(msg.width);
    const height = Number(msg.height);
    const rgba = msg.rgba;
    if (!Number.isInteger(index) || !Number.isInteger(width) || !Number.isInteger(height) || width <= 0 || height <= 0) return;
    if (!(rgba instanceof ArrayBuffer) || rgba.byteLength < width * height * 4) return;
    if (!p.needed.has(index)) return;
    let imageData;
    try {
      imageData = new ImageData(new Uint8ClampedArray(rgba, 0, width * height * 4), width, height);
    } catch (error) {
      p.images.set(index, { status: 'error', width: 0, height: 0, imageData: null, error: '位图数据无效' });
      updatePreviewThumb(index);
      if (p.lightbox && p.lightbox.index === index) renderLightbox();
      return;
    }
    p.images.set(index, { status: 'ready', width, height, imageData, error: null });
    updatePreviewThumb(index);
    if (p.lightbox && p.lightbox.index === index) renderLightbox();
    return;
  }
  if (msg.type === 'error') {
    const message = typeof msg.message === 'string' && msg.message ? msg.message : '字幕解析失败';
    if (msg.index === undefined || msg.index === null) {
      if (p.doc.status !== 'ready') {
        failPreviewDoc(seq, message);
        return;
      }
      let affected = false;
      for (const [idx, img] of [...p.images.entries()]) {
        if (img.status === 'loading') {
          p.images.set(idx, { status: 'error', width: 0, height: 0, imageData: null, error: message });
          updatePreviewThumb(idx);
          affected = true;
        }
      }
      if (p.lightbox) renderLightbox();
      if (affected) toast('error', '字幕位图渲染失败：' + message);
      return;
    }
    const index = Number(msg.index);
    if (!Number.isInteger(index) || !p.needed.has(index)) return;
    p.images.set(index, { status: 'error', width: 0, height: 0, imageData: null, error: message });
    updatePreviewThumb(index);
    if (p.lightbox && p.lightbox.index === index) renderLightbox();
  }
}

async function openPreviewFile(path) {
  const p = state.preview;
  const target = String(path || '');
  if (!target) return;
  closePreviewLightbox();
  destroyPreviewWorker();
  if (p.abort) { try { p.abort.abort(); } catch { /* ignore */ } p.abort = null; }
  const seq = p.doc.seq + 1;
  p.doc = { seq, path: target, status: 'loading', error: null, rows: [], videoWidth: 0, videoHeight: 0 };
  p.selectedPath = target;
  p.page = 1;
  p.images.clear();
  p.needed.clear();
  const jump = $('viewerJumpInput');
  if (jump) { jump.classList.remove('invalid'); jump.value = ''; }
  renderPreviewAll({ keepListScroll: true });
  const controller = new AbortController();
  p.abort = controller;
  let blob;
  try {
    blob = await apiBinary('/media/sup', { path: target }, controller.signal);
  } catch (error) {
    if (seq !== p.doc.seq) return;
    p.abort = null;
    if (error && error.name === 'AbortError') return;
    if (error?.code === 'network_error') setConnection('offline', error);
    failPreviewDoc(seq, error?.message || String(error));
    return;
  }
  if (seq !== p.doc.seq) return;
  p.abort = null;
  if (!(blob instanceof Blob) || blob.size === 0) {
    failPreviewDoc(seq, 'SUP 文件为空，无法解析。');
    return;
  }
  if (blob.size > PREVIEW_MAX_BYTES) {
    failPreviewDoc(seq, 'SUP 文件超过 512 MiB 上限，无法在浏览器中解析。');
    return;
  }
  const worker = createPreviewWorker(seq);
  if (!worker) return;
  try {
    worker.postMessage({ type: 'open', blob });
  } catch (error) {
    failPreviewDoc(seq, '无法把字幕数据发送给解析 Worker：' + (error?.message || String(error)));
  }
}

function selectPreviewFile(path) {
  const p = state.preview;
  if (!path) return;
  if (p.selectedPath === path && p.doc.path === path && p.doc.status !== 'error') return;
  openPreviewFile(path);
}

function setSupEmpty(variant, detail = '') {
  const art = $('supEmptyArt');
  const title = $('supEmptyTitle');
  const desc = $('supEmptyDesc');
  const actions = $('supEmptyActions');
  actions.textContent = '';
  const badge = (name, spin = false) => { art.innerHTML = `<div class="empty-badge">${icon(name, spin ? 'spin' : '')}</div>`; };
  const addAction = (label, cls, iconName, handler) => {
    const button = document.createElement('button');
    button.type = 'button';
    button.className = `btn ${cls} btn-sm`;
    button.innerHTML = `${icon(iconName)}<span></span>`;
    button.querySelector('span').textContent = label;
    button.addEventListener('click', handler);
    actions.appendChild(button);
  };
  if (variant === 'no-dir') {
    badge('folder-open');
    title.textContent = '还没有 SUP 目录';
    desc.textContent = '默认使用工作台输出目录；也可以临时切换目录，不会修改工作台设置。';
    addAction('选择目录', 'btn-primary', 'folder-open', () => openDirDialog('preview'));
  } else if (variant === 'loading') {
    badge('refresh', true);
    title.textContent = '正在读取 SUP 列表…';
    desc.textContent = '仅列出当前目录的 .sup 文件，最多 2000 个。';
  } else if (variant === 'error') {
    badge('alert');
    title.textContent = '读取 SUP 列表失败';
    desc.textContent = detail || '无法读取该目录，请稍后重试。';
    addAction('重试', 'btn-primary', 'refresh', () => loadPreviewList({ selectFirst: true }));
    addAction('切换目录', 'btn-ghost', 'switch', () => openDirDialog('preview'));
  } else if (variant === 'empty') {
    badge('file-sub');
    title.textContent = '目录中没有 .sup 文件';
    desc.textContent = '当前目录下没有 .sup 文件。可重新读取，或临时切换到其他目录。';
    addAction('刷新', 'btn-primary', 'refresh', () => loadPreviewList({ selectFirst: true }));
    addAction('切换目录', 'btn-ghost', 'switch', () => openDirDialog('preview'));
  } else if (variant === 'no-match') {
    badge('search');
    title.textContent = '没有匹配的 SUP 文件';
    desc.textContent = '没有符合当前搜索条件的文件，请调整关键词或清空搜索。';
    addAction('清空搜索', 'btn-ghost', 'close', () => {
      state.preview.search = '';
      renderPreviewList({ resetScroll: true });
      $('supSearch').focus();
    });
  }
}

function renderPreviewList(opts = {}) {
  const p = state.preview;
  const listEl = $('supList');
  const prevScroll = listEl.scrollTop;
  const searchInput = $('supSearch');
  if (document.activeElement !== searchInput && searchInput.value !== p.search) searchInput.value = p.search;
  $('supSearchClear').hidden = !p.search;
  searchInput.disabled = !p.directory;
  $('supRefreshButton').disabled = p.loading || !p.directory;
  $('supRefreshIcon').classList.toggle('spin', p.loading);
  $('supDirButton').disabled = false;
  const dirPath = $('supDirPath');
  dirPath.textContent = p.directory || '未选择目录';
  dirPath.title = p.directory || '';
  const tag = $('supDirTag');
  if (p.directory && p.followOutput) {
    tag.hidden = false;
    tag.textContent = '工作台输出目录';
    tag.title = '正在跟随工作台输出目录；临时切换不会修改工作台设置';
  } else {
    tag.hidden = true;
  }
  const out = String(state.settings.outputDirectory || '').trim();
  const resetButton = $('supDirResetButton');
  resetButton.hidden = !(!p.followOutput && out);
  resetButton.title = out ? '恢复跟随工作台输出目录：' + out : '';

  const query = p.search.trim().toLowerCase();
  const visible = query
    ? p.files.filter((file) => String(file.name).toLowerCase().includes(query) || String(file.path).toLowerCase().includes(query))
    : p.files;

  let summary;
  if (!p.directory) summary = '尚未选择 SUP 目录';
  else if (p.loading && !p.loaded) summary = '正在读取 SUP 列表…';
  else if (p.error && !p.loaded) summary = '读取失败';
  else if (!p.loaded) summary = '等待读取';
  else if (!p.files.length) summary = '未发现 .sup 文件';
  else summary = `${p.files.length} 个 SUP 文件${query ? ` · 匹配 ${visible.length} 个` : ''}`;
  $('supListSummary').textContent = summary;

  const tableWrap = $('supTableWrap');
  const empty = $('supEmpty');
  let variant = null;
  if (!p.directory) variant = 'no-dir';
  else if ((p.loading && !p.loaded) || (!p.loaded && !p.error && !p.loading && !p.files.length)) variant = 'loading';
  else if (p.error && !p.loaded) variant = 'error';
  else if (!p.files.length) variant = 'empty';
  else if (!visible.length) variant = 'no-match';

  if (variant) {
    tableWrap.hidden = true;
    empty.hidden = false;
    setSupEmpty(variant, p.error || '');
    return;
  }

  empty.hidden = true;
  tableWrap.hidden = false;
  listEl.textContent = '';
  const fragment = document.createDocumentFragment();
  for (const file of visible) {
    const selected = p.selectedPath === file.path;
    const row = document.createElement('div');
    row.className = 'sup-row' + (selected ? ' selected' : '');
    row.setAttribute('role', 'option');
    row.setAttribute('aria-selected', selected ? 'true' : 'false');
    row.tabIndex = 0;
    row.dataset.path = file.path;
    row.title = file.path;
    row.innerHTML = `<span class="sup-row-ic" aria-hidden="true">${icon('file-sub')}</span>`
      + `<span class="sup-row-text"><span class="sup-row-name"></span><span class="sup-row-meta"></span></span>`
      + `<span class="sup-row-mark" aria-hidden="true">${icon('check')}</span>`;
    row.querySelector('.sup-row-name').textContent = file.name;
    const modified = formatDate(file.modified);
    row.querySelector('.sup-row-meta').textContent = `${formatSize(file.size)}${modified !== '—' ? ' · ' + modified : ''}`;
    fragment.appendChild(row);
  }
  listEl.appendChild(fragment);
  listEl.scrollTop = opts.resetScroll ? 0 : prevScroll;
}

function resetPreviewForDirectoryChange(dir) {
  const p = state.preview;
  p.listSeq += 1;
  if (p.listAbort) { try { p.listAbort.abort(); } catch { /* ignore */ } p.listAbort = null; }
  p.directory = dir;
  p.files = [];
  p.loaded = false;
  p.loading = false;
  p.error = null;
  p.search = '';
  p.selectedPath = null;
  resetPreviewDoc();
}

async function loadPreviewList(opts = {}) {
  const p = state.preview;
  const directory = p.directory;
  if (!directory) return null;
  if (p.listAbort) { try { p.listAbort.abort(); } catch { /* ignore */ } p.listAbort = null; }
  const seq = ++p.listSeq;
  const controller = new AbortController();
  p.listAbort = controller;
  p.loading = true;
  p.error = null;
  renderPreviewList({ resetScroll: !!opts.resetScroll });
  try {
    const raw = await api('/media/list', {
      method: 'POST',
      body: { directory, extension: 'sup' },
      signal: controller.signal
    });
    if (seq !== p.listSeq || !samePath(directory, p.directory)) return null;
    const list = normalizeSourceFiles(raw);
    p.listAbort = null;
    p.loading = false;
    p.loaded = true;
    p.error = null;
    p.files = list;
    const wantedPath = typeof opts.selectPath === 'string' && opts.selectPath ? opts.selectPath : null;
    const wanted = wantedPath ? list.find((file) => file.path === wantedPath) || null : null;
    const current = p.selectedPath ? list.find((file) => file.path === p.selectedPath) || null : null;
    if (wanted) {
      openPreviewFile(wanted.path);
    } else if (current) {
      if (opts.reloadSelected) openPreviewFile(current.path);
      else renderPreviewAll({ keepListScroll: true });
    } else if (opts.selectFirst !== false && list.length) {
      openPreviewFile(list[0].path);
    } else {
      resetPreviewDoc();
      p.selectedPath = null;
      renderPreviewAll({ keepListScroll: true });
    }
    return list;
  } catch (error) {
    if (seq !== p.listSeq) return null;
    p.listAbort = null;
    p.loading = false;
    p.loaded = false;
    p.files = [];
    if (error && error.name === 'AbortError') return null;
    if (error?.code === 'network_error') setConnection('offline', error);
    p.error = error?.message || String(error);
    resetPreviewDoc();
    p.selectedPath = null;
    renderPreviewAll();
    return null;
  }
}

function setPreviewDirectory(path, opts = {}) {
  const p = state.preview;
  const clean = String(path || '').trim();
  p.followOutput = opts.follow === true;
  resetPreviewForDirectoryChange(clean);
  renderPreviewAll();
  if (clean && state.view === 'preview') {
    return loadPreviewList({ selectFirst: opts.selectFirst !== false, selectPath: opts.selectPath || null });
  }
  return Promise.resolve(null);
}

function syncPreviewDirectoryFromSettings() {
  const p = state.preview;
  if (!p.followOutput) return false;
  const out = String(state.settings.outputDirectory || '').trim();
  if (samePath(p.directory, out)) return false;
  resetPreviewForDirectoryChange(out);
  return true;
}

function enterPreviewView(opts = {}) {
  if (opts.skipPreviewLoad) { renderPreviewAll(); return; }
  syncPreviewDirectoryFromSettings();
  renderPreviewAll();
  const p = state.preview;
  if (p.directory && !p.loaded && !p.loading) loadPreviewList({ selectFirst: true });
}

function buildViewerState(iconName, title, desc, actions = [], opts = {}) {
  const wrap = document.createElement('div');
  wrap.className = 'pv-state';
  const art = document.createElement('div');
  art.className = 'empty-art small';
  art.innerHTML = `<div class="empty-badge">${icon(iconName, opts.spin ? 'spin' : '')}</div>`;
  const heading = document.createElement('h3');
  heading.textContent = title;
  const text = document.createElement('p');
  text.textContent = desc;
  wrap.append(art, heading, text);
  if (actions.length) {
    const box = document.createElement('div');
    box.className = 'empty-actions';
    for (const action of actions) {
      const button = document.createElement('button');
      button.type = 'button';
      button.className = `btn ${action.cls || 'btn-ghost'} btn-sm`;
      button.innerHTML = `${icon(action.icon || 'refresh')}<span></span>`;
      button.querySelector('span').textContent = action.label;
      button.addEventListener('click', action.run);
      box.appendChild(button);
    }
    wrap.appendChild(box);
  }
  return wrap;
}

function buildPreviewRow(row, index) {
  const el = document.createElement('div');
  el.className = 'pv-row' + (row.forced ? ' forced' : '');
  el.dataset.index = String(index);
  el.setAttribute('role', 'row');
  const num = document.createElement('span');
  num.className = 'pv-cell pv-num';
  num.textContent = String(index + 1).padStart(3, '0');
  const start = document.createElement('span');
  start.className = 'pv-cell pv-start mono';
  start.textContent = formatPtsTime(row.startMs);
  start.title = `开始：${row.startMs} ms`;
  const end = document.createElement('span');
  end.className = 'pv-cell pv-end mono';
  end.textContent = formatPtsTime(row.endMs);
  end.title = `结束：${row.endMs} ms`;
  const dur = document.createElement('span');
  dur.className = 'pv-cell pv-dur mono';
  dur.textContent = formatPtsDuration(row.endMs - row.startMs);
  dur.title = `时长：${Math.max(0, row.endMs - row.startMs)} ms`;
  const cell = document.createElement('span');
  cell.className = 'pv-cell pv-canvas-cell';
  const btn = document.createElement('button');
  btn.type = 'button';
  btn.className = 'pv-thumb';
  btn.dataset.pvAction = 'zoom';
  btn.dataset.index = String(index);
  btn.setAttribute('aria-label', `查看第 ${index + 1} 行字幕位图大图`);
  btn.title = `第 ${index + 1} 行 · ${row.width}×${row.height} px${row.forced ? ' · 强制显示' : ''} · 点击查看大图`;
  cell.appendChild(btn);
  fillPreviewThumb(btn, index);
  el.append(num, start, end, dur, cell);
  return el;
}

function renderPreviewViewer() {
  const p = state.preview;
  const doc = p.doc;
  const titleEl = $('viewerTitle');
  const subEl = $('viewerSub');
  const metaEl = $('viewerMeta');
  const toolbar = $('viewerToolbar');
  const body = $('viewerBody');
  const foot = $('viewerFoot');
  const file = p.selectedPath ? p.files.find((item) => item.path === p.selectedPath) || null : null;

  let title = '选择 SUP 文件';
  let sub = '从左侧选择 .sup 文件，查看起止时间、时长与实际位图';
  if (doc.status === 'loading' || doc.status === 'ready' || doc.status === 'error') {
    title = doc.path ? baseName(doc.path) : 'SUP 文件';
    sub = doc.path || '';
  }
  titleEl.textContent = title;
  titleEl.title = doc.path || '';
  subEl.textContent = sub;
  subEl.title = doc.path || '';

  metaEl.textContent = '';
  const chips = [];
  if (file) {
    chips.push([icon('file-sub'), formatSize(file.size), '文件大小']);
    const modified = formatDate(file.modified);
    if (modified !== '—') chips.push([icon('clock'), modified, formatFullDate(file.modified)]);
  }
  if (doc.status === 'ready' && doc.videoWidth && doc.videoHeight) {
    chips.push([icon('monitor'), `${doc.videoWidth}×${doc.videoHeight}`, '视频分辨率']);
  }
  for (const [ic, text, tip] of chips) {
    const chip = document.createElement('span');
    chip.className = 'viewer-chip';
    chip.title = tip;
    chip.innerHTML = `${ic}<span></span>`;
    chip.querySelector('span').textContent = text;
    metaEl.appendChild(chip);
  }

  toolbar.hidden = true;
  foot.hidden = true;
  body.textContent = '';

  if (doc.status === 'idle') {
    body.appendChild(buildViewerState('eye', '选择 SUP 文件开始预览', '从左侧列表选择 .sup 文件，将解析出每条字幕的起止时间、时长与实际位图；点击位图可查看大图。'));
    return;
  }
  if (doc.status === 'loading') {
    body.appendChild(buildViewerState('refresh', '正在解析 SUP…', `${doc.path ? baseName(doc.path) + ' · ' : ''}正在下载文件并在浏览器本地分块解析 PGS 字幕`, [], { spin: true }));
    return;
  }
  if (doc.status === 'error') {
    body.appendChild(buildViewerState('alert', '无法预览该字幕', doc.error || '解析失败', [
      { label: '重试', cls: 'btn-primary', icon: 'refresh', run: () => { if (p.selectedPath) openPreviewFile(p.selectedPath); } }
    ]));
    return;
  }

  const rows = doc.rows;
  if (!rows.length) {
    body.appendChild(buildViewerState('file-sub', '没有可显示的字幕事件', '该 SUP 中未解析到图形字幕位图，文件可能为空或仅包含元数据。'));
    return;
  }

  const totalPages = previewPageCount();
  p.page = Math.min(Math.max(1, p.page), totalPages);
  const forcedCount = rows.filter((row) => row.forced).length;
  const jumpInput = $('viewerJumpInput');
  const jumpButton = $('viewerJumpButton');
  toolbar.hidden = false;
  $('viewerStats').textContent = `视频分辨率 ${doc.videoWidth && doc.videoHeight ? `${doc.videoWidth}×${doc.videoHeight}` : '未知'} · 共 ${rows.length} 条 · 强制 ${forcedCount} 条`;
  jumpInput.max = String(rows.length);
  jumpInput.disabled = false;
  jumpButton.disabled = false;
  if (document.activeElement !== jumpInput) jumpInput.value = '';

  const table = document.createElement('div');
  table.className = 'pv-table';
  table.setAttribute('role', 'table');
  table.setAttribute('aria-label', 'SUP 字幕行列表');
  const thead = document.createElement('div');
  thead.className = 'pv-thead';
  thead.setAttribute('aria-hidden', 'true');
  for (const [label, cls] of [['行号', 'pv-num'], ['开始时间', 'pv-start'], ['结束时间', 'pv-end'], ['时长', 'pv-dur'], ['字幕位图（点击看大图）', '']]) {
    const span = document.createElement('span');
    if (cls) span.className = cls;
    span.textContent = label;
    thead.appendChild(span);
  }
  const tbody = document.createElement('div');
  tbody.className = 'pv-tbody';
  tbody.setAttribute('role', 'rowgroup');
  const [start, end] = previewPageRange();
  const fragment = document.createDocumentFragment();
  for (let i = start; i < end; i += 1) fragment.appendChild(buildPreviewRow(rows[i], i));
  tbody.appendChild(fragment);
  table.append(thead, tbody);
  body.appendChild(table);

  foot.hidden = false;
  $('viewerPageInfo').textContent = `第 ${p.page} / ${totalPages} 页`;
  $('viewerFirstButton').disabled = p.page <= 1;
  $('viewerPrevButton').disabled = p.page <= 1;
  $('viewerNextButton').disabled = p.page >= totalPages;
  $('viewerLastButton').disabled = p.page >= totalPages;
  $('viewerPageHint').textContent = `每页 ${PREVIEW_PAGE_SIZE} 条 · 当前第 ${start + 1}–${end} 条`;
  syncNeededImages();
}

function renderPreviewAll(opts = {}) {
  renderPreviewList({ keepListScroll: opts.keepListScroll });
  renderPreviewViewer();
}

function previewGoToPage(page) {
  const p = state.preview;
  if (p.doc.status !== 'ready') return;
  const total = previewPageCount();
  const target = Math.min(Math.max(1, Math.floor(page) || 1), total);
  if (target === p.page) return;
  p.page = target;
  p.images.clear();
  p.needed.clear();
  renderPreviewViewer();
}

function previewJumpToRow(raw) {
  const p = state.preview;
  const rows = p.doc.rows;
  if (p.doc.status !== 'ready' || !rows.length) return;
  const input = $('viewerJumpInput');
  const value = Math.floor(Number(raw));
  if (!Number.isFinite(value) || value < 1 || value > rows.length) {
    input.classList.add('invalid');
    toast('info', `请输入 1–${rows.length} 之间的行号。`);
    return;
  }
  input.classList.remove('invalid');
  input.value = String(value);
  const targetPage = Math.ceil(value / PREVIEW_PAGE_SIZE);
  if (targetPage !== p.page) {
    p.page = targetPage;
    p.images.clear();
    p.needed.clear();
    renderPreviewViewer();
  }
  const rowEl = $('viewerBody').querySelector(`.pv-row[data-index="${value - 1}"]`);
  if (rowEl) {
    rowEl.scrollIntoView({ block: 'center' });
    rowEl.classList.add('flash');
    setTimeout(() => { if (rowEl.isConnected) rowEl.classList.remove('flash'); }, 1500);
  }
}

async function openSupPreview(path) {
  const clean = String(path || '').trim();
  if (!clean) return;
  const dir = parentPath(clean);
  if (!dir) {
    toast('error', '无法确定该 SUP 文件的所在目录。');
    return;
  }
  const p = state.preview;
  p.followOutput = samePath(dir, state.settings.outputDirectory || '');
  resetPreviewForDirectoryChange(dir);
  setView('preview', { skipPreviewLoad: true });
  const list = await loadPreviewList({ selectPath: clean, selectFirst: false });
  if (list && !list.some((file) => file.path === clean)) {
    toast('error', '未在当前目录列表中找到该 SUP 文件：' + baseName(clean));
  } else if (!list && p.error) {
    toast('error', '打开 SUP 预览失败：' + p.error);
  }
}

/* ── MKV mux ─────────────────────────────────────────────── */

function muxDirKey(m = state.mux) {
  return `${String(m.videoDirectory || '').trim()}\n${String(m.subtitleDirectory || '').trim()}`;
}
function muxDirsReady() {
  const m = state.mux;
  const video = String(m.videoDirectory || '').trim();
  const sup = String(m.subtitleDirectory || '').trim();
  return !!video && !!sup && isAbsolutePath(video) && isAbsolutePath(sup);
}

function clearMuxPairing() {
  const m = state.mux;
  m.scanSeq += 1;
  m.scanning = false;
  m.scanned = false;
  m.scanError = null;
  m.lastAutoKey = '';
  m.rows = [];
  m.subtitles = [];
  m.filter = 'all';
  m.submitError = '';
  m.submitMessage = null;
}

function syncMuxInputs() {
  const m = state.mux;
  const pairs = [['muxVideoDir', m.videoDirectory], ['muxSupDir', m.subtitleDirectory], ['muxOutDir', m.outputParent]];
  for (const [id, value] of pairs) {
    const input = $(id);
    if (!input) continue;
    if (document.activeElement !== input && input.value !== value) input.value = value;
    syncPathInputTitle(input);
  }
}

function syncMuxLanguageUi() {
  const m = state.mux;
  const custom = m.language === MUX_CUSTOM_LANGUAGE;
  const select = $('muxLanguage');
  if (select) {
    if (select.value !== m.language) select.value = m.language;
    select.disabled = m.submitting;
  }
  const wrap = $('muxLanguageCustomWrap');
  if (wrap) wrap.hidden = !custom;
  const input = $('muxLanguageCustom');
  if (input) {
    if (document.activeElement !== input && input.value !== m.customLanguage) input.value = m.customLanguage;
    input.disabled = m.submitting;
    input.classList.toggle('invalid', !!m.languageError);
    input.setAttribute('aria-invalid', m.languageError ? 'true' : 'false');
  }
  const errorEl = $('muxLanguageError');
  if (errorEl) {
    errorEl.hidden = !m.languageError;
    errorEl.textContent = m.languageError || '';
  }
}

function openMuxOverwriteConfirm(checked) {
  const count = checked.length;
  const paths = checked.map((row) => row.video.path);
  return openConfirmDialog({
    title: '确认覆盖源视频',
    message: `将用封装后的 MKV 替换以下 ${count} 个源视频。此操作不创建备份。`,
    examples: paths,
    warning: '覆盖后，原文件无法恢复。',
    confirmLabel: `确认覆盖并提交（${count}）`,
    cancelLabel: '取消',
    danger: true
  });
}

function syncMuxDirectoriesFromDefaults() {
  const m = state.mux;
  const out = String(state.settings.outputDirectory || '').trim();
  const nextSup = m.supTouched ? m.subtitleDirectory : out;
  const nextVideo = m.videoTouched ? m.videoDirectory : nextSup;
  const nextOut = m.outTouched ? m.outputParent : nextVideo;
  const dirsChanged = !samePath(nextSup, m.subtitleDirectory) || !samePath(nextVideo, m.videoDirectory);
  const outChanged = !samePath(nextOut, m.outputParent);
  if (!dirsChanged && !outChanged) return false;
  m.subtitleDirectory = nextSup;
  m.videoDirectory = nextVideo;
  m.outputParent = nextOut;
  if (dirsChanged) clearMuxPairing();
  syncMuxInputs();
  return dirsChanged;
}

function applyMuxDirInput(key, rawValue, commit = false) {
  const m = state.mux;
  if (m.submitting) { syncMuxInputs(); return false; }
  const value = String(rawValue ?? '').trim();
  const beforeVideo = m.videoDirectory;
  const beforeSup = m.subtitleDirectory;
  if (key === 'video') {
    m.videoTouched = true;
    m.videoDirectory = value;
    if (!m.outTouched) m.outputParent = m.videoDirectory;
  } else if (key === 'sup') {
    m.supTouched = true;
    m.subtitleDirectory = value;
    if (!m.videoTouched) m.videoDirectory = value;
    if (!m.outTouched) m.outputParent = m.videoDirectory;
  } else if (key === 'out') {
    m.outTouched = true;
    m.outputParent = value;
  }
  const dirsChanged = !samePath(beforeVideo, m.videoDirectory) || !samePath(beforeSup, m.subtitleDirectory);
  if (dirsChanged) clearMuxPairing();
  syncMuxInputs();
  renderMux();
  if (commit) {
    if (dirsChanged && muxDirsReady()) runMuxScan();
    else if (!dirsChanged) maybeAutoScanMux();
  }
  return dirsChanged;
}

function applyMuxDirChoice(key, rawPath) {
  const path = String(rawPath || '').trim();
  if (!path) return;
  const before = muxDirKey();
  applyMuxDirInput(key, path, false);
  const after = muxDirKey();
  if (key === 'out') {
    if (!state.mux.scanned) maybeAutoScanMux();
    return;
  }
  if (before !== after && muxDirsReady()) runMuxScan();
}

function normalizeMuxRows(rawRows, subtitles) {
  const subtitleMap = new Map(subtitles.map((sub) => [sub.path, sub]));
  const seen = new Set();
  const rows = [];
  for (const raw of Array.isArray(rawRows) ? rawRows : []) {
    if (!raw || typeof raw !== 'object' || !raw.video || typeof raw.video.path !== 'string' || !raw.video.path) continue;
    const videoPath = raw.video.path;
    if (seen.has(videoPath)) continue;
    seen.add(videoPath);
    const video = {
      path: videoPath,
      name: typeof raw.video.name === 'string' && raw.video.name ? raw.video.name : baseName(videoPath),
      size: Number(raw.video.size) || 0,
      modified: raw.video.modified || null
    };
    const match = MATCH_TYPES.includes(raw.match) ? raw.match : 'none';
    const subtitlePath = typeof raw.subtitlePath === 'string' && raw.subtitlePath ? raw.subtitlePath : null;
    const candidates = [];
    const candidateSeen = new Set();
    for (const candidate of Array.isArray(raw.candidates) ? raw.candidates : []) {
      if (typeof candidate !== 'string' || !candidate || candidateSeen.has(candidate)) continue;
      candidateSeen.add(candidate);
      candidates.push(candidate);
    }
    if (subtitlePath && !subtitleMap.has(subtitlePath)) {
      subtitleMap.set(subtitlePath, { path: subtitlePath, name: baseName(subtitlePath), size: 0, modified: null });
    }
    const unique = match === 'exact' || match === 'keyword';
    rows.push({
      video,
      match,
      subtitlePath,
      originalSubtitlePath: subtitlePath,
      candidates,
      checked: unique && !!subtitlePath,
      manual: false
    });
  }
  return { rows, subtitles: [...subtitleMap.values()] };
}

function muxVisibleRows() {
  const m = state.mux;
  if (m.filter === 'all') return m.rows;
  return m.rows.filter((row) => row.match === m.filter);
}
function muxCheckedRows() {
  return state.mux.rows.filter((row) => row.checked && !!row.subtitlePath);
}
function muxInvalidRows() {
  return state.mux.rows.filter((row) => row.checked && !row.subtitlePath);
}

async function runMuxScan(opts = {}) {
  const m = state.mux;
  const videoDirectory = String(m.videoDirectory || '').trim();
  const subtitleDirectory = String(m.subtitleDirectory || '').trim();
  if (!videoDirectory || !subtitleDirectory) {
    m.scanError = '请先选择 MKV 视频目录与 SUP 字幕目录。';
    m.scanning = false;
    m.scanned = false;
    renderMux();
    return;
  }
  if (!isAbsolutePath(videoDirectory) || !isAbsolutePath(subtitleDirectory)) {
    m.scanError = '目录须为绝对路径，例如 /vol1/1000/Media。';
    m.scanning = false;
    m.scanned = false;
    renderMux();
    return;
  }
  const seq = ++m.scanSeq;
  m.scanning = true;
  m.scanned = false;
  m.scanError = null;
  m.submitError = '';
  m.submitMessage = null;
  m.rows = [];
  m.subtitles = [];
  m.filter = 'all';
  renderMux();
  try {
    const response = await api('/mux/match', {
      method: 'POST',
      body: { videoDirectory, subtitleDirectory }
    });
    if (seq !== m.scanSeq) return;
    if (!samePath(videoDirectory, m.videoDirectory) || !samePath(subtitleDirectory, m.subtitleDirectory)) return;
    const subtitles = normalizeSourceFiles(response?.subtitles);
    const normalized = normalizeMuxRows(response?.rows, subtitles);
    m.subtitles = normalized.subtitles;
    m.rows = normalized.rows;
    m.scanning = false;
    m.scanned = true;
    m.scanError = null;
    renderMux();
  } catch (error) {
    if (seq !== m.scanSeq) return;
    if (error?.code === 'network_error') setConnection('offline', error);
    m.scanning = false;
    m.scanned = false;
    m.scanError = error?.message || String(error);
    m.rows = [];
    m.subtitles = [];
    if (!opts.auto) toast('error', '扫描配对失败：' + m.scanError);
    renderMux();
  }
}

function maybeAutoScanMux() {
  const m = state.mux;
  if (state.view !== 'mux' || m.scanning || m.scanned || m.submitting) return;
  if (!muxDirsReady()) return;
  const key = muxDirKey();
  if (m.lastAutoKey === key) return;
  m.lastAutoKey = key;
  runMuxScan({ auto: true });
}

function focusMuxRowControl(key, selector) {
  const body = $('muxPairsBody');
  if (!body) return;
  for (const rowEl of body.querySelectorAll('.mux-row')) {
    if (rowEl.dataset.key !== key) continue;
    const control = rowEl.querySelector(selector);
    if (control && !control.disabled) control.focus({ preventScroll: true });
    break;
  }
}

function toggleMuxRow(key, checked) {
  const m = state.mux;
  if (m.submitting) return;
  const row = m.rows.find((item) => item.video.path === key);
  if (!row) return;
  if (checked && !row.subtitlePath) {
    toast('info', '请先为该视频选择 SUP 字幕，再勾选提交。');
    renderMux();
    focusMuxRowControl(key, 'select[data-mux-select]');
    return;
  }
  row.checked = !!checked;
  m.submitError = '';
  m.submitMessage = null;
  renderMux();
  focusMuxRowControl(key, 'input[data-mux-check]');
}

function changeMuxRowSubtitle(key, value) {
  const m = state.mux;
  if (m.submitting) return;
  const row = m.rows.find((item) => item.video.path === key);
  if (!row) return;
  const next = typeof value === 'string' && value ? value : null;
  row.subtitlePath = next;
  row.manual = !!next && next !== row.originalSubtitlePath;
  row.checked = !!next;
  m.submitError = '';
  m.submitMessage = null;
  renderMux();
  focusMuxRowControl(key, 'select[data-mux-select]');
}

function muxToggleSelectAll(checked) {
  const m = state.mux;
  if (m.submitting) return;
  for (const row of muxVisibleRows()) {
    if (!row.subtitlePath) continue;
    row.checked = !!checked;
  }
  m.submitError = '';
  m.submitMessage = null;
  renderMux();
}

function muxSetFilter(value) {
  const m = state.mux;
  m.filter = ['all', 'exact', 'keyword', 'ambiguous', 'none'].includes(value) ? value : 'all';
  renderMux();
  const body = $('muxPairsBody');
  if (body) body.scrollTop = 0;
}

function buildMuxSubtitleOptions(row, subtitles) {
  const options = [];
  const seen = new Set();
  const placeholder = document.createElement('option');
  placeholder.value = '';
  placeholder.textContent = row.match === 'ambiguous' ? '请选择字幕（待确认）…' : row.match === 'none' ? '未找到候选，手动选择…' : '不配对（不提交）';
  options.push(placeholder);
  for (const path of row.candidates) {
    if (typeof path !== 'string' || !path || seen.has(path)) continue;
    seen.add(path);
    const option = document.createElement('option');
    option.value = path;
    option.textContent = `候选 · ${baseName(path)}`;
    option.title = path;
    options.push(option);
  }
  if (row.subtitlePath && !seen.has(row.subtitlePath)) {
    seen.add(row.subtitlePath);
    const option = document.createElement('option');
    option.value = row.subtitlePath;
    option.textContent = baseName(row.subtitlePath);
    option.title = row.subtitlePath;
    options.push(option);
  }
  const rest = [];
  for (const sub of subtitles) {
    if (!sub || typeof sub.path !== 'string' || seen.has(sub.path)) continue;
    seen.add(sub.path);
    rest.push(sub);
  }
  if (rest.length) {
    const group = document.createElement('optgroup');
    group.label = '全部 SUP 字幕';
    for (const sub of rest) {
      const option = document.createElement('option');
      option.value = sub.path;
      option.textContent = sub.name || baseName(sub.path);
      option.title = sub.path;
      group.appendChild(option);
    }
    options.push(group);
  }
  return options;
}

function buildMuxRow(row, subtitles, submitting) {
  const el = document.createElement('div');
  el.className = 'mux-row' + (row.checked ? ' checked' : '') + (row.subtitlePath ? '' : ' unpaired');
  el.dataset.key = row.video.path;
  el.setAttribute('role', 'listitem');

  const checkLabel = document.createElement('label');
  checkLabel.className = 'mux-check check-line' + (row.subtitlePath ? '' : ' disabled');
  checkLabel.title = row.subtitlePath ? (row.checked ? '取消勾选' : '勾选后提交封装') : '请先为该视频选择 SUP 字幕，再勾选提交';
  const checkbox = document.createElement('input');
  checkbox.type = 'checkbox';
  checkbox.dataset.muxCheck = '1';
  checkbox.checked = row.checked;
  checkbox.disabled = !row.subtitlePath || submitting;
  checkbox.setAttribute('aria-label', `选择 ${row.video.name || baseName(row.video.path)}`);
  const checkUi = document.createElement('span');
  checkUi.className = 'check-ui';
  checkUi.setAttribute('aria-hidden', 'true');
  checkUi.innerHTML = icon('check');
  checkLabel.append(checkbox, checkUi);

  const video = document.createElement('div');
  video.className = 'mux-video';
  const vname = document.createElement('span');
  vname.className = 'mux-vname';
  vname.textContent = row.video.name || baseName(row.video.path);
  vname.title = row.video.path;
  const vmeta = document.createElement('span');
  vmeta.className = 'mux-vmeta';
  const modified = formatDate(row.video.modified);
  vmeta.textContent = `${formatSize(row.video.size)}${modified !== '—' ? ' · ' + modified : ''}`;
  vmeta.title = row.video.path;
  video.append(vname, vmeta);

  const sub = document.createElement('div');
  sub.className = 'mux-sub';
  const select = document.createElement('select');
  select.className = 'select mux-select' + (row.subtitlePath ? '' : ' unpaired');
  select.dataset.muxSelect = '1';
  select.disabled = submitting;
  select.setAttribute('aria-label', `为 ${row.video.name || baseName(row.video.path)} 选择 SUP 字幕`);
  for (const option of buildMuxSubtitleOptions(row, subtitles)) select.appendChild(option);
  select.value = row.subtitlePath || '';
  const subMeta = document.createElement('span');
  subMeta.className = 'mux-sub-meta';
  let metaText;
  if (row.subtitlePath && row.manual) metaText = `已手动改配：${baseName(row.subtitlePath)}`;
  else if (!row.subtitlePath && row.match === 'ambiguous') metaText = row.candidates.length ? `${row.candidates.length} 个候选，请手动确认后勾选` : '存在歧义，请手动确认后勾选';
  else if (!row.subtitlePath && row.match === 'none') metaText = '没有候选字幕，可在下拉框中手动指定';
  else if (row.subtitlePath) metaText = `${row.match === 'exact' ? '同名精确配对' : row.match === 'keyword' ? '关键词配对' : '已指定字幕'}：${baseName(row.subtitlePath)}`;
  else metaText = '未配对';
  subMeta.textContent = metaText;
  subMeta.title = row.subtitlePath || metaText;
  sub.append(select, subMeta);

  const badgeCell = document.createElement('div');
  badgeCell.className = 'mux-badge-cell';
  const badge = document.createElement('span');
  badge.className = 'match-badge match-' + row.match;
  badge.textContent = MATCH_LABELS[row.match] || '无匹配';
  badgeCell.appendChild(badge);
  if (row.manual) {
    const tag = document.createElement('span');
    tag.className = 'manual-tag';
    tag.textContent = '手动改配';
    badgeCell.appendChild(tag);
  }
  el.append(checkLabel, video, sub, badgeCell);
  return el;
}

function buildMuxEmpty(iconName, title, desc, actions = [], spin = false) {
  const wrap = document.createElement('div');
  wrap.className = 'mux-empty';
  const art = document.createElement('div');
  art.className = 'empty-art small';
  art.innerHTML = `<div class="empty-badge">${icon(iconName, spin ? 'spin' : '')}</div>`;
  const heading = document.createElement('h3');
  heading.textContent = title;
  const text = document.createElement('p');
  text.textContent = desc;
  wrap.append(art, heading, text);
  if (actions.length) {
    const box = document.createElement('div');
    box.className = 'empty-actions';
    for (const action of actions) {
      const button = document.createElement('button');
      button.type = 'button';
      button.className = `btn ${action.cls || 'btn-ghost'} btn-sm`;
      button.innerHTML = `${icon(action.icon || 'refresh')}<span></span>`;
      button.querySelector('span').textContent = action.label;
      button.disabled = action.disabled === true;
      button.addEventListener('click', action.run);
      box.appendChild(button);
    }
    wrap.appendChild(box);
  }
  return wrap;
}

function renderMuxPairs() {
  const m = state.mux;
  const body = $('muxPairsBody');
  const head = $('muxPairHead');
  const bulk = $('muxBulkBar');
  const prevScroll = body.scrollTop;
  const counts = { all: m.rows.length, exact: 0, keyword: 0, ambiguous: 0, none: 0 };
  for (const row of m.rows) counts[row.match] += 1;
  const filterEl = $('muxFilter');
  for (const option of filterEl.options) {
    const key = option.value;
    if (Object.prototype.hasOwnProperty.call(counts, key)) option.textContent = `${MATCH_LABELS[key] || '全部'}（${counts[key]}）`;
  }
  filterEl.value = m.filter;
  filterEl.disabled = m.scanning || !m.rows.length;

  const showBulk = m.scanned && m.rows.length > 0;
  bulk.hidden = !showBulk;
  head.hidden = !showBulk;

  let summary;
  if (m.scanning) summary = '正在扫描 MKV 与 SUP 目录…';
  else if (m.scanError) summary = '扫描失败';
  else if (!m.scanned) summary = '选择目录后点击扫描配对';
  else if (!m.rows.length) summary = '没有找到可配对的 MKV 视频';
  else summary = `${m.rows.length} 个 MKV · 精确 ${counts.exact} · 关键词 ${counts.keyword} · 待确认 ${counts.ambiguous} · 无匹配 ${counts.none}`;
  $('muxPairsSummary').textContent = summary;
  $('muxPairsSummary').title = summary;

  const visible = muxVisibleRows();
  const checkedCount = muxCheckedRows().length;
  if (showBulk) {
    const selectable = visible.filter((row) => !!row.subtitlePath);
    const checkedVisible = selectable.filter((row) => row.checked).length;
    const selectAll = $('muxSelectAll');
    selectAll.disabled = selectable.length === 0 || m.submitting;
    selectAll.checked = selectable.length > 0 && checkedVisible === selectable.length;
    selectAll.indeterminate = checkedVisible > 0 && checkedVisible < selectable.length;
    $('muxSelectAllWrap').classList.toggle('disabled', selectable.length === 0 || m.submitting);
    $('muxSelectAllCount').textContent = selectable.length ? `（${selectable.length}）` : '';
    $('muxBulkMeta').textContent = `共 ${m.rows.length} 个视频 · 已勾选 ${checkedCount} 组${m.filter !== 'all' ? ` · 当前筛选 ${visible.length} 个` : ''}`;
  }

  body.textContent = '';
  if (m.scanning) {
    body.appendChild(buildMuxEmpty('refresh', '正在扫描并匹配…', '正在读取 MKV 视频目录与 SUP 字幕目录，并按文件名生成配对清单。', [], true));
    return;
  }
  if (m.scanError) {
    body.appendChild(buildMuxEmpty('alert', '扫描配对失败', m.scanError, [
      { label: '重试扫描', cls: 'btn-primary', icon: 'refresh', run: () => runMuxScan(), disabled: !muxDirsReady() || m.submitting }
    ]));
    return;
  }
  if (!m.scanned) {
    const ready = muxDirsReady();
    body.appendChild(buildMuxEmpty('package', '等待扫描配对', ready ? '目录已就绪，点击「扫描配对」列出精确匹配、关键词匹配、待确认与无匹配的视频。' : '请先选择 MKV 视频目录与 SUP 字幕目录（默认使用工作台输出目录），然后点击「扫描配对」。', [
      { label: '扫描配对', cls: 'btn-primary', icon: 'search', run: () => runMuxScan(), disabled: !ready || m.submitting }
    ]));
    return;
  }
  if (!m.rows.length) {
    body.appendChild(buildMuxEmpty('inbox', '没有可配对的视频', '视频目录中没有找到 .mkv 文件，或 SUP 字幕目录为空。请检查目录后重新扫描。', [
      { label: '重新扫描', cls: 'btn-primary', icon: 'refresh', run: () => runMuxScan(), disabled: m.submitting }
    ]));
    return;
  }
  if (!visible.length) {
    body.appendChild(buildMuxEmpty('search', '当前筛选下没有项目', '切换上方筛选条件，查看其他配对结果。', [
      { label: '查看全部', cls: 'btn-ghost', icon: 'close', run: () => muxSetFilter('all') }
    ]));
    return;
  }
  const fragment = document.createDocumentFragment();
  for (const row of visible) fragment.appendChild(buildMuxRow(row, m.subtitles, m.submitting));
  body.appendChild(fragment);
  body.scrollTop = prevScroll;
}

function updateMuxSubmitBar() {
  const m = state.mux;
  const button = $('muxSubmitButton');
  if (!button) return;
  const checked = muxCheckedRows();
  const invalid = muxInvalidRows();
  const offline = state.connection === 'offline';
  const overwrite = m.overwriteOriginal === true;
  const language = resolveMuxLanguage(m);
  const languageInvalid = !language;
  const outputParent = String(m.outputParent || '').trim();
  const finalOutput = outputParent ? joinChildPath(outputParent, MUX_SUBDIR) : '';
  const blocked = m.submitting || offline || checked.length === 0 || invalid.length > 0 || languageInvalid;

  button.disabled = blocked;
  const iconUse = $('muxSubmitIcon')?.querySelector('use');
  if (iconUse) iconUse.setAttribute('href', m.submitting ? '#i-refresh' : '#i-package');
  $('muxSubmitIcon')?.classList.toggle('spin', m.submitting);
  $('muxSubmitLabel').textContent = m.submitting ? '正在提交…' : `批量提交封装${checked.length ? `（${checked.length}）` : ''}`;
  let buttonTitle = '';
  if (m.submitting) buttonTitle = '正在提交封装任务';
  else if (offline) buttonTitle = '服务未连接';
  else if (invalid.length) buttonTitle = '存在已勾选但未配对的视频，无法提交';
  else if (languageInvalid) buttonTitle = '请填写有效的标准化 BCP47 语言代码，例如 nl 或 pt-BR';
  else if (!checked.length) buttonTitle = m.scanned ? '请先勾选至少一组已配对的视频与 SUP 字幕' : '请先扫描配对并勾选要封装的视频';
  else if (!m.scanned) buttonTitle = '目录已变更，请先重新扫描配对';
  else if (overwrite) buttonTitle = `提交 ${checked.length} 组覆盖封装任务，直接覆盖各源视频（无备份）`;
  else buttonTitle = `提交 ${checked.length} 组 MKV 封装任务，输出到 ${finalOutput || '所选输出父目录'}`;
  button.title = buttonTitle;
  $('muxSubmitButton').dataset.blockedReason = blocked && !m.submitting ? buttonTitle : '';

  const dot = $('muxDot');
  let dotClass = '';
  let statusText = '尚未提交';
  if (m.submitting) { dotClass = 'active'; statusText = '正在提交封装任务…'; }
  else if (m.submitError) { dotClass = 'err'; statusText = '提交失败'; }
  else if (m.submitMessage) { dotClass = 'ok'; statusText = m.submitMessage; }
  else if (m.scanError) { dotClass = 'err'; statusText = '扫描失败，暂无可提交配对'; }
  else if (invalid.length) { dotClass = 'err'; statusText = `有 ${invalid.length} 组已勾选但未配对`; }
  else if (languageInvalid) { dotClass = 'err'; statusText = '请填写有效的语言代码'; }
  else if (checked.length) { dotClass = ''; statusText = overwrite ? `待提交 ${checked.length} 组 · 覆盖源视频` : `待提交 ${checked.length} 组 · 已配对完整`; }
  else if (m.scanned) { statusText = '请勾选要封装的配对'; }
  dot.className = 'run-dot' + (dotClass ? ' ' + dotClass : '');
  $('muxSubmitStatus').textContent = statusText;
  $('muxSubmitStatus').title = statusText;

  const note = $('muxSubmitNote');
  note.textContent = '';
  if (invalid.length) {
    note.textContent = '存在已勾选但未配对的视频，请为其选择 SUP 字幕或取消勾选后再提交。';
  } else if (overwrite) {
    note.textContent = '输出位置：各源视频所在目录';
  } else {
    const lead = document.createTextNode(checked.length && finalOutput ? `已勾选 ${checked.length} 组，输出至 ` : '输出位置：');
    note.appendChild(lead);
    if (finalOutput) {
      const pathSpan = document.createElement('span');
      pathSpan.className = 'mono';
      pathSpan.textContent = finalOutput;
      note.appendChild(pathSpan);
    } else {
      note.appendChild(document.createTextNode('请选择输出父目录，程序将自动创建「' + MUX_SUBDIR + '」子目录。'));
    }
  }

  const errorEl = $('muxSubmitError');
  if (errorEl) {
    errorEl.hidden = !m.submitError;
    errorEl.textContent = m.submitError || '';
  }
}

function renderMux() {
  if (!$('muxPairsBody')) return;
  syncMuxInputs();
  syncMuxLanguageUi();
  const m = state.mux;
  const overwrite = m.overwriteOriginal === true;

  const overwriteBox = $('muxOverwrite');
  if (overwriteBox) {
    overwriteBox.checked = overwrite;
    overwriteBox.disabled = m.submitting;
  }
  const overwriteWarn = $('muxOverwriteWarn');
  if (overwriteWarn) overwriteWarn.hidden = !overwrite;
  const outGroup = $('muxOutGroup');
  if (outGroup) outGroup.classList.toggle('mux-out-disabled', overwrite);
  const outTag = $('muxOutTag');
  if (outTag) {
    outTag.textContent = overwrite ? '覆盖时忽略' : '必填';
    outTag.classList.toggle('tag-opt', overwrite);
    outTag.classList.toggle('tag-req', !overwrite);
  }

  const outFinal = $('muxOutFinal');
  const parent = String(m.outputParent || '').trim();
  const outPreview = $('muxOutPreview');
  if (outPreview) outPreview.hidden = overwrite;
  if (outFinal) {
    outFinal.textContent = parent ? joinChildPath(parent, MUX_SUBDIR) : '请选择输出父目录';
    outFinal.title = parent ? joinChildPath(parent, MUX_SUBDIR) : '';
  }
  outPreview?.classList.toggle('placeholder', !parent);

  const scanButton = $('muxScanButton');
  scanButton.disabled = m.scanning || m.submitting || !muxDirsReady();
  $('muxScanLabel').textContent = m.scanning ? '扫描中…' : (m.scanned ? '重新扫描' : '扫描配对');
  const scanUse = $('muxScanIcon')?.querySelector('use');
  if (scanUse) scanUse.setAttribute('href', m.scanning ? '#i-refresh' : (m.scanned ? '#i-refresh' : '#i-search'));
  $('muxScanIcon')?.classList.toggle('spin', m.scanning);
  scanButton.title = !muxDirsReady() ? '请先填写 MKV 视频目录与 SUP 字幕目录' : (m.scanning ? '正在扫描并匹配' : '扫描目录并生成配对清单');

  const status = $('muxScanStatus');
  let statusText = '';
  let statusCls = 'mux-scan-status';
  if (m.scanning) statusText = '正在扫描并匹配…';
  else if (m.scanError) { statusText = '扫描失败，请查看右侧提示。'; statusCls += ' err'; }
  else if (m.scanned) {
    const unique = m.rows.filter((row) => (row.match === 'exact' || row.match === 'keyword') && row.subtitlePath).length;
    statusText = `扫描完成：${m.rows.length} 个 MKV · ${m.subtitles.length} 个 SUP · 默认勾选 ${unique} 组`;
    statusCls += ' ok';
  } else if (muxDirsReady()) statusText = '目录已就绪，点击扫描配对。';
  else statusText = '请选择 MKV 视频目录与 SUP 字幕目录。';
  status.className = statusCls;
  status.textContent = statusText;
  status.title = statusText;

  const inputsLocked = m.submitting;
  for (const id of ['muxVideoDir', 'muxSupDir', 'muxVideoPickButton', 'muxSupPickButton']) {
    const el = $(id);
    if (el) el.disabled = inputsLocked;
  }
  for (const id of ['muxOutDir', 'muxOutPickButton']) {
    const el = $(id);
    if (el) el.disabled = inputsLocked || overwrite;
  }

  renderMuxPairs();
  updateMuxSubmitBar();
}

async function submitMuxJobs() {
  const m = state.mux;
  if (m.submitting || state.jobsClearing) return;
  m.submitError = '';
  m.submitMessage = null;
  m.languageError = '';
  const invalid = muxInvalidRows();
  const checked = muxCheckedRows();
  if (invalid.length) {
    m.submitError = '存在已勾选但未配对的视频，请先选择 SUP 字幕或取消勾选。';
    renderMux();
    toast('error', m.submitError);
    return;
  }
  if (!checked.length) {
    toast('info', '请先勾选至少一组已配对的视频与 SUP 字幕。');
    return;
  }
  if (!m.scanned) {
    m.submitError = '目录已变更，请先重新扫描配对后再提交。';
    renderMux();
    return;
  }
  const language = resolveMuxLanguage(m);
  if (!language) {
    m.languageError = m.language === MUX_CUSTOM_LANGUAGE && m.customLanguage.trim()
      ? '请输入有效的标准化 BCP47 语言代码，例如 nl 或 pt-BR。'
      : '请填写标准化 BCP47 语言代码，例如 nl 或 pt-BR。';
    m.submitError = m.languageError;
    renderMux();
    if (m.language === MUX_CUSTOM_LANGUAGE) $('muxLanguageCustom')?.focus();
    toast('error', m.languageError);
    return;
  }
  if (m.language === MUX_CUSTOM_LANGUAGE) m.customLanguage = language;
  const overwrite = m.overwriteOriginal === true;
  const outputParent = String(m.outputParent || '').trim();
  if (!overwrite && !outputParent) {
    m.submitError = '请选择输出父目录。';
    renderMux();
    return;
  }
  if (overwrite) {
    const confirmed = await openMuxOverwriteConfirm(checked);
    if (!confirmed || m.submitting || state.jobsClearing) return;
  }
  const pairs = checked.map((row) => ({ videoPath: row.video.path, subtitlePath: row.subtitlePath }));
  m.submitting = true;
  renderMux();
  try {
    const rawJobs = await api('/mux/jobs', {
      method: 'POST',
      body: {
        pairs,
        outputDirectory: overwrite ? '' : outputParent,
        muxLanguage: language,
        overwriteOriginal: overwrite
      }
    });
    const created = (Array.isArray(rawJobs) ? rawJobs : []).filter((job) => job && typeof job.id === 'string');
    if (!created.length) throw new ApiError('封装任务提交后未返回任务信息。', 'mux_jobs_empty');
    state.jobsLoaded = true;
    state.jobsError = null;
    const createdIds = new Set(created.map((job) => job.id));
    state.jobs = [...created, ...state.jobs.filter((job) => !createdIds.has(job.id))];
    for (const job of created) state.jobStatuses[job.id] = job.status;
    if (!['all', 'active'].includes(state.prefs.jobFilter)) {
      state.prefs.jobFilter = 'active';
      savePrefs();
    }
    state.selectedJobId = created[0].id;
    state.detailJob = created[0];
    state.detailSignature = '';
    resetLogState();
    for (const row of checked) row.checked = false;
    m.overwriteOriginal = false;
    m.submitMessage = `已提交 ${created.length} 个封装任务${overwrite ? '（覆盖源视频）' : ''}，已提交行已取消勾选，可前往任务队列查看进度。`;
    renderJobs();
    renderDetail(true);
    updateNavBadge();
    toast('success', `已提交 ${created.length} 个 MKV 封装任务${overwrite ? '（覆盖源视频）' : ''}`, { action: { label: '查看任务队列', run: () => setView('jobs') } });
    await refreshJobs({ force: true, withDetail: state.view === 'jobs', needLog: state.view === 'jobs' });
  } catch (error) {
    if (error?.code === 'network_error') setConnection('offline', error);
    m.submitError = '提交封装任务失败：' + (error?.message || String(error));
    toast('error', m.submitError);
  } finally {
    m.submitting = false;
    renderMux();
    ensurePolling();
  }
}

function enterMuxView() {
  syncMuxDirectoriesFromDefaults();
  syncMuxInputs();
  renderMux();
  maybeAutoScanMux();
}

function syncDerivedDirsFromSettings() {
  const p = state.preview;
  const previewChanged = syncPreviewDirectoryFromSettings();
  if (previewChanged || state.view === 'preview') {
    renderPreviewAll();
    if (state.view === 'preview' && p.directory && !p.loaded && !p.loading) loadPreviewList({ selectFirst: true });
  }
  syncMuxDirectoriesFromDefaults();
  if (state.view === 'mux') {
    renderMux();
    maybeAutoScanMux();
  }
}

/* ── Views ───────────────────────────────────────────────── */

const VIEW_ELEMENTS = { workbench: 'view-workbench', preview: 'view-preview', mux: 'view-mux', jobs: 'view-jobs' };
const NAV_ELEMENTS = { workbench: 'navWorkbench', preview: 'navPreview', mux: 'navMux', jobs: 'navJobs' };

function applyViewVisibility(view) {
  if (!Object.prototype.hasOwnProperty.call(VIEW_ELEMENTS, view)) view = 'workbench';
  state.view = view;
  for (const [key, id] of Object.entries(VIEW_ELEMENTS)) {
    const el = $(id);
    if (el) el.hidden = key !== view;
  }
  for (const [key, id] of Object.entries(NAV_ELEMENTS)) {
    const el = $(id);
    if (!el) continue;
    if (key === view) el.setAttribute('aria-current', 'page');
    else el.removeAttribute('aria-current');
  }
  return view;
}

function setView(view, opts = {}) {
  if (!Object.prototype.hasOwnProperty.call(VIEW_ELEMENTS, view)) view = 'workbench';
  applyViewVisibility(view);
  closeStatusPopover();
  try { history.replaceState(null, '', '#' + view); } catch { /* ignore */ }

  if (view === 'jobs') {
    if (!state.jobsLoaded) {
      renderJobs();
      renderDetail(true);
      if (!opts.skipLoad) refreshJobs({ withDetail: true, forceDetail: true, needLog: true });
    } else {
      ensureJobSelection();
      renderJobs();
      renderDetail(true);
      if (state.selectedJobId) {
        if (state.log.jobId !== state.selectedJobId) { resetLogState(); renderLog(); fetchJobLog(state.selectedJobId); }
        fetchJobDetail(state.selectedJobId);
      } else {
        renderLog();
      }
    }
  } else if (view === 'preview') {
    enterPreviewView(opts);
  } else if (view === 'mux') {
    enterMuxView();
  } else {
    renderFiles({ keepScroll: true });
    updateRunPanel();
  }
}

/* ── Directory dialog & fnOS authorization ────────────────── */

function setDirState(patch) { Object.assign(state.dir, patch); }

function openDirDialog(kind) {
  state.dir = { kind, current: null, entries: [], loading: false, error: null, seq: state.dir.seq + 1, authBusy: false, message: null, messageKind: null };
  const titles = {
    source: '添加字幕目录',
    output: '选择输出目录',
    font: '选择字体目录',
    preview: '选择 SUP 预览目录',
    muxVideo: '选择 MKV 视频目录',
    muxSup: '选择 SUP 字幕目录',
    muxOut: '选择输出父目录'
  };
  $('dirDialogTitle').textContent = titles[kind] || '选择目录';
  $('dirDialogSub').textContent = kind === 'source'
    ? '浏览已授权的目录并加入扫描范围，或通过飞牛授权新的目录。'
    : kind === 'output' || kind === 'font'
      ? '浏览或输入已授权目录中的路径，也可通过飞牛授权新的目录。'
      : '浏览或输入已授权目录中的路径，也可通过飞牛授权新的目录；这些目录仅用于当前预览或封装，不会修改工作台设置。';
  let existing = '';
  if (kind === 'output') existing = $('outputDirectory').value.trim();
  else if (kind === 'font') existing = $('fontDirectory').value.trim();
  else if (kind === 'preview') existing = state.preview.directory || '';
  else if (kind === 'muxVideo') existing = $('muxVideoDir').value.trim();
  else if (kind === 'muxSup') existing = $('muxSupDir').value.trim();
  else if (kind === 'muxOut') existing = $('muxOutDir').value.trim();
  $('dirPathInput').value = existing || '';
  renderDirDialog();
  const dialog = $('dirDialog');
  if (!dialog.open) dialog.showModal();
  loadDir(null, { fillInput: false });
}

function setDirMessage(text, kind = 'info') {
  state.dir.message = text || null;
  state.dir.messageKind = kind;
  if ($('dirDialog').open) updateDirAuthUi();
}

async function loadDir(path, opts = {}) {
  const target = typeof path === 'string' && path.trim() ? path.trim() : null;
  const seq = ++state.dir.seq;
  setDirState({ loading: true, error: null });
  renderDirDialog();
  try {
    const query = target ? `?path=${encodeURIComponent(target)}` : '';
    const list = await api('/folders' + query);
    if (seq !== state.dir.seq) return;
    state.dir.entries = (Array.isArray(list) ? list : []).filter((item) => typeof item === 'string');
    state.dir.current = target;
    state.dir.loading = false;
    state.dir.error = null;
    if (opts.fillInput !== false) $('dirPathInput').value = target || '';
    renderDirDialog();
  } catch (error) {
    if (seq !== state.dir.seq) return;
    if (error?.code === 'network_error') setConnection('offline', error);
    state.dir.loading = false;
    state.dir.entries = [];
    state.dir.error = error?.message || String(error);
    renderDirDialog();
  }
}

function goDirInput() {
  const value = $('dirPathInput').value.trim();
  if (!value) { loadDir(null); return; }
  if (!isAbsolutePath(value)) {
    state.dir.error = '请输入绝对路径，例如 /vol1/1000/Media。';
    state.dir.entries = [];
    state.dir.loading = false;
    renderDirDialog();
    return;
  }
  loadDir(value);
}

async function refreshDirBrowser() {
  if (state.dir.loading) return;
  setDirMessage(null);
  setDirState({ loading: true, error: null });
  renderDirDialog();
  try { await refreshAuth(); } catch (error) {
    if (error?.code === 'network_error') setConnection('offline', error);
    state.dir.loading = false;
    state.dir.error = error?.message || String(error);
    renderDirDialog();
    return;
  }
  await loadDir(state.dir.current, { fillInput: true });
}

function upTargetFor(current) {
  if (!current) return null;
  const root = matchedRoot(current);
  if (!root) return null;
  if (samePath(current, root)) return { toRoots: true, path: null };
  const parent = parentPath(current);
  if (!parent || samePath(parent, current)) return { toRoots: true, path: null };
  return { toRoots: false, path: parent };
}

function updateDirAuthUi() {
  const d = state.dir;
  const button = $('dirAuthButton');
  if (!button) return;
  const dev = state.development === true;
  button.disabled = d.authBusy || dev;
  $('dirAuthLabel').textContent = d.authBusy ? '正在等待授权…' : '飞牛授权新目录';
  $('dirAuthIcon').classList.toggle('spin', d.authBusy);
  button.title = dev ? '开发模式下无需飞牛授权' : '调用飞牛文件授权选择目录';
  const status = $('dirAuthStatus');
  let text = d.message;
  if (!text) {
    text = dev
      ? '开发模式：直接浏览或输入已授权的路径即可。'
      : '授权完成后，新目录会出现在授权根目录中，可直接复用。';
  }
  status.textContent = text;
  status.className = 'dir-auth-status' + (d.message && d.messageKind ? ' ' + d.messageKind : '');
}

function renderDirCrumbs() {
  const el = $('dirCrumbs');
  el.textContent = '';
  const d = state.dir;
  if (!d.current) {
    const current = document.createElement('span');
    current.className = 'crumb current';
    current.textContent = '授权根目录';
    el.appendChild(current);
    return;
  }
  const root = matchedRoot(d.current);
  if (!root) {
    const current = document.createElement('span');
    current.className = 'crumb current mono';
    current.textContent = d.current;
    current.title = d.current;
    el.appendChild(current);
    return;
  }
  const rootButton = document.createElement('button');
  rootButton.type = 'button';
  rootButton.className = 'crumb';
  rootButton.textContent = '授权根目录';
  rootButton.title = root;
  rootButton.addEventListener('click', () => loadDir(null));
  el.appendChild(rootButton);
  if (!samePath(d.current, root)) {
    const trimmedRoot = trimPath(root);
    const sep = root.includes('\\') && !root.includes('/') ? '\\' : '/';
    const rel = trimPath(d.current).slice(trimmedRoot === '/' ? 0 : trimmedRoot.length);
    const parts = rel.split(/[\\/]+/).filter(Boolean);
    let acc = trimmedRoot === '/' ? '' : trimmedRoot;
    parts.forEach((part, index) => {
      acc = acc === '/' ? '/' + part : acc + sep + part;
      const sepEl = document.createElement('span');
      sepEl.className = 'crumb-sep';
      sepEl.innerHTML = icon('chevron-right');
      el.appendChild(sepEl);
      const isLast = index === parts.length - 1;
      const target = acc;
      const button = document.createElement('button');
      button.type = 'button';
      button.className = 'crumb' + (isLast ? ' current' : '');
      button.textContent = part;
      button.title = target;
      button.addEventListener('click', () => { if (!isLast) loadDir(target); });
      el.appendChild(button);
    });
  }
}

function buildDirRow({ path, name, hint, kind }) {
  const row = document.createElement('div');
  row.className = 'dir-row';
  row.setAttribute('role', 'option');
  const enter = document.createElement('button');
  enter.type = 'button';
  enter.className = 'dir-enter';
  enter.title = '进入 ' + path;
  const ic = document.createElement('span');
  ic.className = 'dir-ic' + (kind === 'root' ? ' root' : '');
  ic.innerHTML = icon(kind === 'root' ? 'folder-open' : 'folder');
  const text = document.createElement('span');
  text.className = 'dir-text';
  const nameEl = document.createElement('span');
  nameEl.className = 'dir-name' + (kind === 'root' ? ' path' : '');
  nameEl.textContent = name;
  const pathEl = document.createElement('span');
  pathEl.className = 'dir-path';
  pathEl.textContent = hint;
  pathEl.title = hint;
  text.append(nameEl, pathEl);
  const chev = document.createElement('span');
  chev.className = 'dir-chev';
  chev.innerHTML = icon('chevron-right');
  enter.append(ic, text, chev);
  enter.addEventListener('click', () => loadDir(path));
  row.appendChild(enter);
  const pick = document.createElement('button');
  pick.type = 'button';
  pick.className = 'btn btn-soft btn-sm';
  pick.textContent = '选择';
  pick.title = '选择目录：' + path;
  pick.addEventListener('click', () => chooseDir(path));
  row.appendChild(pick);
  return row;
}

function renderDirList() {
  const list = $('dirList');
  list.textContent = '';
  const d = state.dir;
  if (d.loading) {
    const empty = document.createElement('div');
    empty.className = 'dir-empty';
    empty.innerHTML = `<span class="inline-loading">${icon('refresh', 'spin')}<span>正在读取目录…</span></span>`;
    list.appendChild(empty);
    return;
  }
  if (d.error) {
    const empty = document.createElement('div');
    empty.className = 'dir-empty';
    empty.textContent = d.current ? '无法读取目标目录，请检查路径，或返回授权根目录后重试。' : '无法读取目录列表，请点击“刷新”重试。';
    list.appendChild(empty);
    return;
  }
  if (!d.current) {
    if (!d.entries.length) {
      const empty = document.createElement('div');
      empty.className = 'dir-empty';
      empty.textContent = '还没有已授权的目录。点击下方“飞牛授权新目录”发起授权，或在上方输入已授权目录的绝对路径。';
      list.appendChild(empty);
      return;
    }
    for (const root of d.entries) {
      list.appendChild(buildDirRow({ path: root, name: root, hint: '授权根目录', kind: 'root' }));
    }
    return;
  }
  const up = upTargetFor(d.current);
  if (up) {
    const row = document.createElement('div');
    row.className = 'dir-row';
    const enter = document.createElement('button');
    enter.type = 'button';
    enter.className = 'dir-enter';
    enter.title = up.toRoots ? '返回授权根目录' : '返回上级目录：' + up.path;
    enter.innerHTML = `<span class="dir-ic up">${icon('arrow-up')}</span><span class="dir-text"><span class="dir-name"></span><span class="dir-path"></span></span>`;
    enter.querySelector('.dir-name').textContent = up.toRoots ? '返回授权根目录' : '返回上级目录';
    enter.querySelector('.dir-path').textContent = up.toRoots ? '查看全部授权根目录' : up.path;
    enter.addEventListener('click', () => loadDir(up.toRoots ? null : up.path));
    row.appendChild(enter);
    list.appendChild(row);
  }
  for (const entry of d.entries) {
    list.appendChild(buildDirRow({ path: entry, name: baseName(entry) || entry, hint: entry, kind: 'sub' }));
  }
  if (!d.entries.length) {
    const empty = document.createElement('div');
    empty.className = 'dir-empty';
    empty.textContent = '此目录下没有子目录，可直接点击“选择当前目录”，或在上方输入更深层的路径。';
    list.appendChild(empty);
  }
}

function renderDirDialog() {
  if (!$('dirDialog').open && !state.dir.kind) return;
  renderDirCrumbs();
  renderDirList();
  updateDirAuthUi();
  const alert = $('dirAlert');
  if (state.dir.error) {
    alert.hidden = false;
    alert.innerHTML = `${icon('alert')}<span></span>`;
    alert.querySelector('span').textContent = state.dir.error;
  } else {
    alert.hidden = true;
    alert.textContent = '';
  }
  $('dirRefreshButton').disabled = state.dir.loading;
  $('dirRefreshButton').querySelector('.icon')?.classList.toggle('spin', state.dir.loading);
  const useButton = $('dirUseCurrentButton');
  useButton.disabled = !state.dir.current || state.dir.loading;
  const hint = $('dirCurrentHint');
  hint.textContent = state.dir.current ? '当前目录：' + state.dir.current : (state.dir.loading ? '正在读取授权目录…' : '当前位于授权根目录，请选择或进入一个目录。');
  hint.title = state.dir.current || '';
}

function closeDirDialog() {
  state.dir.seq += 1;
  state.dir.loading = false;
  const dialog = $('dirDialog');
  if (dialog.open) dialog.close();
}

function getSdk() {
  if (state.sdk !== undefined) return Promise.resolve(state.sdk);
  if (!state.sdkPromise) {
    state.sdkPromise = import('./trim-web-app.js')
      .then((mod) => { state.sdk = mod && mod.TrimApp ? new mod.TrimApp({ appName: 'supcraft' }) : null; return state.sdk; })
      .catch((error) => { console.warn('SDK load failed', error); state.sdk = null; return null; });
  }
  return state.sdkPromise;
}

async function applyDirectoryChoice(kind, rawPath) {
  const path = String(rawPath || '').trim();
  if (!kind || !path) return;
  if (kind === 'source') {
    if (state.settings.sourceDirectories.some((dir) => samePath(dir, path))) {
      toast('info', '该目录已在字幕目录中。');
      return;
    }
    const prevDirs = [...state.settings.sourceDirectories];
    const prevKnown = new Set(state.files.map((file) => file.path));
    state.settings.sourceDirectories = [...prevDirs, path];
    renderSources();
    updateScanAvailability();
    const ok = await persistSettings({ silent: true });
    if (!ok) {
      state.settings.sourceDirectories = prevDirs;
      renderSources();
      updateScanAvailability();
      return;
    }
    toast('success', '已添加字幕目录：' + path);
    await loadFiles({ mode: 'add', previousPaths: prevKnown, silent: true });
  } else if (kind === 'output') {
    $('outputDirectory').value = path;
    syncPathInputTitle($('outputDirectory'));
    clearFieldError('outputDirectory');
    setRunError('');
    const ok = await persistSettings({ silent: true });
    if (ok) toast('success', '输出目录已保存。');
  } else if (kind === 'font') {
    $('fontDirectory').value = path;
    syncPathInputTitle($('fontDirectory'));
    clearFieldError('fontDirectory');
    updateFontUi();
    const ok = await persistSettings({ silent: true });
    if (ok) toast('success', '字体目录已保存。');
  } else if (kind === 'preview') {
    const out = String(state.settings.outputDirectory || '').trim();
    const follow = !!out && samePath(path, out);
    toast('success', '预览目录已临时切换：' + path);
    await setPreviewDirectory(path, { follow, selectFirst: true });
  } else if (kind === 'muxVideo') {
    applyMuxDirChoice('video', path);
    toast('success', 'MKV 视频目录已更新：' + path);
  } else if (kind === 'muxSup') {
    applyMuxDirChoice('sup', path);
    toast('success', 'SUP 字幕目录已更新：' + path);
  } else if (kind === 'muxOut') {
    applyMuxDirChoice('out', path);
    toast('success', '输出父目录已更新：' + path);
  }
}

async function chooseDir(path) {
  const kind = state.dir.kind;
  const clean = String(path || '').trim();
  if (!kind || !clean) return;
  closeDirDialog();
  await applyDirectoryChoice(kind, clean);
}

function readPendingAuth() {
  try {
    const raw = localStorage.getItem(KEYS.auth);
    if (!raw) return null;
    const pending = JSON.parse(raw);
    if (!pending || typeof pending !== 'object' || typeof pending.state !== 'string' || !pending.state) return null;
    const age = Date.now() - Number(pending.createdAt || 0);
    if (!Number.isFinite(age) || age < 0 || age > AUTH_MAX_AGE) { localStorage.removeItem(KEYS.auth); return null; }
    return pending;
  } catch { return null; }
}
function writePendingAuth(pending) {
  try { localStorage.setItem(KEYS.auth, JSON.stringify(pending)); return true; } catch { return false; }
}
function clearPendingAuth() {
  try { localStorage.removeItem(KEYS.auth); } catch { /* ignore */ }
}
function randomState() {
  try {
    if (!window.crypto || typeof window.crypto.getRandomValues !== 'function') return null;
    const bytes = new Uint8Array(32);
    window.crypto.getRandomValues(bytes);
    return Array.from(bytes, (byte) => byte.toString(16).padStart(2, '0')).join('');
  } catch { return null; }
}

async function applyAuthResult(kind, before, roots, resultPaths) {
  if (state.authApplying) return false;
  state.authApplying = true;
  try {
    const beforeList = Array.isArray(before) ? before : [];
    const added = roots.filter((root) => !beforeList.some((old) => samePath(old, root)));
    let chosen = added[0] || null;
    if (!chosen && Array.isArray(resultPaths)) {
      for (const path of resultPaths) {
        if (typeof path === 'string' && roots.some((root) => isUnderRoot(path, root))) { chosen = path; break; }
      }
    }
    if (chosen) {
      if ($('dirDialog').open) closeDirDialog();
      toast('success', added.length ? '已获得新的授权目录：' + chosen : '已选择已授权目录：' + chosen);
      await applyDirectoryChoice(kind, chosen);
      return true;
    }
    // 没有新目录：回到授权根目录刷新列表，便于直接复用已授权目录
    if ($('dirDialog').open) {
      setDirMessage('授权已完成，但没有发现新的可用目录。可直接在列表中选择已授权目录，或检查飞牛授权范围。', 'info');
      await loadDir(null, { fillInput: true });
    } else {
      toast('info', '授权已完成，但没有发现新的可用目录。');
    }
    return false;
  } finally {
    state.authApplying = false;
  }
}

async function startAuthFlow() {
  if (state.dir.authBusy) return;
  const kind = state.dir.kind;
  if (!kind) return;
  if (state.development) {
    setDirMessage('开发模式下无需飞牛授权，可直接浏览或输入已授权的路径。', 'warn');
    return;
  }
  const sdk = await getSdk();
  if (!sdk) {
    setDirMessage('无法加载飞牛 SDK（trim-web-app.js），请直接浏览或手动输入已授权目录，或在飞牛应用中重新打开本页。', 'danger');
    toast('error', '飞牛 SDK 不可用');
    return;
  }
  state.dir.authBusy = true;
  state.dir.message = null;
  updateDirAuthUi();
  try {
    await sdk.ready();
    if (sdk.isWeb === false) {
      throw new Error('当前为移动端 WebView 环境，不支持网页授权。');
    }
    if (sdk.isStandaloneWeb) {
      const authState = randomState();
      if (!authState) throw new Error('当前环境无法生成安全随机数，不能发起授权。');
      const before = await refreshAuth();
      const pending = { state: authState, kind, before: [...before], createdAt: Date.now(), method: 'pickSharedFile', appName: 'supcraft' };
      if (!writePendingAuth(pending)) throw new Error('浏览器存储不可用，无法安全保存授权状态。');
      const url = await sdk.openAppAuth('pickSharedFile', {
        appName: 'supcraft',
        sidebarGroup: ['myFiles', 'otherShare', 'external', 'favorites'],
        redirectUri: CALLBACK_PATH,
        state: authState
      }, { target: '_blank', features: 'width=760,height=640' });
      state.dir.authBusy = false;
      setDirMessage('已发起飞牛授权，请在授权窗口中选择目录并确认。若窗口未弹出，请允许浏览器弹窗后重试。', 'info');
      if (!url) console.warn('openAppAuth returned no url');
    } else {
      const before = await refreshAuth();
      state.dir.message = '请在飞牛授权窗口中选择目录并确认…';
      state.dir.messageKind = 'info';
      updateDirAuthUi();
      const authTitles = {
        source: '选择字幕目录',
        output: '选择输出目录',
        font: '选择字体目录',
        preview: '选择 SUP 预览目录',
        muxVideo: '选择 MKV 视频目录',
        muxSup: '选择 SUP 字幕目录',
        muxOut: '选择输出父目录'
      };
      const result = await sdk.pickSharedFile({
        title: authTitles[kind] || '选择目录',
        okText: '确认授权',
        creatable: true,
        sidebarGroup: ['myFiles', 'otherShare', 'external', 'favorites']
      });
      const picked = Array.isArray(result?.data) ? result.data.filter((item) => typeof item === 'string') : [];
      if (!result) {
        if ($('dirDialog').open) setDirMessage('未选择目录或授权未完成，可重新发起授权，或直接浏览、输入已授权目录。', 'info');
        return;
      }
      const roots = await refreshAuth();
      const completed = await applyAuthResult(kind, before, roots, picked);
      if (!completed && !picked.length && $('dirDialog').open) {
        setDirMessage('未选择目录或授权未完成，可重新发起授权，或直接浏览、输入已授权目录。', 'info');
      }
    }
  } catch (error) {
    const message = '发起授权失败：' + (error?.message || String(error));
    if ($('dirDialog').open) setDirMessage(message, 'danger');
    toast('error', message);
  } finally {
    state.dir.authBusy = false;
    if ($('dirDialog').open) updateDirAuthUi();
  }
}

async function onAuthMessage(event) {
  if (event.origin !== location.origin) return;
  if (event.source === window || !event.source) return;
  const data = event.data;
  if (!data || typeof data !== 'object' || data.type !== 'supcraft:auth-result') return;
  const result = data.result;
  if (!result || typeof result !== 'object') return;

  const pending = readPendingAuth();
  if (!pending) return;
  if (!$('dirDialog').open || state.dir.kind !== pending.kind) return;

  // 严格校验随机 state 与来源字段
  if (typeof result.state !== 'string' || result.state !== pending.state) {
    toast('error', '授权校验失败：state 不匹配，已忽略该结果。');
    return;
  }
  if (result.method && result.method !== 'pickSharedFile') {
    toast('error', '授权校验失败：授权方式不匹配，已忽略该结果。');
    return;
  }
  if (result.appName && result.appName !== 'supcraft') {
    toast('error', '授权校验失败：应用标识不匹配，已忽略该结果。');
    return;
  }
  clearPendingAuth();
  if (state.authApplying) return;

  if (result.status === 'error' || result.error) {
    const code = typeof result.error === 'string' ? result.error : '';
    const message = code === 'access_denied'
      ? '授权被拒绝。'
      : code === 'state_mismatch' || code === 'state_expired'
        ? '授权校验失败：state 不匹配或授权会话已失效，请重新发起授权。'
        : code === 'invalid_callback'
          ? '授权回调参数无效，请重新发起授权。'
          : `授权失败：${code || '未知错误'}`;
    if ($('dirDialog').open) setDirMessage(message, 'danger');
    toast('error', message);
    return;
  }

  state.dir.authBusy = true;
  if ($('dirDialog').open) setDirMessage('授权完成，正在刷新授权目录…', 'info');
  try {
    const roots = await refreshAuth();
    const paths = Array.isArray(result.path) ? result.path.filter((item) => typeof item === 'string') : [];
    await applyAuthResult(pending.kind, pending.before, roots, paths);
  } catch (error) {
    const message = '刷新授权目录失败：' + (error?.message || String(error));
    if ($('dirDialog').open) setDirMessage(message, 'danger');
    toast('error', message);
  } finally {
    state.dir.authBusy = false;
    if ($('dirDialog').open) updateDirAuthUi();
  }
}

async function checkPendingAuth() {
  if (state.authApplying || !$('dirDialog').open) return;
  const now = Date.now();
  if (now - state.pendingCheckAt < 1200) return;
  state.pendingCheckAt = now;
  const pending = readPendingAuth();
  if (!pending || pending.method !== 'pickSharedFile') return;
  if (state.dir.kind !== pending.kind || state.dir.authBusy) return;
  try {
    const roots = await refreshAuth();
    const before = Array.isArray(pending.before) ? pending.before : [];
    const added = roots.filter((root) => !before.some((old) => samePath(old, root)));
    if (!added.length) return;
    // 再次确认 pending 未被替换
    const current = readPendingAuth();
    if (!current || current.state !== pending.state) return;
    clearPendingAuth();
    await applyAuthResult(pending.kind, before, roots, []);
    if ($('dirDialog').open) updateDirAuthUi();
  } catch { /* 等待用户下一次操作 */ }
}

/* ── Boot & events ───────────────────────────────────────── */

function bindEvents() {
  $('brandLink').addEventListener('click', (event) => { event.preventDefault(); setView('workbench'); });
  $('navWorkbench').addEventListener('click', () => setView('workbench'));
  $('navPreview').addEventListener('click', () => setView('preview'));
  $('navMux').addEventListener('click', () => setView('mux'));
  $('navJobs').addEventListener('click', () => setView('jobs'));
  $('statusButton').addEventListener('click', () => {
    if ($('statusPopover').hidden) openStatusPopover(); else closeStatusPopover();
  });
  $('statusPopoverClose').addEventListener('click', closeStatusPopover);
  $('statusRefreshButton').addEventListener('click', refreshStatusFromPopover);
  $('themeButton').addEventListener('click', cycleTheme);
  $('noticeClose').addEventListener('click', hideNotice);

  // Workbench: files
  $('addSourceButton').addEventListener('click', () => openDirDialog('source'));
  $('scanButton').addEventListener('click', () => scanFilesWithFeedback('manual'));
  $('fileSearch').addEventListener('input', (event) => {
    state.search = event.target.value;
    renderFiles({ keepScroll: false });
  });
  $('searchClear').addEventListener('click', () => {
    state.search = '';
    $('fileSearch').value = '';
    renderFiles();
    $('fileSearch').focus();
  });
  $('fileFilter').addEventListener('change', (event) => {
    state.fileFilter = ['all', 'selected', 'unselected'].includes(event.target.value) ? event.target.value : 'all';
    renderFiles({ keepScroll: false });
  });
  $('selectAll').addEventListener('change', (event) => selectAllVisible(event.target.checked));
  $('fileList').addEventListener('click', (event) => {
    const row = event.target.closest('.file-row');
    if (!row || !row.dataset.path) return;
    toggleFile(row.dataset.path, !state.selected.has(row.dataset.path));
  });
  $('fileList').addEventListener('keydown', (event) => {
    if (event.key !== 'Enter' && event.key !== ' ') return;
    const row = event.target.closest('.file-row');
    if (!row || !row.dataset.path) return;
    event.preventDefault();
    toggleFile(row.dataset.path, !state.selected.has(row.dataset.path));
  });

  // Workbench: settings
  $('outputPickButton').addEventListener('click', () => openDirDialog('output'));
  $('fontPickButton').addEventListener('click', () => openDirDialog('font'));
  const outputInput = $('outputDirectory');
  outputInput.addEventListener('input', () => { syncPathInputTitle(outputInput); clearFieldError('outputDirectory'); setRunError(''); });
  outputInput.addEventListener('change', () => { syncPathInputTitle(outputInput); persistSettings({ silent: true }); });
  outputInput.addEventListener('keydown', (event) => { if (event.key === 'Enter') { event.preventDefault(); outputInput.blur(); } });
  const fontInput = $('fontDirectory');
  fontInput.addEventListener('input', () => { syncPathInputTitle(fontInput); clearFieldError('fontDirectory'); updateFontUi(); });
  fontInput.addEventListener('change', () => { syncPathInputTitle(fontInput); persistSettings({ silent: true }); });
  fontInput.addEventListener('keydown', (event) => { if (event.key === 'Enter') { event.preventDefault(); fontInput.blur(); } });
  $('fontCheckButton').addEventListener('click', openFontDialog);

  $('formatSeg').addEventListener('click', (event) => {
    const button = event.target.closest('.seg-btn');
    if (!button || button.disabled) return;
    const format = button.dataset.format;
    if (!FORMATS.includes(format) || state.prefs.format === format) return;
    state.prefs.format = format;
    savePrefs();
    clearFieldError('format');
    updateOptionConstraints();
    updateRunPanel();
  });
  $('formatSeg').addEventListener('keydown', (event) => {
    if (!['ArrowLeft', 'ArrowRight'].includes(event.key)) return;
    const buttons = [...$('formatSeg').querySelectorAll('.seg-btn')].filter((button) => !button.disabled);
    if (!buttons.length) return;
    event.preventDefault();
    const currentIndex = buttons.findIndex((button) => button.dataset.format === state.prefs.format);
    const next = buttons[(currentIndex + (event.key === 'ArrowRight' ? 1 : -1) + buttons.length) % buttons.length];
    next.focus();
    next.click();
  });
  $('resolution').addEventListener('change', (event) => {
    const value = Number(event.target.value);
    if (!RESOLUTIONS.includes(value)) return;
    state.prefs.resolution = value;
    const high = value > 1080;
    if (high && state.prefs.format !== 'bdn') {
      state.prefs.format = 'bdn';
      toast('info', `${value}p 仅支持 BDN，输出格式已切换为 BDN。`);
    }
    savePrefs();
    clearFieldError('format');
    updateOptionConstraints();
    updateRunPanel();
  });
  $('frameRate').addEventListener('change', (event) => {
    const value = Number(event.target.value);
    if (!FRAME_RATES.includes(value)) return;
    state.prefs.frameRate = value;
    savePrefs();
    clearFieldError('format');
  });
  $('language').addEventListener('input', (event) => {
    clearFieldError('language');
    const value = event.target.value.trim();
    if (/^[A-Za-z]{3}$/.test(value)) {
      state.prefs.language = value;
      savePrefs();
      updateOptionConstraints();
    }
  });
  $('language').addEventListener('blur', (event) => {
    event.target.value = event.target.value.trim();
    if (/^[A-Za-z]{3}$/.test(event.target.value)) {
      state.prefs.language = event.target.value;
      savePrefs();
      updateOptionConstraints();
    }
  });
  $('hdr').addEventListener('change', (event) => {
    state.prefs.hdr = event.target.checked === true;
    savePrefs();
    updateOptionConstraints();
  });
  $('dimPercent').addEventListener('input', (event) => {
    clearFieldError('dimPercent');
    const value = Number(event.target.value);
    if (event.target.value !== '' && Number.isFinite(value) && value >= 0 && value <= 100) {
      state.prefs.dimPercent = Math.round(value);
      savePrefs();
      updateOptionConstraints();
    }
  });
  $('dimPercent').addEventListener('change', (event) => {
    const value = Math.round(Number(event.target.value));
    if (Number.isFinite(value)) {
      const clamped = Math.min(100, Math.max(0, value));
      state.prefs.dimPercent = clamped;
      event.target.value = String(clamped);
      savePrefs();
      clearFieldError('dimPercent');
      updateOptionConstraints();
    }
  });
  $('palettePng').addEventListener('change', (event) => {
    state.prefs.palettePng = event.target.checked === true;
    savePrefs();
    updateOptionConstraints();
  });
  $('useGpu').addEventListener('change', (event) => {
    state.prefs.useGpu = event.target.checked === true;
    savePrefs();
    updateOptionConstraints();
  });
  $('fastEffects').addEventListener('change', (event) => {
    state.prefs.fastEffects = event.target.checked === true;
    savePrefs();
    updateOptionConstraints();
  });
  $('useBuiltinFallback').addEventListener('change', (event) => {
    state.prefs.useBuiltinFallback = event.target.checked === true;
    savePrefs();
    updateFontUi();
    updateOptionConstraints();
    updateRunPanel();
    persistSettings({ silent: true });
  });
  $('advancedPanel').addEventListener('toggle', () => {
    state.prefs.advancedOpen = $('advancedPanel').open === true;
    savePrefs();
  });
  $('resetOptionsButton').addEventListener('click', () => {
    const keepBuiltin = state.prefs.useBuiltinFallback;
    state.prefs = { ...defaultPrefs(), useBuiltinFallback: keepBuiltin, advancedOpen: state.prefs.advancedOpen, jobFilter: state.prefs.jobFilter };
    savePrefs();
    clearOptionErrors();
    syncPrefsToControls();
    toast('success', '已恢复默认转换参数');
  });
  $('startButton').addEventListener('click', start);
  $('cancelRunButton').addEventListener('click', cancelRun);

  // Jobs
  $('jobsRefreshButton').addEventListener('click', manualRefreshJobs);
  $('jobsClearButton').addEventListener('click', confirmAndClearJobs);
  $('jobFilters').addEventListener('click', (event) => {
    const chip = event.target.closest('.chip[data-filter]');
    if (!chip) return;
    setJobFilter(chip.dataset.filter);
  });
  $('jobList').addEventListener('click', (event) => {
    const action = event.target.closest('[data-job-action]');
    if (action) {
      event.stopPropagation();
      const id = action.dataset.id;
      if (action.dataset.jobAction === 'cancel') cancelJob(id);
      else if (action.dataset.jobAction === 'retry') retryJob(id);
      return;
    }
    const card = event.target.closest('.job-card');
    if (card && card.dataset.jobId) selectJob(card.dataset.jobId);
  });
  $('jobList').addEventListener('keydown', (event) => {
    if (event.key !== 'Enter' && event.key !== ' ') return;
    if (event.target.closest('button')) return;
    const card = event.target.closest('.job-card');
    if (!card || !card.dataset.jobId) return;
    event.preventDefault();
    selectJob(card.dataset.jobId);
  });
  $('jobDetail').addEventListener('click', (event) => {
    const button = event.target.closest('[data-detail-action]');
    if (!button) return;
    const action = button.dataset.detailAction;
    const id = button.dataset.id || state.selectedJobId;
    if (action === 'cancel') cancelJob(id);
    else if (action === 'retry') retryJob(id);
    else if (action === 'open-output') openOutputLocation(currentDetailJob());
    else if (action === 'preview-sup') openSupPreview(button.dataset.path || '');
    else if (action === 'refresh-log') { fetchJobDetail(state.selectedJobId); fetchJobLog(state.selectedJobId); }
    else if (action === 'copy-log') {
      const text = currentDetailJob() && state.log.jobId === state.selectedJobId ? state.log.text : '';
      copyText(text || $('jobLogView')?.textContent || '').then((ok) => toast(ok ? 'success' : 'error', ok ? '日志已复制' : '复制失败，请手动选择日志文本'));
    } else if (action === 'go-workbench') setView('workbench');
  });
  $('jobDetail').addEventListener('scroll', (event) => {
    const target = event.target;
    if (!target || target.id !== 'jobLogView') return;
    const nearBottom = target.scrollHeight - target.scrollTop - target.clientHeight < 24;
    state.logAutoScroll = nearBottom;
    if (!nearBottom) state.logScrollTop = target.scrollTop;
  }, true);

  // SUP preview
  $('supDirButton').addEventListener('click', () => openDirDialog('preview'));
  $('supRefreshButton').addEventListener('click', () => {
    if (state.preview.loading) return;
    loadPreviewList({ selectFirst: true, reloadSelected: true, keepListScroll: true });
  });
  $('supDirResetButton').addEventListener('click', () => {
    const out = String(state.settings.outputDirectory || '').trim();
    if (!out) return;
    state.preview.followOutput = true;
    setPreviewDirectory(out, { follow: true, selectFirst: true });
  });
  $('supSearch').addEventListener('input', (event) => {
    state.preview.search = event.target.value;
    renderPreviewList({ resetScroll: true });
  });
  $('supSearchClear').addEventListener('click', () => {
    state.preview.search = '';
    $('supSearch').value = '';
    renderPreviewList({ resetScroll: true });
    $('supSearch').focus();
  });
  $('supList').addEventListener('click', (event) => {
    const row = event.target.closest('.sup-row');
    if (!row || !row.dataset.path) return;
    selectPreviewFile(row.dataset.path);
  });
  $('supList').addEventListener('keydown', (event) => {
    if (event.key !== 'Enter' && event.key !== ' ') return;
    const row = event.target.closest('.sup-row');
    if (!row || !row.dataset.path) return;
    event.preventDefault();
    selectPreviewFile(row.dataset.path);
  });
  $('viewerBody').addEventListener('click', (event) => {
    const target = event.target.closest('[data-pv-action]');
    if (!target) return;
    if (target.dataset.pvAction === 'zoom') {
      const index = Number(target.dataset.index);
      if (Number.isInteger(index)) openPreviewLightbox(index);
    }
  });
  $('viewerFirstButton').addEventListener('click', () => previewGoToPage(1));
  $('viewerPrevButton').addEventListener('click', () => previewGoToPage(state.preview.page - 1));
  $('viewerNextButton').addEventListener('click', () => previewGoToPage(state.preview.page + 1));
  $('viewerLastButton').addEventListener('click', () => previewGoToPage(previewPageCount()));
  $('viewerJumpButton').addEventListener('click', () => previewJumpToRow($('viewerJumpInput').value));
  $('viewerJumpInput').addEventListener('input', (event) => event.target.classList.remove('invalid'));
  $('viewerJumpInput').addEventListener('keydown', (event) => {
    if (event.key === 'Enter') {
      event.preventDefault();
      previewJumpToRow(event.target.value);
    }
  });
  $('supImagePrevButton').addEventListener('click', () => stepPreviewLightbox(-1));
  $('supImageNextButton').addEventListener('click', () => stepPreviewLightbox(1));
  $('supImageStage').addEventListener('click', (event) => {
    const target = event.target.closest('[data-pv-action="retry-image"]');
    if (!target || !state.preview.lightbox) return;
    const index = state.preview.lightbox.index;
    requestPreviewImage(index, true);
    renderLightbox();
    updatePreviewThumb(index);
  });
  $('supImageDialog').addEventListener('click', (event) => {
    if (event.target === $('supImageDialog')) $('supImageDialog').close();
  });
  $('supImageDialog').addEventListener('close', onPreviewLightboxClosed);

  // MKV mux
  $('muxVideoPickButton').addEventListener('click', () => openDirDialog('muxVideo'));
  $('muxSupPickButton').addEventListener('click', () => openDirDialog('muxSup'));
  $('muxOutPickButton').addEventListener('click', () => openDirDialog('muxOut'));
  const muxDirBindings = [['muxVideoDir', 'video'], ['muxSupDir', 'sup'], ['muxOutDir', 'out']];
  for (const [id, key] of muxDirBindings) {
    const input = $(id);
    input.addEventListener('input', () => applyMuxDirInput(key, input.value, false));
    input.addEventListener('change', () => {
      applyMuxDirInput(key, input.value, true);
      const current = key === 'video' ? state.mux.videoDirectory : key === 'sup' ? state.mux.subtitleDirectory : state.mux.outputParent;
      input.value = current || '';
      syncPathInputTitle(input);
    });
    input.addEventListener('keydown', (event) => {
      if (event.key === 'Enter') { event.preventDefault(); input.blur(); }
    });
  }
  $('muxScanButton').addEventListener('click', () => runMuxScan());
  $('muxFilter').addEventListener('change', (event) => muxSetFilter(event.target.value));
  $('muxSelectAll').addEventListener('change', (event) => muxToggleSelectAll(event.target.checked));
  $('muxPairsBody').addEventListener('change', (event) => {
    const target = event.target;
    if (!target) return;
    if (target.matches('input[data-mux-check]')) {
      const rowEl = target.closest('.mux-row');
      if (rowEl) toggleMuxRow(rowEl.dataset.key, target.checked);
    } else if (target.matches('select[data-mux-select]')) {
      const rowEl = target.closest('.mux-row');
      if (rowEl) changeMuxRowSubtitle(rowEl.dataset.key, target.value);
    }
  });
  $('muxSubmitButton').addEventListener('click', submitMuxJobs);
  $('muxLanguage').addEventListener('change', (event) => {
    const m = state.mux;
    if (m.submitting) { syncMuxLanguageUi(); return; }
    const value = event.target.value === MUX_CUSTOM_LANGUAGE ? MUX_CUSTOM_LANGUAGE : (MUX_LANGUAGE_MAP.has(event.target.value) ? event.target.value : 'zh-Hans');
    m.language = value;
    m.languageError = '';
    m.submitError = '';
    m.submitMessage = null;
    syncMuxLanguageUi();
    updateMuxSubmitBar();
    if (value === MUX_CUSTOM_LANGUAGE) $('muxLanguageCustom')?.focus();
  });
  const muxLanguageInput = $('muxLanguageCustom');
  muxLanguageInput.addEventListener('input', () => {
    const m = state.mux;
    if (m.submitting) return;
    m.customLanguage = muxLanguageInput.value;
    m.languageError = '';
    m.submitError = '';
    m.submitMessage = null;
    syncMuxLanguageUi();
    updateMuxSubmitBar();
  });
  muxLanguageInput.addEventListener('blur', () => {
    const m = state.mux;
    if (m.submitting || m.language !== MUX_CUSTOM_LANGUAGE) return;
    const raw = muxLanguageInput.value.trim();
    const normalized = normalizeMuxLanguageCode(raw);
    if (normalized) {
      m.customLanguage = normalized;
      muxLanguageInput.value = normalized;
      m.languageError = '';
    } else {
      m.customLanguage = raw;
      m.languageError = raw ? '语言代码格式无效，请使用标准化 BCP47，例如 nl 或 pt-BR。' : '请填写标准化 BCP47 语言代码，例如 nl 或 pt-BR。';
    }
    m.submitError = '';
    m.submitMessage = null;
    syncMuxLanguageUi();
    updateMuxSubmitBar();
  });
  muxLanguageInput.addEventListener('keydown', (event) => {
    if (event.key === 'Enter') { event.preventDefault(); muxLanguageInput.blur(); }
  });
  $('muxOverwrite').addEventListener('change', (event) => {
    const m = state.mux;
    if (m.submitting) { renderMux(); return; }
    m.overwriteOriginal = event.target.checked === true;
    m.submitError = '';
    m.submitMessage = null;
    renderMux();
  });

  // Confirm dialog
  const confirmDialog = $('confirmDialog');
  const closeConfirmDialog = () => { if (confirmDialog.open) confirmDialog.close(); };
  $('confirmDialogCancel').addEventListener('click', closeConfirmDialog);
  $('confirmDialogClose').addEventListener('click', closeConfirmDialog);
  $('confirmDialogOk').addEventListener('click', () => {
    const pending = confirmDialogResolve;
    confirmDialogResolve = null;
    closeConfirmDialog();
    if (pending) pending.resolve(true);
  });
  confirmDialog.addEventListener('close', () => {
    const pending = confirmDialogResolve;
    confirmDialogResolve = null;
    if (pending) pending.resolve(false);
  });
  confirmDialog.addEventListener('click', (event) => {
    if (event.target === confirmDialog) closeConfirmDialog();
  });

  // Font dialog
  $('analyzeFontsButton').addEventListener('click', () => runFontAnalysis());
  $('missingOnly').addEventListener('change', (event) => {
    state.fontMissingOnly = event.target.checked === true;
    renderFontDialog();
  });
  $('clearFontDialogButton').addEventListener('click', clearFontDialogInputs);
  $('applyFontButton').addEventListener('click', applyFontChanges);
  $('fontDialog').addEventListener('click', (event) => { if (event.target === $('fontDialog')) $('fontDialog').close(); });

  // Dir dialog
  $('dirPathInput').addEventListener('keydown', (event) => { if (event.key === 'Enter') { event.preventDefault(); goDirInput(); } });
  $('dirGoButton').addEventListener('click', goDirInput);
  $('dirRefreshButton').addEventListener('click', refreshDirBrowser);
  $('dirAuthButton').addEventListener('click', startAuthFlow);
  $('dirUseCurrentButton').addEventListener('click', () => { if (state.dir.current) chooseDir(state.dir.current); });
  $('dirDialog').addEventListener('click', (event) => { if (event.target === $('dirDialog')) closeDirDialog(); });
  $('dirDialog').addEventListener('close', () => {
    state.dir.seq += 1;
    state.dir.loading = false;
    if (!state.authApplying) clearPendingAuth();
  });

  for (const button of document.querySelectorAll('[data-close-dialog]')) {
    button.addEventListener('click', () => {
      const dialog = $(button.dataset.closeDialog);
      if (!dialog) return;
      if (dialog.id === 'dirDialog') closeDirDialog(); else dialog.close();
    });
  }

  // Global listeners
  window.addEventListener('message', onAuthMessage);
  window.addEventListener('focus', () => { checkPendingAuth(); });
  window.addEventListener('resize', () => { positionStatusPopover(); layoutLightboxCanvas(); });
  document.addEventListener('visibilitychange', () => {
    if (document.visibilityState === 'visible') {
      checkPendingAuth();
      if (activeJobCount() > 0) refreshJobs({ background: true });
      ensurePolling();
    } else {
      ensurePolling();
    }
  });
  document.addEventListener('keydown', (event) => { if (event.key === 'Escape') closeStatusPopover(); });
  document.addEventListener('click', (event) => {
    const pop = $('statusPopover');
    if (!pop || pop.hidden) return;
    if (pop.contains(event.target) || $('statusButton').contains(event.target)) return;
    closeStatusPopover();
  });
}

async function loadWorkspace() {
  try {
    const view = await api('/settings');
    applySettingsView(view, { syncInputs: true, syncBuiltin: true });
    if (Array.isArray(view?.issues) && view.issues.length) {
      for (const issue of view.issues) {
        if (typeof issue !== 'string') continue;
        if (issue.startsWith('输出目录')) markInvalid('outputDirectory', issue);
        else if (issue.startsWith('字体目录')) markInvalid('fontDirectory', issue);
      }
      showNotice('warn', '配置检查：' + view.issues.join('；'), 'config');
    } else if (state.noticeSource === 'config') hideNotice();
  } catch (error) {
    const message = '读取设置失败：' + (error?.message || String(error));
    if (error?.code === 'network_error') setConnection('offline', error);
    showNotice('danger', message, 'config');
    toast('error', message);
  }

  const tasks = [refreshJobs({ withDetail: state.view === 'jobs', forceDetail: state.view === 'jobs', needLog: state.view === 'jobs', background: true })];
  if (state.settings.sourceDirectories.length) tasks.push(loadFiles({ mode: 'keep', silent: true }));
  else { state.files = []; state.filesLoaded = false; renderFiles(); }
  await Promise.allSettled(tasks);
  updateRunPanel();
  updateNavBadge();
  ensurePolling();
}

function ensureWorkspaceLoaded() {
  if (state.workspaceLoaded) return Promise.resolve();
  if (state.workspacePromise) return state.workspacePromise;
  state.workspacePromise = loadWorkspace()
    .then(() => { state.workspaceLoaded = true; })
    .catch(() => {})
    .finally(() => { state.workspacePromise = null; });
  return state.workspacePromise;
}

async function boot() {
  state.prefs = loadPrefs();
  initTheme();
  bindEvents();
  syncPrefsToControls();
  renderFiles();
  renderJobs();
  renderDetail(true);
  updateRunPanel();
  updateNavBadge();
  renderStatusPopover();
  renderPreviewAll();
  syncMuxInputs();
  renderMux();
  const hash = String(location.hash || '').replace(/^#/, '');
  const initialView = ['jobs', 'preview', 'mux'].includes(hash) ? hash : 'workbench';
  applyViewVisibility(initialView);

  try {
    await checkHealth();
    await ensureWorkspaceLoaded();
  } catch (error) {
    // checkHealth 已展示离线状态；任务区域给出失败态，重连后自动补拉工作区
    state.jobsError = error;
    showNotice('danger', '无法连接 SupCraft 服务：' + (error?.message || '请确认应用正在运行。'), 'connection');
    renderJobs();
    renderDetail(true);
    ensurePolling();
  }
  if (initialView === 'preview') enterPreviewView();
  else if (initialView === 'mux') enterMuxView();
  // 宿主主题：不阻塞首屏
  initHostTheme();
  // 如果之前发起的授权仍在等待（例如独立窗口回调后回到本页），尝试补检一次
  if (readPendingAuth()) setTimeout(checkPendingAuth, 400);
}

if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', boot);
else boot();
