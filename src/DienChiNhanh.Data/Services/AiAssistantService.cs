using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using DienChiNhanh.Core.Billing;
using DienChiNhanh.Core.Entities;
using DienChiNhanh.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace DienChiNhanh.Data.Services;

/// <summary>
/// Trợ lý AI phân tích dữ liệu điện lực tiếng Việt tự nhiên (chạy trực tiếp SQL Server + tùy chọn Gemini API).
/// </summary>
public sealed class AiAssistantService
{
    private readonly IDbContextFactory<AppDbContext> _contextFactory;
    private readonly DashboardService _dashboardService;
    private readonly ReadingService _readingService;
    private readonly ReportService _reportService;

    public AiAssistantService(
        IDbContextFactory<AppDbContext> contextFactory,
        DashboardService dashboardService,
        ReadingService readingService,
        ReportService reportService)
    {
        _contextFactory = contextFactory;
        _dashboardService = dashboardService;
        _readingService = readingService;
        _reportService = reportService;
    }

    public async Task<AiQueryResponse> AskAsync(
        AiQueryRequest request,
        CancellationToken cancellationToken = default)
    {
        var question = (request.Question ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(question))
        {
            throw new DomainValidationException("Vui lòng nhập câu hỏi bằng tiếng Việt để trợ lý phân tích.", "Question");
        }

        PeriodHelper.ValidatePeriod(request.DefaultYear, request.DefaultMonth);

        var normalized = NormalizeVietnamese(question);
        var (year, month) = ExtractPeriod(normalized, request.DefaultYear, request.DefaultMonth);
        var customerCode = ExtractCustomerCode(question);
        var (minAmount, maxAmount) = ExtractAmountThresholds(normalized);
        var topN = ExtractTopN(normalized, fallback: 5);
        var intent = DetectIntent(normalized, customerCode);

        var baseResponse = intent switch
        {
            "CustomerLookup" => await HandleCustomerLookupAsync(customerCode!, year, month, cancellationToken),
            "UnpaidDebt" => await HandleUnpaidDebtAsync(year, month, minAmount, maxAmount, cancellationToken),
            "UnrecordedOrDraft" => await HandleUnrecordedOrDraftAsync(year, month, cancellationToken),
            "ComparePeriods" => await HandleComparePeriodsAsync(year, month, cancellationToken),
            "RevenueAndMethods" => await HandleRevenueAndMethodsAsync(year, month, cancellationToken),
            "TopConsumersOrAnomaly" => await HandleTopConsumersAsync(year, month, topN, cancellationToken),
            _ => await HandleOverviewAsync(year, month, cancellationToken)
        };

        var provider = GeminiApiHelper.NormalizeProvider(request.AiProvider);
        var apiKey = GeminiApiHelper.ResolveApiKey(request.GeminiApiKey, provider);
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            return baseResponse;
        }

        var summaryPrompt = BuildGeminiGroundedPrompt(question, baseResponse);
        var (ok, aiText, error) = await GeminiApiHelper.GenerateTextAsync(
            apiKey,
            request.GeminiModel,
            summaryPrompt,
            cancellationToken,
            provider,
            request.AiApiBaseUrl,
            request.AiProtocol);

        var providerLabel = provider == GeminiApiHelper.ProviderOpenAi ? "API bên thứ 3" : "Gemini";

        if (!ok || string.IsNullOrWhiteSpace(aiText))
        {
            return baseResponse with
            {
                Warning = $"Đã sử dụng phân tích SQL cục bộ ({providerLabel} không khả dụng: {error})."
            };
        }

