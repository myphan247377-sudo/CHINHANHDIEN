import React, { useEffect, useState } from 'react';
import {
  Sparkles,
  Send,
  Loader2,
  KeyRound,
  AlertTriangle,
  CheckCircle2,
  Cpu,
  MessageSquare,
  Trash2,
  RefreshCw,
  Globe,
  Activity,
  XCircle,
} from 'lucide-react';
import { invoke } from '../lib/bridge';
import {
  AiConnectionTestResponse,
  AiModelsResponse,
  AiProtocol,
  AiProvider,
  AiQueryResponse,
  AiSettingsDto,
  ToastItem,
} from '../lib/types';
import { PeriodPicker } from '../components/PeriodPicker';

interface AiAssistantViewProps {
  onToast: (toast: Omit<ToastItem, 'id'>) => void;
}

const SAMPLE_PROMPTS = [
  'Kỳ 11/2026 còn những hộ nào nợ tiền điện?',
  'Hộ nào chưa ghi điện hoặc đang là nháp kỳ 11/2026?',
  'So sánh sản lượng điện kỳ 11/2026 với tháng trước',
  'Top 5 hộ tiêu thụ điện cao nhất kỳ 11/2026',
  'Thống kê doanh thu và phương thức thanh toán kỳ 11/2026',
  'Tra cứu lịch sử sử dụng điện của hộ PE01001289',
];

const PROTOCOL_OPTIONS: { value: AiProtocol; label: string }[] = [
  { value: 'Auto', label: 'Tự động dò giao thức (Khuyên dùng)' },
  { value: 'OpenAiChat', label: 'OpenAI Chat (/v1/chat/completions)' },
  { value: 'OpenAiResponses', label: 'OpenAI Responses / Codex (/v1/responses)' },
  { value: 'AnthropicMessages', label: 'Anthropic Claude (/v1/messages)' },
  { value: 'GeminiNative', label: 'Gemini Native (/v1beta/models)' },
];

