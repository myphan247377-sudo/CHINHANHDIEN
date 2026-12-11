import React, { useCallback, useEffect, useRef, useState } from 'react';
import { Loader2, Zap, Database } from 'lucide-react';
import { invoke, subscribeHostEvents } from './lib/bridge';
import {
  AppInfoDto,
  AppUpdateProgressDto,
  AppVersionCheckResult,
  DataChangedPayload,
  InvoiceFocusNav,
  TabKey,
  ThemeConfig,
  ToastItem,
  UserDto,
} from './lib/types';
import {
  DEFAULT_THEME_CONFIG,
  WALLPAPER_PRESETS,
  clearCustomWallpaper,
  loadCustomWallpaper,
  loadThemeConfig,
  processWallpaperFile,
  sanitizeWallpaperUrl,
  saveCustomWallpaper,
  saveThemeConfig,
  toSafeCssUrl,
} from './lib/themeStorage';
import { TitleBar } from './components/TitleBar';
import { NAV_ITEMS, Sidebar } from './components/Sidebar';
import { CommandPalette } from './components/CommandPalette';
import { ToastContainer } from './components/ToastContainer';
import { DbSettingsModal } from './components/DbSettingsModal';
import { UpdateModal } from './components/UpdateModal';
import { ThemeSettingsModal } from './components/ThemeSettingsModal';
import { LoginView } from './views/LoginView';
import { DashboardView } from './views/DashboardView';
import { CustomersView } from './views/CustomersView';
import { ReadingsView } from './views/ReadingsView';
import { TariffsView } from './views/TariffsView';
import { InvoicesView } from './views/InvoicesView';
import { ReportsView } from './views/ReportsView';
import { AdminView } from './views/AdminView';
import { Stage5OperationsView } from './views/Stage5OperationsView';

