using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using DienChiNhanh.Api;
using DienChiNhanh.Api.Hubs;
using DienChiNhanh.Api.Security;
using DienChiNhanh.Core.Billing;
using DienChiNhanh.Core.Contracts;
using DienChiNhanh.Core.Entities;
using DienChiNhanh.Core.Security;
using DienChiNhanh.Data;
using DienChiNhanh.Data.Models;
using DienChiNhanh.Data.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
if (string.IsNullOrWhiteSpace(builder.Configuration["urls"]))
    builder.WebHost.UseUrls("http://localhost:5088");

builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
    options.SerializerOptions.PropertyNameCaseInsensitive = true;
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
});

builder.Services.AddSingleton(_ => new DynamicAppDbContextFactory(DatabaseConfig.LoadSettings()));
builder.Services.AddSingleton<IDbContextFactory<AppDbContext>>(sp => sp.GetRequiredService<DynamicAppDbContextFactory>());
builder.Services.AddSingleton<CustomerMeterService>();
builder.Services.AddSingleton<ReadingService>();
builder.Services.AddSingleton<TariffService>();
builder.Services.AddSingleton<InvoiceService>();
builder.Services.AddSingleton<PaymentService>();
builder.Services.AddSingleton<ReportService>();
builder.Services.AddSingleton<DashboardService>();
builder.Services.AddSingleton<AuthService>();
builder.Services.AddSingleton<AuditService>();
builder.Services.AddSingleton<MeterOcrService>();
builder.Services.AddSingleton<ContractService>();
builder.Services.AddSingleton<InspectionService>();
builder.Services.AddSingleton<EInvoiceService>();
builder.Services.AddSingleton<VietQrPaymentService>();
builder.Services.AddSingleton<SePayVerificationService>();
builder.Services.AddSingleton<DebtCutoffService>();
builder.Services.AddSingleton<CustomerPortalService>();
builder.Services.AddSingleton<JwtTokenService>();
builder.Services.AddSingleton<IBranchRealtimeNotifier, SignalRBranchRealtimeNotifier>();

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = JwtTokenService.BuildTokenValidationParameters(builder.Configuration);
        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                var accessToken = context.Request.Query["access_token"];
                var path = context.HttpContext.Request.Path;
                if (!string.IsNullOrEmpty(accessToken) && path.StartsWithSegments("/hubs"))
                {
                    context.Token = accessToken;
                }
                return Task.CompletedTask;
            },
            OnTokenValidated = async context =>
            {
                var principal = context.Principal!;
                var id = JwtTokenService.ExtractUserId(principal);
                var factory = context.HttpContext.RequestServices.GetRequiredService<IDbContextFactory<AppDbContext>>();
                await using var db = await factory.CreateDbContextAsync(context.HttpContext.RequestAborted);
                var user = await db.AppUsers.AsNoTracking().Where(u => u.Id == id && u.IsActive &&
                    (u.LockoutEndUtc == null || u.LockoutEndUtc <= DateTime.UtcNow) &&
                    (u.Role != UserRole.Customer || (u.Customer != null && u.Customer.IsActive)))
                    .Select(u => new { u.Role, u.CustomerId, u.Username, u.RefreshToken })
                    .SingleOrDefaultAsync(context.HttpContext.RequestAborted);
                if (user?.RefreshToken == null || !principal.IsInRole(user.Role.ToString()) ||
                    user.Username != principal.Identity?.Name || user.CustomerId != JwtTokenService.ExtractCustomerId(principal) ||
                    principal.FindFirst("session")?.Value != JwtTokenService.SessionId(user.RefreshToken))
                    context.Fail("Phiên đăng nhập không còn hiệu lực.");
            },
            OnChallenge = async context =>
            {
                context.HandleResponse();
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                context.Response.ContentType = "application/json; charset=utf-8";
                await context.Response.WriteAsJsonAsync(new
                {
                    error = "Phiên làm việc đã hết hạn hoặc chưa đăng nhập."
                });
            },
            OnForbidden = async context =>
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                context.Response.ContentType = "application/json; charset=utf-8";
                await context.Response.WriteAsJsonAsync(new
                {
                    error = "Tài khoản hiện tại không có quyền thực hiện thao tác này."
                });
            }
        };
    });

builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("AdminOnly", policy => policy.RequireRole(nameof(UserRole.Admin)));
    options.AddPolicy("MeterOps", policy => policy.RequireRole(nameof(UserRole.Admin), nameof(UserRole.MeterReader)));
    options.AddPolicy("BillingOps", policy => policy.RequireRole(nameof(UserRole.Admin), nameof(UserRole.BillingClerk)));
    options.AddPolicy("CashierOps", policy => policy.RequireRole(nameof(UserRole.Admin), nameof(UserRole.Cashier)));
    options.AddPolicy("DirectorOrAdmin", policy => policy.RequireRole(nameof(UserRole.Admin), nameof(UserRole.BranchDirector)));
    options.AddPolicy("BusinessOrDirector", policy => policy.RequireRole(nameof(UserRole.Admin), nameof(UserRole.BillingClerk), nameof(UserRole.BranchDirector)));
    options.AddPolicy("MeterOrBusiness", policy => policy.RequireRole(nameof(UserRole.Admin), nameof(UserRole.MeterReader), nameof(UserRole.BillingClerk)));
    options.AddPolicy("TariffManage", policy => policy.RequireRole(nameof(UserRole.Admin), nameof(UserRole.BillingClerk), nameof(UserRole.BranchDirector)));
    options.AddPolicy("CashierOrBilling", policy => policy.RequireRole(nameof(UserRole.Admin), nameof(UserRole.Cashier), nameof(UserRole.BillingClerk)));
    options.AddPolicy("ReportAccess", policy => policy.RequireRole(nameof(UserRole.Admin), nameof(UserRole.BillingClerk), nameof(UserRole.Cashier), nameof(UserRole.BranchDirector)));
    options.AddPolicy("InternalStaff", policy => policy.RequireRole(
        nameof(UserRole.Admin),
        nameof(UserRole.MeterReader),
        nameof(UserRole.BillingClerk),
        nameof(UserRole.Cashier),
        nameof(UserRole.BranchDirector)));
});

builder.Services.AddSignalR()
    .AddJsonProtocol(options =>
    {
        options.PayloadSerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
        options.PayloadSerializerOptions.PropertyNameCaseInsensitive = true;
        options.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter());
    });

var app = builder.Build();

try
{
    var dbFactory = app.Services.GetRequiredService<DynamicAppDbContextFactory>();
    await DatabaseInitializer.InitializeAsync(dbFactory);
}
catch (Exception ex)
{
    app.Logger.LogWarning(ex, "Không thể khởi tạo/migration CSDL lúc khởi động Web API.");
}

app.Use(async (context, next) =>
{
    try
    {
        await next();
    }
    catch (DomainValidationException ex)
    {
        var statusCode = ex.FieldName is not null && ex.FieldName.Equals("AccountLocked", StringComparison.OrdinalIgnoreCase)
            ? StatusCodes.Status423Locked
            : ex.FieldName is not null && ex.FieldName.Contains("RowVersion", StringComparison.OrdinalIgnoreCase)
                ? StatusCodes.Status409Conflict
                : StatusCodes.Status400BadRequest;

        context.Response.StatusCode = statusCode;
        context.Response.ContentType = "application/json; charset=utf-8";
        await context.Response.WriteAsJsonAsync(new
        {
            error = ex.Message,
            field = ex.FieldName
        });
    }
    catch (Exception ex) when (!context.Response.HasStarted)
    {
        app.Logger.LogError(ex, "Lỗi xử lý yêu cầu {Path}", context.Request.Path);
        context.Response.StatusCode = StatusCodes.Status500InternalServerError;
        context.Response.ContentType = "application/json; charset=utf-8";
        await context.Response.WriteAsJsonAsync(new
        {
            error = "Có lỗi xử lý yêu cầu trên máy chủ."
        });
    }
});


app.Use(async (ctx, next) =>
{
    ctx.Response.Headers.CacheControl = "no-store";
    await next();
});
app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/portal", [AllowAnonymous] () =>
    Results.Content(PortalHtml.Render(), "text/html; charset=utf-8"));

var api = app.MapGroup("/api");

api.MapGet("/health", [AllowAnonymous] async (DynamicAppDbContextFactory dbFactory) =>
{
    bool dbConnected;
    string? dbError = null;
    try
    {
        await using var db = dbFactory.CreateDbContext();
        dbConnected = await db.Database.CanConnectAsync();
    }
    catch (Exception)
    {
        dbConnected = false;
        dbError = "Không kết nối được cơ sở dữ liệu.";
    }

    return Results.Ok(new
    {
        ok = true,
        version = "5.0.13",
        server = "",
        database = "",
        dbConnected,
        dbError
    });
});