export const AiAssistantView: React.FC<AiAssistantViewProps> = ({ onToast }) => {
  const [year, setYear] = useState(2026);
  const [month, setMonth] = useState(11);
  const [question, setQuestion] = useState('');
  const [asking, setAsking] = useState(false);
  const [response, setResponse] = useState<AiQueryResponse | null>(null);

  const [aiSettings, setAiSettings] = useState<AiSettingsDto | null>(null);
  const [configOpen, setConfigOpen] = useState(false);
  const [providerInput, setProviderInput] = useState<AiProvider>('Gemini');
  const [apiBaseUrlInput, setApiBaseUrlInput] = useState('');
  const [apiKeyInput, setApiKeyInput] = useState('');
  const [modelInput, setModelInput] = useState('gemini-2.5-flash');
  const [protocolInput, setProtocolInput] = useState<AiProtocol>('GeminiNative');
  const [availableModels, setAvailableModels] = useState<string[]>([]);
  const [modelFilter, setModelFilter] = useState('');
  const [loadingModels, setLoadingModels] = useState(false);
  const [testingConnection, setTestingConnection] = useState(false);
  const [testResult, setTestResult] = useState<AiConnectionTestResponse | null>(null);
  const [savingKey, setSavingKey] = useState(false);

  const applyProfileToForm = (cfg: AiSettingsDto | null, targetProvider: AiProvider) => {
    if (targetProvider === 'OpenAICompatible') {
      const profile = cfg?.openAiProfile;
      setApiBaseUrlInput(profile?.apiBaseUrl || 'https://api.xingchiapi.com');
      setModelInput(profile?.model || '');
      setProtocolInput(profile?.apiProtocol || 'Auto');
    } else {
      const profile = cfg?.geminiProfile;
      setApiBaseUrlInput(profile?.apiBaseUrl || '');
      setModelInput(profile?.model || 'gemini-2.5-flash');
      setProtocolInput('GeminiNative');
    }
  };

  const loadSettings = async () => {
    try {
      const cfg = await invoke<AiSettingsDto>('ai.getSettings');
      setAiSettings(cfg);
      if (cfg) {
        const activeProvider: AiProvider =
          cfg.provider === 'OpenAICompatible' ? 'OpenAICompatible' : 'Gemini';
        setProviderInput(activeProvider);
        applyProfileToForm(cfg, activeProvider);
      }
    } catch {
      // ignore if session expired
    }
  };

  useEffect(() => {
    void loadSettings();
  }, []);

  const switchProvider = (nextProvider: AiProvider) => {
    setProviderInput(nextProvider);
    applyProfileToForm(aiSettings, nextProvider);
    setApiKeyInput('');
    setAvailableModels([]);
    setModelFilter('');
    setTestResult(null);
  };

  const submitQuestion = async (rawQuestion?: string) => {
    const q = (rawQuestion ?? question).trim();
    if (!q || asking) return;
    if (rawQuestion !== undefined) {
      setQuestion(rawQuestion);
    }

    setAsking(true);
    try {
      const res = await invoke<AiQueryResponse>('ai.ask', {
        question: q,
        defaultYear: year,
        defaultMonth: month,
      });
      setResponse(res);
    } catch (err) {
      onToast({
        kind: 'error',
        title: 'Không thể phân tích câu hỏi',
        message: err instanceof Error ? err.message : String(err),
      });
    } finally {
      setAsking(false);
    }
  };

  const handleFetchModels = async () => {
    if (loadingModels) return;
    setLoadingModels(true);
    setTestResult(null);
    try {
      const res = await invoke<AiModelsResponse>('ai.fetchModels', {
        provider: providerInput,
        apiBaseUrl: apiBaseUrlInput.trim() || null,
        apiKey: apiKeyInput.trim() || null,
      });
      setAvailableModels(res.models);
      if (res.models.length > 0 && (!modelInput.trim() || !res.models.includes(modelInput.trim()))) {
        setModelInput(res.recommendedModel || res.models[0]);
      }
      onToast({
        kind: res.models.length > 0 ? 'success' : 'info',
        message:
          res.models.length > 0
            ? `Đã tải ${res.models.length} model từ ${res.endpointUsed}.`
            : `Kết nối thành công tới ${res.endpointUsed} nhưng danh sách model trống.`,
      });
    } catch (err) {
      onToast({
        kind: 'error',
        title: 'Không tải được danh sách Model',
        message: err instanceof Error ? err.message : String(err),
      });
    } finally {
      setLoadingModels(false);
    }
  };

  const handleTestConnection = async () => {
    if (testingConnection) return;
    setTestingConnection(true);
    try {
      const res = await invoke<AiConnectionTestResponse>('ai.testConnection', {
        provider: providerInput,
        apiBaseUrl: apiBaseUrlInput.trim() || null,
        apiKey: apiKeyInput.trim() || null,
        model: modelInput.trim(),
        apiProtocol: isOpenAiMode ? protocolInput : 'GeminiNative',
      });
      setTestResult(res);
      onToast({
        kind: res.ok ? 'success' : 'error',
        title: res.ok ? 'Kết nối AI thành công' : 'Kiểm tra kết nối thất bại',
        message: res.ok
          ? `${res.modelUsed} (${res.protocolUsed}) phản hồi trong ${res.latencyMs} ms.`
          : res.error || 'Không rõ nguyên nhân lỗi.',
      });
    } catch (err) {
      onToast({
        kind: 'error',
        title: 'Lỗi kiểm tra kết nối AI',
        message: err instanceof Error ? err.message : String(err),
      });
    } finally {
      setTestingConnection(false);
    }
  };

  const handleSaveKey = async (clearKey = false) => {
    if (savingKey) return;
    setSavingKey(true);
    try {
      const saved = await invoke<AiSettingsDto>('ai.saveSettings', {
        provider: providerInput,
        apiBaseUrl: apiBaseUrlInput.trim(),
        apiKey: clearKey ? '' : apiKeyInput.trim(),
        model: modelInput.trim(),
        apiProtocol: isOpenAiMode ? protocolInput : 'GeminiNative',
        clearKey,
      });
      setAiSettings(saved);
      const savedProvider: AiProvider =
        saved.provider === 'OpenAICompatible' ? 'OpenAICompatible' : 'Gemini';
      setProviderInput(savedProvider);
      applyProfileToForm(saved, savedProvider);
      setApiKeyInput('');
      setTestResult(null);
      if (!clearKey) {
        setConfigOpen(false);
      }
      onToast({
        kind: 'success',
        message: clearKey
          ? `Đã xóa API Key của ${savedProvider === 'OpenAICompatible' ? 'API bên thứ 3' : 'Google Gemini'}.`
          : `Đã lưu cấu hình AI (${savedProvider === 'OpenAICompatible' ? 'API bên thứ 3' : 'Google Gemini'} · ${saved.model || 'Mặc định'}) thành công.`,
      });
    } catch (err) {
      onToast({
        kind: 'error',
        message: err instanceof Error ? err.message : String(err),
      });
    } finally {
      setSavingKey(false);
    }
  };

  const filteredModels = modelFilter.trim()
    ? availableModels.filter((m) =>
        m.toLowerCase().includes(modelFilter.trim().toLowerCase()),
      )
    : availableModels;

  const isOpenAiMode = providerInput === 'OpenAICompatible';
  const currentSavedProfile = isOpenAiMode
    ? aiSettings?.openAiProfile
    : aiSettings?.geminiProfile;

  return (
    <div className="h-full flex flex-col gap-3.5 animate-fade-in">
      {/* Header */}
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <h1 className="text-[17px] font-semibold tracking-tight text-[var(--text-primary)] flex items-center gap-2">
            <Sparkles className="w-4.5 h-4.5 text-[var(--accent-text)]" />
            8. Trợ lý AI Phân tích dữ liệu chi nhánh
          </h1>
          <p className="text-[12px] text-[var(--text-muted)]">
            Hỏi bằng tiếng Việt tự nhiên về công nợ, sản lượng, đối soát kỳ trước &amp; cảnh báo bất thường (hỗ trợ Offline SQL, Gemini &amp; API bên thứ 3).
          </p>
        </div>

        <div className="flex flex-wrap items-center gap-2">
          <PeriodPicker
            year={year}
            month={month}
            onChange={(y, m) => {
              setYear(y);
              setMonth(m);
            }}
          />
          <button
            type="button"
            onClick={() => setConfigOpen((v) => !v)}
            className="h-8 px-3 rounded-lg text-[12px] font-medium flex items-center gap-1.5 bg-[var(--bg-surface)] hover:bg-[var(--bg-hover)] text-[var(--text-primary)] border border-[var(--border)] cursor-pointer"
          >
            <KeyRound className="w-3.5 h-3.5 text-[var(--accent-text)]" />
            {aiSettings?.hasApiKey
              ? `${aiSettings.provider === 'OpenAICompatible' ? 'API 3rd' : 'Gemini'} (${aiSettings.model || 'Mặc định'} · ${aiSettings.maskedApiKey})`
              : 'Cấu hình API AI'}
          </button>
        </div>
      </div>

      {/* Optional AI Config Panel (Gemini or OpenAI-Compatible 3rd-party) */}
      {configOpen && (
        <div className="cosmic-panel p-4 rounded-xl bg-[var(--bg-surface)] border border-[var(--border-strong)] space-y-3">
          <div className="flex flex-wrap items-center justify-between gap-2">
            <div>
              <h3 className="text-[13px] font-semibold text-[var(--text-primary)]">
                Cấu hình nhà cung cấp AI (Google Gemini hoặc API bên thứ 3 đa giao thức)
              </h3>
              <p className="text-[11.5px] text-[var(--text-muted)]">
                Mỗi nhà cung cấp lưu Key &amp; Model riêng biệt để tránh lẫn cấu hình. Nếu bỏ trống Key, hệ thống chạy hoàn toàn bằng Offline SQL.
              </p>
            </div>
            {!isOpenAiMode && (
              <button
                type="button"
                onClick={() =>
                  void invoke('app.openExternalUrl', {
                    url: 'https://aistudio.google.com/apikey',
                  }).catch(() => {})
                }
                className="text-[11.5px] text-[var(--accent-text)] hover:underline cursor-pointer"
              >
                Lấy API Key miễn phí tại Google AI Studio ↗
              </button>
            )}
          </div>

          {/* Provider Switcher */}
          <div className="grid grid-cols-2 gap-2">
            <button
              type="button"
              onClick={() => switchProvider('OpenAICompatible')}
              className={`h-8.5 px-3 rounded-lg text-[12px] font-medium border flex items-center justify-center gap-1.5 cursor-pointer ${
                isOpenAiMode
                  ? 'bg-[var(--accent-soft)] text-[var(--accent-text)] border-[var(--accent)]/50'
                  : 'bg-[var(--bg-elevated)] text-[var(--text-secondary)] border-[var(--border)] hover:text-[var(--text-primary)]'
              }`}
            >
              <Globe className="w-3.5 h-3.5" />
              API bên thứ 3 (OpenAI / Sub2API)
              {aiSettings?.openAiProfile?.hasApiKey && (
                <span className="text-[10px] opacity-80">• Đã lưu Key</span>
              )}
            </button>
            <button
              type="button"
              onClick={() => switchProvider('Gemini')}
              className={`h-8.5 px-3 rounded-lg text-[12px] font-medium border flex items-center justify-center gap-1.5 cursor-pointer ${
                !isOpenAiMode
                  ? 'bg-[var(--accent-soft)] text-[var(--accent-text)] border-[var(--accent)]/50'
                  : 'bg-[var(--bg-elevated)] text-[var(--text-secondary)] border-[var(--border)] hover:text-[var(--text-primary)]'
              }`}
            >
              <Sparkles className="w-3.5 h-3.5" />
              Google Gemini
              {aiSettings?.geminiProfile?.hasApiKey && (
                <span className="text-[10px] opacity-80">• Đã lưu Key</span>
              )}
            </button>
          </div>

          {isOpenAiMode ? (
            <div className="grid grid-cols-1 md:grid-cols-12 gap-2.5">
              <div className="md:col-span-7">
                <div className="flex flex-wrap items-center justify-between gap-2 mb-1">
                  <label className="text-[11px] font-medium text-[var(--text-secondary)]">
                    API Endpoint Base URL *
                  </label>
                  <div className="flex items-center gap-2 text-[10.5px] font-mono">
                    <button
                      type="button"
                      onClick={() => setApiBaseUrlInput('https://api.xingchiapi.com')}
                      className="text-[var(--accent-text)] hover:underline cursor-pointer"
                    >
                      api.xingchiapi.com
                    </button>
                    <span className="text-[var(--text-muted)]">·</span>
                    <button
                      type="button"
                      onClick={() => setApiBaseUrlInput('https://api.xingchiapi.com/antigravity')}
                      className="text-[var(--accent-text)] hover:underline cursor-pointer"
                    >
                      /antigravity
                    </button>
                  </div>
                </div>
                <input
                  type="text"
                  value={apiBaseUrlInput}
                  onChange={(e) => setApiBaseUrlInput(e.target.value)}
                  placeholder="https://api.xingchiapi.com"
                  className="w-full h-8.5 px-3 rounded-lg bg-[var(--bg-input)] border border-[var(--border)] focus:border-[var(--accent)] font-mono text-[12.5px] text-[var(--text-primary)] outline-none"
                />
              </div>

              <div className="md:col-span-5">
                <label className="block text-[11px] font-medium text-[var(--text-secondary)] mb-1">
                  Giao thức gọi API
                </label>
                <select
                  value={protocolInput}
                  onChange={(e) => setProtocolInput(e.target.value as AiProtocol)}
                  className="w-full h-8.5 px-2.5 rounded-lg bg-[var(--bg-input)] border border-[var(--border)] focus:border-[var(--accent)] text-[12px] text-[var(--text-primary)] outline-none"
                >
                  {PROTOCOL_OPTIONS.map((opt) => (
                    <option key={opt.value} value={opt.value}>
                      {opt.label}
                    </option>
                  ))}
                </select>
              </div>
            </div>
          ) : (
            <div>
              <div className="flex items-center justify-between mb-1">
                <label className="text-[11px] font-medium text-[var(--text-secondary)]">
                  Gemini Base URL (tùy chọn — bỏ trống nếu dùng Google chính thức)
                </label>
                {apiBaseUrlInput && (
                  <button
                    type="button"
                    onClick={() => setApiBaseUrlInput('')}
                    className="text-[10.5px] text-[var(--accent-text)] hover:underline cursor-pointer"
                  >
                    Đặt về mặc định Google
                  </button>
                )}
              </div>
              <input
                type="text"
                value={apiBaseUrlInput}
                onChange={(e) => setApiBaseUrlInput(e.target.value)}
                placeholder="Mặc định: https://generativelanguage.googleapis.com"
                className="w-full h-8.5 px-3 rounded-lg bg-[var(--bg-input)] border border-[var(--border)] focus:border-[var(--accent)] font-mono text-[12.5px] text-[var(--text-primary)] outline-none"
              />
            </div>
          )}

          <div className="grid grid-cols-1 md:grid-cols-12 gap-2.5 items-end">
            <div className="md:col-span-5">
              <label className="block text-[11px] font-medium text-[var(--text-secondary)] mb-1">
                API Key ({isOpenAiMode ? 'API bên thứ 3' : 'Gemini'}){' '}
                {currentSavedProfile?.hasApiKey
                  ? `(đang lưu: ${currentSavedProfile.maskedApiKey})`
                  : '(chưa lưu)'}
              </label>
              <input
                type="password"
                value={apiKeyInput}
                onChange={(e) => setApiKeyInput(e.target.value)}
                placeholder={
                  isOpenAiMode
                    ? 'Dán sk-... (để trống nếu giữ key đang lưu)'
                    : 'Dán AIza... hoặc AQ.A... (để trống nếu giữ key)'
                }
                className="w-full h-8.5 px-3 rounded-lg bg-[var(--bg-input)] border border-[var(--border)] focus:border-[var(--accent)] font-mono text-[12.5px] text-[var(--text-primary)] outline-none"
              />
            </div>

            <div className="md:col-span-4">
              <label className="block text-[11px] font-medium text-[var(--text-secondary)] mb-1">
                Model AI đang chọn
              </label>
              <input
                type="text"
                value={modelInput}
                onChange={(e) => setModelInput(e.target.value)}
                placeholder={isOpenAiMode ? 'Bấm Tải Model hoặc nhập tên...' : 'gemini-2.5-flash'}
                className="w-full h-8.5 px-3 rounded-lg bg-[var(--bg-input)] border border-[var(--border)] focus:border-[var(--accent)] font-mono text-[12.5px] text-[var(--text-primary)] outline-none"
              />
            </div>

            <div className="md:col-span-3">
              <button
                type="button"
                disabled={loadingModels}
                onClick={() => void handleFetchModels()}
                className="w-full h-8.5 px-3 rounded-lg text-[12px] font-medium bg-[var(--bg-elevated)] hover:bg-[var(--bg-hover)] text-[var(--text-primary)] border border-[var(--border-strong)] flex items-center justify-center gap-1.5 cursor-pointer disabled:opacity-50"
              >
                <RefreshCw className={`w-3.5 h-3.5 ${loadingModels ? 'animate-spin' : ''}`} />
                Tải danh sách Model
              </button>
            </div>
          </div>

          {availableModels.length > 0 && (
            <div className="p-3 rounded-lg bg-[var(--bg-elevated)] border border-[var(--border)] space-y-2">
              <div className="flex flex-wrap items-center justify-between gap-2">
                <span className="text-[11.5px] font-medium text-[var(--text-secondary)]">
                  Tìm thấy {availableModels.length} model — bấm để chọn nhanh:
                </span>
                <input
                  type="text"
                  value={modelFilter}
                  onChange={(e) => setModelFilter(e.target.value)}
                  placeholder="Lọc tên model (VD: gpt, claude, gemini)..."
                  className="h-7 px-2.5 rounded-md bg-[var(--bg-input)] border border-[var(--border)] text-[11.5px] text-[var(--text-primary)] outline-none w-60"
                />
              </div>
              <div className="max-h-32 overflow-y-auto flex flex-wrap gap-1.5">
                {filteredModels.map((m) => (
                  <button
                    key={m}
                    type="button"
                    onClick={() => setModelInput(m)}
                    className={`px-2 py-1 rounded text-[11px] font-mono border cursor-pointer transition-colors ${
                      modelInput === m
                        ? 'bg-[var(--accent)] text-white border-[var(--accent)]'
                        : 'bg-[var(--bg-surface)] text-[var(--text-secondary)] hover:text-[var(--text-primary)] border-[var(--border)]'
                    }`}
                  >
                    {m}
                  </button>
                ))}
              </div>
            </div>
          )}

          {testResult && (
            <div
              className={`p-3 rounded-lg border text-[12px] space-y-1 ${
                testResult.ok
                  ? 'bg-[var(--accent-soft)] border-[var(--accent)]/40 text-[var(--text-primary)]'
                  : 'bg-[var(--danger-soft)] border-[var(--danger)]/40 text-[var(--danger-text)]'
              }`}
            >
              <div className="flex items-center gap-1.5 font-semibold">
                {testResult.ok ? (
                  <CheckCircle2 className="w-4 h-4 text-[var(--accent-text)] shrink-0" />
                ) : (
                  <XCircle className="w-4 h-4 shrink-0" />
                )}
                <span>
                  {testResult.ok
                    ? `Kết nối thành công (${testResult.latencyMs} ms)`
                    : `Kết nối thất bại (${testResult.latencyMs} ms)`}
                </span>
              </div>
              <div className="text-[11px] font-mono opacity-85 break-all">
                Model: {testResult.modelUsed || '(trống)'} · Giao thức: {testResult.protocolUsed} · Endpoint:{' '}
                {testResult.endpointUsed || '(mặc định)'}
              </div>
              {testResult.ok && testResult.replyPreview && (
                <div className="text-[11.5px]">Phản hồi thử: “{testResult.replyPreview}”</div>
              )}
              {!testResult.ok && testResult.error && (
                <div className="text-[11.5px] whitespace-pre-wrap break-words">{testResult.error}</div>
              )}
            </div>
          )}

          <div className="flex flex-wrap items-center justify-between gap-2">
            <button
              type="button"
              disabled={testingConnection}
              onClick={() => void handleTestConnection()}
              className="h-8 px-3 rounded-lg text-[12px] font-medium bg-[var(--bg-elevated)] hover:bg-[var(--bg-hover)] text-[var(--text-primary)] border border-[var(--border-strong)] flex items-center gap-1.5 cursor-pointer disabled:opacity-50"
            >
              {testingConnection ? (
                <Loader2 className="w-3.5 h-3.5 animate-spin" />
              ) : (
                <Activity className="w-3.5 h-3.5 text-[var(--accent-text)]" />
              )}
              Kiểm tra kết nối
            </button>

            <div className="flex flex-wrap items-center gap-2">
              {currentSavedProfile?.hasApiKey && (
                <button
                  type="button"
                  disabled={savingKey}
                  onClick={() => void handleSaveKey(true)}
                  className="h-8 px-3 rounded-lg text-[12px] font-medium text-[var(--danger-text)] bg-[var(--danger-soft)] hover:opacity-90 flex items-center gap-1 cursor-pointer"
                >
                  <Trash2 className="w-3.5 h-3.5" />
                  Xóa Key mục này
                </button>
              )}
              <button
                type="button"
                disabled={savingKey}
                onClick={() => void handleSaveKey(false)}
                className="h-8 px-3.5 rounded-lg text-[12px] font-semibold bg-[var(--accent)] hover:bg-[var(--accent-hover)] text-white cursor-pointer disabled:opacity-50"
              >
                Lưu &amp; Kích hoạt cấu hình này
              </button>
            </div>
          </div>
        </div>
      )}

      {/* Question Input Bar */}
      <form
        onSubmit={(e) => {
          e.preventDefault();
          void submitQuestion();
        }}
        className="cosmic-frame cosmic-panel relative p-3 rounded-xl bg-[var(--bg-surface)] border border-[var(--border)] flex flex-wrap items-center gap-2.5"
      >
        <svg
          aria-hidden="true"
          viewBox="0 0 64 24"
          className="cosmic-only pointer-events-none absolute -top-2.5 right-4 w-12 h-5 z-10"
          fill="none"
        >
          <path
            d="M4 16 C18 6, 36 18, 56 6"
            stroke="url(#dcnAiComposerGoldCyan)"
            strokeWidth="1.4"
            strokeLinecap="round"
            opacity="0.85"
          />
          <circle cx="56" cy="6" r="2.2" fill="#fbbf24" />
          <circle cx="34" cy="12" r="1.5" fill="#38bdf8" />
          <defs>
            <linearGradient id="dcnAiComposerGoldCyan" x1="4" y1="16" x2="56" y2="6" gradientUnits="userSpaceOnUse">
              <stop stopColor="#38bdf8" />
              <stop offset="1" stopColor="#fbbf24" />
            </linearGradient>
          </defs>
        </svg>
        <MessageSquare className="w-4 h-4 text-[var(--accent-text)] ml-1 shrink-0" />
        <input
          type="text"
          value={question}
          onChange={(e) => setQuestion(e.target.value)}
          placeholder="Nhập câu hỏi tiếng Việt (VD: Kỳ 11/2026 còn những hộ nào nợ trên 200.000 đ?)"
          className="flex-1 min-w-[240px] h-9 px-3 rounded-lg bg-[var(--bg-input)] border border-[var(--border)] focus:border-[var(--accent)] text-[13px] text-[var(--text-primary)] outline-none"
        />
        <button
          type="submit"
          disabled={!question.trim() || asking}
          className="cosmic-btn-accent h-9 px-4 rounded-lg text-[12.5px] font-semibold bg-[var(--accent)] hover:bg-[var(--accent-hover)] text-white flex items-center gap-1.5 cursor-pointer disabled:opacity-45"
        >
          {asking ? <Loader2 className="w-3.5 h-3.5 animate-spin" /> : <Send className="w-3.5 h-3.5" />}
          Phân tích ngay
        </button>
      </form>

      {/* Quick Prompts */}
      <div className="flex flex-wrap items-center gap-1.5">
        <span className="text-[11.5px] text-[var(--text-muted)] mr-1">Gợi ý nhanh:</span>
        {SAMPLE_PROMPTS.map((sample) => (
          <button
            key={sample}
            type="button"
            disabled={asking}
            onClick={() => void submitQuestion(sample)}
            className="px-2.5 py-1 rounded-full text-[11.5px] bg-[var(--bg-elevated)] hover:bg-[var(--bg-hover)] text-[var(--text-secondary)] hover:text-[var(--text-primary)] border border-[var(--border)] transition-colors cursor-pointer disabled:opacity-50"
          >
            {sample}
          </button>
        ))}
      </div>

      {/* Response Panel */}
      <div className="flex-1 min-h-0 rounded-xl bg-[var(--bg-surface)] border border-[var(--border)] flex flex-col overflow-hidden">
        {!response ? (
          <div className="flex-1 flex flex-col items-center justify-center p-8 text-center text-[var(--text-muted)] gap-2">
            <Cpu className="w-8 h-8 opacity-60 text-[var(--accent-text)]" />
            <p className="text-[13px] font-medium text-[var(--text-secondary)]">
              Chọn một câu hỏi gợi ý phía trên hoặc gõ câu hỏi nghiệp vụ bất kỳ.
            </p>
            <p className="text-[12px] max-w-lg">
              Dữ liệu trả lời được truy vấn trực tiếp từ SQL Server hiện hành, đảm bảo khớp 100% số liệu báo cáo và hóa đơn.
            </p>
          </div>
        ) : (
          <div className="flex-1 min-h-0 flex flex-col overflow-y-auto p-4 space-y-4">
            {/* Summary Callout */}
            <div className="p-4 rounded-xl bg-[var(--bg-elevated)] border border-[var(--border)] space-y-2">
              <div className="flex flex-wrap items-center justify-between gap-2">
                <div className="inline-flex items-center gap-1.5 text-[11.5px] font-semibold text-[var(--accent-text)]">
                  <CheckCircle2 className="w-3.5 h-3.5" />
                  Kỳ phân tích: {String(response.month).padStart(2, '0')}/{response.year} · Chế độ: {response.engineMode}
                </div>
                <span className="text-[10.5px] font-mono px-2 py-0.5 rounded bg-[var(--bg-surface)] border border-[var(--border)] text-[var(--text-muted)]">
                  {response.detectedIntent}
                </span>
              </div>

              <p className="text-[13.5px] leading-relaxed text-[var(--text-primary)] whitespace-pre-line">
                {response.answer}
              </p>

              {response.warning && (
                <div className="p-2.5 rounded-lg bg-[var(--warning-soft)] border border-[var(--warning)]/30 flex items-start gap-2 text-[11.5px] text-[var(--warning-text)]">
                  <AlertTriangle className="w-3.5 h-3.5 shrink-0 mt-0.5" />
                  <span className="whitespace-pre-wrap break-words">{response.warning}</span>
                </div>
              )}
            </div>

            {/* Structured Table */}
            {response.rows.length > 0 && (
              <div className="rounded-xl border border-[var(--border)] overflow-hidden">
                <table className="w-full text-left border-collapse text-[12.5px]">
                  <thead className="bg-[var(--bg-elevated)] text-[var(--text-secondary)] border-b border-[var(--border)]">
                    <tr>
                      {response.tableHeaders.map((header, idx) => (
                        <th key={idx} className="px-3.5 py-2.5 font-semibold">
                          {header}
                        </th>
                      ))}
                    </tr>
                  </thead>
                  <tbody className="divide-y divide-[var(--border)]">
                    {response.rows.map((row, idx) => (
                      <tr key={idx} className="hover:bg-[var(--bg-hover)]/60">
                        <td className="px-3.5 py-2 font-mono font-medium text-[var(--text-primary)]">
                          {row.col1}
                        </td>
                        <td className="px-3.5 py-2 text-[var(--text-primary)]">{row.col2}</td>
                        <td className="px-3.5 py-2 text-[var(--text-secondary)] tabular-nums">
                          {row.col3}
                        </td>
                        <td className="px-3.5 py-2 text-[var(--text-secondary)]">{row.col4}</td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            )}

            {/* Follow-up Suggestions */}
            {response.suggestedFollowUps.length > 0 && (
              <div className="flex flex-wrap items-center gap-1.5 pt-1">
                <span className="text-[11.5px] text-[var(--text-muted)] mr-1">Hỏi tiếp:</span>
                {response.suggestedFollowUps.map((f) => (
                  <button
                    key={f}
                    type="button"
                    disabled={asking}
                    onClick={() => void submitQuestion(f)}
                    className="px-2.5 py-1 rounded-full text-[11.5px] bg-[var(--accent-soft)] hover:opacity-90 text-[var(--accent-text)] border border-[var(--accent)]/30 cursor-pointer"
                  >
                    {f}
                  </button>
                ))}
              </div>
            )}
          </div>
        )}
      </div>
    </div>
  );
};
