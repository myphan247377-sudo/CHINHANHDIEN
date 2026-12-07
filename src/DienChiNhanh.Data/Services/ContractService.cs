using DienChiNhanh.Core.Billing;
using DienChiNhanh.Core.Entities;
using DienChiNhanh.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace DienChiNhanh.Data.Services;

/// <summary>
/// Use case quản lý TBA, tuyến ghi, hợp đồng mua bán điện (HĐMBĐ), phân bổ đa mục đích 100% và hạn kiểm định công tơ.
/// </summary>
public sealed class ContractService
{
    private readonly IDbContextFactory<AppDbContext> _contextFactory;

    public ContractService(IDbContextFactory<AppDbContext> contextFactory)
    {
        _contextFactory = contextFactory;
    }

    public async Task<CatalogOverviewDto> GetCatalogAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken);

        var substations = await db.Substations
            .AsNoTracking()
            .OrderBy(s => s.Code)
            .Select(s => new SubstationDto(s.Id, s.Code, s.Name, s.Area, s.CapacityKva, s.IsActive))
            .ToListAsync(cancellationToken);

        var routes = await db.ReadingRoutes
            .AsNoTracking()
            .Include(r => r.Substation)
            .OrderBy(r => r.Code)
            .Select(r => new ReadingRouteDto(
                r.Id,
                r.Code,
                r.Name,
                r.SubstationId,
                r.Substation.Code,
                r.AssignedReaderUsername,
                r.StandardReadingDay,
                r.IsActive))
            .ToListAsync(cancellationToken);

        var groups = await db.TariffGroups
            .AsNoTracking()
            .OrderBy(g => g.Id)
            .Select(g => new TariffGroupDto(g.Id, g.Code, g.Name, g.PricingMode, g.LegacyCustomerType))
            .ToListAsync(cancellationToken);

        return new CatalogOverviewDto(substations, routes, groups);
    }

    public async Task<IReadOnlyList<ContractDto>> GetContractsAsync(
        string? searchText = null,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken);

        var query = db.ElectricityContracts
            .AsNoTracking()
            .Include(c => c.Customer)
            .Include(c => c.ReadingRoute)
            .Include(c => c.Purposes)
                .ThenInclude(p => p.TariffGroup)
            .Include(c => c.Meters)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(searchText))
        {
            var term = searchText.Trim().ToLowerInvariant();
            query = query.Where(c =>
                c.ContractNumber.ToLower().Contains(term) ||
                c.Customer.Code.ToLower().Contains(term) ||
                c.Customer.FullName.ToLower().Contains(term) ||
                c.Customer.CccdMst.ToLower().Contains(term));
        }

        var list = await query
            .OrderBy(c => c.Customer.Code)
            .ThenBy(c => c.ContractNumber)
            .ToListAsync(cancellationToken);

        return list.Select(MapDto).ToList();
    }

    public async Task<ContractDto> SaveContractAsync(
        SaveContractRequest request,
        CancellationToken cancellationToken = default)
    {
        var contractNumber = (request.ContractNumber ?? string.Empty).Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(contractNumber))
        {
            throw new DomainValidationException("Số hiệu hợp đồng không được để trống.", "ContractNumber");
        }

        if (request.HouseholdCount < 1)
        {
            throw new DomainValidationException("Số hộ dùng chung phải >= 1.", "HouseholdCount");
        }

        if (request.Purposes is null || request.Purposes.Count == 0)
        {
            throw new DomainValidationException("Hợp đồng phải có ít nhất một mục đích sử dụng điện.", "Purposes");
        }

        if (request.Purposes.Any(p => p.Percentage <= 0m))
        {
            throw new DomainValidationException("Tỷ lệ phần trăm từng mục đích phải lớn hơn 0%.", "Purposes");
        }

        if (request.Purposes.Select(p => p.TariffGroupId).Distinct().Count() != request.Purposes.Count)
        {
            throw new DomainValidationException("Không được chọn trùng nhóm mục đích trên cùng một hợp đồng.", "Purposes");
        }

        var totalPercentage = request.Purposes.Sum(p => p.Percentage);
        if (totalPercentage != 100m)
        {
            throw new DomainValidationException(
                $"Tổng tỷ lệ phải bằng 100% (hiện tại: {totalPercentage:0.##}%).",
                "Purposes");
        }

        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken);
        await using var tx = await db.Database.BeginTransactionAsync(cancellationToken);

        try
        {
            var customer = await db.Customers.FirstOrDefaultAsync(c => c.Id == request.CustomerId, cancellationToken)
                ?? throw new DomainValidationException("Không tìm thấy khách hàng để lập hợp đồng.", "CustomerId");

            var duplicateNo = await db.ElectricityContracts.AnyAsync(
                c => c.ContractNumber.ToLower() == contractNumber.ToLower() && (!request.Id.HasValue || c.Id != request.Id.Value),
                cancellationToken);
            if (duplicateNo)
            {
                throw new DomainValidationException($"Số hợp đồng '{contractNumber}' đã tồn tại.", "ContractNumber");
            }

            if (request.Status == ContractStatus.Terminated && request.Id.HasValue)
            {
                var hasUnpaid = await db.Invoices.AnyAsync(
                    i => i.ContractId == request.Id.Value &&
                         i.Payment == null &&
                         i.InvoiceStatus != InvoiceStatus.Adjusted,
                    cancellationToken);
                if (hasUnpaid)
                {
                    throw new DomainValidationException(
                        "Khách hàng còn hóa đơn chưa thanh toán, không thể thanh lý hợp đồng.",
                        "Status");
                }
            }

            ElectricityContract contract;
            if (request.Id.HasValue)
            {
                contract = await db.ElectricityContracts
                    .Include(c => c.Purposes)
                    .FirstOrDefaultAsync(c => c.Id == request.Id.Value, cancellationToken)
                    ?? throw new DomainValidationException("Không tìm thấy hợp đồng cần cập nhật.");

                contract.ContractNumber = contractNumber;
                contract.ReadingRouteId = request.ReadingRouteId;
                contract.HouseholdCount = request.HouseholdCount;
                contract.VoltageLevel = request.VoltageLevel;
                contract.Status = request.Status;
                contract.SignedDate = request.SignedDate;
                contract.ServiceAddress = string.IsNullOrWhiteSpace(request.ServiceAddress)
                    ? customer.Address
                    : request.ServiceAddress.Trim();

                db.ContractPurposes.RemoveRange(contract.Purposes);
                await db.SaveChangesAsync(cancellationToken);

                foreach (var p in request.Purposes)
                {
                    contract.Purposes.Add(new ContractPurpose
                    {
                        ContractId = contract.Id,
                        TariffGroupId = p.TariffGroupId,
                        Percentage = p.Percentage
                    });
                }
            }
            else
            {
                contract = new ElectricityContract
                {
                    CustomerId = request.CustomerId,
                    ContractNumber = contractNumber,
                    ReadingRouteId = request.ReadingRouteId,
                    HouseholdCount = request.HouseholdCount,
                    VoltageLevel = request.VoltageLevel,
                    Status = request.Status,
                    SignedDate = request.SignedDate,
                    ServiceAddress = string.IsNullOrWhiteSpace(request.ServiceAddress)
                        ? customer.Address
                        : request.ServiceAddress.Trim(),
                    Purposes = request.Purposes.Select(p => new ContractPurpose
                    {
                        TariffGroupId = p.TariffGroupId,
                        Percentage = p.Percentage
                    }).ToList()
                };
                db.ElectricityContracts.Add(contract);
            }

            await db.SaveChangesAsync(cancellationToken);
            await tx.CommitAsync(cancellationToken);

            var reloaded = await db.ElectricityContracts
                .AsNoTracking()
                .Include(c => c.Customer)
                .Include(c => c.ReadingRoute)
                .Include(c => c.Purposes)
                    .ThenInclude(p => p.TariffGroup)
                .Include(c => c.Meters)
                .FirstAsync(c => c.Id == contract.Id, cancellationToken);

            return MapDto(reloaded);
        }
        catch
        {
            await tx.RollbackAsync(cancellationToken);
            throw;
        }
    }

    public async Task<IReadOnlyList<ExpiringMeterDto>> GetMetersExpiringCalibrationAsync(
        int withinDays = 30,
        DateOnly? asOfDate = null,
        CancellationToken cancellationToken = default)
    {
        var today = asOfDate ?? DateOnly.FromDateTime(DateTime.Today);
        var limitDate = today.AddDays(Math.Max(1, withinDays));

        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken);
        var meters = await db.Meters
            .AsNoTracking()
            .Include(m => m.Customer)
            .Where(m => m.IsActive &&
                        m.CalibrationDueDate.HasValue &&
                        m.CalibrationDueDate.Value <= limitDate)
            .OrderBy(m => m.CalibrationDueDate)
            .ToListAsync(cancellationToken);

        return meters.Select(m => new ExpiringMeterDto(
            MeterId: m.Id,
            SerialNumber: m.SerialNumber,
            CustomerCode: m.Customer.Code,
            CustomerName: m.Customer.FullName,
            CalibrationDueDate: m.CalibrationDueDate!.Value,
            DaysRemaining: m.CalibrationDueDate.Value.DayNumber - today.DayNumber))
            .ToList();
    }

    private static ContractDto MapDto(ElectricityContract c) =>
        new(
            Id: c.Id,
            CustomerId: c.CustomerId,
            CustomerCode: c.Customer.Code,
            CustomerName: c.Customer.FullName,
            ContractNumber: c.ContractNumber,
            ReadingRouteId: c.ReadingRouteId,
            ReadingRouteCode: c.ReadingRoute?.Code,
            HouseholdCount: c.HouseholdCount,
            VoltageLevel: c.VoltageLevel,
            Status: c.Status,
            SignedDate: c.SignedDate,
            ServiceAddress: c.ServiceAddress,
            Purposes: c.Purposes
                .OrderByDescending(p => p.Percentage)
                .Select(p => new ContractPurposeDto(
                    p.TariffGroupId,
                    p.TariffGroup.Code,
                    p.TariffGroup.Name,
                    p.TariffGroup.PricingMode,
                    p.Percentage))
                .ToList(),
            ActiveMeterCount: c.Meters.Count(m => m.IsActive));
}