api.MapGet("/public/lookup", [Authorize] async (
    HttpContext ctx,
    string? customerCode,
    int? periodYear,
    int? periodMonth,
    DynamicAppDbContextFactory dbFactory) =>
{
    var code = (customerCode ?? string.Empty).Trim().ToUpperInvariant();
    if (string.IsNullOrWhiteSpace(code))
    {
        throw new DomainValidationException("Vui lòng nhập mã khách hàng để tra cứu.", "customerCode");
    }

    if (periodYear.HasValue ^ periodMonth.HasValue)
    {
        throw new DomainValidationException("Vui lòng nhập đầy đủ cả tháng và năm khi lọc theo kỳ.");
    }

    if (periodYear.HasValue && periodMonth.HasValue)
    {
        PeriodHelper.ValidatePeriod(periodYear.Value, periodMonth.Value);
    }

    await using var db = dbFactory.CreateDbContext();
    var owner = JwtTokenService.ExtractCustomerId(ctx.User);
    var query = db.Invoices
        .AsNoTracking()
        .Include(i => i.BillingPeriod)
        .Include(i => i.Lines)
        .Include(i => i.Payment)
        .Where(i => (!owner.HasValue || i.Meter.CustomerId == owner.Value) && i.CustomerCodeSnapshot.ToUpper() == code &&
                    i.InvoiceStatus != InvoiceStatus.Draft &&
                    i.InvoiceStatus != InvoiceStatus.PendingTaxCode &&
                    i.InvoiceStatus != InvoiceStatus.Adjusted);

    if (periodYear.HasValue && periodMonth.HasValue)
    {
        query = query.Where(i =>
            i.BillingPeriod.Year == periodYear.Value &&
            i.BillingPeriod.Month == periodMonth.Value);
    }

    var invoice = await query
        .OrderByDescending(i => i.BillingPeriod.Year)
        .ThenByDescending(i => i.BillingPeriod.Month)
        .ThenByDescending(i => i.IssuedAt)
        .FirstOrDefaultAsync();

    if (invoice is null)
    {
        return Results.NotFound(new
        {
            error = $"Không tìm thấy hóa đơn tiền điện cho mã khách hàng '{code}'."
        });
    }

    return Results.Ok(new
    {
        invoiceId = invoice.Id,
        invoiceNumber = invoice.InvoiceNumber,
        periodYear = invoice.BillingPeriod.Year,
        periodMonth = invoice.BillingPeriod.Month,
        customerCode = invoice.CustomerCodeSnapshot,
        customerName = invoice.CustomerNameSnapshot,
        customerAddress = invoice.CustomerAddressSnapshot,
        meterSerialNumber = invoice.MeterSerialSnapshot,
        oldIndex = invoice.OldIndex,
        newIndex = invoice.NewIndex,
        consumptionKwh = invoice.ConsumptionKwh,
        subtotalVnd = invoice.SubtotalVnd,
        vatAmountVnd = invoice.VatAmountVnd,
        totalVnd = invoice.TotalVnd,
        issuedAt = invoice.IssuedAt,
        isPaid = invoice.Payment is not null,
        paidAt = invoice.Payment?.PaidAt,
        paymentMethod = invoice.Payment?.PaymentMethod,
        lines = invoice.Lines
            .OrderBy(l => l.TierOrder)
            .Select(l => new
            {
                tierOrder = l.TierOrder,
                rangeLabel = l.TierDescription,
                kwh = l.Kwh,
                unitPriceVnd = l.UnitPriceVnd,
                amountVnd = l.LineAmountVnd
            })
            .ToList()
    });
});

api.MapPost("/auth/login", [AllowAnonymous] async (
    LoginApiRequest req,
    AuthService authService,
    AuditService auditService,
    JwtTokenService jwtService) =>
{
    try
    {
        var (user, refreshToken, refreshExpiresUtc) = await authService.AuthenticateWithRefreshAsync(req.Username, req.Password);
        var (token, expiresAtUtc) = jwtService.GenerateToken(user, refreshToken, user.CustomerId);

        await auditService.LogAsync(
            user.Username,
            user.FullName,
            JwtTokenService.FormatRoleLabel(user.Role),
            "Auth.Login",
            "AppUser",
            user.Username,
            $"Đăng nhập API với vai trò {JwtTokenService.FormatRoleLabel(user.Role)}.");

        return Results.Ok(new
        {
            user,
            token,
            expiresAtUtc,
            refreshToken,
            refreshExpiresAtUtc = refreshExpiresUtc
        });
    }
    catch (DomainValidationException ex) when (ex.FieldName is "Password" or "AccountLocked")
    {
        try
        {
            var action = ex.FieldName == "AccountLocked" ? "Auth.AccountLocked" : "Auth.LoginFailed";
            await auditService.LogAsync(
                req.Username ?? string.Empty,
                req.Username ?? string.Empty,
                "Unknown",
                action,
                "AppUser",
                req.Username ?? string.Empty,
                ex.Message);
        }
        catch
        {
            // Không để lỗi audit che lấp lỗi xác thực.
        }

        throw;
    }
});

api.MapPost("/auth/logout", [Authorize] async (
    DynamicAppDbContextFactory dbFactory,
    HttpContext ctx,
    AuditService auditService) =>
{
    var actor = JwtTokenService.ExtractActor(ctx.User);
    await using var db = dbFactory.CreateDbContext();
    var id = JwtTokenService.ExtractUserId(ctx.User);
    var current = await db.AppUsers.AsNoTracking().SingleOrDefaultAsync(u => u.Id == id);
    if (current?.RefreshToken != null && JwtTokenService.SessionId(current.RefreshToken) == ctx.User.FindFirst("session")?.Value)
        await db.AppUsers.Where(u => u.Id == id && u.RefreshToken == current.RefreshToken)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.RefreshToken, (string?)null)
                                      .SetProperty(u => u.RefreshTokenExpiryUtc, (DateTime?)null));
    try
    {
        await auditService.LogAsync(
            actor.Username,
            actor.FullName,
            actor.RoleLabel,
            "Auth.Logout",
            "AppUser",
            actor.Username,
            "Đăng xuất khỏi phiên làm việc API.");
    }
    catch
    {
        // Bỏ qua lỗi ghi log khi đăng xuất.
    }

    return Results.Ok(new { ok = true });
});

api.MapGet("/auth/session", [Authorize] async (
    HttpContext ctx,
    DynamicAppDbContextFactory dbFactory) =>
{
    var actor = JwtTokenService.ExtractActor(ctx.User);
    await using var db = dbFactory.CreateDbContext();
    var dbUser = await db.AppUsers
        .AsNoTracking()
        .Include(u => u.Customer)
        .FirstOrDefaultAsync(u => u.Username == actor.Username);

    if (dbUser is null || !dbUser.IsActive)
    {
        return Results.Unauthorized();
    }

    return Results.Ok(new UserDto(
        dbUser.Id,
        dbUser.Username,
        dbUser.FullName,
        dbUser.Role,
        dbUser.IsActive,
        dbUser.CreatedAt,
        dbUser.CustomerId,
        dbUser.Customer?.Code,
        dbUser.Customer?.FullName));
});

api.MapGet("/users", [Authorize(Policy = "AdminOnly")] (AuthService authService) =>
    authService.GetAllUsersAsync());

api.MapGet("/users/by-customer/{customerId:int}", [Authorize(Policy = "AdminOnly")] async (
    int customerId,
    AuthService authService) =>
{
    var user = await authService.GetUserByCustomerIdAsync(customerId);
    return Results.Ok(user);
});

api.MapPost("/users", [Authorize(Policy = "AdminOnly")] async (
    SaveUserRequest req,
    HttpContext ctx,
    AuthService authService,
    AuditService auditService,
    IBranchRealtimeNotifier notifier) =>
{
    var actor = JwtTokenService.ExtractActor(ctx.User);
    var saved = await authService.SaveUserAsync(req);
    var summary = $"{(req.Id.HasValue ? "Cập nhật" : "Tạo mới")} tài khoản '{saved.Username}' ({saved.FullName}) – vai trò {JwtTokenService.FormatRoleLabel(saved.Role)}.";
    await auditService.LogAsync(actor.Username, actor.FullName, actor.RoleLabel, "User.Save", "AppUser", saved.Username, summary);
    await notifier.NotifyChangedAsync("users", summary, actor.Username);
    return Results.Ok(saved);
});

api.MapPost("/users/{userId:int}/password", [Authorize(Policy = "AdminOnly")] async (
    int userId,
    ChangeUserPasswordRequest req,
    HttpContext ctx,
    AuthService authService,
    AuditService auditService,
    IBranchRealtimeNotifier notifier) =>
{
    var actor = JwtTokenService.ExtractActor(ctx.User);
    var updated = await authService.ChangeUserPasswordAsync(userId, req.NewPassword);
    var summary = $"Quản trị viên đổi mật khẩu cho tài khoản '{updated.Username}' ({updated.FullName}).";
    await auditService.LogAsync(actor.Username, actor.FullName, actor.RoleLabel, "User.ChangePassword", "AppUser", updated.Username, summary);
    await notifier.NotifyChangedAsync("users", summary, actor.Username);
    return Results.Ok(updated);
});

api.MapPatch("/users/{userId:int}/active", [Authorize(Policy = "AdminOnly")] async (
    int userId,
    SetActiveApiRequest req,
    HttpContext ctx,
    AuthService authService,
    AuditService auditService,
    IBranchRealtimeNotifier notifier) =>
{
    var actor = JwtTokenService.ExtractActor(ctx.User);
    await authService.SetUserActiveAsync(userId, req.IsActive);
    var summary = $"{(req.IsActive ? "Kích hoạt lại" : "Khóa")} tài khoản ID={userId}.";
    await auditService.LogAsync(actor.Username, actor.FullName, actor.RoleLabel, "User.SetActive", "AppUser", userId.ToString(), summary);
    await notifier.NotifyChangedAsync("users", summary, actor.Username);
    return Results.Ok(new { ok = true });
});

api.MapDelete("/users/{userId:int}", [Authorize(Policy = "AdminOnly")] async (
    int userId,
    HttpContext ctx,
    AuthService authService,
    AuditService auditService,
    IBranchRealtimeNotifier notifier) =>
{
    var actor = JwtTokenService.ExtractActor(ctx.User);
    var actorUserId = JwtTokenService.ExtractUserId(ctx.User);
    await authService.DeleteUserAsync(userId, actorUserId);
    var summary = $"Xóa vĩnh viễn tài khoản ID={userId}.";
    await auditService.LogAsync(actor.Username, actor.FullName, actor.RoleLabel, "User.Delete", "AppUser", userId.ToString(), summary);
    await notifier.NotifyChangedAsync("users", summary, actor.Username);
    return Results.Ok(new { ok = true });
});

api.MapGet("/audit", [Authorize(Policy = "AdminOnly")] (
    string? searchText,
    string? action,
    int? limit,
    AuditService auditService) =>
    auditService.QueryAsync(searchText, action, limit ?? 200));

