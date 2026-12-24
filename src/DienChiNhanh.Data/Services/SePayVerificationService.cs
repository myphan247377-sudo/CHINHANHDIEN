using System.Globalization;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DienChiNhanh.Core.Billing;
using DienChiNhanh.Core.Entities;
using DienChiNhanh.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace DienChiNhanh.Data.Services;

/// <summary>
/// Tự động kiểm tra và xác thực giao dịch ngân hàng qua SePay API (User API v1/v2) và SePay Webhook.
/// </summary>
public sealed class SePayVerificationService
{
    private const string SePayV1TransactionsUrl = "https://my.sepay.vn/userapi/transactions/list";
    private const string SePayV2TransactionsUrl = "https://userapi.sepay.vn/v2/transactions";
    private const string SePayV1BankAccountsUrl = "https://my.sepay.vn/userapi/bankaccounts/list";

    private readonly IDbContextFactory<AppDbContext> _contextFactory;
    private readonly HttpClient _http;
    private readonly SePaySettings? _settingsOverride;

    public SePayVerificationService(
        IDbContextFactory<AppDbContext> contextFactory,
        HttpMessageHandler? httpMessageHandler = null,
        SePaySettings? settingsOverride = null)
    {
        _contextFactory = contextFactory;
        _settingsOverride = settingsOverride;
        _http = httpMessageHandler is null
            ? new HttpClient { Timeout = TimeSpan.FromSeconds(15) }
            : new HttpClient(httpMessageHandler, disposeHandler: false) { Timeout = TimeSpan.FromSeconds(15) };
    }

    public static string NormalizeAlphanumeric(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return string.Empty;
        }

        var sb = new StringBuilder(input.Length);
        foreach (var ch in input)
        {
            if (char.IsAsciiLetterOrDigit(ch))
            {
                sb.Append(char.ToUpperInvariant(ch));
            }
        }

