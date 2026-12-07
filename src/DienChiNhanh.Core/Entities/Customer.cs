namespace DienChiNhanh.Core.Entities;

/// <summary>
/// Thông tin khách hàng sử dụng điện (KhachHang).
/// </summary>
public sealed class Customer
{
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string Address { get; set; } = string.Empty;
    public CustomerType CustomerType { get; set; } = CustomerType.Household;
    public string CccdMst { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public CustomerCategory CustomerCategory { get; set; } = CustomerCategory.Individual;
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public byte[] RowVersion { get; set; } = [];

    public ICollection<Meter> Meters { get; set; } = new List<Meter>();
    public ICollection<ElectricityContract> Contracts { get; set; } = new List<ElectricityContract>();
    public ICollection<NotificationLog> Notifications { get; set; } = new List<NotificationLog>();
    public ICollection<CustomerRequest> Requests { get; set; } = new List<CustomerRequest>();
}