api.MapGet("/dashboard", [Authorize(Policy = "InternalStaff")] (int year, int month, DashboardService dashboardService) =>
    dashboardService.GetOverviewAsync(year, month));

api.MapGet("/customers", [Authorize(Policy = "InternalStaff")] (string? searchText, bool? activeOnly, CustomerMeterService customerService) =>
    customerService.SearchAsync(searchText, activeOnly ?? false));

api.MapPost("/customers", [Authorize(Policy = "MeterOrBusiness")] async (
    SaveCustomerMeterRequest req,
    HttpContext ctx,
    CustomerMeterService customerService,
    AuditService auditService,
    IBranchRealtimeNotifier notifier) =>
{
    var actor = JwtTokenService.ExtractActor(ctx.User);
    var saved = await customerService.SaveAsync(req);
    var typeText = saved.CustomerType == CustomerType.Business ? "Kinh doanh" : "Sinh hoạt";
    var accountSuffix = !string.IsNullOrWhiteSpace(req.AccountUsername) && !string.IsNullOrWhiteSpace(saved.LinkedUsername)
        ? $" – Tài khoản KH: {saved.LinkedUsername}"
        : string.Empty;
    var summary = $"{(req.CustomerId.HasValue ? "Cập nhật" : "Tạo mới")} hộ {saved.CustomerCode} ({saved.FullName}, {typeText}) – Công tơ {saved.MeterSerialNumber}{accountSuffix}.";
    await auditService.LogAsync(actor.Username, actor.FullName, actor.RoleLabel, "Customer.Save", "Customer", saved.CustomerCode, summary);
    await notifier.NotifyChangedAsync("customers", summary, actor.Username);
    return Results.Ok(saved);
});

api.MapPatch("/meters/{meterId:int}/active", [Authorize(Policy = "MeterOrBusiness")] async (
    int meterId,
    SetActiveApiRequest req,
    HttpContext ctx,
    CustomerMeterService customerService,
    AuditService auditService,
    IBranchRealtimeNotifier notifier) =>
{
    var actor = JwtTokenService.ExtractActor(ctx.User);
    await customerService.SetActiveAsync(meterId, req.IsActive);
    var summary = $"Chuyển công tơ ID={meterId} sang trạng thái {(req.IsActive ? "Đang hoạt động" : "Ngừng sử dụng")}.";
    await auditService.LogAsync(actor.Username, actor.FullName, actor.RoleLabel, "Customer.SetActive", "Meter", meterId.ToString(), summary);
    await notifier.NotifyChangedAsync("customers", summary, actor.Username);
    return Results.Ok(new { ok = true });
});

api.MapDelete("/meters/{meterId:int}", [Authorize(Policy = "MeterOrBusiness")] async (
    int meterId,
    bool? force,
    HttpContext ctx,
    CustomerMeterService customerService,
    AuditService auditService,
    IBranchRealtimeNotifier notifier) =>
{
    var actor = JwtTokenService.ExtractActor(ctx.User);
    var deleted = await customerService.DeleteMeterAsync(meterId, force ?? false);
    await auditService.LogAsync(actor.Username, actor.FullName, actor.RoleLabel, "Meter.Delete", "Meter", deleted.MeterSerialNumber, deleted.Message);
    await notifier.NotifyChangedAsync("customers", deleted.Message, actor.Username);
    return Results.Ok(deleted);
});

api.MapPost("/meters/replace", [Authorize(Policy = "MeterOrBusiness")] async (
    ReplaceMeterRequest req,
    HttpContext ctx,
    CustomerMeterService customerService,
    AuditService auditService,
    IBranchRealtimeNotifier notifier) =>
{
    var actor = JwtTokenService.ExtractActor(ctx.User);
    var replaced = await customerService.ReplaceMeterAsync(req);
    var summary = $"Đổi công tơ cho {replaced.CustomerCode} kỳ {PeriodHelper.FormatPeriod(replaced.PeriodYear, replaced.PeriodMonth)}: {replaced.OldMeterSerial} → {replaced.NewMeterSerial}.";
    await auditService.LogAsync(actor.Username, actor.FullName, actor.RoleLabel, "Meter.Replace", "MeterReplacement", $"{replaced.CustomerCode}:{replaced.NewMeterSerial}", summary);
    await notifier.NotifyChangedAsync("meters", summary, actor.Username);
    return Results.Ok(replaced);
});

api.MapGet("/meters/replacements", [Authorize(Policy = "InternalStaff")] (int? customerId, CustomerMeterService customerService) =>
    customerService.GetReplacementsAsync(customerId));

api.MapGet("/readings", [Authorize(Policy = "InternalStaff")] (int year, int month, string? searchText, ReadingService readingService) =>
    readingService.GetEntriesForPeriodAsync(year, month, searchText));

api.MapPost("/readings/draft", [Authorize(Policy = "MeterOps")] async (
    SaveDraftReadingApiRequest req,
    HttpContext ctx,
    ReadingService readingService,
    AuditService auditService,
    IBranchRealtimeNotifier notifier) =>
{
    var actor = JwtTokenService.ExtractActor(ctx.User);
    var saved = await readingService.SaveDraftReadingAsync(
        req.MeterId,
        req.Year,
        req.Month,
        req.NewIndex,
        req.ExpectedRowVersion);
    var summary = $"Lưu nháp chỉ số công tơ ID={req.MeterId} kỳ {PeriodHelper.FormatPeriod(req.Year, req.Month)}: {saved.OldIndex} → {saved.NewIndex} ({saved.ConsumptionKwh} kWh).";
    await auditService.LogAsync(actor.Username, actor.FullName, actor.RoleLabel, "Reading.SaveDraft", "MeterReading", $"{req.MeterId}:{PeriodHelper.FormatPeriod(req.Year, req.Month)}", summary);
    await notifier.NotifyChangedAsync("readings", summary, actor.Username);

    return Results.Ok(new
    {
        readingId = saved.Id,
        meterId = saved.MeterId,
        oldIndex = saved.OldIndex,
        newIndex = saved.NewIndex,
        carryoverKwh = saved.CarryoverKwh,
        consumptionKwh = saved.ConsumptionKwh,
        status = saved.Status,
        rowVersion = saved.RowVersion.Length > 0 ? Convert.ToBase64String(saved.RowVersion) : null
    });
});

api.MapPost("/readings/import", [Authorize(Policy = "MeterOps")] async (
    ImportReadingsApiRequest req,
    HttpContext ctx,
    ReadingService readingService,
    AuditService auditService,
    IBranchRealtimeNotifier notifier) =>
{
    var actor = JwtTokenService.ExtractActor(ctx.User);
    var result = await readingService.ImportDraftReadingsAsync(req.Year, req.Month, req.Rows);
    var summary = $"Nhập chỉ số qua API kỳ {PeriodHelper.FormatPeriod(req.Year, req.Month)}: thành công {result.ImportedCount} dòng, bỏ qua {result.SkippedCount} dòng.";
    await auditService.LogAsync(actor.Username, actor.FullName, actor.RoleLabel, "Reading.ImportCsv", "BillingPeriod", PeriodHelper.FormatPeriod(req.Year, req.Month), summary);
    await notifier.NotifyChangedAsync("readings", summary, actor.Username);
    return Results.Ok(result);
});

api.MapGet("/tariffs", [Authorize(Policy = "InternalStaff")] (TariffService tariffService) =>
    tariffService.GetAllAsync());

api.MapPost("/tariffs", [Authorize(Policy = "TariffManage")] async (
    SaveTariffApiRequest req,
    HttpContext ctx,
    TariffService tariffService,
    AuditService auditService,
    IBranchRealtimeNotifier notifier) =>
{
    var actor = JwtTokenService.ExtractActor(ctx.User);
    var effectiveFrom = req.EffectiveFrom ?? new DateOnly(req.EffectiveYear ?? DateTime.Today.Year, req.EffectiveMonth ?? 1, 1);
    var saved = await tariffService.SaveAsync(new SaveTariffVersionRequest(
        Id: req.Id,
        EffectiveFrom: effectiveFrom,
        SourceLabel: req.SourceLabel,
        VatBasisPoints: req.VatBasisPoints,
        Tiers: req.Tiers,
        CustomerType: req.CustomerType,
        RowVersion: req.RowVersion));

    var groupLabel = saved.CustomerType == CustomerType.Business ? "Kinh doanh" : "Sinh hoạt";
    var summary = $"Lưu biểu giá {groupLabel} hiệu lực {CurrencyFormatter.FormatDate(saved.EffectiveFrom)} ({saved.Tiers.Count} bậc, VAT {CurrencyFormatter.FormatVatPercent(saved.VatBasisPoints)}).";
    await auditService.LogAsync(actor.Username, actor.FullName, actor.RoleLabel, "Tariff.Save", "TariffVersion", $"{groupLabel}:{CurrencyFormatter.FormatDate(saved.EffectiveFrom)}", summary);
    await notifier.NotifyChangedAsync("tariffs", summary, actor.Username);
    return Results.Ok(saved);
});

api.MapGet("/invoices", [Authorize] (
    int year,
    int month,
    string? searchText,
    InvoiceListFilter? filter,
    HttpContext ctx,
    InvoiceService invoiceService) =>
{
    var actor = JwtTokenService.ExtractActor(ctx.User);
    int? onlyCustomerId = null;
    if (actor.Role == UserRole.Customer)
    {
        onlyCustomerId = JwtTokenService.ExtractCustomerId(ctx.User)
            ?? throw new DomainValidationException("Tài khoản khách hàng chưa được gắn với hộ mua điện hợp lệ.", "CustomerId");
    }

    return invoiceService.GetItemsByPeriodAsync(year, month, searchText, filter ?? InvoiceListFilter.All, onlyCustomerId);
});

