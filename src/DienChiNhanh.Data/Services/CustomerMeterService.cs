using DienChiNhanh.Core.Billing;
using DienChiNhanh.Core.Entities;
using DienChiNhanh.Core.Security;
using DienChiNhanh.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace DienChiNhanh.Data.Services;

/// <summary>
/// Use case quản lý hộ khách hàng, công tơ và nghiệp vụ đổi công tơ giữa kỳ.
/// </summary>
public sealed class CustomerMeterService
{
    private readonly IDbContextFactory<AppDbContext> _contextFactory;

    public CustomerMeterService(IDbContextFactory<AppDbContext> contextFactory)
    {
        _contextFactory = contextFactory;
    }

    public async Task<IReadOnlyList<CustomerMeterDto>> SearchAsync(
        string? searchText = null,
        bool activeOnly = false,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken);

        var query = db.Meters
            .AsNoTracking()
            .Include(m => m.Customer)
            .Include(m => m.Contract)
            .Include(m => m.Readings)
            .AsQueryable();

        if (activeOnly)
        {
            query = query.Where(m => m.IsActive && m.Customer.IsActive);
        }

        if (!string.IsNullOrWhiteSpace(searchText))
        {
            var term = searchText.Trim().ToLowerInvariant();
            query = query.Where(m =>
                m.SerialNumber.ToLower().Contains(term) ||
                m.Customer.Code.ToLower().Contains(term) ||
                m.Customer.FullName.ToLower().Contains(term));
        }

        var meters = await query
            .OrderBy(m => m.Customer.Code)
            .ThenByDescending(m => m.IsActive)
            .ThenBy(m => m.SerialNumber)
            .ToListAsync(cancellationToken);

        var customerIds = meters.Select(m => m.CustomerId).Distinct().ToList();
        var linkedUsers = customerIds.Count == 0
            ? new Dictionary<int, string>()
            : (await db.AppUsers
                .AsNoTracking()
                .Where(u => u.Role == UserRole.Customer &&
                            u.CustomerId.HasValue &&
                            customerIds.Contains(u.CustomerId.Value))
                .Select(u => new { CustomerId = u.CustomerId!.Value, u.Username })
                .ToListAsync(cancellationToken))
                .GroupBy(u => u.CustomerId)
                .ToDictionary(g => g.Key, g => g.First().Username);

        var contractsByCustomer = customerIds.Count == 0
            ? new Dictionary<int, (int Id, string ContractNumber, int HouseholdCount)>()
            : (await db.ElectricityContracts
                .AsNoTracking()
                .Where(c => customerIds.Contains(c.CustomerId))
                .OrderByDescending(c => c.Status == ContractStatus.Active)
                .ThenByDescending(c => c.Id)
                .Select(c => new { c.CustomerId, c.Id, c.ContractNumber, c.HouseholdCount })
                .ToListAsync(cancellationToken))
                .GroupBy(c => c.CustomerId)
                .ToDictionary(g => g.Key, g => (g.First().Id, g.First().ContractNumber, g.First().HouseholdCount));

