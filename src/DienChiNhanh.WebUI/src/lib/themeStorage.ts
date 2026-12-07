import { ThemeConfig, WallpaperPosition } from './types';

export interface WallpaperPreset {
  id: string;
  name: string;
  subtitle: string;
  backgroundCss: string;
  backgroundSize: string;
  backgroundRepeat: string;
  previewCss: string;
}

const STARFIELD_SVG = encodeURIComponent(
  `<svg xmlns="http://www.w3.org/2000/svg" width="520" height="520" viewBox="0 0 520 520">
    <g fill="#ffffff">
      <circle cx="38" cy="44" r="1.2" opacity="0.78"/>
      <circle cx="112" cy="86" r="0.8" opacity="0.55"/>
      <circle cx="196" cy="34" r="1.4" opacity="0.82"/>
      <circle cx="274" cy="72" r="0.9" opacity="0.6"/>
      <circle cx="362" cy="48" r="1.1" opacity="0.72"/>
      <circle cx="468" cy="92" r="1.5" opacity="0.88"/>
      <circle cx="66" cy="168" r="0.9" opacity="0.52"/>
      <circle cx="148" cy="192" r="1.3" opacity="0.75"/>
      <circle cx="238" cy="154" r="0.8" opacity="0.48"/>
      <circle cx="318" cy="186" r="1.5" opacity="0.85"/>
      <circle cx="424" cy="162" r="1.0" opacity="0.65"/>
      <circle cx="492" cy="214" r="0.8" opacity="0.5"/>
      <circle cx="24" cy="284" r="1.3" opacity="0.74"/>
      <circle cx="104" cy="316" r="0.9" opacity="0.58"/>
      <circle cx="186" cy="264" r="1.1" opacity="0.7"/>
      <circle cx="282" cy="306" r="1.6" opacity="0.9"/>
      <circle cx="378" cy="276" r="0.8" opacity="0.52"/>
      <circle cx="454" cy="332" r="1.2" opacity="0.76"/>
      <circle cx="72" cy="402" r="1.4" opacity="0.8"/>
      <circle cx="164" cy="436" r="0.8" opacity="0.54"/>
      <circle cx="246" cy="392" r="1.1" opacity="0.68"/>
      <circle cx="342" cy="448" r="1.3" opacity="0.82"/>
      <circle cx="416" cy="414" r="0.9" opacity="0.6"/>
      <circle cx="496" cy="476" r="1.4" opacity="0.84"/>
    </g>
    <g fill="#fbbf24">
      <circle cx="140" cy="124" r="1.4" opacity="0.75"/>
      <circle cx="392" cy="118" r="1.6" opacity="0.85"/>
      <circle cx="218" cy="356" r="1.5" opacity="0.8"/>
      <circle cx="446" cy="268" r="1.2" opacity="0.7"/>
    </g>
    <g fill="#38bdf8">
      <circle cx="84" cy="242" r="1.5" opacity="0.8"/>
      <circle cx="312" cy="96" r="1.3" opacity="0.72"/>
      <circle cx="356" cy="364" r="1.6" opacity="0.84"/>
      <circle cx="122" cy="474" r="1.3" opacity="0.7"/>
    </g>
  </svg>`,
);

const GEOMETRIC_GRID_SVG = encodeURIComponent(
  `<svg xmlns="http://www.w3.org/2000/svg" width="360" height="360" viewBox="0 0 360 360">
    <g stroke="rgba(56,189,248,0.09)" stroke-width="1" fill="none">
      <path d="M0 90 H360 M0 180 H360 M0 270 H360 M90 0 V360 M180 0 V360 M270 0 V360"/>
    </g>
    <g fill="#fbbf24" opacity="0.55">
      <circle cx="90" cy="90" r="1.6"/>
      <circle cx="270" cy="180" r="1.8"/>
      <circle cx="180" cy="270" r="1.5"/>
    </g>
    <g fill="#38bdf8" opacity="0.65">
      <circle cx="180" cy="90" r="1.6"/>
      <circle cx="90" cy="270" r="1.5"/>
      <circle cx="270" cy="270" r="1.8"/>
    </g>
  </svg>`,
);