api.MapGet("/invoices/preview/{readingId:int}", [Authorize] (int readingId, HttpContext ctx, InvoiceService invoiceService) =>
{
    var actor = JwtTokenService.ExtractActor(ctx.User);
    int? onlyCustomerId = null;
    if (actor.Role == UserRole.Customer)
    {
        onlyCustomerId = JwtTokenService.ExtractCustomerId(ctx.User)
            ?? throw new DomainValidationException("Tài khoản khách hàng chưa được gắn với hộ mua điện hợp lệ.", "CustomerId");
    }

    return invoiceService.PreviewByReadingAsync(readingId, onlyCustomerId);
});

api.MapGet("/invoices/paid-history", [Authorize] (
    string? searchText,
    HttpContext ctx,
    InvoiceService invoiceService) =>
{
    var actor = JwtTokenService.ExtractActor(ctx.User);
    int? onlyCustomerId = null;
    if (actor.Role == UserRole.Customer)
    {
        onlyCustomerId = JwtTokenService.ExtractCustomerId(ctx.User)
            ?? throw new DomainValidationException("Tài khoản khách hàng chưa được gắn với hộ mua điện hợp lệ.", "CustomerId");
    }

    return invoiceService.GetPaidHistoryAsync(onlyCustomerId, searchText);
});

api.MapGet("/invoices/{invoiceId:int}", [Authorize] (int invoiceId, HttpContext ctx, InvoiceService invoiceService) =>
{
    var actor = JwtTokenService.ExtractActor(ctx.User);
    int? onlyCustomerId = null;
    if (actor.Role == UserRole.Customer)
    {
        onlyCustomerId = JwtTokenService.ExtractCustomerId(ctx.User)
            ?? throw new DomainValidationException("Tài khoản khách hàng chưa được gắn với hộ mua điện hợp lệ.", "CustomerId");
    }

    return invoiceService.GetDetailAsync(invoiceId, onlyCustomerId);
});

api.MapPost("/invoices/issue", [Authorize(Policy = "BillingOps")] async (
    IssueInvoiceApiRequest req,
    HttpContext ctx,
    InvoiceService invoiceService,
    AuditService auditService,
    IBranchRealtimeNotifier notifier) =>
{
    var actor = JwtTokenService.ExtractActor(ctx.User);
    var issued = await invoiceService.IssueAsync(req.ReadingId);
    var summary = $"Phát hành hóa đơn {issued.InvoiceNumber} cho hộ {issued.CustomerCodeSnapshot} ({CurrencyFormatter.FormatVnd(issued.TotalVnd)}).";
    await auditService.LogAsync(actor.Username, actor.FullName, actor.RoleLabel, "Invoice.Issue", "Invoice", issued.InvoiceNumber, summary);
    await notifier.NotifyChangedAsync("invoices", summary, actor.Username);
    return Results.Ok(issued);
});

api.MapPost("/invoices/issue-all", [Authorize(Policy = "BillingOps")] async (
    IssueAllInvoicesApiRequest req,
    HttpContext ctx,
    InvoiceService invoiceService,
    AuditService auditService,
    IBranchRealtimeNotifier notifier) =>
{
    var actor = JwtTokenService.ExtractActor(ctx.User);
    var res = await invoiceService.IssueAllDraftsInPeriodAsync(req.Year, req.Month);
    if (res.IssuedCount > 0)
    {
        var summary = $"Phát hành hàng loạt {res.IssuedCount} hóa đơn kỳ {PeriodHelper.FormatPeriod(req.Year, req.Month)}, tổng {CurrencyFormatter.FormatVnd(res.TotalIssuedVnd)}.";
        await auditService.LogAsync(actor.Username, actor.FullName, actor.RoleLabel, "Invoice.BatchIssue", "BillingPeriod", PeriodHelper.FormatPeriod(req.Year, req.Month), summary);
        await notifier.NotifyChangedAsync("invoices", summary, actor.Username);
    }

    return Results.Ok(res);
});

api.MapPost("/payments/record-full", [Authorize(Policy = "CashierOps")] async (
    RecordPaymentApiRequest req,
    HttpContext ctx,
    PaymentService paymentService,
    AuditService auditService,
    IBranchRealtimeNotifier notifier) =>
{
    var actor = JwtTokenService.ExtractActor(ctx.User);
    var payment = await paymentService.RecordFullPaymentAsync(req.InvoiceId, note: req.Note, paymentMethod: req.PaymentMethod);
    var methodLabel = req.PaymentMethod switch
    {
        PaymentMethod.BankTransfer => "Chuyển khoản VietQR",
        PaymentMethod.EWallet => "Ví điện tử",
        _ => "Tiền mặt"
    };
    var summary = $"Thu đủ {CurrencyFormatter.FormatVnd(payment.AmountVnd)} phiếu {payment.InvoiceNumber} ({methodLabel}).";
    await auditService.LogAsync(actor.Username, actor.FullName, actor.RoleLabel, "Payment.Collect", "Payment", payment.InvoiceNumber, summary);
    await notifier.NotifyChangedAsync("payments", summary, actor.Username);
    return Results.Ok(payment);
});

api.MapGet("/reports/period", [Authorize(Policy = "ReportAccess")] (
    int year,
    int month,
    PeriodReportFilter? filter,
    ReportService reportService) =>
    reportService.GetPeriodReportAsync(year, month, filter ?? PeriodReportFilter.All));

api.MapPost("/ai/ocr-meter", [Authorize(Policy = "MeterOps")] (
    MeterOcrRequest req,
    MeterOcrService ocrService) =>
    ocrService.AnalyzeMeterImageAsync(req));

var v1 = api.MapGroup("/v1");

v1.MapPost("/auth/login", [AllowAnonymous] async (
    LoginApiRequest req,
    AuthService authService,
    AuditService auditService,
    JwtTokenService jwtService) =>
{
    try
    {
        var (user, refreshToken, refreshExpiresUtc) = await authService.AuthenticateWithRefreshAsync(req.Username, req.Password);
        var (token, expiresAtUtc) = jwtService.GenerateToken(user, refreshToken, user.CustomerId);

        await auditService.LogAsync(
            user.Username,
            user.FullName,
            JwtTokenService.FormatRoleLabel(user.Role),
            "Auth.Login",
            "AppUser",
            user.Username,
            $"Đăng nhập API v1 với vai trò {JwtTokenService.FormatRoleLabel(user.Role)}.");

        return Results.Ok(new
        {
            user,
            token,
            expiresAtUtc,
            refreshToken,
            refreshExpiresAtUtc = refreshExpiresUtc
        });
    }
    catch (DomainValidationException ex) when (ex.FieldName is "Password" or "AccountLocked")
    {
        try
        {
            var action = ex.FieldName == "AccountLocked" ? "Auth.AccountLocked" : "Auth.LoginFailed";
            await auditService.LogAsync(
                req.Username ?? string.Empty,
                req.Username ?? string.Empty,
                "Unknown",
                action,
                "AppUser",
                req.Username ?? string.Empty,
                ex.Message);
        }
        catch
        {
            // Không để lỗi audit che lấp lỗi xác thực.
        }

        throw;
    }
});

v1.MapPost("/auth/refresh", [AllowAnonymous] async (
    RefreshTokenApiRequest req,
    AuthService authService,
    JwtTokenService jwtService) =>
{
    var (user, refreshToken, refreshExpiresUtc) = await authService.RefreshTokenAsync(req.RefreshToken);
    var (token, expiresAtUtc) = jwtService.GenerateToken(user, refreshToken, user.CustomerId);
    return Results.Ok(new
    {
        user,
        token,
        expiresAtUtc,
        refreshToken,
        refreshExpiresAtUtc = refreshExpiresUtc
    });
});

v1.MapGet("/catalog", [Authorize(Policy = "InternalStaff")] (ContractService contractService) =>
    contractService.GetCatalogAsync());

v1.MapGet("/customers", [Authorize(Policy = "InternalStaff")] (
    string? searchText,
    bool? activeOnly,
    CustomerMeterService customerService) =>
    customerService.SearchAsync(searchText, activeOnly ?? false));

v1.MapPost("/customers", [Authorize(Policy = "BusinessOrDirector")] async (
    SaveCustomerMeterRequest req,
    HttpContext ctx,
    CustomerMeterService customerService,
    AuditService auditService,
    IBranchRealtimeNotifier notifier) =>
{
    var actor = JwtTokenService.ExtractActor(ctx.User);
    var saved = await customerService.SaveAsync(req);
    var accountSuffix = !string.IsNullOrWhiteSpace(req.AccountUsername) && !string.IsNullOrWhiteSpace(saved.LinkedUsername)
        ? $" – Tài khoản KH: {saved.LinkedUsername}"
        : string.Empty;
    var summary = $"{(req.CustomerId.HasValue ? "Cập nhật" : "Tạo mới")} hộ {saved.CustomerCode} ({saved.FullName}) – Công tơ {saved.MeterSerialNumber}{accountSuffix}.";
    var safeReq = req with { AccountPassword = string.IsNullOrEmpty(req.AccountPassword) ? null : "***" };
    await auditService.LogWithDiffAsync(actor.Username, actor.FullName, actor.RoleLabel, "Customer.Save", "Customer", saved.CustomerCode, summary, JsonSerializer.Serialize(safeReq), JsonSerializer.Serialize(saved));
    await notifier.NotifyChangedAsync("customers", summary, actor.Username);
    return Results.Ok(saved);
});

v1.MapGet("/contracts", [Authorize(Policy = "InternalStaff")] (
    string? searchText,
    ContractService contractService) =>
    contractService.GetContractsAsync(searchText));

