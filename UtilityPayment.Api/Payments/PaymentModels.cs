namespace UtilityPayment.Api.Payments;
public sealed record CreatePaymentRequest(string BillType, decimal Amount);
public sealed record UpdatePaymentRequest(string? BillType, decimal? Amount);
public sealed record PaymentDto(Guid Id, string BillType, decimal Amount, string Status, DateTime CreatedAt, DateTime UpdatedAt);
public sealed record PaymentHistoryDto(long Id, string? OldStatus, string NewStatus, DateTime ChangedAt);
