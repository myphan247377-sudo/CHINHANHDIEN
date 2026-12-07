namespace DienChiNhanh.Core.Entities;

/// <summary>
/// Hình thức thanh toán khi thu tiền hóa đơn.
/// </summary>
public enum PaymentMethod
{
    Cash = 0,
    BankTransfer = 1,
    EWallet = 2,
    AutoDebit = 3
}