v1.MapPost("/contracts", [Authorize(Policy = "BusinessOrDirector")] async (
    SaveContractRequest req,
    HttpContext ctx,
    ContractService contractService,
    AuditService auditService,
    IBranchRealtimeNotifier notifier) =>
{
    var actor = JwtTokenService.ExtractActor(ctx.User);
    var saved = await contractService.SaveContractAsync(req);
    var summary = $"{(req.Id.HasValue ? "Cập nhật" : "Tạo mới")} hợp đồng {saved.ContractNumber} cho KH {saved.CustomerCode} ({saved.HouseholdCount} hộ).";
    await auditService.LogWithDiffAsync(actor.Username, actor.FullName, actor.RoleLabel, "Contract.Save", "ElectricityContract", saved.ContractNumber, summary, JsonSerializer.Serialize(req), JsonSerializer.Serialize(saved));
    await notifier.NotifyChangedAsync("contracts", summary, actor.Username);
    return Results.Ok(saved);
});

static int? ResolveCustomerIsolationId(HttpContext ctx, int requestedCustomerId, out IResult? forbiddenResult)
{
    forbiddenResult = null;
    if (!ctx.User.IsInRole(nameof(UserRole.Customer)))
    {
        return null;
    }

    var ownCustomerId = JwtTokenService.ExtractCustomerId(ctx.User);
    if (!ownCustomerId.HasValue || ownCustomerId.Value != requestedCustomerId)
    {
        forbiddenResult = Results.Json(
            new { error = "Tài khoản khách hàng chỉ được xem và tải hợp đồng thuộc hộ mua điện của mình." },
            statusCode: StatusCodes.Status403Forbidden);
    }

    return ownCustomerId;
}

static string BuildSafeContractFileStem(ContractDocumentData doc)
{
    var raw = $"HopDong-{doc.ContractNumber}-{doc.CustomerCode}";
    var invalid = Path.GetInvalidFileNameChars();
    var cleaned = new string(raw.Select(ch => invalid.Contains(ch) || ch == '/' || ch == '\\' ? '-' : ch).ToArray());
    return cleaned;
}

v1.MapGet("/contracts/{customerId:int}/document", [Authorize] async (
    int customerId,
    int? contractId,
    HttpContext ctx,
    ContractService contractService) =>
{
    var onlyCustomerId = ResolveCustomerIsolationId(ctx, customerId, out var forbidden);
    if (forbidden is not null) return forbidden;

    var bundle = await contractService.GetContractDocumentAsync(customerId, contractId, onlyCustomerId);
    return Results.Ok(bundle);
});

v1.MapGet("/contracts/{customerId:int}/docx", [Authorize] async (
    int customerId,
    int? contractId,
    HttpContext ctx,
    ContractService contractService) =>
{
    var onlyCustomerId = ResolveCustomerIsolationId(ctx, customerId, out var forbidden);
    if (forbidden is not null) return forbidden;

    var bundle = await contractService.GetContractDocumentAsync(customerId, contractId, onlyCustomerId);
    var bytes = ContractDocumentGenerator.GenerateDocxBytes(bundle.Document);
    var fileName = $"{BuildSafeContractFileStem(bundle.Document)}.docx";
    return Results.File(
        bytes,
        "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
        fileName);
});

v1.MapGet("/contracts/{customerId:int}/doc", [Authorize] async (
    int customerId,
    int? contractId,
    HttpContext ctx,
    ContractService contractService) =>
{
    var onlyCustomerId = ResolveCustomerIsolationId(ctx, customerId, out var forbidden);
    if (forbidden is not null) return forbidden;

    var bundle = await contractService.GetContractDocumentAsync(customerId, contractId, onlyCustomerId);
    var docHtml = ContractDocumentGenerator.GenerateWordDocHtml(bundle.Document);
    var bytes = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true).GetBytes(docHtml);
    var fileName = $"{BuildSafeContractFileStem(bundle.Document)}.doc";
    return Results.File(bytes, "application/msword", fileName);
});

v1.MapGet("/contracts/{customerId:int}/electronic-html", [Authorize] async (
    int customerId,
    int? contractId,
    HttpContext ctx,
    ContractService contractService) =>
{
    var onlyCustomerId = ResolveCustomerIsolationId(ctx, customerId, out var forbidden);
    if (forbidden is not null) return forbidden;

    var bundle = await contractService.GetContractDocumentAsync(customerId, contractId, onlyCustomerId);
    return Results.Content(bundle.ElectronicHtml, "text/html; charset=utf-8");
});

v1.MapGet("/contracts/{customerId:int}/electronic-xml", [Authorize] async (
    int customerId,
    int? contractId,
    HttpContext ctx,
    ContractService contractService) =>
{
    var onlyCustomerId = ResolveCustomerIsolationId(ctx, customerId, out var forbidden);
    if (forbidden is not null) return forbidden;

    var bundle = await contractService.GetContractDocumentAsync(customerId, contractId, onlyCustomerId);
    var bytes = Encoding.UTF8.GetBytes(bundle.ElectronicXml);
    var fileName = $"{BuildSafeContractFileStem(bundle.Document)}-DienTu.xml";
    return Results.File(bytes, "application/xml; charset=utf-8", fileName);
});

v1.MapGet("/meters/expiring", [Authorize(Policy = "InternalStaff")] (
    int? withinDays,
    ContractService contractService) =>
    contractService.GetMetersExpiringCalibrationAsync(withinDays ?? 30));

v1.MapPost("/meters/replace", [Authorize(Policy = "MeterOrBusiness")] async (
    ReplaceMeterRequest req,
    HttpContext ctx,
    CustomerMeterService customerService,
    AuditService auditService,
    IBranchRealtimeNotifier notifier) =>
{
    var actor = JwtTokenService.ExtractActor(ctx.User);
    var replaced = await customerService.ReplaceMeterAsync(req);
    var summary = $"Đổi công tơ cho {replaced.CustomerCode} kỳ {PeriodHelper.FormatPeriod(replaced.PeriodYear, replaced.PeriodMonth)}: {replaced.OldMeterSerial} -> {replaced.NewMeterSerial}.";
    await auditService.LogWithDiffAsync(actor.Username, actor.FullName, actor.RoleLabel, "Meter.Replace", "MeterReplacement", $"{replaced.CustomerCode}:{replaced.NewMeterSerial}", summary, JsonSerializer.Serialize(req), JsonSerializer.Serialize(replaced));
    await notifier.NotifyChangedAsync("meters", summary, actor.Username);
    return Results.Ok(replaced);
});

v1.MapPost("/readings/advanced", [Authorize(Policy = "MeterOps")] async (
    SaveAdvancedReadingRequest req,
    HttpContext ctx,
    InspectionService inspectionService,
    AuditService auditService,
    IBranchRealtimeNotifier notifier) =>
{
    var actor = JwtTokenService.ExtractActor(ctx.User);
    var saved = await inspectionService.SaveAdvancedReadingAsync(req);
    var summary = $"Ghi chỉ số nâng cao công tơ ID={req.MeterId} kỳ {PeriodHelper.FormatPeriod(req.Year, req.Month)}: {saved.OldIndex} -> {saved.NewIndex} ({saved.ConsumptionKwh} kWh).";
    await auditService.LogAsync(actor.Username, actor.FullName, actor.RoleLabel, "Reading.SaveAdvanced", "MeterReading", $"{req.MeterId}:{PeriodHelper.FormatPeriod(req.Year, req.Month)}", summary);
    await notifier.NotifyChangedAsync("readings", summary, actor.Username);
    return Results.Ok(new
    {
        readingId = saved.Id,
        meterId = saved.MeterId,
        oldIndex = saved.OldIndex,
        newIndex = saved.NewIndex,
        consumptionKwh = saved.ConsumptionKwh,
        approvalStatus = saved.ApprovalStatus,
        anomalyReason = saved.AnomalyReason,
        deviationPercent = saved.DeviationPercent,
        status = saved.Status,
        rowVersion = saved.RowVersion.Length > 0 ? Convert.ToBase64String(saved.RowVersion) : null
    });
});

v1.MapPost("/readings/sync-amr", [Authorize(Policy = "MeterOrBusiness")] async (
    SyncAmrApiRequest req,
    HttpContext ctx,
    InspectionService inspectionService,
    AuditService auditService,
    IBranchRealtimeNotifier notifier) =>
{
    var actor = JwtTokenService.ExtractActor(ctx.User);
    var res = await inspectionService.SyncAmrReadingsAsync(req.Year, req.Month, req.ReadingRouteId);
    var summary = $"Đồng bộ AMR kỳ {PeriodHelper.FormatPeriod(req.Year, req.Month)}: lưu {res.SavedCount}, bất thường {res.AnomalyCount}, bỏ qua {res.SkippedCount}.";
    await auditService.LogAsync(actor.Username, actor.FullName, actor.RoleLabel, "Reading.SyncAmr", "BillingPeriod", PeriodHelper.FormatPeriod(req.Year, req.Month), summary);
    await notifier.NotifyChangedAsync("readings", summary, actor.Username);
    return Results.Ok(res);
});

v1.MapPost("/readings/batch", [Authorize(Policy = "MeterOps")] async (
    BatchReadingSyncRequest req,
    HttpContext ctx,
    InspectionService inspectionService,
    AuditService auditService,
    IBranchRealtimeNotifier notifier) =>
{
    var actor = JwtTokenService.ExtractActor(ctx.User);
    var res = await inspectionService.SyncOfflineBatchAsync(req);
    var summary = $"Đồng bộ batch offline kỳ {PeriodHelper.FormatPeriod(req.Year, req.Month)}: lưu {res.SavedCount}, bất thường {res.AnomalyCount}, bỏ qua {res.SkippedCount}.";
    await auditService.LogAsync(actor.Username, actor.FullName, actor.RoleLabel, "Reading.BatchSync", "BillingPeriod", PeriodHelper.FormatPeriod(req.Year, req.Month), summary);
    await notifier.NotifyChangedAsync("readings", summary, actor.Username);
    return Results.Ok(res);
});

v1.MapGet("/readings/anomalies", [Authorize(Policy = "InternalStaff")] (
    int year,
    int month,
    InspectionService inspectionService) =>
    inspectionService.GetAnomaliesAsync(year, month));

