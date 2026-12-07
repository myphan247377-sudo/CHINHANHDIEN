namespace DienChiNhanh.Core.Entities;

public enum CustomerCategory
{
    Individual = 1,
    HouseholdBusiness = 2,
    Enterprise = 3,
    PublicAdmin = 4
}

public enum VoltageLevel
{
    Low = 1,       // Hạ áp (< 1 kV)
    Medium = 2,    // Trung áp (1 kV - < 35 kV)
    High = 3,      // Cao áp (35 kV - < 220 kV)
    ExtraHigh = 4  // Cao áp (>= 220 kV)
}

public enum ContractStatus
{
    Active = 1,
    SuspendedForDebt = 2,
    Terminated = 3
}

public enum TariffPricingMode
{
    Tiered = 0,
    ThreeTimeSlot = 1,
    Flat = 2
}

public enum TariffTimeSlot
{
    TieredOrFlat = 0,
    Normal = 1,
    OffPeak = 2,
    Peak = 3
}

public enum ReadingApprovalStatus
{
    New = 0,
    AnomalyWarning = 1,
    Approved = 2
}

public enum InvoiceKind
{
    Original = 1,
    Adjustment = 2,
    Replacement = 3
}

public enum InvoiceStatus
{
    Draft = 0,
    PendingTaxCode = 1,
    Unpaid = 2,
    Paid = 3,
    Overdue = 4,
    Adjusted = 5
}

public enum InspectionTicketStatus
{
    Open = 0,
    FieldChecked = 1,
    Approved = 2,
    Rejected = 3
}

public enum CutoffOrderType
{
    Cutoff = 1,
    Reconnect = 2
}

public enum CutoffOrderStatus
{
    Proposed = 0,
    Approved = 1,
    Notified24h = 2,
    Executed = 3,
    CancelledPaid = 4,
    Reconnected = 5
}

public enum NotificationChannel
{
    ZaloOA = 1,
    Sms = 2,
    Email = 3
}

public enum CustomerRequestType
{
    NewConnection = 1,
    BillingComplaint = 2,
    ContractChange = 3
}

public enum CustomerRequestStatus
{
    Open = 0,
    InProgress = 1,
    Resolved = 2
}