export const App: React.FC = () => {
  const [activeTab, setActiveTab] = useState<TabKey>('dashboard');
  const [sidebarCollapsed, setSidebarCollapsed] = useState(false);
  const [themeConfig, setThemeConfig] = useState<ThemeConfig>(loadThemeConfig);
  const [customWallpaperDataUrl, setCustomWallpaperDataUrl] = useState<string | null>(null);
  const [themeModalOpen, setThemeModalOpen] = useState(false);
  const [maximized, setMaximized] = useState(false);
  const [paletteOpen, setPaletteOpen] = useState(false);
  const [dbModalOpen, setDbModalOpen] = useState(false);
  const [updateModalOpen, setUpdateModalOpen] = useState(false);
  const [updateInfo, setUpdateInfo] = useState<AppVersionCheckResult | null>(null);
  const [updateAutoStart, setUpdateAutoStart] = useState(false);
  const [updateProgress, setUpdateProgress] = useState<AppUpdateProgressDto | null>(null);
  const [appInfo, setAppInfo] = useState<AppInfoDto | null>(null);
  const [currentUser, setCurrentUser] = useState<UserDto | null>(null);
  const currentUserRef = useRef<UserDto | null>(null);
  currentUserRef.current = currentUser;
  const [dataRefreshKey, setDataRefreshKey] = useState(0);
  const [toasts, setToasts] = useState<ToastItem[]>([]);
  const [invoiceFocusNav, setInvoiceFocusNav] = useState<InvoiceFocusNav | null>(null);

  const pushToast = useCallback((toast: Omit<ToastItem, 'id'>) => {
    const id = `toast_${Date.now()}_${Math.random().toString(36).slice(2, 7)}`;
    setToasts((prev) => [...prev.slice(-3), { ...toast, id }]);
    setTimeout(() => {
      setToasts((prev) => prev.filter((t) => t.id !== id));
    }, 4200);
  }, []);

  const dismissToast = useCallback((id: string) => {
    setToasts((prev) => prev.filter((t) => t.id !== id));
  }, []);

  // Load custom wallpaper stored in IndexedDB on mount
  useEffect(() => {
    let active = true;
    void loadCustomWallpaper().then((dataUrl) => {
      if (active && dataUrl) {
        setCustomWallpaperDataUrl(dataUrl);
      }
    });
    return () => {
      active = false;
    };
  }, []);

  // Apply theme attribute, glass variables & sync native DWM theme
  useEffect(() => {
    const root = document.documentElement;
    root.setAttribute('data-theme', themeConfig.mode);
    root.setAttribute('data-gold-border', themeConfig.goldCyanBorder ? 'true' : 'false');
    root.style.setProperty('--cosmic-overlay-opacity', themeConfig.overlayOpacity.toFixed(2));
    root.style.setProperty('--cosmic-surface-alpha', themeConfig.glassOpacity.toFixed(2));
    root.style.setProperty(
      '--cosmic-elevated-alpha',
      Math.min(0.95, themeConfig.glassOpacity + 0.08).toFixed(2),
    );
    root.style.setProperty(
      '--cosmic-sidebar-alpha',
      Math.max(0.2, themeConfig.glassOpacity - 0.24).toFixed(2),
    );
    root.style.setProperty('--cosmic-blur', `${themeConfig.glassBlur}px`);
    root.style.setProperty('--cosmic-card-blur', `${Math.max(0, themeConfig.glassBlur - 2)}px`);

    saveThemeConfig(themeConfig);
    void invoke('window.setTheme', { isDark: themeConfig.mode !== 'light' }).catch(() => {});
  }, [themeConfig]);

  // Initial host state + window/db events
  useEffect(() => {
    void invoke<{ maximized: boolean }>('window.getState')
      .then((res) => setMaximized(Boolean(res?.maximized)))
      .catch(() => {});

    void invoke<AppInfoDto>('app.getInfo')
      .then((info) => {
        if (info) {
          setAppInfo(info);
          if (!info.initializing && !info.connected && currentUserRef.current?.role === 'Admin') {
            setDbModalOpen(true);
          }
        }
      })
      .catch(() => {});

    void invoke<UserDto | null>('auth.getSession')
      .then((user) => {
        if (user) {
          setCurrentUser(user);
          if (user.role === 'Customer') setActiveTab('invoices');
        }
      })
      .catch(() => {});

    const timer = window.setTimeout(() => {
      void invoke<AppVersionCheckResult>('app.checkUpdate')
        .then((res) => {
          if (!res) return;
          setUpdateInfo(res);
          if (res.hasUpdate) {
            pushToast({
              kind: 'info',
              title: `Có phiên bản mới v${res.latestVersion}`,
              message: `Bấm nút "Cập nhật v${res.latestVersion}" trên thanh tiêu đề để tự động tải và cài đặt.`,
            });
          }
        })
        .catch(() => {});
    }, 1200);

    const unsubscribe = subscribeHostEvents((ev) => {
      if (ev.event === 'window.stateChanged') {
        setMaximized(Boolean(ev.maximized));
      } else if (ev.event === 'db.statusChanged' && ev.info) {
        const nextInfo = ev.info as AppInfoDto;
        setAppInfo(nextInfo);
        if (!nextInfo.initializing) {
          if (nextInfo.connected) {
            setDataRefreshKey((k) => k + 1);
          } else if (currentUserRef.current?.role === 'Admin') {
            setDbModalOpen(true);
          }
        }
      } else if (ev.event === 'update.progress' && ev.payload) {
        setUpdateProgress(ev.payload as AppUpdateProgressDto);
      } else if (ev.event === 'data.changed' && ev.payload) {
        const changed = ev.payload as DataChangedPayload;
        const activeUsername = currentUserRef.current?.username;
        if (!activeUsername || changed.actor !== activeUsername) {
          pushToast({
            kind: 'info',
            title: 'Đồng bộ thời gian thực',
            message: `${changed.summary} (${changed.actor})`,
          });
          setDataRefreshKey((k) => k + 1);
        }
      }
    });

    return () => {
      window.clearTimeout(timer);
      unsubscribe();
    };
  }, [pushToast]);

  // Global keyboard shortcuts (Ctrl+K, Ctrl+0..7)
  useEffect(() => {
    const onKeyDown = (e: KeyboardEvent) => {
      if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'k') {
        e.preventDefault();
        setPaletteOpen((prev) => !prev);
      } else if (currentUser && (e.ctrlKey || e.metaKey) && e.key >= '0' && e.key <= '7') {
        const idx = Number(e.key);
        const item = NAV_ITEMS[idx];
        if (item && item.allowedRoles.includes(currentUser.role)) {
          e.preventDefault();
          setActiveTab(item.key);
        }
      }
    };
    window.addEventListener('keydown', onKeyDown);
    return () => window.removeEventListener('keydown', onKeyDown);
  }, [currentUser]);

  const handleToggleTheme = useCallback(() => {
    setThemeConfig((prev) => {
      const nextMode =
        prev.mode === 'cosmic' ? 'light' : prev.mode === 'light' ? 'dark' : 'cosmic';
      return { ...prev, mode: nextMode };
    });
  }, []);

  const handleUploadWallpaper = useCallback(
    async (file: File) => {
      try {
        const dataUrl = await processWallpaperFile(file);
        await saveCustomWallpaper(dataUrl);
        setCustomWallpaperDataUrl(dataUrl);
        setThemeConfig((prev) => ({
          ...prev,
          mode: 'cosmic',
          hasCustomImage: true,
          customWallpaperUrl: '',
        }));
        pushToast({
          kind: 'success',
          message: 'Đã cập nhật ảnh nền tùy chỉnh thành công.',
        });
      } catch (err) {
        pushToast({
          kind: 'error',
          title: 'Không thể áp dụng ảnh nền',
          message: err instanceof Error ? err.message : String(err),
        });
      }
    },
    [pushToast],
  );

  const handleClearCustomWallpaper = useCallback(async () => {
    await clearCustomWallpaper();
    setCustomWallpaperDataUrl(null);
    setThemeConfig((prev) => ({
      ...prev,
      hasCustomImage: false,
      customWallpaperUrl: '',
    }));
    pushToast({
      kind: 'info',
      message: 'Đã xóa ảnh nền riêng và quay về mẫu nền có sẵn.',
    });
  }, [pushToast]);

  const handleResetThemeDefaults = useCallback(async () => {
    await clearCustomWallpaper();
    setCustomWallpaperDataUrl(null);
    setThemeConfig({ ...DEFAULT_THEME_CONFIG });
    pushToast({
      kind: 'info',
      message: 'Đã khôi phục giao diện Kính mờ Vàng-Xanh mặc định.',
    });
  }, [pushToast]);

  const handleOpenConfigFolder = useCallback(() => {
    void invoke('app.openDbFolder').catch((err) => {
      pushToast({
        kind: 'error',
        message: err instanceof Error ? err.message : 'Không thể mở thư mục cấu hình.',
      });
    });
  }, [pushToast]);

  const handleOpenInvoiceFromReading = useCallback((nav: InvoiceFocusNav) => {
    setInvoiceFocusNav(nav);
    setActiveTab('invoices');
  }, []);

  const handleDbConnected = useCallback((nextInfo: AppInfoDto) => {
    setAppInfo(nextInfo);
    setCurrentUser(null);
    setDataRefreshKey((k) => k + 1);
  }, []);

  const handleLoginSuccess = useCallback((user: UserDto) => {
    setCurrentUser(user);
    setActiveTab(user.role === 'Customer' ? 'invoices' : 'dashboard');
    setDataRefreshKey((k) => k + 1);
    void invoke<AppInfoDto>('app.getInfo')
      .then((info) => {
        if (info) setAppInfo(info);
      })
      .catch(() => {});
  }, []);

  const handleLogout = useCallback(() => {
    void invoke('auth.logout').catch(() => {});
    setCurrentUser(null);
    setDbModalOpen(false);
    setActiveTab('dashboard');
    void invoke<AppInfoDto>('app.getInfo')
      .then((info) => {
        if (info) setAppInfo(info);
      })
      .catch(() => {});
  }, []);

  const handleClickTitleBarUpdate = useCallback(() => {
    setUpdateProgress(null);
    if (updateInfo?.hasUpdate && updateInfo.downloadUrl) {
      setUpdateAutoStart(true);
    } else {
      setUpdateAutoStart(false);
    }
    setUpdateModalOpen(true);
  }, [updateInfo]);

  const isAdmin = currentUser?.role === 'Admin';
  const isInitializing = appInfo === null || appInfo.initializing;

  const activePreset =
    WALLPAPER_PRESETS.find((p) => p.id === themeConfig.presetId) ?? WALLPAPER_PRESETS[0];

  const safeCustomUrl = sanitizeWallpaperUrl(themeConfig.customWallpaperUrl);
  const isCustomWallpaper =
    (themeConfig.hasCustomImage && Boolean(customWallpaperDataUrl)) || Boolean(safeCustomUrl);

  const wallpaperBackground =
    themeConfig.hasCustomImage && customWallpaperDataUrl
      ? toSafeCssUrl(customWallpaperDataUrl)
      : safeCustomUrl
        ? toSafeCssUrl(safeCustomUrl)
        : activePreset.backgroundCss;

  const wallpaperSizeCss = isCustomWallpaper ? 'cover' : activePreset.backgroundSize;
  const wallpaperRepeatCss = isCustomWallpaper ? 'no-repeat' : activePreset.backgroundRepeat;

  const wallpaperPositionCss =
    themeConfig.wallpaperPosition === 'top'
      ? 'center top'
      : themeConfig.wallpaperPosition === 'bottom'
        ? 'center bottom'
        : 'center center';

  return (
    <div className="relative h-screen w-screen flex flex-col bg-[var(--bg-canvas)] text-[var(--text-primary)] overflow-hidden">
      {themeConfig.mode === 'cosmic' && (
        <>
          <div
            id="dcn-wallpaper-bg"
            className="dcn-wallpaper-bg"
            style={{
              backgroundImage: wallpaperBackground,
              backgroundPosition: wallpaperPositionCss,
              backgroundSize: wallpaperSizeCss,
              backgroundRepeat: wallpaperRepeatCss,
            }}
          />
          <div id="dcn-wallpaper-scrim" className="dcn-wallpaper-scrim" />
        </>
      )}

      <div className="relative z-10 flex-1 min-h-0 flex flex-col">
        <TitleBar
          theme={themeConfig.mode}
          maximized={maximized}
          updateInfo={updateInfo}
          currentVersion={appInfo?.version}
          onClickUpdate={handleClickTitleBarUpdate}
          onToggleTheme={handleToggleTheme}
          onOpenThemeSettings={() => setThemeModalOpen(true)}
          onOpenPalette={() => setPaletteOpen(true)}
        />

        <div className="flex-1 min-h-0 flex">
          {currentUser && (
            <Sidebar
              activeTab={activeTab}
              collapsed={sidebarCollapsed}
              appInfo={appInfo}
              updateInfo={updateInfo}
              currentUser={currentUser}
              onSelectTab={setActiveTab}
              onToggleCollapse={() => setSidebarCollapsed((c) => !c)}
              onOpenThemeSettings={() => setThemeModalOpen(true)}
              onOpenDbSettings={() => {
                if (isAdmin) setDbModalOpen(true);
              }}
              onOpenUpdateModal={handleClickTitleBarUpdate}
              onLogout={handleLogout}
              onToast={pushToast}
            />
          )}

          <main key={dataRefreshKey} className="flex-1 min-w-0 min-h-0 p-4 overflow-hidden">
            {isInitializing ? (
              <div className="h-full flex flex-col items-center justify-center gap-4 text-center animate-fade-in">
                <div className="w-12 h-12 rounded-2xl bg-gradient-to-br from-amber-400 via-sky-400 to-cyan-400 flex items-center justify-center shadow-lg">
                  <Zap className="w-6 h-6 text-white animate-pulse" />
                </div>
                <div className="space-y-1">
                  <div className="flex items-center justify-center gap-2 text-[15px] font-semibold text-[var(--text-primary)]">
                    <Loader2 className="w-4 h-4 animate-spin text-[var(--accent-text)]" />
                    {appInfo?.connectionMode === 'ApiServer'
                      ? 'Đang kết nối máy chủ API Electricity bill ProMax...'
                      : 'Đang kết nối Microsoft SQL Server...'}
                  </div>
                  <p className="text-[12.5px] text-[var(--text-muted)]">
                    {appInfo?.connectionMode === 'ApiServer'
                      ? 'Đang kiểm tra trạng thái Web API và kênh đồng bộ thời gian thực.'
                      : 'Đang kiểm tra cấu trúc bảng và đồng bộ dữ liệu Electricity bill ProMax.'}
                  </p>
                </div>
                {appInfo && (
                  <div className="inline-flex items-center gap-2 px-3 py-1.5 rounded-full bg-[var(--bg-surface)] border border-[var(--border)] text-[11.5px] text-[var(--text-secondary)]">
                    <Database className="w-3.5 h-3.5 text-[var(--accent-text)]" />
                    {appInfo.connectionMode === 'ApiServer'
                      ? 'Đang kết nối máy chủ API Electricity bill ProMax'
                      : 'Hệ thống cơ sở dữ liệu Electricity bill ProMax'}
                  </div>
                )}
              </div>
            ) : !currentUser ? (
              <LoginView
                appInfo={appInfo}
                onLoginSuccess={handleLoginSuccess}
                onOpenThemeSettings={() => setThemeModalOpen(true)}
                onToast={pushToast}
              />
            ) : (
              <>
                {activeTab === 'dashboard' && (
                  <DashboardView
                    onNavigateTab={(tab) => {
                      const target = NAV_ITEMS.find((n) => n.key === tab);
                      if (target && target.allowedRoles.includes(currentUser.role)) {
                        setActiveTab(tab);
                      } else {
                        pushToast({
                          kind: 'info',
                          message: 'Vai trò hiện tại không có quyền truy cập màn hình này.',
                        });
                      }
                    }}
                    onToast={pushToast}
                  />
                )}
                {activeTab === 'customers' && (
                  <CustomersView userRole={currentUser.role} onToast={pushToast} />
                )}
                {activeTab === 'readings' && (
                  <ReadingsView
                    userRole={currentUser.role}
                    onOpenInvoice={handleOpenInvoiceFromReading}
                    onToast={pushToast}
                  />
                )}
                {activeTab === 'tariffs' && (
                  <TariffsView userRole={currentUser.role} onToast={pushToast} />
                )}
                {activeTab === 'invoices' && (
                  <InvoicesView
                    userRole={currentUser.role}
                    currentUser={currentUser}
                    focusNav={invoiceFocusNav}
                    onClearFocusNav={() => setInvoiceFocusNav(null)}
                    onToast={pushToast}
                  />
                )}
                {activeTab === 'operations' && (
                  <Stage5OperationsView userRole={currentUser.role} onToast={pushToast} />
                )}
                {activeTab === 'reports' && <ReportsView onToast={pushToast} />}
                {activeTab === 'admin' && currentUser.role === 'Admin' && (
                  <AdminView currentUser={currentUser} onToast={pushToast} />
                )}
              </>
            )}
          </main>
        </div>
      </div>

      <CommandPalette
        open={paletteOpen}
        theme={themeConfig.mode}
        currentUser={currentUser}
        onClose={() => setPaletteOpen(false)}
        onSelectTab={setActiveTab}
        onToggleTheme={handleToggleTheme}
        onOpenThemeSettings={() => setThemeModalOpen(true)}
        onToggleSidebar={() => setSidebarCollapsed((c) => !c)}
        onOpenDbSettings={() => {
          if (isAdmin) setDbModalOpen(true);
        }}
        onOpenUpdateModal={() => setUpdateModalOpen(true)}
        onLogout={handleLogout}
      />

      <ThemeSettingsModal
        open={themeModalOpen}
        config={themeConfig}
        customWallpaperDataUrl={customWallpaperDataUrl}
        onClose={() => setThemeModalOpen(false)}
        onChangeConfig={setThemeConfig}
        onUploadWallpaper={handleUploadWallpaper}
        onClearCustomWallpaper={handleClearCustomWallpaper}
        onResetDefaults={handleResetThemeDefaults}
      />

      <DbSettingsModal
        open={dbModalOpen && isAdmin}
        isAuthenticated={Boolean(currentUser)}
        initialError={
          appInfo && !appInfo.initializing && !appInfo.connected ? appInfo.connectionError : null
        }
        onClose={() => setDbModalOpen(false)}
        onConnected={handleDbConnected}
        onOpenConfigFolder={handleOpenConfigFolder}
        onToast={pushToast}
      />

      <UpdateModal
        open={updateModalOpen}
        initialCheckResult={updateInfo}
        autoStartDownload={updateAutoStart}
        progress={updateProgress}
        onUpdateChecked={setUpdateInfo}
        onClearAutoStart={() => setUpdateAutoStart(false)}
        onClose={() => {
          setUpdateAutoStart(false);
          setUpdateModalOpen(false);
        }}
        onToast={pushToast}
      />

      <ToastContainer toasts={toasts} onDismiss={dismissToast} />
    </div>
  );
};

export default App;