v1.MapPost("/readings/inspections", [Authorize(Policy = "MeterOrBusiness")] async (
    CreateInspectionTicketRequest req,
    HttpContext ctx,
    InspectionService inspectionService,
    AuditService auditService,
    IBranchRealtimeNotifier notifier) =>
{
    var actor = JwtTokenService.ExtractActor(ctx.User);
    var ticket = await inspectionService.CreateInspectionTicketAsync(req);
    var summary = $"Tạo phiếu kiểm tra hiện trường {ticket.TicketCode} cho chỉ số ID={req.MeterReadingId}.";
    await auditService.LogAsync(actor.Username, actor.FullName, actor.RoleLabel, "Inspection.Create", "InspectionTicket", ticket.TicketCode, summary);
    await notifier.NotifyChangedAsync("inspections", summary, actor.Username);
    return Results.Ok(ticket);
});

v1.MapPost("/readings/{id:int}/approve", [Authorize(Policy = "BusinessOrDirector")] async (
    int id,
    HttpContext ctx,
    InspectionService inspectionService,
    AuditService auditService,
    IBranchRealtimeNotifier notifier) =>
{
    var actor = JwtTokenService.ExtractActor(ctx.User);
    ApproveReadingApiRequest? body = null;
    if (ctx.Request.ContentLength > 0)
    {
        body = await ctx.Request.ReadFromJsonAsync<ApproveReadingApiRequest>();
    }

    var approved = await inspectionService.ApproveReadingAsync(new ApproveReadingRequest(
        ReadingId: id,
        ApprovedBy: actor.Username,
        ConfirmedNewIndex: body?.ConfirmedNewIndex,
        FieldFindings: body?.FieldFindings,
        EvidencePhotoUrl: body?.EvidencePhotoUrl,
        IsRollover: body?.IsRollover));

    var summary = $"Phê duyệt chỉ số bất thường ID={id} ({approved.ConsumptionKwh} kWh).";
    await auditService.LogAsync(actor.Username, actor.FullName, actor.RoleLabel, "Reading.Approve", "MeterReading", id.ToString(), summary);
    await notifier.NotifyChangedAsync("readings", summary, actor.Username);
    return Results.Ok(new
    {
        readingId = approved.Id,
        newIndex = approved.NewIndex,
        consumptionKwh = approved.ConsumptionKwh,
        approvalStatus = approved.ApprovalStatus
    });
});

v1.MapGet("/tariffs/versions", [Authorize(Policy = "InternalStaff")] (TariffService tariffService) =>
    tariffService.GetAllAsync());

v1.MapPost("/tariffs/versions", [Authorize(Policy = "TariffManage")] async (
    SaveTariffApiRequest req,
    HttpContext ctx,
    TariffService tariffService,
    AuditService auditService,
    IBranchRealtimeNotifier notifier) =>
{
    var actor = JwtTokenService.ExtractActor(ctx.User);
    var effectiveFrom = req.EffectiveFrom ?? new DateOnly(req.EffectiveYear ?? DateTime.Today.Year, req.EffectiveMonth ?? 1, 1);
    var saved = await tariffService.SaveAsync(new SaveTariffVersionRequest(
        Id: req.Id,
        EffectiveFrom: effectiveFrom,
        SourceLabel: req.SourceLabel,
        VatBasisPoints: req.VatBasisPoints,
        Tiers: req.Tiers,
        CustomerType: req.CustomerType,
        RowVersion: req.RowVersion));

    var summary = $"Lưu biểu giá {saved.SourceLabel} hiệu lực {saved.EffectiveFrom:dd/MM/yyyy} (VAT {(saved.VatBasisPoints / 100m):0.##}%).";
    await auditService.LogWithDiffAsync(actor.Username, actor.FullName, actor.RoleLabel, "Tariff.Save", "TariffVersion", saved.Id.ToString(), summary, JsonSerializer.Serialize(req), JsonSerializer.Serialize(saved));
    await notifier.NotifyChangedAsync("tariffs", summary, actor.Username);
    return Results.Ok(saved);
});

v1.MapPost("/billing/run-draft", [Authorize(Policy = "BillingOps")] async (
    RunDraftBillingRequest req,
    HttpContext ctx,
    EInvoiceService eInvoiceService,
    AuditService auditService,
    IBranchRealtimeNotifier notifier) =>
{
    var actor = JwtTokenService.ExtractActor(ctx.User);
    var res = await eInvoiceService.RunDraftBillingAsync(req);
    var summary = $"Tính hóa đơn nháp kỳ {PeriodHelper.FormatPeriod(req.Year, req.Month)}: tạo {res.CreatedCount}, bỏ qua {res.SkippedCount}.";
    await auditService.LogAsync(actor.Username, actor.FullName, actor.RoleLabel, "Billing.RunDraft", "BillingPeriod", PeriodHelper.FormatPeriod(req.Year, req.Month), summary);
    await notifier.NotifyChangedAsync("invoices", summary, actor.Username);
    return Results.Ok(res);
});

v1.MapPost("/billing/publish", [Authorize(Policy = "BillingOps")] async (
    PublishEInvoicesRequest req,
    HttpContext ctx,
    EInvoiceService eInvoiceService,
    AuditService auditService,
    IBranchRealtimeNotifier notifier) =>
{
    var actor = JwtTokenService.ExtractActor(ctx.User);
    var res = await eInvoiceService.PublishEInvoicesAsync(req);
    var summary = $"Phát hành CQT kỳ {PeriodHelper.FormatPeriod(req.Year, req.Month)}: thành công {res.PublishedCount}, chờ mã CQT {res.PendingTaxCodeCount}.";
    await auditService.LogAsync(actor.Username, actor.FullName, actor.RoleLabel, "Billing.Publish", "BillingPeriod", PeriodHelper.FormatPeriod(req.Year, req.Month), summary);
    await notifier.NotifyChangedAsync("invoices", summary, actor.Username);
    return Results.Ok(res);
});

v1.MapPost("/billing/retry-tax", [Authorize(Policy = "BillingOps")] async (
    RetryTaxApiRequest req,
    HttpContext ctx,
    EInvoiceService eInvoiceService,
    AuditService auditService,
    IBranchRealtimeNotifier notifier) =>
{
    var actor = JwtTokenService.ExtractActor(ctx.User);
    var res = await eInvoiceService.RetryPendingTaxCodesAsync(req.Year, req.Month);
    var summary = $"Retry cấp mã CQT kỳ {PeriodHelper.FormatPeriod(req.Year, req.Month)}: thành công {res.PublishedCount}.";
    await auditService.LogAsync(actor.Username, actor.FullName, actor.RoleLabel, "Billing.RetryTax", "BillingPeriod", PeriodHelper.FormatPeriod(req.Year, req.Month), summary);
    await notifier.NotifyChangedAsync("invoices", summary, actor.Username);
    return Results.Ok(res);
});

v1.MapGet("/invoices/{id:int}/pdf", [Authorize] async (
    HttpContext ctx, InvoiceService invoices,
    int id,
    EInvoiceService eInvoiceService) =>
{
    var detail = await invoices.GetDetailAsync(id, JwtTokenService.ExtractCustomerId(ctx.User));
    if (detail is null || detail.InvoiceStatus is not (InvoiceStatus.Unpaid or InvoiceStatus.Paid or InvoiceStatus.Overdue))
        return Results.NotFound();
    var html = await eInvoiceService.RenderInvoiceHtmlAsync(id);
    return Results.Content(html, "text/html; charset=utf-8");
});

v1.MapGet("/invoices/{id:int}/xml", [Authorize] async (
    HttpContext ctx, InvoiceService invoices,
    int id,
    EInvoiceService eInvoiceService) =>
{
    var detail = await invoices.GetDetailAsync(id, JwtTokenService.ExtractCustomerId(ctx.User));
    if (detail is null || detail.InvoiceStatus is not (InvoiceStatus.Unpaid or InvoiceStatus.Paid or InvoiceStatus.Overdue))
        return Results.NotFound();
    var xml = await eInvoiceService.GetInvoiceXmlAsync(id);
    return Results.Content(xml, "application/xml; charset=utf-8");
});

v1.MapPost("/invoices/{id:int}/adjust", [Authorize(Policy = "BillingOps")] async (
    int id,
    AdjustInvoiceApiRequest req,
    HttpContext ctx,
    EInvoiceService eInvoiceService,
    AuditService auditService,
    IBranchRealtimeNotifier notifier) =>
{
    var actor = JwtTokenService.ExtractActor(ctx.User);
    var adjusted = await eInvoiceService.CreateAdjustmentInvoiceAsync(new CreateAdjustmentInvoiceRequest(
        OriginalInvoiceId: id,
        Kind: req.Kind,
        SurchargeVnd: req.SurchargeVnd,
        RefundVnd: req.RefundVnd,
        Reason: req.Reason));
    var summary = $"Lập hóa đơn điều chỉnh/thay thế {adjusted.InvoiceNumber} cho hóa đơn gốc ID={id}.";
    await auditService.LogWithDiffAsync(actor.Username, actor.FullName, actor.RoleLabel, "Invoice.Adjust", "Invoice", adjusted.InvoiceNumber, summary, JsonSerializer.Serialize(req), JsonSerializer.Serialize(adjusted));
    await notifier.NotifyChangedAsync("invoices", summary, actor.Username);
    return Results.Ok(adjusted);
});

v1.MapPost("/payments/create-qr", [Authorize] async (
    CreateQrApiRequest req,
    HttpContext ctx,
    VietQrPaymentService vietQrPaymentService) =>
{
    var actor = JwtTokenService.ExtractActor(ctx.User);
    int? onlyCustomerId = null;
    if (actor.Role == UserRole.Customer)
    {
        onlyCustomerId = JwtTokenService.ExtractCustomerId(ctx.User)
            ?? throw new DomainValidationException("Tài khoản khách hàng chưa được gắn với hộ mua điện hợp lệ.", "CustomerId");
    }

    return Results.Ok(await vietQrPaymentService.CreateDynamicQrAsync(req.InvoiceId, onlyCustomerId));
});