        return baseResponse with
        {
            Answer = aiText,
            EngineMode = $"{providerLabel} + SQL"
        };
    }

    public async Task<AiModelsResponse> FetchAvailableModelsAsync(
        AiModelsRequest request,
        CancellationToken cancellationToken = default)
    {
        var provider = GeminiApiHelper.NormalizeProvider(request.Provider);
        var (endpointUsed, models) = await GeminiApiHelper.FetchModelsAsync(
            provider,
            request.ApiBaseUrl,
            request.ApiKey,
            cancellationToken);

        return new AiModelsResponse(
            provider,
            endpointUsed,
            models,
            GeminiApiHelper.PickRecommendedModel(provider, models));
    }

    public async Task<AiConnectionTestResponse> TestConnectionAsync(
        AiConnectionTestRequest request,
        CancellationToken cancellationToken = default)
    {
        var provider = GeminiApiHelper.NormalizeProvider(request.Provider);
        var protocol = GeminiApiHelper.NormalizeProtocol(request.ApiProtocol);
        var apiKey = GeminiApiHelper.ResolveApiKey(request.ApiKey, provider);
        var model = string.IsNullOrWhiteSpace(request.Model)
            ? (provider == GeminiApiHelper.ProviderGemini ? GeminiApiHelper.DefaultModel : string.Empty)
            : request.Model.Trim();

        if (string.IsNullOrWhiteSpace(apiKey))
        {
            return new AiConnectionTestResponse(
                Ok: false,
                Provider: provider,
                EndpointUsed: request.ApiBaseUrl ?? string.Empty,
                ProtocolUsed: protocol,
                ModelUsed: model,
                LatencyMs: 0,
                ReplyPreview: null,
                Error: "Chưa có API Key cho nhà cung cấp đang chọn.");
        }

        if (provider == GeminiApiHelper.ProviderOpenAi && string.IsNullOrWhiteSpace(model))
        {
            return new AiConnectionTestResponse(
                Ok: false,
                Provider: provider,
                EndpointUsed: request.ApiBaseUrl ?? string.Empty,
                ProtocolUsed: protocol,
                ModelUsed: string.Empty,
                LatencyMs: 0,
                ReplyPreview: null,
                Error: "Chưa chọn Model cho API bên thứ 3. Hãy bấm 'Tải danh sách Model' hoặc nhập tên model.");
        }

        var sw = Stopwatch.StartNew();
        var res = await GeminiApiHelper.GenerateTextDetailedAsync(
            apiKey,
            model,
            "Chỉ trả lời đúng 2 từ: KẾT NỐI OK",
            cancellationToken,
            provider,
            request.ApiBaseUrl,
            protocol);
        sw.Stop();

        var preview = string.IsNullOrWhiteSpace(res.Text)
            ? null
            : (res.Text.Length > 200 ? res.Text[..200] + "..." : res.Text);

        return new AiConnectionTestResponse(
            Ok: res.Ok,
            Provider: provider,
            EndpointUsed: res.EndpointUsed,
            ProtocolUsed: res.ProtocolUsed,
            ModelUsed: model,
            LatencyMs: sw.ElapsedMilliseconds,
            ReplyPreview: preview,
            Error: res.Error);
    }

    private async Task<AiQueryResponse> HandleCustomerLookupAsync(
        string customerCode,
        int year,
        int month,
        CancellationToken cancellationToken)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken);
        var customer = await db.Customers
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Code.ToUpper() == customerCode, cancellationToken);

        if (customer is null)
        {
            return new AiQueryResponse(
                Answer: $"Không tìm thấy khách hàng có mã '{customerCode}' trong hệ thống.",
                EngineMode: "Offline SQL",
                DetectedIntent: "CustomerLookup",
                Year: year,
                Month: month,
                TableHeaders: ["Mã hộ", "Chủ hộ", "Trạng thái", "Ghi chú"],
                Rows: [],
                SuggestedFollowUps:
                [
                    $"Kỳ {PeriodHelper.FormatPeriod(year, month)} có những hộ nào chưa thu tiền?",
                    $"Top 5 hộ tiêu thụ điện cao nhất kỳ {PeriodHelper.FormatPeriod(year, month)}"
                ]);
        }

        var invoices = await db.Invoices
            .AsNoTracking()
            .Include(i => i.Payment)
            .Where(i => i.CustomerCodeSnapshot.ToUpper() == customerCode)
            .OrderByDescending(i => i.PeriodYear)
            .ThenByDescending(i => i.PeriodMonth)
            .Take(6)
            .ToListAsync(cancellationToken);

        var typeLabel = customer.CustomerType == CustomerType.Business ? "Kinh doanh" : "Sinh hoạt";
        if (invoices.Count == 0)
        {
            return new AiQueryResponse(
                Answer: $"Khách hàng {customer.Code} – {customer.FullName} ({typeLabel}, địa chỉ: {customer.Address}) hiện chưa có hóa đơn nào được phát hành.",
                EngineMode: "Offline SQL",
                DetectedIntent: "CustomerLookup",
                Year: year,
                Month: month,
                TableHeaders: ["Mã hộ", "Chủ hộ", "Loại hộ", "Trạng thái"],
                Rows:
                [
                    new AiInsightTableRow(customer.Code, customer.FullName, typeLabel, customer.IsActive ? "Đang hoạt động" : "Ngừng sử dụng")
                ],
                SuggestedFollowUps:
                [
                    $"Hộ nào chưa ghi điện kỳ {PeriodHelper.FormatPeriod(year, month)}?",
                    $"Tóm tắt tình hình chi nhánh kỳ {PeriodHelper.FormatPeriod(year, month)}"
                ]);
        }

        var latest = invoices[0];
        var unpaidTotal = invoices.Where(i => i.Payment is null).Sum(i => i.TotalVnd);
        var answer =
            $"Hộ {customer.Code} – {customer.FullName} ({typeLabel}): kỳ gần nhất {PeriodHelper.FormatPeriod(latest.PeriodYear, latest.PeriodMonth)} tiêu thụ {latest.ConsumptionKwh:N0} kWh, " +
            $"tổng tiền {CurrencyFormatter.FormatVnd(latest.TotalVnd)} ({(latest.Payment is null ? "Chưa thanh toán" : "Đã thanh toán")}). " +
            $"Tổng dư nợ qua {invoices.Count} kỳ gần nhất: {CurrencyFormatter.FormatVnd(unpaidTotal)}.";

        var rows = invoices.Select(inv => new AiInsightTableRow(
            PeriodHelper.FormatPeriod(inv.PeriodYear, inv.PeriodMonth),
            inv.InvoiceNumber,
            $"{inv.ConsumptionKwh:N0} kWh",
            $"{CurrencyFormatter.FormatVnd(inv.TotalVnd)} • {(inv.Payment is null ? "Chưa thu" : "Đã thu")}"))
            .ToList();

        return new AiQueryResponse(
            Answer: answer,
            EngineMode: "Offline SQL",
            DetectedIntent: "CustomerLookup",
            Year: year,
            Month: month,
            TableHeaders: ["Kỳ", "Số phiếu", "Sản lượng", "Thành tiền & Trạng thái"],
            Rows: rows,
            SuggestedFollowUps:
            [
                $"So sánh sản lượng kỳ {PeriodHelper.FormatPeriod(year, month)} với kỳ trước",
                $"Kỳ {PeriodHelper.FormatPeriod(year, month)} còn những hộ nào chưa đóng tiền?"
            ]);
    }

    private async Task<AiQueryResponse> HandleUnpaidDebtAsync(
        int year,
        int month,
        long? minAmount,
        long? maxAmount,
        CancellationToken cancellationToken)
    {
        var report = await _reportService.GetPeriodReportAsync(year, month, PeriodReportFilter.Unpaid, cancellationToken);
        var filtered = report.Rows.AsEnumerable();

        if (minAmount.HasValue)
        {
            filtered = filtered.Where(r => r.TotalVnd > minAmount.Value);
        }

        if (maxAmount.HasValue)
        {
            filtered = filtered.Where(r => r.TotalVnd < maxAmount.Value);
        }

        var matched = filtered.OrderByDescending(r => r.TotalVnd).ToList();
        var conditionNote = minAmount.HasValue
            ? $" với số tiền trên {CurrencyFormatter.FormatVnd(minAmount.Value)}"
            : maxAmount.HasValue
                ? $" với số tiền dưới {CurrencyFormatter.FormatVnd(maxAmount.Value)}"
                : string.Empty;

        var totalMatched = matched.Sum(r => r.TotalVnd);
        var answer = matched.Count == 0
            ? $"Kỳ {PeriodHelper.FormatPeriod(year, month)} không có hộ nào chưa thanh toán{conditionNote} (Tổng công nợ kỳ: {CurrencyFormatter.FormatVnd(report.TotalRemainingVnd)})."
            : $"Kỳ {PeriodHelper.FormatPeriod(year, month)} có {matched.Count} hóa đơn chưa thu tiền{conditionNote}, tổng số tiền còn nợ là {CurrencyFormatter.FormatVnd(totalMatched)}.";

        var rows = matched.Take(15).Select(r => new AiInsightTableRow(
            r.CustomerCode,
            r.CustomerName,
            $"{r.ConsumptionKwh:N0} kWh",
            CurrencyFormatter.FormatVnd(r.TotalVnd)))
            .ToList();

        return new AiQueryResponse(
            Answer: answer,
            EngineMode: "Offline SQL",
            DetectedIntent: "UnpaidDebt",
            Year: year,
            Month: month,
            TableHeaders: ["Mã hộ", "Khách hàng", "Sản lượng", "Số tiền còn nợ"],
            Rows: rows,
            SuggestedFollowUps:
            [
                $"Thống kê doanh thu và phương thức thanh toán kỳ {PeriodHelper.FormatPeriod(year, month)}",
                $"Hộ nào chưa ghi điện kỳ {PeriodHelper.FormatPeriod(year, month)}?"
            ]);
    }

    private async Task<AiQueryResponse> HandleUnrecordedOrDraftAsync(
        int year,
        int month,
        CancellationToken cancellationToken)
    {
        var entries = await _readingService.GetEntriesForPeriodAsync(year, month, cancellationToken: cancellationToken);
        var pending = entries
            .Where(e => e.Status != ReadingStatus.Issued)
            .ToList();

        var unrecordedCount = pending.Count(e => e.Status is null && string.IsNullOrEmpty(e.BlockingReason));
        var draftCount = pending.Count(e => e.Status == ReadingStatus.Draft);
        var blockedCount = pending.Count(e => !string.IsNullOrEmpty(e.BlockingReason));

        var answer = pending.Count == 0
            ? $"Tất cả {entries.Count} công tơ đủ điều kiện trong kỳ {PeriodHelper.FormatPeriod(year, month)} đều đã phát hành hóa đơn."
            : $"Kỳ {PeriodHelper.FormatPeriod(year, month)} còn {pending.Count} công tơ chưa hoàn tất phát hành: {unrecordedCount} chưa ghi chỉ số, {draftCount} đang ở trạng thái Nháp, {blockedCount} bị chặn điều kiện kỳ trước.";

        var rows = pending.Take(15).Select(e => new AiInsightTableRow(
            e.CustomerCode,
            e.CustomerName,
            e.MeterSerialNumber,
            !string.IsNullOrEmpty(e.BlockingReason)
                ? $"Bị chặn: {e.BlockingReason}"
                : e.Status == ReadingStatus.Draft
                    ? $"Nháp ({e.ConsumptionKwh ?? 0:N0} kWh)"
                    : "Chưa nhập chỉ số mới"))
            .ToList();

        return new AiQueryResponse(
            Answer: answer,
            EngineMode: "Offline SQL",
            DetectedIntent: "UnrecordedOrDraft",
            Year: year,
            Month: month,
            TableHeaders: ["Mã hộ", "Khách hàng", "Số công tơ", "Tình trạng hiện tại"],
            Rows: rows,
            SuggestedFollowUps:
            [
                $"Kỳ {PeriodHelper.FormatPeriod(year, month)} có những hộ nào chưa thu tiền?",
                $"Top 5 hộ tiêu thụ cao nhất kỳ {PeriodHelper.FormatPeriod(year, month)}"
            ]);
    }

    private async Task<AiQueryResponse> HandleComparePeriodsAsync(
        int year,
        int month,
        CancellationToken cancellationToken)
    {
        var (prevYear, prevMonth) = PeriodHelper.GetPreviousPeriod(year, month);
        var current = await _dashboardService.GetOverviewAsync(year, month, trendMonths: 6, cancellationToken);
        var previous = await _dashboardService.GetOverviewAsync(prevYear, prevMonth, trendMonths: 6, cancellationToken);

        var kwhDiff = current.TotalKwh - previous.TotalKwh;
        var kwhPct = previous.TotalKwh > 0 ? Math.Round(kwhDiff * 100.0 / previous.TotalKwh, 1) : 0;
        var revDiff = current.TotalReceivableVnd - previous.TotalReceivableVnd;
        var revPct = previous.TotalReceivableVnd > 0 ? Math.Round(revDiff * 100.0 / previous.TotalReceivableVnd, 1) : 0;

        var currLabel = PeriodHelper.FormatPeriod(year, month);
        var prevLabel = PeriodHelper.FormatPeriod(prevYear, prevMonth);

        var answer =
            $"So sánh kỳ {currLabel} với kỳ {prevLabel}: Sản lượng đạt {current.TotalKwh:N0} kWh " +
            $"({FormatSignedNumber(kwhDiff)} kWh, {(kwhDiff >= 0 ? "+" : "")}{kwhPct:0.#}%), tổng phải thu {CurrencyFormatter.FormatVnd(current.TotalReceivableVnd)} " +
            $"({(revDiff >= 0 ? "+" : "")}{revPct:0.#}%), tỷ lệ thu đạt {(current.TotalReceivableVnd > 0 ? Math.Round(current.TotalCollectedVnd * 100.0 / current.TotalReceivableVnd, 1) : 0):0.#}%.";

        var rows = new List<AiInsightTableRow>
        {
            new("Tổng sản lượng (kWh)", $"{previous.TotalKwh:N0}", $"{current.TotalKwh:N0}", $"{FormatSignedNumber(kwhDiff)} ({kwhPct:0.#}%)"),
            new("Tổng phải thu", CurrencyFormatter.FormatVnd(previous.TotalReceivableVnd), CurrencyFormatter.FormatVnd(current.TotalReceivableVnd), CurrencyFormatter.FormatVnd(Math.Abs(revDiff)) + (revDiff >= 0 ? " (tăng)" : " (giảm)")),
            new("Đã thu ngân sách", CurrencyFormatter.FormatVnd(previous.TotalCollectedVnd), CurrencyFormatter.FormatVnd(current.TotalCollectedVnd), $"Nợ còn: {CurrencyFormatter.FormatVnd(current.TotalRemainingVnd)}"),
            new("Số hóa đơn đã phát hành", $"{previous.IssuedInvoiceCount}", $"{current.IssuedInvoiceCount}", $"Đã ghi: {current.RecordedReadingCount}/{current.ActiveMeterCount}")
        };

        return new AiQueryResponse(
            Answer: answer,
            EngineMode: "Offline SQL",
            DetectedIntent: "ComparePeriods",
            Year: year,
            Month: month,
            TableHeaders: ["Chỉ tiêu", prevLabel, currLabel, "Chênh lệch"],
            Rows: rows,
            SuggestedFollowUps:
            [
                $"Top 5 hộ tiêu thụ cao nhất kỳ {currLabel}",
                $"Thống kê doanh thu và phương thức thanh toán kỳ {currLabel}"
            ]);
    }

    private async Task<AiQueryResponse> HandleRevenueAndMethodsAsync(
        int year,
        int month,
        CancellationToken cancellationToken)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken);
        var payments = await db.Payments
            .AsNoTracking()
            .Include(p => p.Invoice)
            .Where(p => p.Invoice.PeriodYear == year && p.Invoice.PeriodMonth == month)
            .ToListAsync(cancellationToken);

        var report = await _reportService.GetPeriodReportAsync(year, month, PeriodReportFilter.All, cancellationToken);
        var byMethod = payments
            .GroupBy(p => p.PaymentMethod)
            .Select(g => new
            {
                Method = g.Key,
                Count = g.Count(),
                Amount = g.Sum(x => x.AmountVnd)
            })
            .OrderByDescending(x => x.Amount)
            .ToList();

        var answer =
            $"Kỳ {PeriodHelper.FormatPeriod(year, month)}: Đã phát hành {report.InvoiceCount} hóa đơn với tổng phải thu {CurrencyFormatter.FormatVnd(report.TotalReceivableVnd)}. " +
            $"Đã thu {report.PaidCount} phiếu = {CurrencyFormatter.FormatVnd(report.TotalCollectedVnd)}; còn nợ {report.UnpaidCount} phiếu = {CurrencyFormatter.FormatVnd(report.TotalRemainingVnd)}.";

        var rows = byMethod.Select(m => new AiInsightTableRow(
            FormatPaymentMethod(m.Method),
            $"{m.Count} giao dịch",
            CurrencyFormatter.FormatVnd(m.Amount),
            report.TotalCollectedVnd > 0 ? $"{Math.Round(m.Amount * 100.0 / report.TotalCollectedVnd, 1):0.#}% tổng thu" : "0%"))
            .ToList();

        return new AiQueryResponse(
            Answer: answer,
            EngineMode: "Offline SQL",
            DetectedIntent: "RevenueAndMethods",
            Year: year,
            Month: month,
            TableHeaders: ["Phương thức", "Số phiếu", "Số tiền đã thu", "Tỷ trọng"],
            Rows: rows,
            SuggestedFollowUps:
            [
                $"Kỳ {PeriodHelper.FormatPeriod(year, month)} còn những hộ nào chưa đóng tiền?",
                $"So sánh doanh thu kỳ {PeriodHelper.FormatPeriod(year, month)} với kỳ trước"
            ]);
    }

    private async Task<AiQueryResponse> HandleTopConsumersAsync(
        int year,
        int month,
        int topN,
        CancellationToken cancellationToken)
    {
        var overview = await _dashboardService.GetOverviewAsync(year, month, trendMonths: 6, cancellationToken);
        var entries = await _readingService.GetEntriesForPeriodAsync(year, month, cancellationToken: cancellationToken);

        var topConsumers = entries
            .Where(e => e.ConsumptionKwh.HasValue)
            .OrderByDescending(e => e.ConsumptionKwh!.Value)
            .Take(topN)
            .ToList();

        var spikeAlerts = overview.Alerts
            .Where(a => string.Equals(a.Kind, "SpikeAnomaly", StringComparison.OrdinalIgnoreCase))
            .ToList();

        var answer = topConsumers.Count == 0
            ? $"Kỳ {PeriodHelper.FormatPeriod(year, month)} chưa có số liệu sản lượng điện nào được ghi nhận."
            : $"Top {topConsumers.Count} hộ tiêu thụ điện cao nhất kỳ {PeriodHelper.FormatPeriod(year, month)}: dẫn đầu là {topConsumers[0].CustomerCode} ({topConsumers[0].CustomerName}) với {topConsumers[0].ConsumptionKwh ?? 0:N0} kWh." +
              (spikeAlerts.Count > 0 ? $" Phát hiện {spikeAlerts.Count} cảnh báo sản lượng tăng đột biến so với kỳ trước." : string.Empty);

        var rows = topConsumers.Select(c => new AiInsightTableRow(
            c.CustomerCode,
            c.CustomerName,
            $"{c.ConsumptionKwh ?? 0:N0} kWh",
            c.Status == ReadingStatus.Issued ? "Đã phát hành hóa đơn" : "Nháp chưa phát hành"))
            .ToList();

        return new AiQueryResponse(
            Answer: answer,
            EngineMode: "Offline SQL",
            DetectedIntent: "TopConsumersOrAnomaly",
            Year: year,
            Month: month,
            TableHeaders: ["Mã hộ", "Khách hàng", "Sản lượng", "Trạng thái"],
            Rows: rows,
            SuggestedFollowUps:
            [
                $"So sánh kỳ {PeriodHelper.FormatPeriod(year, month)} với kỳ trước",
                $"Kỳ {PeriodHelper.FormatPeriod(year, month)} còn những hộ nào chưa thu tiền?"
            ]);
    }

    private async Task<AiQueryResponse> HandleOverviewAsync(
        int year,
        int month,
        CancellationToken cancellationToken)
    {
        var overview = await _dashboardService.GetOverviewAsync(year, month, trendMonths: 6, cancellationToken);
        var periodLabel = PeriodHelper.FormatPeriod(year, month);
        var answer =
            $"Tóm tắt chi nhánh kỳ {periodLabel}: Có {overview.ActiveCustomerCount} hộ hoạt động, đã ghi {overview.RecordedReadingCount}/{overview.ActiveMeterCount} công tơ " +
            $"({overview.TotalKwh:N0} kWh), phát hành {overview.IssuedInvoiceCount} hóa đơn với tổng phải thu {CurrencyFormatter.FormatVnd(overview.TotalReceivableVnd)}. " +
            $"Đã thu {CurrencyFormatter.FormatVnd(overview.TotalCollectedVnd)}, còn nợ {CurrencyFormatter.FormatVnd(overview.TotalRemainingVnd)} ({overview.UnpaidInvoiceCount} phiếu).";

        var rows = overview.Alerts.Take(10).Select(a => new AiInsightTableRow(
            a.CustomerCode ?? "CHI NHÁNH",
            a.Title,
            a.Severity.ToUpperInvariant(),
            a.Description))
            .ToList();

        if (rows.Count == 0)
        {
            rows.Add(new AiInsightTableRow(
                "CHI NHÁNH",
                "Không có cảnh báo bất thường",
                "OK",
                $"Kỳ {periodLabel} đang vận hành ổn định."));
        }

        return new AiQueryResponse(
            Answer: answer,
            EngineMode: "Offline SQL",
            DetectedIntent: "BranchOverview",
            Year: year,
            Month: month,
            TableHeaders: ["Đối tượng", "Cảnh báo / Điểm chú ý", "Mức độ", "Chi tiết"],
            Rows: rows,
            SuggestedFollowUps:
            [
                $"Kỳ {periodLabel} còn những hộ nào nợ tiền điện?",
                $"So sánh sản lượng kỳ {periodLabel} với tháng trước",
                $"Top 5 hộ tiêu thụ điện cao nhất kỳ {periodLabel}"
            ]);
    }

    private static string BuildGeminiGroundedPrompt(string question, AiQueryResponse grounded)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Bạn là trợ lý điều hành chi nhánh điện. Chỉ sử dụng ĐÚNG các số liệu thực tế sau đây để trả lời ngắn gọn, súc tích bằng tiếng Việt (3-5 câu), không bịa thêm số:");
        sb.AppendLine($"- Câu hỏi của nhân viên: {question}");
        sb.AppendLine($"- Tóm tắt dữ liệu SQL ({grounded.Year:0000}-{grounded.Month:00}, intent={grounded.DetectedIntent}): {grounded.Answer}");
        if (grounded.Rows.Count > 0)
        {
            sb.AppendLine($"- Bảng dữ liệu ({string.Join(" | ", grounded.TableHeaders)}):");
            foreach (var row in grounded.Rows.Take(10))
            {
                sb.AppendLine($"  * {row.Col1} | {row.Col2} | {row.Col3} | {row.Col4}");
            }
        }
        return sb.ToString();
    }

    private static string DetectIntent(string normalized, string? customerCode)
    {
        if (!string.IsNullOrEmpty(customerCode) && !normalized.Contains("tong quan"))
        {
            return "CustomerLookup";
        }

        if (ContainsAny(normalized, "no", "chua thu", "chua thanh toan", "chua dong", "cong no"))
        {
            return "UnpaidDebt";
        }

        if (ContainsAny(normalized, "chua ghi", "chua nhap", "ban nhap", "chua phat hanh", "chua lap"))
        {
            return "UnrecordedOrDraft";
        }

        if (ContainsAny(normalized, "so sanh", "thang truoc", "ky truoc", "xu huong", "tang giam", "bien dong"))
        {
            return "ComparePeriods";
        }

        if (ContainsAny(normalized, "doanh thu", "da thu", "tien mat", "chuyen khoan", "vietqr", "vi dien tu", "phuong thuc"))
        {
            return "RevenueAndMethods";
        }

        if (ContainsAny(normalized, "top", "cao nhat", "nhieu nhat", "bat thuong", "dot bien"))
        {
            return "TopConsumersOrAnomaly";
        }

        return "BranchOverview";
    }

    private static (int Year, int Month) ExtractPeriod(string normalized, int defaultYear, int defaultMonth)
    {
        var slashMatch = Regex.Match(normalized, @"\b(1[0-2]|0?[1-9])\s*[/\-]\s*(20\d{2})\b");
        if (slashMatch.Success &&
            int.TryParse(slashMatch.Groups[1].Value, out var m1) &&
            int.TryParse(slashMatch.Groups[2].Value, out var y1))
        {
            return (y1, m1);
        }

        var textMatch = Regex.Match(normalized, @"thang\s+(1[0-2]|0?[1-9])\s*(?:nam\s*)?(20\d{2})\b");
        if (textMatch.Success &&
            int.TryParse(textMatch.Groups[1].Value, out var m2) &&
            int.TryParse(textMatch.Groups[2].Value, out var y2))
        {
            return (y2, m2);
        }

        if (ContainsAny(normalized, "thang truoc", "ky truoc"))
        {
            return PeriodHelper.GetPreviousPeriod(defaultYear, defaultMonth);
        }

        var monthOnlyMatch = Regex.Match(normalized, @"thang\s+(1[0-2]|0?[1-9])\b");
        if (monthOnlyMatch.Success && int.TryParse(monthOnlyMatch.Groups[1].Value, out var m3))
        {
            return (defaultYear, m3);
        }

        return (defaultYear, defaultMonth);
    }

    private static string? ExtractCustomerCode(string question)
    {
        var match = Regex.Match(question, @"\bKH\d+\b", RegexOptions.IgnoreCase);
        return match.Success ? match.Value.ToUpperInvariant() : null;
    }

    private static (long? MinAmount, long? MaxAmount) ExtractAmountThresholds(string normalized)
    {
        var minMatch = Regex.Match(normalized, @"(?:tren|lon hon|>|tu)\s+([\d.,]+)\s*(trieu|tr|nghin|ngan|k|d|vnd)?");
        if (minMatch.Success && TryParseVietnameseAmount(minMatch.Groups[1].Value, minMatch.Groups[2].Value, out var minVal))
        {
            return (minVal, null);
        }

        var maxMatch = Regex.Match(normalized, @"(?:duoi|nho hon|<)\s+([\d.,]+)\s*(trieu|tr|nghin|ngan|k|d|vnd)?");
        if (maxMatch.Success && TryParseVietnameseAmount(maxMatch.Groups[1].Value, maxMatch.Groups[2].Value, out var maxVal))
        {
            return (null, maxVal);
        }

        return (null, null);
    }

    private static bool TryParseVietnameseAmount(string numberText, string unit, out long amount)
    {
        amount = 0;
        var cleanUnit = unit.Trim().ToLowerInvariant();
        if (cleanUnit is "trieu" or "tr")
        {
            var normalizedDecimal = numberText.Replace(',', '.');
            if (decimal.TryParse(normalizedDecimal, NumberStyles.Any, CultureInfo.InvariantCulture, out var val))
            {
                amount = (long)Math.Round(val * 1_000_000m, MidpointRounding.AwayFromZero);
                return true;
            }
            return false;
        }

        var digitsOnly = numberText.Replace(".", string.Empty).Replace(",", string.Empty);
        if (!long.TryParse(digitsOnly, out var baseNum))
        {
            return false;
        }

        amount = cleanUnit is "k" or "nghin" or "ngan" ? baseNum * 1_000L : baseNum;
        return true;
    }

    private static int ExtractTopN(string normalized, int fallback)
    {
        var match = Regex.Match(normalized, @"\btop\s*(\d{1,2})\b");
        if (match.Success && int.TryParse(match.Groups[1].Value, out var n) && n >= 1 && n <= 20)
        {
            return n;
        }
        return fallback;
    }

    private static bool ContainsAny(string haystack, params string[] terms) =>
        terms.Any(t => haystack.Contains(t, StringComparison.OrdinalIgnoreCase));

    private static string NormalizeVietnamese(string input)
    {
        var formD = input.ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(formD.Length);
        foreach (var ch in formD)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark)
            {
                sb.Append(ch == 'đ' ? 'd' : ch);
            }
        }
        return sb.ToString().Normalize(NormalizationForm.FormC);
    }

    private static string FormatSignedNumber(long value) =>
        value >= 0 ? $"+{value:N0}" : value.ToString("N0");

    private static string FormatPaymentMethod(PaymentMethod method) => method switch
    {
        PaymentMethod.BankTransfer => "Chuyển khoản VietQR",
        PaymentMethod.EWallet => "Ví điện tử",
        _ => "Tiền mặt"
    };
}