        return meters.Select(m =>
        {
            var contractId = m.ContractId;
            var contractNumber = m.Contract?.ContractNumber;
            var householdCount = m.Contract?.HouseholdCount ?? 1;
            if (!contractId.HasValue && contractsByCustomer.TryGetValue(m.CustomerId, out var fallbackContract))
            {
                contractId = fallbackContract.Id;
                contractNumber = fallbackContract.ContractNumber;
                householdCount = fallbackContract.HouseholdCount;
            }

            return new CustomerMeterDto(
                CustomerId: m.CustomerId,
                CustomerCode: m.Customer.Code,
                FullName: m.Customer.FullName,
                Address: m.Customer.Address,
                CustomerIsActive: m.Customer.IsActive,
                MeterId: m.Id,
                MeterSerialNumber: m.SerialNumber,
                StartYear: m.StartYear,
                StartMonth: m.StartMonth,
                InitialIndex: m.InitialIndex,
                MeterIsActive: m.IsActive,
                HasReadingHistory: m.Readings.Count > 0,
                CustomerType: m.Customer.CustomerType,
                CustomerRowVersion: RowVersionHelper.Encode(m.Customer.RowVersion),
                LinkedUsername: linkedUsers.TryGetValue(m.CustomerId, out var linkedUsername) ? linkedUsername : null,
                CccdMst: m.Customer.CccdMst,
                Phone: m.Customer.Phone,
                Email: m.Customer.Email,
                ContractId: contractId,
                ContractNumber: contractNumber,
                HouseholdCount: householdCount);
        })
            .ToList();
    }

    public async Task<CustomerMeterDto> SaveAsync(
        SaveCustomerMeterRequest request,
        CancellationToken cancellationToken = default)
    {
        var code = (request.CustomerCode ?? string.Empty).Trim().ToUpperInvariant();
        var fullName = (request.FullName ?? string.Empty).Trim();
        var address = (request.Address ?? string.Empty).Trim();
        var serial = (request.MeterSerialNumber ?? string.Empty).Trim().ToUpperInvariant();

        if (string.IsNullOrWhiteSpace(code))
        {
            throw new DomainValidationException("Mã khách hàng không được để trống.", "CustomerCode");
        }

        if (string.IsNullOrWhiteSpace(fullName))
        {
            throw new DomainValidationException("Họ tên khách hàng không được để trống.", "FullName");
        }

        if (string.IsNullOrWhiteSpace(address))
        {
            throw new DomainValidationException("Địa chỉ không được để trống.", "Address");
        }

        if (string.IsNullOrWhiteSpace(serial))
        {
            throw new DomainValidationException("Số sê-ri công tơ không được để trống.", "MeterSerialNumber");
        }

        PeriodHelper.ValidatePeriod(request.StartYear, request.StartMonth);

        if (request.InitialIndex < 0)
        {
            throw new DomainValidationException("Chỉ số ban đầu không được âm.", "InitialIndex");
        }

        var effectiveHouseholdCount = request.HouseholdCount ?? 1;
        if (effectiveHouseholdCount < 1)
        {
            throw new DomainValidationException("Số hộ dùng chung phải >= 1.", "HouseholdCount");
        }

        var cccdMst = (request.CccdMst ?? string.Empty).Trim();
        var phone = (request.Phone ?? string.Empty).Trim();
        if (phone.Length > 0 && (phone.Length > 10 || !phone.All(char.IsAsciiDigit)))
        {
            throw new DomainValidationException(
                "Số điện thoại chỉ được nhập chữ số và tối đa 10 chữ số.",
                "Phone");
        }
        var email = (request.Email ?? string.Empty).Trim();
        var requestedContractNumber = (request.ContractNumber ?? string.Empty).Trim().ToUpperInvariant();

        var isCreatingCustomer = !(request.CustomerId.HasValue && request.MeterId.HasValue);
        var accountUsername = (request.AccountUsername ?? string.Empty).Trim().ToLowerInvariant();
        var accountPassword = request.AccountPassword ?? string.Empty;
        var hasAccountInput = !string.IsNullOrWhiteSpace(accountUsername) || !string.IsNullOrWhiteSpace(accountPassword);
        var shouldCreateAccount = (isCreatingCustomer && request.RequireCustomerAccount) || hasAccountInput;

        if (shouldCreateAccount)
        {
            if (accountUsername.Length < 3)
            {
                throw new DomainValidationException(
                    "Tên đăng nhập khách hàng phải có ít nhất 3 ký tự.",
                    "AccountUsername");
            }

            if (accountUsername.Any(char.IsWhiteSpace))
            {
                throw new DomainValidationException(
                    "Tên đăng nhập khách hàng không được chứa khoảng trắng.",
                    "AccountUsername");
            }

            if (accountPassword.Length < 6)
            {
                throw new DomainValidationException(
                    "Mật khẩu tài khoản khách hàng phải có ít nhất 6 ký tự.",
                    "AccountPassword");
            }
        }

        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken);

        if (shouldCreateAccount)
        {
            var duplicateUsername = await db.AppUsers.AnyAsync(
                u => u.Username.ToLower() == accountUsername,
                cancellationToken);
            if (duplicateUsername)
            {
                throw new DomainValidationException(
                    $"Tên đăng nhập '{accountUsername}' đã tồn tại.",
                    "AccountUsername");
            }
        }

        var duplicateCode = await db.Customers.AnyAsync(
            c => c.Code.ToLower() == code.ToLower() && (!request.CustomerId.HasValue || c.Id != request.CustomerId.Value),
            cancellationToken);
        if (duplicateCode)
        {
            throw new DomainValidationException($"Mã khách hàng '{code}' đã tồn tại.", "CustomerCode");
        }

        var duplicateSerial = await db.Meters.AnyAsync(
            m => m.SerialNumber.ToLower() == serial.ToLower() && (!request.MeterId.HasValue || m.Id != request.MeterId.Value),
            cancellationToken);
        if (duplicateSerial)
        {
            throw new DomainValidationException($"Số sê-ri công tơ '{serial}' đã tồn tại.", "MeterSerialNumber");
        }

        Customer customer;
        Meter meter;
        ElectricityContract? savedContract = null;
        var hasHistory = false;
        string? savedLinkedUsername = null;

        const string concurrencyMessage =
            "Thông tin khách hàng vừa được người khác cập nhật. Vui lòng tải lại danh sách trước khi lưu.";

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            if (!isCreatingCustomer)
            {
                customer = await db.Customers.FirstOrDefaultAsync(c => c.Id == request.CustomerId!.Value, cancellationToken)
                    ?? throw new DomainValidationException("Không tìm thấy khách hàng cần cập nhật.");

                RowVersionHelper.ApplyExpectedRowVersion(
                    db,
                    customer,
                    customer.RowVersion,
                    request.CustomerRowVersion,
                    concurrencyMessage,
                    "CustomerRowVersion");

                meter = await db.Meters
                    .Include(m => m.Readings)
                    .Include(m => m.Contract)
                    .FirstOrDefaultAsync(m => m.Id == request.MeterId!.Value && m.CustomerId == customer.Id, cancellationToken)
                    ?? throw new DomainValidationException("Không tìm thấy công tơ cần cập nhật.");

                hasHistory = meter.Readings.Count > 0;
                if (hasHistory &&
                    (meter.StartYear != request.StartYear ||
                     meter.StartMonth != request.StartMonth ||
                     meter.InitialIndex != request.InitialIndex))
                {
                    throw new DomainValidationException(
                        "Công tơ đã có lịch sử ghi điện, không được thay đổi tháng bắt đầu hoặc chỉ số ban đầu.",
                        "InitialIndex");
                }

                customer.Code = code;
                customer.FullName = fullName;
                customer.Address = address;
                if (customer.CustomerType != request.CustomerType && meter.ContractId.HasValue)
                {
                    var purposes = await db.ContractPurposes.Include(p => p.TariffGroup)
                        .Where(p => p.ContractId == meter.ContractId).ToListAsync(cancellationToken);
                    if (purposes.Count == 1 && purposes[0].TariffGroup.Code is "SH" or "KD_KHAC")
                    {
                        var group = request.CustomerType == CustomerType.Business ? "KD_KHAC" : "SH";
                        purposes[0].TariffGroup = await db.TariffGroups.SingleAsync(g => g.Code == group, cancellationToken);
                    }
                }
                customer.CustomerType = request.CustomerType;
                if (request.CccdMst is not null)
                {
                    customer.CccdMst = cccdMst;
                }
                if (request.Phone is not null)
                {
                    customer.Phone = phone;
                }
                if (request.Email is not null)
                {
                    customer.Email = email;
                }
                db.Entry(customer).Property(x => x.FullName).IsModified = true;

                meter.SerialNumber = serial;
                meter.StartYear = request.StartYear;
                meter.StartMonth = request.StartMonth;
                meter.InitialIndex = request.InitialIndex;

                savedContract = meter.Contract ?? await db.ElectricityContracts
                    .OrderByDescending(c => c.Status == ContractStatus.Active)
                    .ThenByDescending(c => c.Id)
                    .FirstOrDefaultAsync(c => c.CustomerId == customer.Id, cancellationToken);
                if (savedContract is not null)
                {
                    savedContract.ServiceAddress = address;
                    if (request.HouseholdCount.HasValue)
                    {
                        savedContract.HouseholdCount = request.HouseholdCount.Value;
                    }
                }

                var existingCustomerUser = await db.AppUsers
                    .FirstOrDefaultAsync(u => u.Role == UserRole.Customer && u.CustomerId == customer.Id, cancellationToken);

                if (existingCustomerUser is not null)
                {
                    if (shouldCreateAccount)
                    {
                        throw new DomainValidationException(
                            $"Hộ khách hàng '{code}' đã có tài khoản đăng nhập '{existingCustomerUser.Username}'.",
                            "AccountUsername");
                    }

                    existingCustomerUser.FullName = fullName;
                    savedLinkedUsername = existingCustomerUser.Username;
                }
                else if (shouldCreateAccount)
                {
                    db.AppUsers.Add(new AppUser
                    {
                        Username = accountUsername,
                        FullName = fullName,
                        PasswordHash = PasswordHasher.HashPassword(accountPassword),
                        EncryptedPassword = PasswordProtector.Protect(accountPassword),
                        Role = UserRole.Customer,
                        CustomerId = customer.Id,
                        IsActive = customer.IsActive,
                        CreatedAt = DateTime.UtcNow
                    });
                    savedLinkedUsername = accountUsername;
                }
            }
            else
            {
                customer = new Customer
                {
                    Code = code,
                    FullName = fullName,
                    Address = address,
                    CustomerType = request.CustomerType,
                    CccdMst = cccdMst,
                    Phone = phone,
                    Email = email,
                    CustomerCategory = request.CustomerType == CustomerType.Business
                        ? CustomerCategory.HouseholdBusiness
                        : CustomerCategory.Individual,
                    IsActive = true,
                    CreatedAt = DateTime.UtcNow
                };

                string contractNo;
                if (!string.IsNullOrWhiteSpace(requestedContractNumber))
                {
                    var duplicateContractNo = await db.ElectricityContracts.AnyAsync(
                        c => c.ContractNumber.ToLower() == requestedContractNumber.ToLower(),
                        cancellationToken);
                    if (duplicateContractNo)
                    {
                        throw new DomainValidationException($"Số hợp đồng '{requestedContractNumber}' đã tồn tại.", "ContractNumber");
                    }
                    contractNo = requestedContractNumber;
                }
                else
                {
                    var baseContractNo = $"{DateTime.Now:yyyy}/HD-{code}";
                    contractNo = baseContractNo;
                    var suffix = 2;
                    while (await db.ElectricityContracts.AnyAsync(
                               c => c.ContractNumber.ToLower() == contractNo.ToLower(),
                               cancellationToken))
                    {
                        contractNo = $"{baseContractNo}-{suffix++}";
                    }
                }

                var defaultRouteId = await db.ReadingRoutes
                    .AsNoTracking()
                    .Where(r => r.IsActive)
                    .OrderBy(r => r.Id)
                    .Select(r => (int?)r.Id)
                    .FirstOrDefaultAsync(cancellationToken);

                var preferredGroupCode = request.CustomerType == CustomerType.Business ? "KD_KHAC" : "SH";
                var tariffGroupId = await db.TariffGroups
                    .AsNoTracking()
                    .Where(g => g.Code == preferredGroupCode)
                    .Select(g => (int?)g.Id)
                    .FirstOrDefaultAsync(cancellationToken)
                    ?? await db.TariffGroups
                        .AsNoTracking()
                        .OrderBy(g => g.Id)
                        .Select(g => (int?)g.Id)
                        .FirstOrDefaultAsync(cancellationToken);

                savedContract = new ElectricityContract
                {
                    Customer = customer,
                    ContractNumber = contractNo,
                    ReadingRouteId = defaultRouteId,
                    HouseholdCount = effectiveHouseholdCount,
                    VoltageLevel = VoltageLevel.Low,
                    Status = ContractStatus.Active,
                    SignedDate = DateOnly.FromDateTime(DateTime.Now),
                    ServiceAddress = address
                };

                if (tariffGroupId.HasValue)
                {
                    savedContract.Purposes.Add(new ContractPurpose
                    {
                        TariffGroupId = tariffGroupId.Value,
                        Percentage = 100m
                    });
                }

                meter = new Meter
                {
                    Customer = customer,
                    Contract = savedContract,
                    SerialNumber = serial,
                    StartYear = request.StartYear,
                    StartMonth = request.StartMonth,
                    InitialIndex = request.InitialIndex,
                    IsActive = true
                };

                db.Customers.Add(customer);
                db.ElectricityContracts.Add(savedContract);
                db.Meters.Add(meter);

                if (shouldCreateAccount)
                {
                    db.AppUsers.Add(new AppUser
                    {
                        Username = accountUsername,
                        FullName = fullName,
                        PasswordHash = PasswordHasher.HashPassword(accountPassword),
                        EncryptedPassword = PasswordProtector.Protect(accountPassword),
                        Role = UserRole.Customer,
                        Customer = customer,
                        IsActive = true,
                        CreatedAt = DateTime.UtcNow
                    });
                    savedLinkedUsername = accountUsername;
                }
            }

            await RowVersionHelper.SaveChangesWithConcurrencyAsync(db, concurrencyMessage, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DomainValidationException)
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync(cancellationToken);
            if (shouldCreateAccount)
            {
                throw new DomainValidationException($"Tên đăng nhập '{accountUsername}' đã tồn tại.", "AccountUsername");
            }

            throw;
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }

        return new CustomerMeterDto(
            CustomerId: customer.Id,
            CustomerCode: customer.Code,
            FullName: customer.FullName,
            Address: customer.Address,
            CustomerIsActive: customer.IsActive,
            MeterId: meter.Id,
            MeterSerialNumber: meter.SerialNumber,
            StartYear: meter.StartYear,
            StartMonth: meter.StartMonth,
            InitialIndex: meter.InitialIndex,
            MeterIsActive: meter.IsActive,
            HasReadingHistory: hasHistory,
            CustomerType: customer.CustomerType,
            CustomerRowVersion: RowVersionHelper.Encode(customer.RowVersion),
            LinkedUsername: savedLinkedUsername,
            CccdMst: customer.CccdMst,
            Phone: customer.Phone,
            Email: customer.Email,
            ContractId: savedContract?.Id,
            ContractNumber: savedContract?.ContractNumber,
            HouseholdCount: savedContract?.HouseholdCount ?? effectiveHouseholdCount);
    }

    public async Task SetActiveAsync(
        int meterId,
        bool isActive,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken);

        var meter = await db.Meters
            .Include(m => m.Customer)
            .FirstOrDefaultAsync(m => m.Id == meterId, cancellationToken)
            ?? throw new DomainValidationException("Không tìm thấy công tơ.");

        if (isActive)
        {
            var otherActive = await db.Meters.AnyAsync(
                m => m.CustomerId == meter.CustomerId && m.Id != meter.Id && m.IsActive,
                cancellationToken);
            if (otherActive)
            {
                throw new DomainValidationException("Hộ này đã có một công tơ khác đang hoạt động.");
            }

            meter.IsActive = true;
            meter.Customer.IsActive = true;
        }
        else
        {
            meter.IsActive = false;
            var anyOtherActive = await db.Meters.AnyAsync(
                m => m.CustomerId == meter.CustomerId && m.Id != meter.Id && m.IsActive,
                cancellationToken);
            if (!anyOtherActive)
            {
                meter.Customer.IsActive = false;
            }
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<MeterReplacementDto> ReplaceMeterAsync(
        ReplaceMeterRequest request,
        CancellationToken cancellationToken = default)
    {
        PeriodHelper.ValidatePeriod(request.PeriodYear, request.PeriodMonth);

        var newSerial = (request.NewMeterSerialNumber ?? string.Empty).Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(newSerial))
        {
            throw new DomainValidationException("Số sê-ri công tơ mới không được để trống.", "NewMeterSerialNumber");
        }

        if (request.OldMeterFinalIndex < 0)
        {
            throw new DomainValidationException("Chỉ số chốt công tơ cũ không được âm.", "OldMeterFinalIndex");
        }

        if (request.NewMeterInitialIndex < 0)
        {
            throw new DomainValidationException("Chỉ số ban đầu của công tơ mới không được âm.", "NewMeterInitialIndex");
        }

        var reason = (request.Reason ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(reason))
        {
            reason = "Đổi công tơ định kỳ / thay thế";
        }

        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken);
        await using var tx = await db.Database.BeginTransactionAsync(cancellationToken);

        try
        {
            var oldMeter = await db.Meters
                .Include(m => m.Customer)
                .FirstOrDefaultAsync(m => m.Id == request.OldMeterId, cancellationToken)
                ?? throw new DomainValidationException("Không tìm thấy công tơ cần thay thế.");

            if (!oldMeter.IsActive || !oldMeter.Customer.IsActive)
            {
                throw new DomainValidationException("Chỉ có thể đổi công tơ đang hoạt động.");
            }

            var serialExists = await db.Meters.AnyAsync(
                m => m.SerialNumber.ToLower() == newSerial.ToLower(),
                cancellationToken);
            if (serialExists)
            {
                throw new DomainValidationException($"Số sê-ri công tơ mới '{newSerial}' đã tồn tại.", "NewMeterSerialNumber");
            }

            var cmp = PeriodHelper.ComparePeriods(
                request.PeriodYear,
                request.PeriodMonth,
                oldMeter.StartYear,
                oldMeter.StartMonth);
            if (cmp < 0)
            {
                throw new DomainValidationException(
                    $"Kỳ đổi công tơ ({PeriodHelper.FormatPeriod(request.PeriodYear, request.PeriodMonth)}) không thể nhỏ hơn kỳ bắt đầu công tơ cũ ({PeriodHelper.FormatPeriod(oldMeter.StartYear, oldMeter.StartMonth)}).");
            }

            // Chặn nếu công tơ cũ đã có chỉ số phát hành hoặc hóa đơn trong kỳ đổi
            var currentPeriod = await db.BillingPeriods
                .FirstOrDefaultAsync(p => p.Year == request.PeriodYear && p.Month == request.PeriodMonth, cancellationToken);

            if (currentPeriod is not null)
            {
                var currentReading = await db.MeterReadings
                    .Include(r => r.Invoice)
                    .FirstOrDefaultAsync(
                        r => r.MeterId == oldMeter.Id && r.BillingPeriodId == currentPeriod.Id,
                        cancellationToken);

                if (currentReading is not null)
                {
                    if (currentReading.Status == ReadingStatus.Issued || currentReading.Invoice is not null)
                    {
                        throw new DomainValidationException(
                            $"Công tơ cũ đã phát hành hóa đơn trong kỳ {PeriodHelper.FormatPeriod(request.PeriodYear, request.PeriodMonth)}, hãy thực hiện đổi công tơ ở kỳ tiếp theo.");
                    }

                    // Nếu mới là bản nháp trên công tơ cũ ở kỳ đổi thì xóa nháp đó để chuyển sang công tơ mới
                    db.MeterReadings.Remove(currentReading);
                }
            }

            int oldStartIndex;
            if (cmp == 0)
            {
                oldStartIndex = oldMeter.InitialIndex;
            }
            else
            {
                var (prevYear, prevMonth) = PeriodHelper.GetPreviousPeriod(request.PeriodYear, request.PeriodMonth);
                var prevPeriod = await db.BillingPeriods
                    .AsNoTracking()
                    .FirstOrDefaultAsync(p => p.Year == prevYear && p.Month == prevMonth, cancellationToken);

                var prevReading = prevPeriod is null
                    ? null
                    : await db.MeterReadings
                        .AsNoTracking()
                        .FirstOrDefaultAsync(
                            r => r.MeterId == oldMeter.Id && r.BillingPeriodId == prevPeriod.Id,
                            cancellationToken);

                if (prevReading is null || prevReading.Status != ReadingStatus.Issued)
                {
                    throw new DomainValidationException(
                        $"Công tơ cũ thiếu chỉ số đã phát hành của kỳ {PeriodHelper.FormatPeriod(prevYear, prevMonth)} trước khi đổi công tơ.");
                }

                oldStartIndex = prevReading.NewIndex;
            }

            if (request.OldMeterFinalIndex < oldStartIndex)
            {
                throw new DomainValidationException(
                    $"Chỉ số chốt công tơ cũ ({request.OldMeterFinalIndex:N0}) phải lớn hơn hoặc bằng chỉ số đầu kỳ ({oldStartIndex:N0}).",
                    "OldMeterFinalIndex");
            }

            var oldMeterKwh = TariffCalculator.CalculateConsumption(
                oldStartIndex,
                request.OldMeterFinalIndex,
                oldMeter.DialDigits,
                oldMeter.Multiplier,
                isRollover: false);

            // Cộng dồn cả phần carryover nếu chính công tơ cũ cũng từng nhận đổi trong cùng kỳ
            var existingCarryover = await db.MeterReplacements
                .AsNoTracking()
                .Where(r => r.NewMeterId == oldMeter.Id &&
                            r.PeriodYear == request.PeriodYear &&
                            r.PeriodMonth == request.PeriodMonth)
                .Select(r => r.OldMeterKwh)
                .FirstOrDefaultAsync(cancellationToken);

            var totalCarryoverKwh = oldMeterKwh + existingCarryover;

            oldMeter.IsActive = false;

            var newMeter = new Meter
            {
                CustomerId = oldMeter.CustomerId,
                ContractId = oldMeter.ContractId,
                SerialNumber = newSerial,
                StartYear = request.PeriodYear,
                StartMonth = request.PeriodMonth,
                InitialIndex = request.NewMeterInitialIndex,
                Multiplier = oldMeter.Multiplier,
                DialDigits = oldMeter.DialDigits,
                IsAmr = oldMeter.IsAmr,
                CalibrationDueDate = oldMeter.CalibrationDueDate,
                PhaseType = oldMeter.PhaseType,
                SealCode = string.Empty,
                IsActive = true
            };

            db.Meters.Add(newMeter);
            await db.SaveChangesAsync(cancellationToken);

            var replacement = new MeterReplacement
            {
                CustomerId = oldMeter.CustomerId,
                OldMeterId = oldMeter.Id,
                NewMeterId = newMeter.Id,
                PeriodYear = request.PeriodYear,
                PeriodMonth = request.PeriodMonth,
                OldMeterStartIndex = oldStartIndex,
                OldMeterFinalIndex = request.OldMeterFinalIndex,
                OldMeterKwh = totalCarryoverKwh,
                NewMeterInitialIndex = request.NewMeterInitialIndex,
                OldMeterMultiplier = oldMeter.Multiplier,
                OldSealCode = oldMeter.SealCode,
                Reason = reason,
                ReplacedAt = DateTime.Now
            };

            db.MeterReplacements.Add(replacement);
            await db.SaveChangesAsync(cancellationToken);
            await tx.CommitAsync(cancellationToken);

            return new MeterReplacementDto(
                Id: replacement.Id,
                CustomerId: oldMeter.CustomerId,
                CustomerCode: oldMeter.Customer.Code,
                CustomerName: oldMeter.Customer.FullName,
                OldMeterId: oldMeter.Id,
                OldMeterSerial: oldMeter.SerialNumber,
                NewMeterId: newMeter.Id,
                NewMeterSerial: newMeter.SerialNumber,
                PeriodYear: replacement.PeriodYear,
                PeriodMonth: replacement.PeriodMonth,
                OldMeterStartIndex: replacement.OldMeterStartIndex,
                OldMeterFinalIndex: replacement.OldMeterFinalIndex,
                OldMeterKwh: replacement.OldMeterKwh,
                NewMeterInitialIndex: replacement.NewMeterInitialIndex,
                Reason: replacement.Reason,
                ReplacedAt: replacement.ReplacedAt);
        }
        catch
        {
            await tx.RollbackAsync(cancellationToken);
            throw;
        }
    }

    public async Task<IReadOnlyList<MeterReplacementDto>> GetReplacementsAsync(
        int? customerId = null,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken);

        var query = db.MeterReplacements
            .AsNoTracking()
            .Include(r => r.Customer)
            .Include(r => r.OldMeter)
            .Include(r => r.NewMeter)
            .AsQueryable();

        if (customerId.HasValue)
        {
            query = query.Where(r => r.CustomerId == customerId.Value);
        }

        var list = await query
            .OrderByDescending(r => r.ReplacedAt)
            .ThenByDescending(r => r.Id)
            .ToListAsync(cancellationToken);

        return list.Select(r => new MeterReplacementDto(
            Id: r.Id,
            CustomerId: r.CustomerId,
            CustomerCode: r.Customer.Code,
            CustomerName: r.Customer.FullName,
            OldMeterId: r.OldMeterId,
            OldMeterSerial: r.OldMeter.SerialNumber,
            NewMeterId: r.NewMeterId,
            NewMeterSerial: r.NewMeter.SerialNumber,
            PeriodYear: r.PeriodYear,
            PeriodMonth: r.PeriodMonth,
            OldMeterStartIndex: r.OldMeterStartIndex,
            OldMeterFinalIndex: r.OldMeterFinalIndex,
            OldMeterKwh: r.OldMeterKwh,
            NewMeterInitialIndex: r.NewMeterInitialIndex,
            Reason: r.Reason,
            ReplacedAt: r.ReplacedAt))
            .ToList();
    }

    public async Task<DeleteMeterResultDto> DeleteMeterAsync(
        int meterId,
        bool forceCascade = false,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken);

        var meter = await db.Meters
            .Include(m => m.Customer)
            .FirstOrDefaultAsync(m => m.Id == meterId, cancellationToken)
            ?? throw new DomainValidationException("Không tìm thấy công tơ cần xóa.");

        var hasReadings = await db.MeterReadings.AnyAsync(r => r.MeterId == meterId, cancellationToken);
        var hasInvoices = await db.Invoices.AnyAsync(i => i.MeterId == meterId, cancellationToken);
        var hasReplacements = await db.MeterReplacements.AnyAsync(
            r => r.OldMeterId == meterId || r.NewMeterId == meterId,
            cancellationToken);

        if (!forceCascade && (hasReadings || hasInvoices || hasReplacements))
        {
            throw new DomainValidationException(
                $"Công tơ '{meter.SerialNumber}' đã có lịch sử ghi điện, hóa đơn hoặc đổi công tơ nên không thể xóa vĩnh viễn. Vui lòng chọn 'Ngừng sử dụng' hoặc bật chế độ xóa toàn bộ.");
        }

        var customerId = meter.CustomerId;
        var customerCode = meter.Customer.Code;
        var customerName = meter.Customer.FullName;
        var serialNumber = meter.SerialNumber;

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            if (forceCascade)
            {
                var customerMeterIds = await db.Meters
                    .Where(m => m.CustomerId == customerId)
                    .Select(m => m.Id)
                    .ToListAsync(cancellationToken);

                var contractIds = await db.ElectricityContracts
                    .Where(c => c.CustomerId == customerId)
                    .Select(c => c.Id)
                    .ToListAsync(cancellationToken);

                var readingIds = await db.MeterReadings
                    .Where(r => customerMeterIds.Contains(r.MeterId))
                    .Select(r => r.Id)
                    .ToListAsync(cancellationToken);

                var invoiceIds = await db.Invoices
                    .Where(i => customerMeterIds.Contains(i.MeterId)
                        || (i.ContractId.HasValue && contractIds.Contains(i.ContractId.Value))
                        || readingIds.Contains(i.MeterReadingId))
                    .Select(i => i.Id)
                    .ToListAsync(cancellationToken);

                if (invoiceIds.Count > 0 || contractIds.Count > 0)
                {
                    var cutoffs = await db.CutoffOrders
                        .Where(o => invoiceIds.Contains(o.InvoiceId)
                            || (o.ContractId.HasValue && contractIds.Contains(o.ContractId.Value)))
                        .ToListAsync(cancellationToken);
                    db.CutoffOrders.RemoveRange(cutoffs);
                }

                var notifications = await db.NotificationLogs
                    .Where(n => n.CustomerId == customerId
                        || (n.InvoiceId.HasValue && invoiceIds.Contains(n.InvoiceId.Value)))
                    .ToListAsync(cancellationToken);
                db.NotificationLogs.RemoveRange(notifications);

                if (invoiceIds.Count > 0)
                {
                    var payments = await db.Payments
                        .Where(p => invoiceIds.Contains(p.InvoiceId))
                        .ToListAsync(cancellationToken);
                    db.Payments.RemoveRange(payments);
                    await db.SaveChangesAsync(cancellationToken);

                    // Xóa hóa đơn điều chỉnh/thay thế trước (self-referencing FK Restrict) rồi xóa hóa đơn gốc
                    var childInvoices = await db.Invoices
                        .Where(i => invoiceIds.Contains(i.Id) && i.OriginalInvoiceId != null)
                        .ToListAsync(cancellationToken);
                    if (childInvoices.Count > 0)
                    {
                        db.Invoices.RemoveRange(childInvoices);
                        await db.SaveChangesAsync(cancellationToken);
                    }

                    var remainingInvoices = await db.Invoices
                        .Where(i => invoiceIds.Contains(i.Id))
                        .ToListAsync(cancellationToken);
                    if (remainingInvoices.Count > 0)
                    {
                        db.Invoices.RemoveRange(remainingInvoices);
                        await db.SaveChangesAsync(cancellationToken);
                    }
                }

                if (readingIds.Count > 0)
                {
                    var tickets = await db.InspectionTickets
                        .Where(t => readingIds.Contains(t.MeterReadingId))
                        .ToListAsync(cancellationToken);
                    db.InspectionTickets.RemoveRange(tickets);

                    var readings = await db.MeterReadings
                        .Where(r => readingIds.Contains(r.Id))
                        .ToListAsync(cancellationToken);
                    db.MeterReadings.RemoveRange(readings);
                    await db.SaveChangesAsync(cancellationToken);
                }

                var replacements = await db.MeterReplacements
                    .Where(r => r.CustomerId == customerId
                        || customerMeterIds.Contains(r.OldMeterId)
                        || customerMeterIds.Contains(r.NewMeterId))
                    .ToListAsync(cancellationToken);
                if (replacements.Count > 0)
                {
                    db.MeterReplacements.RemoveRange(replacements);
                    await db.SaveChangesAsync(cancellationToken);
                }

                var requests = await db.CustomerRequests
                    .Where(r => r.CustomerId == customerId)
                    .ToListAsync(cancellationToken);
                db.CustomerRequests.RemoveRange(requests);

                var linkedUsers = await db.AppUsers
                    .Where(u => u.CustomerId == customerId)
                    .ToListAsync(cancellationToken);
                foreach (var u in linkedUsers)
                {
                    u.CustomerId = null;
                    if (u.Role == UserRole.Customer)
                    {
                        u.IsActive = false;
                    }
                }

                var metersToRemove = await db.Meters
                    .Where(m => m.CustomerId == customerId)
                    .ToListAsync(cancellationToken);
                db.Meters.RemoveRange(metersToRemove);
                await db.SaveChangesAsync(cancellationToken);

                if (contractIds.Count > 0)
                {
                    var contracts = await db.ElectricityContracts
                        .Where(c => contractIds.Contains(c.Id))
                        .ToListAsync(cancellationToken);
                    db.ElectricityContracts.RemoveRange(contracts);
                    await db.SaveChangesAsync(cancellationToken);
                }

                db.Customers.Remove(meter.Customer);
                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);

                return new DeleteMeterResultDto(
                    MeterId: meterId,
                    CustomerId: customerId,
                    CustomerCode: customerCode,
                    MeterSerialNumber: serialNumber,
                    CustomerAlsoDeleted: true,
                    Message: $"Đã xóa vĩnh viễn khách hàng {customerCode} ({customerName}) cùng toàn bộ dữ liệu liên quan.");
            }

            db.Meters.Remove(meter);
            await db.SaveChangesAsync(cancellationToken);

            var hasOtherMeters = await db.Meters.AnyAsync(m => m.CustomerId == customerId, cancellationToken);
            var hasCustomerReplacements = await db.MeterReplacements.AnyAsync(r => r.CustomerId == customerId, cancellationToken);

            var customerAlsoDeleted = false;
            if (!hasOtherMeters && !hasCustomerReplacements)
            {
                var linkedUsers = await db.AppUsers
                    .Where(u => u.CustomerId == customerId)
                    .ToListAsync(cancellationToken);
                foreach (var u in linkedUsers)
                {
                    u.CustomerId = null;
                    if (u.Role == UserRole.Customer)
                    {
                        u.IsActive = false;
                    }
                }

                var requests = await db.CustomerRequests
                    .Where(r => r.CustomerId == customerId)
                    .ToListAsync(cancellationToken);
                db.CustomerRequests.RemoveRange(requests);

                var notifications = await db.NotificationLogs
                    .Where(n => n.CustomerId == customerId)
                    .ToListAsync(cancellationToken);
                db.NotificationLogs.RemoveRange(notifications);

                var contracts = await db.ElectricityContracts
                    .Where(c => c.CustomerId == customerId)
                    .ToListAsync(cancellationToken);
                if (contracts.Count > 0)
                {
                    var cIds = contracts.Select(c => c.Id).ToList();
                    var cutoffs = await db.CutoffOrders
                        .Where(o => o.ContractId.HasValue && cIds.Contains(o.ContractId.Value))
                        .ToListAsync(cancellationToken);
                    db.CutoffOrders.RemoveRange(cutoffs);
                    db.ElectricityContracts.RemoveRange(contracts);
                }

                await db.SaveChangesAsync(cancellationToken);

                db.Customers.Remove(meter.Customer);
                await db.SaveChangesAsync(cancellationToken);
                customerAlsoDeleted = true;
            }

            await transaction.CommitAsync(cancellationToken);

            var message = customerAlsoDeleted
                ? $"Đã xóa công tơ {serialNumber} và hồ sơ hộ {customerCode} (chưa phát sinh dữ liệu)."
                : $"Đã xóa công tơ {serialNumber} khỏi hộ {customerCode}.";

            return new DeleteMeterResultDto(
                MeterId: meterId,
                CustomerId: customerId,
                CustomerCode: customerCode,
                MeterSerialNumber: serialNumber,
                CustomerAlsoDeleted: customerAlsoDeleted,
                Message: message);
        }
        catch (DomainValidationException)
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync(cancellationToken);
            throw new DomainValidationException(
                $"Không thể xóa công tơ '{serialNumber}' vì đang được tham chiếu trong dữ liệu chi nhánh. Vui lòng chọn 'Ngừng sử dụng'.");
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }
}