v1.MapPost("/payments/verify-sepay", [Authorize] async (
    VerifySePayApiRequest req,
    HttpContext ctx,
    SePayVerificationService sePayService,
    AuditService auditService,
    IBranchRealtimeNotifier notifier) =>
{
    var actor = JwtTokenService.ExtractActor(ctx.User);
    int? onlyCustomerId = null;
    if (actor.Role == UserRole.Customer)
    {
        onlyCustomerId = JwtTokenService.ExtractCustomerId(ctx.User)
            ?? throw new DomainValidationException("Tài khoản khách hàng chưa được gắn với hộ mua điện hợp lệ.", "CustomerId");
    }

    var res = await sePayService.VerifyInvoicePaymentAsync(req.InvoiceId, onlyCustomerId);
    if (res.Paid && !res.AlreadyPaid)
    {
        var summary = $"Xác thực tự động SePay gạch nợ hóa đơn {res.InvoiceNumber} ({res.BankReferenceCode}).";
        await auditService.LogAsync(actor.Username, actor.FullName, actor.RoleLabel, "Payment.SePayAuto", "Invoice", res.InvoiceNumber, summary);
        await notifier.NotifyChangedAsync("payments", summary, actor.Username);
    }

    return Results.Ok(onlyCustomerId.HasValue ? res with { MatchedContent = null, CheckedTransactionCount = 0 } : res);
});

v1.MapPost("/payments/sepay-webhook", [AllowAnonymous] async (
    SePayWebhookPayload payload,
    HttpContext ctx,
    IConfiguration configuration,
    SePayVerificationService sePayService,
    AuditService auditService,
    IBranchRealtimeNotifier notifier) =>
{
    var authHeader = ctx.Request.Headers.Authorization.FirstOrDefault();
    var configKey = configuration["SePay:WebhookApiKey"];
    var (statusCode, success, res) = await sePayService.ProcessSePayWebhookAsync(payload, authHeader, configKey);
    if (!success && statusCode >= 400)
    {
        return Results.Json(new { success = false, message = res.Message }, statusCode: statusCode);
    }

    if (res.Paid && !res.AlreadyPaid)
    {
        var summary = $"SePay Webhook tự động gạch nợ hóa đơn {res.InvoiceNumber} ({res.BankReferenceCode}).";
        await auditService.LogAsync("sepay-webhook", "SePay Webhook", "System", "Payment.SePayWebhook", "Invoice", res.InvoiceNumber, summary);
        await notifier.NotifyChangedAsync("payments", summary, "sepay-webhook");
    }

    return Results.Ok(new
    {
        success,
        status = res.Status,
        message = res.Message,
        invoiceId = res.InvoiceId,
        paymentId = res.PaymentId
    });
});

v1.MapGet("/sepay/settings", [Authorize(Policy = "AdminOnly")] () =>
    Results.Ok(SePayConfig.LoadView()));

v1.MapPost("/sepay/settings", [Authorize(Policy = "AdminOnly")] async (
    SaveSePaySettingsRequest req,
    HttpContext ctx,
    AuditService auditService) =>
{
    var actor = JwtTokenService.ExtractActor(ctx.User);
    var saved = SePayConfig.SaveSettings(req);
    await auditService.LogAsync(
        actor.Username,
        actor.FullName,
        actor.RoleLabel,
        "SePay.UpdateConfig",
        "SePayConfig",
        saved.AccountNumber,
        $"Cập nhật cấu hình SePay cho {saved.BankName} - {saved.AccountNumber} ({saved.AccountHolderName}).");
    return Results.Ok(saved);
});

v1.MapPost("/sepay/test", [Authorize(Policy = "AdminOnly")] async (
    TestSePayApiRequest? req,
    SePayVerificationService sePayService) =>
    Results.Ok(await sePayService.TestConnectionAsync(req?.ApiToken)));

v1.MapPost("/payments/webhook", [AllowAnonymous] async (
    BankWebhookRequest req,
    HttpContext ctx,
    IConfiguration configuration,
    VietQrPaymentService vietQrPaymentService,
    AuditService auditService,
    IBranchRealtimeNotifier notifier) =>
{
    var signature = ctx.Request.Headers["X-Signature"].FirstOrDefault()
        ?? ctx.Request.Headers["X-Webhook-Signature"].FirstOrDefault();
    var secret = configuration["Payment:WebhookSecret"];
    var res = await vietQrPaymentService.ProcessBankWebhookAsync(req, signature, secret);
    if (res.StatusCode == StatusCodes.Status200OK)
    {
        var summary = $"Webhook VietQR gạch nợ hóa đơn ID={req.InvoiceId} số tiền {CurrencyFormatter.FormatVnd(req.AmountVnd)} ({req.BankReferenceCode}).";
        await auditService.LogAsync("webhook", "VietQR Sandbox", "System", "Payment.Webhook", "Invoice", req.InvoiceId.ToString(), summary);
        await notifier.NotifyChangedAsync("payments", summary, "webhook");
    }

    return Results.Json(res, statusCode: res.StatusCode);
});

v1.MapPost("/payments/counter", [Authorize(Policy = "CashierOps")] async (
    RecordPaymentApiRequest req,
    HttpContext ctx,
    PaymentService paymentService,
    AuditService auditService,
    IBranchRealtimeNotifier notifier) =>
{
    var actor = JwtTokenService.ExtractActor(ctx.User);
    var payment = await paymentService.RecordFullPaymentAsync(req.InvoiceId, note: req.Note, paymentMethod: req.PaymentMethod);
    var summary = $"Thu tại quầy {CurrencyFormatter.FormatVnd(payment.AmountVnd)} phiếu {payment.InvoiceNumber}.";
    await auditService.LogAsync(actor.Username, actor.FullName, actor.RoleLabel, "Payment.Counter", "Payment", payment.InvoiceNumber, summary);
    await notifier.NotifyChangedAsync("payments", summary, actor.Username);
    return Results.Ok(payment);
});

v1.MapGet("/payments/{invoiceId:int}/receipt-html", [Authorize] async (
    int invoiceId,
    HttpContext ctx,
    InvoiceService invoiceService) =>
{
    var actor = JwtTokenService.ExtractActor(ctx.User);
    int? onlyCustomerId = null;
    if (actor.Role == UserRole.Customer)
    {
        onlyCustomerId = JwtTokenService.ExtractCustomerId(ctx.User)
            ?? throw new DomainValidationException("Tài khoản khách hàng chưa được gắn với hộ mua điện hợp lệ.", "CustomerId");
    }

    var detail = await invoiceService.GetDetailAsync(invoiceId, onlyCustomerId);
    if (detail is null)
    {
        return Results.NotFound(new { error = "Không tìm thấy hóa đơn." });
    }

    if (!detail.IsPaid || !detail.PaidAt.HasValue)
    {
        return Results.BadRequest(new { error = "Hóa đơn chưa được thanh toán nên chưa thể xuất giấy xác nhận thanh toán." });
    }

    var html = PaymentReceiptGenerator.GenerateReceiptHtml(detail.ToPaymentReceiptData());
    return Results.Content(html, "text/html; charset=utf-8");
});

v1.MapPost("/payments/reconcile", [Authorize(Policy = "CashierOps")] async (
    ReconcileStatementApiRequest req,
    HttpContext ctx,
    VietQrPaymentService vietQrPaymentService,
    AuditService auditService) =>
{
    var actor = JwtTokenService.ExtractActor(ctx.User);
    var result = await vietQrPaymentService.ReconcileBankStatementAsync(req.Rows);
    var summary = $"Đối soát sao kê ngân hàng: khớp {result.MatchedCount}, lệch {result.MismatchCount}, chưa khớp {result.UnmatchedCount}.";
    await auditService.LogAsync(actor.Username, actor.FullName, actor.RoleLabel, "Payment.Reconcile", "Payment", DateTime.UtcNow.ToString("yyyyMMdd"), summary);
    return Results.Ok(result);
});

v1.MapGet("/cutoffs", [Authorize(Policy = "InternalStaff")] (
    CutoffOrderStatus? status,
    DebtCutoffService debtCutoffService) =>
    debtCutoffService.GetCutoffOrdersAsync(status));

v1.MapPost("/cutoffs/scan-overdue", [Authorize(Policy = "CashierOrBilling")] async (
    HttpContext ctx,
    DebtCutoffService debtCutoffService,
    AuditService auditService,
    IBranchRealtimeNotifier notifier) =>
{
    var actor = JwtTokenService.ExtractActor(ctx.User);
    ScanOverdueApiRequest? body = null;
    if (ctx.Request.ContentLength > 0)
    {
        body = await ctx.Request.ReadFromJsonAsync<ScanOverdueApiRequest>();
    }

    var res = await debtCutoffService.ScanOverdueAndRemindAsync(body?.AsOfDate);
    var summary = $"Quét quá hạn: đánh dấu {res.MarkedOverdueCount}, nhắc lần 1: {res.Reminder1SentCount}, nhắc lần 2: {res.Reminder2SentCount}.";
    await auditService.LogAsync(actor.Username, actor.FullName, actor.RoleLabel, "Debt.ScanOverdue", "Invoice", DateTime.UtcNow.ToString("yyyyMMdd"), summary);
    await notifier.NotifyChangedAsync("cutoffs", summary, actor.Username);
    return Results.Ok(res);
});