        return sb.ToString();
    }

    public static IReadOnlyList<SePayTransactionDto> ParseTransactionsJson(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        JsonElement listElement;

        if (root.TryGetProperty("transactions", out var v1List) && v1List.ValueKind == JsonValueKind.Array)
        {
            listElement = v1List;
        }
        else if (root.TryGetProperty("data", out var v2List) && v2List.ValueKind == JsonValueKind.Array)
        {
            listElement = v2List;
        }
        else
        {
            return [];
        }

        var items = new List<SePayTransactionDto>();
        foreach (var el in listElement.EnumerateArray())
        {
            if (el.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            var id = ReadStringFlexible(el, "id");
            var gateway = ReadStringFlexible(el, "gateway", "bank_brand_name", "bank_short_name");
            var txDate = ReadStringFlexible(el, "transaction_date", "transactionDate", "when");
            var accNum = ReadStringFlexible(el, "account_number", "accountNumber");
            var amountIn = ReadDecimalFlexible(el, "amount_in", "amountIn");
            var amountOut = ReadDecimalFlexible(el, "amount_out", "amountOut");
            var content = ReadStringFlexible(el, "transaction_content", "content", "description");
            var refNumber = ReadStringFlexible(el, "reference_number", "reference_code", "referenceCode");
            var code = ReadStringFlexible(el, "code", "payment_code");

            if (amountIn <= 0 && el.TryGetProperty("transferType", out var tt) &&
                string.Equals(tt.GetString(), "in", StringComparison.OrdinalIgnoreCase))
            {
                amountIn = ReadDecimalFlexible(el, "transferAmount");
            }

            items.Add(new SePayTransactionDto(
                Id: id,
                Gateway: gateway,
                TransactionDate: txDate,
                AccountNumber: accNum,
                AmountIn: amountIn,
                AmountOut: amountOut,
                TransactionContent: content,
                ReferenceNumber: refNumber,
                Code: code));
        }

        return items;
    }

    public async Task<SePayVerifyResultDto> VerifyInvoicePaymentAsync(
        int invoiceId,
        int? onlyCustomerId = null,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken);
        var invoice = await db.Invoices
            .AsNoTracking()
            .Include(i => i.Meter)
            .Include(i => i.Payment)
            .FirstOrDefaultAsync(i => i.Id == invoiceId, cancellationToken)
            ?? throw new DomainValidationException("Không tìm thấy hóa đơn cần kiểm tra thanh toán.");

        if (onlyCustomerId.HasValue && invoice.Meter.CustomerId != onlyCustomerId.Value)
        {
            throw new DomainValidationException(
                "Bạn chỉ có quyền kiểm tra thanh toán hóa đơn thuộc hộ khách hàng của mình.",
                "CustomerId");
        }

        if (invoice.InvoiceStatus is not (InvoiceStatus.Unpaid or InvoiceStatus.Overdue or InvoiceStatus.Paid))
        {
            throw new DomainValidationException(
                $"Hóa đơn {invoice.InvoiceNumber} chưa phát hành chính thức hoặc đã điều chỉnh.",
                "InvoiceStatus");
        }

        if (invoice.Payment is not null || invoice.InvoiceStatus == InvoiceStatus.Paid)
        {
            return new SePayVerifyResultDto(
                Paid: true,
                AlreadyPaid: true,
                Status: "ALREADY_PAID",
                Message: $"Hóa đơn {invoice.InvoiceNumber} đã được thanh toán.",
                InvoiceId: invoice.Id,
                InvoiceNumber: invoice.InvoiceNumber,
                PaymentId: invoice.Payment?.Id,
                BankReferenceCode: invoice.Payment?.BankReferenceCode,
                MatchedAmountVnd: invoice.Payment?.AmountVnd ?? invoice.TotalVnd);
        }

        var settings = _settingsOverride ?? SePayConfig.LoadSettings();
        if (string.IsNullOrWhiteSpace(settings.ApiToken))
        {
            return new SePayVerifyResultDto(
                Paid: false,
                AlreadyPaid: false,
                Status: "NOT_CONFIGURED",
                Message: "Chưa cấu hình SePay API Token. Vui lòng liên hệ quản trị viên thiết lập trong mục Quản trị -> Cấu hình SePay.",
                InvoiceId: invoice.Id,
                InvoiceNumber: invoice.InvoiceNumber);
        }

        var (transactions, fetchError) = await FetchRecentTransactionsAsync(settings, cancellationToken);
        if (!string.IsNullOrWhiteSpace(fetchError))
        {
            return new SePayVerifyResultDto(
                Paid: false,
                AlreadyPaid: false,
                Status: "SEPAY_ERROR",
                Message: fetchError,
                InvoiceId: invoice.Id,
                InvoiceNumber: invoice.InvoiceNumber);
        }

        var invoiceKey = NormalizeAlphanumeric(invoice.InvoiceNumber);
        SePayTransactionDto? underpaidTx = null;

        foreach (var tx in transactions)
        {
            if (tx.AmountIn <= 0 || tx.AmountOut > 0 || !long.TryParse(tx.Id, out var txId) || txId <= 0)
            {
                continue;
            }

            if (string.IsNullOrWhiteSpace(settings.AccountNumber) || string.IsNullOrWhiteSpace(tx.Id) ||
                !string.Equals(tx.AccountNumber?.Trim(), settings.AccountNumber.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var normCode = NormalizeAlphanumeric(tx.Code);
            var isContentMatch = MatchesInvoice(tx.TransactionContent, normCode, invoiceKey, invoice.CustomerCodeSnapshot);
            if (!isContentMatch)
            {
                continue;
            }

            if (tx.AmountIn < invoice.TotalVnd)
            {
                underpaidTx ??= tx;
                continue;
            }

            if (tx.AmountIn != invoice.TotalVnd) continue;
            var amountVnd = invoice.TotalVnd;
            var bankRef = BuildBankReferenceCode(txId.ToString(CultureInfo.InvariantCulture));
            return await SettleInvoiceWithSePayAsync(
                invoiceId: invoice.Id,
                bankReferenceCode: bankRef,
                receivedAmountVnd: amountVnd,
                matchedContent: tx.TransactionContent,
                transactionDate: tx.TransactionDate,
                accountNumber: settings.AccountNumber,
                sourceLabel: "SePay API",
                checkedCount: transactions.Count,
                cancellationToken: cancellationToken);
        }

        if (underpaidTx is not null)
        {
            var received = (long)Math.Round(underpaidTx.AmountIn, MidpointRounding.AwayFromZero);
            return new SePayVerifyResultDto(
                Paid: false,
                AlreadyPaid: false,
                Status: "UNDERPAID",
                Message: $"Đã thấy giao dịch chứa mã {invoice.InvoiceNumber} nhưng số tiền nhận ({CurrencyFormatter.FormatVnd(received)}) nhỏ hơn số phải nộp ({CurrencyFormatter.FormatVnd(invoice.TotalVnd)}).",
                InvoiceId: invoice.Id,
                InvoiceNumber: invoice.InvoiceNumber,
                MatchedAmountVnd: received,
                MatchedContent: underpaidTx.TransactionContent,
                TransactionDate: underpaidTx.TransactionDate,
                CheckedTransactionCount: transactions.Count);
        }

        return new SePayVerifyResultDto(
            Paid: false,
            AlreadyPaid: false,
            Status: "PENDING",
            Message: $"Chưa ghi nhận giao dịch khớp hóa đơn {invoice.InvoiceNumber} trên {settings.BankName} ({settings.AccountNumber}).",
            InvoiceId: invoice.Id,
            InvoiceNumber: invoice.InvoiceNumber,
            CheckedTransactionCount: transactions.Count);
    }

    public async Task<(int HttpStatusCode, bool Success, SePayVerifyResultDto Result)> ProcessSePayWebhookAsync(
        SePayWebhookPayload payload,
        string? authorizationHeader,
        string? expectedApiKeyOverride = null,
        CancellationToken cancellationToken = default)
    {
        var settings = _settingsOverride ?? SePayConfig.LoadSettings();
        var expectedKey = !string.IsNullOrWhiteSpace(expectedApiKeyOverride)
            ? expectedApiKeyOverride.Trim()
            : settings.WebhookApiKey.Trim();

        if (!VerifyWebhookAuthorization(authorizationHeader, expectedKey))
        {
            return (401, false, new SePayVerifyResultDto(
                Paid: false,
                AlreadyPaid: false,
                Status: "UNAUTHORIZED",
                Message: "Authorization Apikey của SePay Webhook không hợp lệ.",
                InvoiceId: 0,
                InvoiceNumber: string.Empty));
        }

        if (payload.Id <= 0 || string.IsNullOrWhiteSpace(settings.AccountNumber) ||
            !string.Equals(payload.AccountNumber?.Trim(), settings.AccountNumber.Trim(), StringComparison.OrdinalIgnoreCase))
            return (400, false, new SePayVerifyResultDto(false, false, "INVALID_TRANSACTION",
                "Sai tài khoản nhận hoặc thiếu mã giao dịch.", 0, string.Empty));

        if (!string.Equals(payload.TransferType, "in", StringComparison.OrdinalIgnoreCase) || payload.TransferAmount <= 0)
        {
            return (200, true, new SePayVerifyResultDto(
                Paid: false,
                AlreadyPaid: false,
                Status: "IGNORED",
                Message: "Bỏ qua giao dịch không phải tiền vào.",
                InvoiceId: 0,
                InvoiceNumber: string.Empty));
        }

        var normCode = NormalizeAlphanumeric(payload.Code);
        var bankRef = BuildBankReferenceCode(payload.Id.ToString(CultureInfo.InvariantCulture));

        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken);

        var existingPayment = await db.Payments
            .AsNoTracking()
            .Include(p => p.Invoice)
            .FirstOrDefaultAsync(p => (p.BankReferenceCode == bankRef || p.BankReferenceCode!.StartsWith(bankRef + "-")), cancellationToken);
        if (existingPayment is not null)
        {
            return (200, true, new SePayVerifyResultDto(
                Paid: true,
                AlreadyPaid: true,
                Status: "ALREADY_PAID",
                Message: $"Giao dịch {bankRef} đã được gạch nợ trước đó cho hóa đơn {existingPayment.Invoice.InvoiceNumber}.",
                InvoiceId: existingPayment.InvoiceId,
                InvoiceNumber: existingPayment.Invoice.InvoiceNumber,
                PaymentId: existingPayment.Id,
                BankReferenceCode: existingPayment.BankReferenceCode,
                MatchedAmountVnd: existingPayment.AmountVnd,
                MatchedContent: payload.Content,
                TransactionDate: payload.TransactionDate));
        }

        var candidates = await db.Invoices
            .AsNoTracking()
            .Where(i => i.Payment == null &&
                        (i.InvoiceStatus == InvoiceStatus.Unpaid || i.InvoiceStatus == InvoiceStatus.Overdue))
            .OrderByDescending(i => i.Id)
            .Select(i => new { i.Id, i.InvoiceNumber, i.TotalVnd, i.CustomerCodeSnapshot })
            .ToListAsync(cancellationToken);

        var matches = candidates
            .Select(c => new { Candidate = c, Key = NormalizeAlphanumeric(c.InvoiceNumber) })
            .Where(x => MatchesInvoice(payload.Content, normCode, x.Key, x.Candidate.CustomerCodeSnapshot)).Take(2).ToList();

        var matched = matches.Count == 1 ? matches[0] : null;
        if (matched is null)
        {
            return (200, true, new SePayVerifyResultDto(
                Paid: false,
                AlreadyPaid: false,
                Status: "UNMATCHED",
                Message: "Không tìm thấy hóa đơn chưa thanh toán khớp nội dung chuyển khoản.",
                InvoiceId: 0,
                InvoiceNumber: string.Empty,
                MatchedContent: payload.Content));
        }

        var receivedVnd = (long)Math.Round(payload.TransferAmount, MidpointRounding.AwayFromZero);
        if (payload.TransferAmount < matched.Candidate.TotalVnd)
        {
            return (200, true, new SePayVerifyResultDto(
                Paid: false,
                AlreadyPaid: false,
                Status: "UNDERPAID",
                Message: $"Số tiền chuyển khoản ({CurrencyFormatter.FormatVnd(receivedVnd)}) nhỏ hơn hóa đơn {matched.Candidate.InvoiceNumber} ({CurrencyFormatter.FormatVnd(matched.Candidate.TotalVnd)}).",
                InvoiceId: matched.Candidate.Id,
                InvoiceNumber: matched.Candidate.InvoiceNumber,
                MatchedAmountVnd: receivedVnd,
                MatchedContent: payload.Content,
                TransactionDate: payload.TransactionDate));
        }

        if (payload.TransferAmount != matched.Candidate.TotalVnd)
            return (200, true, new SePayVerifyResultDto(false, false, "AMOUNT_MISMATCH",
                "Số tiền chuyển khoản không khớp. Cần đối soát.", matched.Candidate.Id, matched.Candidate.InvoiceNumber));

        var result = await SettleInvoiceWithSePayAsync(
            invoiceId: matched.Candidate.Id,
            bankReferenceCode: bankRef,
            receivedAmountVnd: receivedVnd,
            matchedContent: payload.Content ?? payload.Description ?? string.Empty,
            transactionDate: payload.TransactionDate ?? string.Empty,
            accountNumber: payload.AccountNumber ?? settings.AccountNumber,
            sourceLabel: "SePay Webhook",
            checkedCount: 1,
            cancellationToken: cancellationToken);

        return (200, true, result);
    }

    public async Task<SePayTestConnectionResultDto> TestConnectionAsync(
        string? tokenOverride = null,
        CancellationToken cancellationToken = default)
    {
        var settings = _settingsOverride ?? SePayConfig.LoadSettings();
        var token = !string.IsNullOrWhiteSpace(tokenOverride) ? tokenOverride.Trim() : settings.ApiToken;

        if (string.IsNullOrWhiteSpace(token))
        {
            return new SePayTestConnectionResultDto(
                Success: false,
                Message: "Chưa nhập SePay API Token để kiểm tra.");
        }

        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, $"{SePayV1BankAccountsUrl}?limit=20");
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var res = await _http.SendAsync(req, cancellationToken);
            var body = await res.Content.ReadAsStringAsync(cancellationToken);

            if (!res.IsSuccessStatusCode)
            {
                return new SePayTestConnectionResultDto(
                    Success: false,
                    Message: $"SePay từ chối kết nối (HTTP {(int)res.StatusCode}). Vui lòng kiểm tra lại API Token.");
            }

            using var doc = JsonDocument.Parse(body);
            if (!doc.RootElement.TryGetProperty("bankaccounts", out var accountsEl) ||
                accountsEl.ValueKind != JsonValueKind.Array)
            {
                return new SePayTestConnectionResultDto(
                    Success: true,
                    Message: "Kết nối SePay thành công nhưng chưa có danh sách tài khoản ngân hàng.");
            }

            var count = accountsEl.GetArrayLength();
            string? matchedAcc = null;
            string? matchedHolder = null;
            string? matchedBank = null;

            foreach (var acc in accountsEl.EnumerateArray())
            {
                var accNo = ReadStringFlexible(acc, "account_number");
                var holder = ReadStringFlexible(acc, "account_holder_name");
                var bank = ReadStringFlexible(acc, "bank_short_name", "bank_full_name");

                if (string.IsNullOrEmpty(matchedAcc) ||
                    string.Equals(accNo, settings.AccountNumber, StringComparison.OrdinalIgnoreCase))
                {
                    matchedAcc = accNo;
                    matchedHolder = holder;
                    matchedBank = bank;
                    if (string.Equals(accNo, settings.AccountNumber, StringComparison.OrdinalIgnoreCase))
                    {
                        break;
                    }
                }
            }

            var summary = count > 0
                ? $"Kết nối SePay thành công ({count} tài khoản). Đã liên kết {matchedBank} - {matchedAcc} ({matchedHolder})."
                : "Kết nối SePay thành công nhưng chưa liên kết tài khoản ngân hàng.";

            return new SePayTestConnectionResultDto(
                Success: true,
                Message: summary,
                BankAccountCount: count,
                MatchedAccountNumber: matchedAcc,
                MatchedAccountHolder: matchedHolder,
                MatchedBankName: matchedBank);
        }
        catch (Exception ex)
        {
            return new SePayTestConnectionResultDto(
                Success: false,
                Message: $"Lỗi kết nối tới SePay: {ex.Message}");
        }
    }

    private async Task<(IReadOnlyList<SePayTransactionDto> Transactions, string? ErrorMessage)> FetchRecentTransactionsAsync(
        SePaySettings settings,
        CancellationToken cancellationToken)
    {
        var v1Url = string.IsNullOrWhiteSpace(settings.AccountNumber)
            ? $"{SePayV1TransactionsUrl}?limit=25"
            : $"{SePayV1TransactionsUrl}?account_number={Uri.EscapeDataString(settings.AccountNumber)}&limit=25";

        var v1Result = await TryFetchEndpointAsync(v1Url, settings.ApiToken, cancellationToken);
        if (v1Result.Success)
        {
            return (v1Result.Transactions, null);
        }

        var v2Result = await TryFetchEndpointAsync($"{SePayV2TransactionsUrl}?per_page=25", settings.ApiToken, cancellationToken);
        if (v2Result.Success)
        {
            return (v2Result.Transactions, null);
        }

        return ([], v1Result.ErrorMessage ?? v2Result.ErrorMessage ?? "Không thể truy vấn giao dịch từ SePay.");
    }

    private async Task<(bool Success, IReadOnlyList<SePayTransactionDto> Transactions, string? ErrorMessage)> TryFetchEndpointAsync(
        string url,
        string apiToken,
        CancellationToken cancellationToken)
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiToken);
            using var res = await _http.SendAsync(req, cancellationToken);
            var body = await res.Content.ReadAsStringAsync(cancellationToken);

            if (!res.IsSuccessStatusCode)
            {
                var errMsg = res.StatusCode == System.Net.HttpStatusCode.Unauthorized
                    ? "SePay API Token không hợp lệ hoặc đã hết hạn (HTTP 401)."
                    : $"SePay API trả về lỗi HTTP {(int)res.StatusCode}.";
                return (false, [], errMsg);
            }

            var parsed = ParseTransactionsJson(body);
            return (true, parsed, null);
        }
        catch (Exception ex)
        {
            return (false, [], $"Không thể kết nối máy chủ SePay: {ex.Message}");
        }
    }

    private async Task<SePayVerifyResultDto> SettleInvoiceWithSePayAsync(
        int invoiceId,
        string bankReferenceCode,
        long receivedAmountVnd,
        string matchedContent,
        string transactionDate,
        string accountNumber,
        string sourceLabel,
        int checkedCount,
        CancellationToken cancellationToken)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken);
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, cancellationToken);

        try
        {
            var duplicateRef = await db.Payments
                .AsNoTracking()
                .FirstOrDefaultAsync(p => (p.BankReferenceCode == bankReferenceCode || p.BankReferenceCode!.StartsWith(bankReferenceCode + "-")), cancellationToken);
            if (duplicateRef is not null)
            {
                await tx.RollbackAsync(cancellationToken);
                if (duplicateRef.InvoiceId != invoiceId)
                    return new SePayVerifyResultDto(false, false, "REFERENCE_USED",
                        "Giao dịch đã được sử dụng.", invoiceId, string.Empty);
                var existingInv = await db.Invoices.AsNoTracking().FirstOrDefaultAsync(i => i.Id == duplicateRef.InvoiceId, cancellationToken);
                return new SePayVerifyResultDto(
                    Paid: true,
                    AlreadyPaid: true,
                    Status: "ALREADY_PAID",
                    Message: $"Giao dịch {bankReferenceCode} đã được gạch nợ trước đó cho hóa đơn {existingInv?.InvoiceNumber ?? duplicateRef.InvoiceId.ToString()}.",
                    InvoiceId: existingInv?.Id ?? invoiceId,
                    InvoiceNumber: existingInv?.InvoiceNumber ?? string.Empty,
                    PaymentId: duplicateRef.Id,
                    BankReferenceCode: duplicateRef.BankReferenceCode,
                    MatchedAmountVnd: duplicateRef.AmountVnd,
                    MatchedContent: matchedContent,
                    TransactionDate: transactionDate,
                    CheckedTransactionCount: checkedCount);
            }

            var invoice = await db.Invoices
                .Include(i => i.Payment)
                .Include(i => i.Meter)
                .Include(i => i.Contract)
                .FirstOrDefaultAsync(i => i.Id == invoiceId, cancellationToken)
                ?? throw new DomainValidationException("Không tìm thấy hóa đơn cần gạch nợ.");

            if (invoice.Payment is not null || invoice.InvoiceStatus == InvoiceStatus.Paid)
            {
                await tx.RollbackAsync(cancellationToken);
                return new SePayVerifyResultDto(
                    Paid: true,
                    AlreadyPaid: true,
                    Status: "ALREADY_PAID",
                    Message: $"Hóa đơn {invoice.InvoiceNumber} đã được thanh toán trước đó.",
                    InvoiceId: invoice.Id,
                    InvoiceNumber: invoice.InvoiceNumber,
                    PaymentId: invoice.Payment?.Id,
                    BankReferenceCode: invoice.Payment?.BankReferenceCode,
                    MatchedAmountVnd: invoice.Payment?.AmountVnd ?? invoice.TotalVnd,
                    MatchedContent: matchedContent,
                    TransactionDate: transactionDate,
                    CheckedTransactionCount: checkedCount);
            }

            if (invoice.InvoiceStatus is not (InvoiceStatus.Unpaid or InvoiceStatus.Overdue) ||
                receivedAmountVnd != invoice.TotalVnd)
                throw new DomainValidationException("Hóa đơn chưa đủ điều kiện gạch nợ.");
            var rawNote = $"Xác thực tự động qua {sourceLabel} (TK {accountNumber}) - {matchedContent}".Trim();
            var payment = new Payment
            {
                InvoiceId = invoice.Id,
                AmountVnd = invoice.TotalVnd,
                PaymentMethod = PaymentMethod.BankTransfer,
                BankReferenceCode = Truncate(bankReferenceCode, 60),
                PaidAt = DateTime.Now,
                Note = Truncate(rawNote, 250)
            };

            db.Payments.Add(payment);
            invoice.InvoiceStatus = InvoiceStatus.Paid;
            var autoReconnect = await DebtCutoffService.OnPaymentAsync(db, invoice, cancellationToken);

            db.NotificationLogs.Add(new NotificationLog
            {
                CustomerId = invoice.Meter.CustomerId,
                InvoiceId = invoice.Id,
                Channel = NotificationChannel.ZaloOA,
                NotificationType = "PAYMENT_RECEIPT",
                Recipient = invoice.CustomerCodeSnapshot,
                Title = Truncate($"Biên nhận thanh toán hóa đơn {invoice.InvoiceNumber}", 200),
                Content = Truncate($"Đã xác thực tự động qua {sourceLabel}: {CurrencyFormatter.FormatVnd(receivedAmountVnd)} (Mã GD: {bankReferenceCode}).", 600),
                Status = "SENT_SEPAY",
                SentAt = DateTime.UtcNow
            });

            await db.SaveChangesAsync(cancellationToken);
            await tx.CommitAsync(cancellationToken);

            return new SePayVerifyResultDto(
                Paid: true,
                AlreadyPaid: false,
                Status: "PAID",
                Message: $"Đã xác thực giao dịch {bankReferenceCode} và gạch nợ thành công hóa đơn {invoice.InvoiceNumber}.",
                InvoiceId: invoice.Id,
                InvoiceNumber: invoice.InvoiceNumber,
                PaymentId: payment.Id,
                BankReferenceCode: payment.BankReferenceCode,
                MatchedAmountVnd: receivedAmountVnd,
                MatchedContent: matchedContent,
                TransactionDate: transactionDate,
                AutoReconnectTriggered: autoReconnect,
                CheckedTransactionCount: checkedCount);
        }
        catch (DbUpdateException)
        {
            await tx.RollbackAsync(cancellationToken);

            await using var verifyDb = await _contextFactory.CreateDbContextAsync(cancellationToken);
            var existing = await verifyDb.Invoices
                .AsNoTracking()
                .Include(i => i.Payment)
                .FirstOrDefaultAsync(i => i.Id == invoiceId, cancellationToken);

            if (existing?.Payment is not null || existing?.InvoiceStatus == InvoiceStatus.Paid)
            {
                return new SePayVerifyResultDto(
                    Paid: true,
                    AlreadyPaid: true,
                    Status: "ALREADY_PAID",
                    Message: $"Hóa đơn {existing.InvoiceNumber} đã được xác thực thanh toán trước đó.",
                    InvoiceId: existing.Id,
                    InvoiceNumber: existing.InvoiceNumber,
                    PaymentId: existing.Payment?.Id,
                    BankReferenceCode: existing.Payment?.BankReferenceCode,
                    MatchedAmountVnd: existing.Payment?.AmountVnd ?? existing.TotalVnd,
                    CheckedTransactionCount: checkedCount);
            }

            throw;
        }
        catch
        {
            await tx.RollbackAsync(cancellationToken);
            throw;
        }
    }

    private static bool VerifyWebhookAuthorization(string? authorizationHeader, string expectedApiKey)
    {
        if (string.IsNullOrWhiteSpace(authorizationHeader) || string.IsNullOrWhiteSpace(expectedApiKey))
        {
            return false;
        }

        const string prefix = "Apikey ";
        var header = authorizationHeader.Trim();
        if (!header.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var providedKey = header[prefix.Length..].Trim();
        var expectedBytes = Encoding.UTF8.GetBytes(expectedApiKey.Trim());
        var providedBytes = Encoding.UTF8.GetBytes(providedKey);
        return expectedBytes.Length == providedBytes.Length &&
               CryptographicOperations.FixedTimeEquals(expectedBytes, providedBytes);
    }

    // Webhook và truy vấn API có thể trả số tham chiếu khác nhau cho cùng một ID.
    private static string BuildBankReferenceCode(string txId) => $"SEPAY-{txId.Trim()}";

    private static bool MatchesInvoice(string? rawContent, string code, string key, string? customerCode)
    {
        if (key.Length == 0) return false;
        var content = NormalizeAlphanumeric(rawContent);
        if (content.IndexOf("TTDIEN", StringComparison.Ordinal) != content.LastIndexOf("TTDIEN", StringComparison.Ordinal))
            return false;
        var index = content.IndexOf("TTDIEN" + key, StringComparison.Ordinal);
        if (index < 0) return code == key;
        var end = index + 6 + key.Length;
        if (end == content.Length || !char.IsAsciiDigit(content[end])) return true;

        // Keep the original boundary: "HD2026120001 01" is invoice + customer,
        // whereas "HD20261200015" must not match invoice HD2026120001.
        var normalizedCustomer = NormalizeAlphanumeric(customerCode);
        if (normalizedCustomer.Length == 0 ||
            !content.AsSpan(end).StartsWith(normalizedCustomer, StringComparison.Ordinal)) return false;
        var customerEnd = end + normalizedCustomer.Length;
        if (customerEnd < content.Length && char.IsAsciiDigit(content[customerEnd])) return false;

        var significantCharacters = 0;
        for (var i = 0; i < rawContent!.Length; i++)
        {
            if (!char.IsAsciiLetterOrDigit(rawContent[i])) continue;
            if (++significantCharacters == end)
                return i + 1 < rawContent.Length && char.IsWhiteSpace(rawContent[i + 1]);
        }
        return false;
    }

    private static string Truncate(string value, int maxLen) =>
        value.Length <= maxLen ? value : value[..maxLen];

    private static string ReadStringFlexible(JsonElement obj, params string[] keys)
    {
        foreach (var key in keys)
        {
            if (!obj.TryGetProperty(key, out var prop) || prop.ValueKind == JsonValueKind.Null)
            {
                continue;
            }

            return prop.ValueKind switch
            {
                JsonValueKind.String => (prop.GetString() ?? string.Empty).Trim(),
                JsonValueKind.Number => prop.GetRawText(),
                _ => prop.ToString().Trim()
            };
        }

        return string.Empty;
    }

    private static decimal ReadDecimalFlexible(JsonElement obj, params string[] keys)
    {
        foreach (var key in keys)
        {
            if (!obj.TryGetProperty(key, out var prop) || prop.ValueKind == JsonValueKind.Null)
            {
                continue;
            }

            if (prop.ValueKind == JsonValueKind.Number && prop.TryGetDecimal(out var numVal))
            {
                return numVal;
            }

            if (prop.ValueKind == JsonValueKind.String &&
                decimal.TryParse(prop.GetString(), NumberStyles.Any, CultureInfo.InvariantCulture, out var strVal))
            {
                return strVal;
            }
        }

        return 0m;
    }
}