export const WALLPAPER_PRESETS: WallpaperPreset[] = [
  {
    id: 'cosmic-starlight',
    name: 'Ánh sao Vũ trụ',
    subtitle: 'Trời đêm ánh vàng & tinh vân xanh',
    backgroundCss: [
      `url("data:image/svg+xml,${STARFIELD_SVG}")`,
      'radial-gradient(ellipse 68% 55% at 72% 28%, rgba(251, 191, 36, 0.30) 0%, rgba(245, 158, 11, 0.10) 42%, transparent 72%)',
      'radial-gradient(ellipse 75% 60% at 22% 74%, rgba(56, 189, 248, 0.28) 0%, rgba(14, 165, 233, 0.08) 45%, transparent 75%)',
      'radial-gradient(circle at 52% 48%, rgba(30, 58, 138, 0.34) 0%, transparent 65%)',
      'linear-gradient(145deg, #040814 0%, #081229 48%, #040916 100%)',
    ].join(', '),
    backgroundSize: '520px 520px, cover, cover, cover, cover',
    backgroundRepeat: 'repeat, no-repeat, no-repeat, no-repeat, no-repeat',
    previewCss:
      'radial-gradient(circle at 72% 28%, rgba(251, 191, 36, 0.55), transparent 56%), radial-gradient(circle at 24% 76%, rgba(56, 189, 248, 0.5), transparent 58%), linear-gradient(145deg, #040814, #0a1733)',
  },
  {
    id: 'electric-aurora',
    name: 'Hào quang Điện lực',
    subtitle: 'Dải cực quang vàng-xanh & lưới sáng',
    backgroundCss: [
      `url("data:image/svg+xml,${GEOMETRIC_GRID_SVG}")`,
      'radial-gradient(ellipse 80% 42% at 62% 18%, rgba(56, 189, 248, 0.32) 0%, transparent 68%)',
      'radial-gradient(ellipse 65% 48% at 28% 82%, rgba(251, 191, 36, 0.26) 0%, transparent 68%)',
      'radial-gradient(ellipse 50% 40% at 85% 75%, rgba(14, 165, 233, 0.20) 0%, transparent 65%)',
      'linear-gradient(155deg, #030712 0%, #09152e 50%, #050c1d 100%)',
    ].join(', '),
    backgroundSize: '360px 360px, cover, cover, cover, cover',
    backgroundRepeat: 'repeat, no-repeat, no-repeat, no-repeat, no-repeat',
    previewCss:
      'radial-gradient(circle at 68% 22%, rgba(56, 189, 248, 0.58), transparent 56%), radial-gradient(circle at 26% 80%, rgba(251, 191, 36, 0.52), transparent 58%), linear-gradient(155deg, #030712, #0b1938)',
  },
  {
    id: 'midnight-gold',
    name: 'Đêm Hoàng kim',
    subtitle: 'Obsidian trầm ấm với quầng sáng vàng',
    backgroundCss: [
      `url("data:image/svg+xml,${STARFIELD_SVG}")`,
      'radial-gradient(circle at 78% 24%, rgba(251, 191, 36, 0.28) 0%, rgba(217, 119, 6, 0.08) 40%, transparent 68%)',
      'radial-gradient(circle at 18% 72%, rgba(56, 189, 248, 0.16) 0%, transparent 56%)',
      'linear-gradient(160deg, #070911 0%, #0d1221 52%, #05070e 100%)',
    ].join(', '),
    backgroundSize: '520px 520px, cover, cover, cover',
    backgroundRepeat: 'repeat, no-repeat, no-repeat, no-repeat',
    previewCss:
      'radial-gradient(circle at 76% 26%, rgba(251, 191, 36, 0.62), transparent 58%), radial-gradient(circle at 20% 74%, rgba(56, 189, 248, 0.34), transparent 55%), linear-gradient(160deg, #070911, #101629)',
  },
  {
    id: 'ocean-nebula',
    name: 'Tinh vân Lam Ngọc',
    subtitle: 'Sương vũ trụ xanh lam sâu dịu mắt',
    backgroundCss: [
      `url("data:image/svg+xml,${STARFIELD_SVG}")`,
      'radial-gradient(ellipse 72% 58% at 32% 28%, rgba(56, 189, 248, 0.28) 0%, transparent 66%)',
      'radial-gradient(ellipse 62% 52% at 80% 78%, rgba(34, 211, 238, 0.22) 0%, transparent 66%)',
      'radial-gradient(circle at 60% 34%, rgba(251, 191, 36, 0.14) 0%, transparent 52%)',
      'linear-gradient(145deg, #030b16 0%, #07192f 52%, #040d1b 100%)',
    ].join(', '),
    backgroundSize: '520px 520px, cover, cover, cover, cover',
    backgroundRepeat: 'repeat, no-repeat, no-repeat, no-repeat, no-repeat',
    previewCss:
      'radial-gradient(circle at 30% 30%, rgba(56, 189, 248, 0.56), transparent 58%), radial-gradient(circle at 78% 76%, rgba(251, 191, 36, 0.36), transparent 54%), linear-gradient(145deg, #030b16, #08203a)',
  },
  {
    id: 'evn-official',
    name: 'EVN Chính thức',
    subtitle: 'Xanh EVN #0B3D91 & Hổ phách #D97706 chuẩn ProMax',
    backgroundCss: [
      `url("data:image/svg+xml,${GEOMETRIC_GRID_SVG}")`,
      'radial-gradient(ellipse 75% 48% at 75% 15%, rgba(217, 119, 6, 0.24) 0%, transparent 65%)',
      'radial-gradient(ellipse 70% 55% at 20% 80%, rgba(11, 61, 145, 0.42) 0%, transparent 72%)',
      'linear-gradient(145deg, #051636 0%, #0B3D91 52%, #072A66 100%)',
    ].join(', '),
    backgroundSize: '360px 360px, cover, cover, cover',
    backgroundRepeat: 'repeat, no-repeat, no-repeat, no-repeat',
    previewCss:
      'radial-gradient(circle at 74% 20%, rgba(217, 119, 6, 0.65), transparent 52%), linear-gradient(145deg, #051636, #0B3D91)',
  },
];