v1.MapPost("/cutoffs/issue", [Authorize(Policy = "BillingOps")] async (
    IssueCutoffApiRequest req,
    HttpContext ctx,
    DebtCutoffService debtCutoffService,
    AuditService auditService,
    IBranchRealtimeNotifier notifier) =>
{
    var actor = JwtTokenService.ExtractActor(ctx.User);
    var order = await debtCutoffService.ProposeCutoffAsync(new ProposeCutoffRequest(req.InvoiceId, actor.Username, req.Note));
    var summary = $"Đề xuất lệnh cắt điện {order.OrderCode} cho KH {order.CustomerCode}.";
    await auditService.LogAsync(actor.Username, actor.FullName, actor.RoleLabel, "Cutoff.Propose", "CutoffOrder", order.OrderCode, summary);
    await notifier.NotifyChangedAsync("cutoffs", summary, actor.Username);
    return Results.Ok(order);
});

v1.MapPost("/cutoffs/{id:int}/approve", [Authorize(Policy = "DirectorOrAdmin")] async (
    int id,
    HttpContext ctx,
    DebtCutoffService debtCutoffService,
    AuditService auditService,
    IBranchRealtimeNotifier notifier) =>
{
    var actor = JwtTokenService.ExtractActor(ctx.User);
    var order = await debtCutoffService.ApproveCutoffAsync(id, actor.Username);
    var summary = $"Phê duyệt lệnh cắt điện {order.OrderCode}.";
    await auditService.LogAsync(actor.Username, actor.FullName, actor.RoleLabel, "Cutoff.Approve", "CutoffOrder", order.OrderCode, summary);
    await notifier.NotifyChangedAsync("cutoffs", summary, actor.Username);
    return Results.Ok(order);
});

v1.MapPost("/cutoffs/{id:int}/execute", [Authorize(Policy = "MeterOps")] async (
    int id,
    HttpContext ctx,
    DebtCutoffService debtCutoffService,
    AuditService auditService,
    IBranchRealtimeNotifier notifier) =>
{
    var actor = JwtTokenService.ExtractActor(ctx.User);
    ExecuteCutoffApiRequest? body = null;
    if (ctx.Request.ContentLength > 0)
    {
        body = await ctx.Request.ReadFromJsonAsync<ExecuteCutoffApiRequest>();
    }

    var res = await debtCutoffService.ExecuteCutoffAsync(new ExecuteCutoffRequest(id, actor.Username, body?.SealCode));
    var summary = $"Thực thi lệnh cắt điện ID={id}: {res.FinalStatus} ({res.Message}).";
    await auditService.LogAsync(actor.Username, actor.FullName, actor.RoleLabel, "Cutoff.Execute", "CutoffOrder", id.ToString(), summary);
    await notifier.NotifyChangedAsync("cutoffs", summary, actor.Username);
    return Results.Ok(res);
});

v1.MapPost("/cutoffs/{id:int}/reconnect", [Authorize(Policy = "MeterOps")] async (
    int id,
    HttpContext ctx,
    DebtCutoffService debtCutoffService,
    AuditService auditService,
    IBranchRealtimeNotifier notifier) =>
{
    var actor = JwtTokenService.ExtractActor(ctx.User);
    var order = await debtCutoffService.ExecuteReconnectAsync(id, actor.Username);
    var summary = $"Đóng điện trở lại theo lệnh {order.OrderCode}.";
    await auditService.LogAsync(actor.Username, actor.FullName, actor.RoleLabel, "Cutoff.Reconnect", "CutoffOrder", order.OrderCode, summary);
    await notifier.NotifyChangedAsync("cutoffs", summary, actor.Username);
    return Results.Ok(order);
});

v1.MapGet("/reports/dashboard", [Authorize(Policy = "ReportAccess")] (
    int year,
    int month,
    DashboardService dashboardService) =>
    dashboardService.GetOverviewAsync(year, month));

v1.MapGet("/reports/vat-aging", [Authorize(Policy = "ReportAccess")] (
    int year,
    int month,
    CustomerPortalService customerPortalService) =>
    customerPortalService.GetVatAndDebtAgingReportAsync(year, month));

v1.MapGet("/notifications", [Authorize(Policy = "InternalStaff")] (
    int? customerId,
    int? limit,
    CustomerPortalService customerPortalService) =>
    customerPortalService.GetNotificationsAsync(customerId, limit ?? 100));

v1.MapGet("/audit-logs", [Authorize(Policy = "AdminOnly")] (
    string? searchText,
    string? action,
    int? limit,
    AuditService auditService) =>
    auditService.QueryAsync(searchText, action, limit ?? 200));

v1.MapGet("/portal/overview", [Authorize] async (
    HttpContext ctx, string customerCode, CustomerPortalService customerPortalService) =>
{
    var overview = await customerPortalService.GetOverviewAsync(customerCode, onlyCustomerId: JwtTokenService.ExtractCustomerId(ctx.User));
    return overview == null ? Results.NotFound(new { error = "Không tìm thấy khách hàng." }) : Results.Ok(overview);
});

v1.MapGet("/portal/estimate", [AllowAnonymous] (
    int kwh,
    int? householdCount,
    CustomerPortalService customerPortalService) =>
    customerPortalService.EstimateBillAsync(kwh, householdCount ?? 1));

v1.MapGet("/portal/requests", [Authorize(Policy = "BusinessOrDirector")] (
    CustomerRequestStatus? status,
    CustomerPortalService customerPortalService) =>
    customerPortalService.GetRequestsAsync(status));

v1.MapPost("/portal/requests", [AllowAnonymous] async (
    HttpContext ctx, DynamicAppDbContextFactory dbFactory,
    SubmitCustomerRequestDto req,
    CustomerPortalService customerPortalService,
    IBranchRealtimeNotifier notifier) =>
{
    if (!string.IsNullOrWhiteSpace(req.CustomerCode))
    {
        if (ctx.User.Identity?.IsAuthenticated != true) return Results.Unauthorized();
        var owner = JwtTokenService.ExtractCustomerId(ctx.User);
        await using var db = dbFactory.CreateDbContext();
        if (owner.HasValue && !await db.Customers.AnyAsync(c => c.Id == owner && c.Code == req.CustomerCode.Trim()))
            return Results.Forbid();
    }
    var created = await customerPortalService.SubmitRequestAsync(req);
    await notifier.NotifyChangedAsync("requests", $"Tiếp nhận yêu cầu khách hàng {created.RequestCode}.", "portal");
    return Results.Ok(created);
});

v1.MapPost("/portal/requests/{id:int}/resolve", [Authorize(Policy = "BusinessOrDirector")] async (
    int id,
    ResolveCustomerRequestApi req,
    HttpContext ctx,
    CustomerPortalService customerPortalService,
    AuditService auditService,
    IBranchRealtimeNotifier notifier) =>
{
    var actor = JwtTokenService.ExtractActor(ctx.User);
    var resolved = await customerPortalService.ResolveRequestAsync(id, req.ResponseNote);
    await auditService.LogAsync(actor.Username, actor.FullName, actor.RoleLabel, "PortalRequest.Resolve", "CustomerRequest", resolved.RequestCode, $"Xử lý yêu cầu {resolved.RequestCode}.");
    await notifier.NotifyChangedAsync("requests", $"Đã xử lý yêu cầu {resolved.RequestCode}.", actor.Username);
    return Results.Ok(resolved);
});

v1.MapPost("/portal/create-qr", [Authorize] async (
    CreateQrApiRequest req, HttpContext ctx, VietQrPaymentService service) =>
    Results.Ok(await service.CreateDynamicQrAsync(req.InvoiceId, JwtTokenService.ExtractCustomerId(ctx.User))));

// Giữ phản hồi rõ ràng cho máy trạm cũ, không tạo giao dịch giả.
v1.MapPost("/portal/simulate-vietqr-pay", [Authorize] () => Results.StatusCode(StatusCodes.Status410Gone));

app.MapHub<BranchHub>("/hubs/branch");

app.Run();

public sealed record LoginApiRequest(string Username, string Password);
public sealed record RefreshTokenApiRequest(string RefreshToken);
public sealed record SetActiveApiRequest(bool IsActive);
public sealed record SaveDraftReadingApiRequest(int MeterId, int Year, int Month, int NewIndex, string? ExpectedRowVersion = null);
public sealed record ImportReadingsApiRequest(int Year, int Month, IReadOnlyList<ReadingImportRowInput> Rows);
public sealed record SyncAmrApiRequest(int Year, int Month, int? ReadingRouteId = null);
public sealed record ApproveReadingApiRequest(int? ConfirmedNewIndex = null, string? FieldFindings = null, string? EvidencePhotoUrl = null, bool? IsRollover = null);
public sealed record SaveTariffApiRequest(
    int? Id,
    int? EffectiveYear,
    int? EffectiveMonth,
    DateOnly? EffectiveFrom,
    string SourceLabel,
    int VatBasisPoints,
    IReadOnlyList<TariffTierSpec> Tiers,
    CustomerType CustomerType = CustomerType.Household,
    string? RowVersion = null);
public sealed record IssueInvoiceApiRequest(int ReadingId);
public sealed record IssueAllInvoicesApiRequest(int Year, int Month);
public sealed record RetryTaxApiRequest(int Year, int Month);
public sealed record AdjustInvoiceApiRequest(InvoiceKind Kind, long SurchargeVnd, long RefundVnd, string Reason);
public sealed record CreateQrApiRequest(int InvoiceId);
public sealed record VerifySePayApiRequest(int InvoiceId);
public sealed record TestSePayApiRequest(string? ApiToken = null);
public sealed record ReconcileStatementApiRequest(IReadOnlyList<BankStatementRow> Rows);
public sealed record ScanOverdueApiRequest(DateOnly? AsOfDate = null);
public sealed record IssueCutoffApiRequest(int InvoiceId, string? Note = null);
public sealed record ExecuteCutoffApiRequest(string? SealCode = null);
public sealed record ResolveCustomerRequestApi(string ResponseNote);
public sealed record RecordPaymentApiRequest(int InvoiceId, string? Note = null, PaymentMethod PaymentMethod = PaymentMethod.Cash);

public partial class Program;
