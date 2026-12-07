namespace DienChiNhanh.Core.Entities;

/// <summary>
/// Yêu cầu đăng ký cấp điện mới hoặc khiếu nại hóa đơn từ khách hàng (KhieuNai).
/// </summary>
public sealed class CustomerRequest
{
    public int Id { get; set; }
    public int? CustomerId { get; set; }
    public string RequestCode { get; set; } = string.Empty;
    public CustomerRequestType RequestType { get; set; } = CustomerRequestType.BillingComplaint;
    public string ApplicantName { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
    public string Address { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public CustomerRequestStatus Status { get; set; } = CustomerRequestStatus.Open;
    public string ResponseNote { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ResolvedAt { get; set; }

    public Customer? Customer { get; set; }
}