export const DEFAULT_THEME_CONFIG: ThemeConfig = {
  mode: 'cosmic',
  presetId: 'cosmic-starlight',
  customWallpaperUrl: '',
  hasCustomImage: false,
  wallpaperPosition: 'center',
  overlayOpacity: 0.42,
  glassOpacity: 0.68,
  glassBlur: 12,
  goldCyanBorder: true,
};

const THEME_CONFIG_STORAGE_KEY = 'dcn_theme_config_v2';
const CUSTOM_WALLPAPER_FALLBACK_KEY = 'dcn_custom_wallpaper_fallback';
const IDB_NAME = 'dcn_theme_assets_db';
const IDB_STORE = 'assets';
const IDB_WALLPAPER_KEY = 'custom_wallpaper';

function clamp(val: number, min: number, max: number, fallback: number): number {
  if (!Number.isFinite(val)) return fallback;
  return Math.min(max, Math.max(min, val));
}

export function sanitizeWallpaperUrl(raw: string): string {
  const trimmed = (raw ?? '').trim();
  if (!trimmed) return '';
  try {
    const parsed = new URL(trimmed);
    if (parsed.protocol !== 'http:' && parsed.protocol !== 'https:') {
      return '';
    }
    return parsed.href;
  } catch {
    return '';
  }
}

export function toSafeCssUrl(url: string): string {
  const escaped = url.replace(/\\/g, '\\\\').replace(/"/g, '\\"');
  return `url("${escaped}")`;
}

function normalizePosition(pos: unknown): WallpaperPosition {
  if (pos === 'top' || pos === 'bottom' || pos === 'center') return pos;
  return 'center';
}

export function loadThemeConfig(): ThemeConfig {
  try {
    const raw = localStorage.getItem(THEME_CONFIG_STORAGE_KEY);
    if (!raw) return { ...DEFAULT_THEME_CONFIG };
    const parsed = JSON.parse(raw) as Partial<ThemeConfig>;
    const mode =
      parsed.mode === 'cosmic' || parsed.mode === 'dark' || parsed.mode === 'light'
        ? parsed.mode
        : DEFAULT_THEME_CONFIG.mode;
    const presetExists = WALLPAPER_PRESETS.some((p) => p.id === parsed.presetId);
    return {
      mode,
      presetId: presetExists && parsed.presetId ? parsed.presetId : DEFAULT_THEME_CONFIG.presetId,
      customWallpaperUrl:
        typeof parsed.customWallpaperUrl === 'string'
          ? sanitizeWallpaperUrl(parsed.customWallpaperUrl)
          : '',
      hasCustomImage: Boolean(parsed.hasCustomImage),
      wallpaperPosition: normalizePosition(parsed.wallpaperPosition),
      overlayOpacity: clamp(
        Number(parsed.overlayOpacity),
        0.1,
        0.85,
        DEFAULT_THEME_CONFIG.overlayOpacity,
      ),
      glassOpacity: clamp(
        Number(parsed.glassOpacity),
        0.35,
        0.92,
        DEFAULT_THEME_CONFIG.glassOpacity,
      ),
      glassBlur: clamp(Number(parsed.glassBlur), 0, 20, DEFAULT_THEME_CONFIG.glassBlur),
      goldCyanBorder:
        typeof parsed.goldCyanBorder === 'boolean'
          ? parsed.goldCyanBorder
          : DEFAULT_THEME_CONFIG.goldCyanBorder,
    };
  } catch {
    return { ...DEFAULT_THEME_CONFIG };
  }
}

export function saveThemeConfig(config: ThemeConfig): void {
  try {
    localStorage.setItem(THEME_CONFIG_STORAGE_KEY, JSON.stringify(config));
  } catch {
    // ignore storage quota errors
  }
}

function openAssetsDb(): Promise<IDBDatabase> {
  return new Promise((resolve, reject) => {
    if (typeof indexedDB === 'undefined') {
      reject(new Error('IndexedDB không khả dụng.'));
      return;
    }
    const req = indexedDB.open(IDB_NAME, 1);
    req.onupgradeneeded = () => {
      const db = req.result;
      if (!db.objectStoreNames.contains(IDB_STORE)) {
        db.createObjectStore(IDB_STORE);
      }
    };
    req.onsuccess = () => resolve(req.result);
    req.onerror = () => reject(req.error ?? new Error('Không thể mở kho lưu trữ ảnh.'));
  });
}

export async function saveCustomWallpaper(dataUrl: string): Promise<void> {
  try {
    const db = await openAssetsDb();
    await new Promise<void>((resolve, reject) => {
      const tx = db.transaction(IDB_STORE, 'readwrite');
      tx.objectStore(IDB_STORE).put(dataUrl, IDB_WALLPAPER_KEY);
      tx.oncomplete = () => resolve();
      tx.onerror = () => reject(tx.error ?? new Error('Không thể lưu ảnh nền.'));
    });
    db.close();
  } catch {
    try {
      localStorage.setItem(CUSTOM_WALLPAPER_FALLBACK_KEY, dataUrl);
    } catch {
      throw new Error('Ảnh quá lớn hoặc trình duyệt không cho phép lưu cục bộ.');
    }
  }
}

export async function loadCustomWallpaper(): Promise<string | null> {
  try {
    const db = await openAssetsDb();
    const result = await new Promise<string | null>((resolve, reject) => {
      const tx = db.transaction(IDB_STORE, 'readonly');
      const req = tx.objectStore(IDB_STORE).get(IDB_WALLPAPER_KEY);
      req.onsuccess = () => resolve(typeof req.result === 'string' ? req.result : null);
      req.onerror = () => reject(req.error);
    });
    db.close();
    if (result) return result;
  } catch {
    // fallback below
  }
  try {
    return localStorage.getItem(CUSTOM_WALLPAPER_FALLBACK_KEY);
  } catch {
    return null;
  }
}

export async function clearCustomWallpaper(): Promise<void> {
  try {
    const db = await openAssetsDb();
    await new Promise<void>((resolve, reject) => {
      const tx = db.transaction(IDB_STORE, 'readwrite');
      tx.objectStore(IDB_STORE).delete(IDB_WALLPAPER_KEY);
      tx.oncomplete = () => resolve();
      tx.onerror = () => reject(tx.error);
    });
    db.close();
  } catch {
    // ignore
  }
  try {
    localStorage.removeItem(CUSTOM_WALLPAPER_FALLBACK_KEY);
  } catch {
    // ignore
  }
}

export async function processWallpaperFile(file: File): Promise<string> {
  if (!file.type.startsWith('image/')) {
    throw new Error('Vui lòng chọn tệp hình ảnh hợp lệ (PNG, JPG, WebP...).');
  }

  const objectUrl = URL.createObjectURL(file);
  try {
    const img = await new Promise<HTMLImageElement>((resolve, reject) => {
      const el = new Image();
      el.onload = () => resolve(el);
      el.onerror = () => reject(new Error('Không thể đọc dữ liệu ảnh đã chọn.'));
      el.src = objectUrl;
    });

    const maxEdge = 2560;
    const width = img.naturalWidth || img.width;
    const height = img.naturalHeight || img.height;
    if (!width || !height) {
      throw new Error('Kích thước ảnh không hợp lệ.');
    }

    const scale = Math.min(1, maxEdge / Math.max(width, height));
    const targetW = Math.max(1, Math.round(width * scale));
    const targetH = Math.max(1, Math.round(height * scale));

    const canvas = document.createElement('canvas');
    canvas.width = targetW;
    canvas.height = targetH;
    const ctx = canvas.getContext('2d');
    if (!ctx) {
      throw new Error('Trình duyệt không hỗ trợ xử lý ảnh Canvas.');
    }

    ctx.imageSmoothingEnabled = true;
    ctx.imageSmoothingQuality = 'high';
    ctx.drawImage(img, 0, 0, targetW, targetH);

    const webp = canvas.toDataURL('image/webp', 0.86);
    if (webp.startsWith('data:image/webp')) {
      return webp;
    }
    return canvas.toDataURL('image/jpeg', 0.88);
  } finally {
    URL.revokeObjectURL(objectUrl);
  }
}
