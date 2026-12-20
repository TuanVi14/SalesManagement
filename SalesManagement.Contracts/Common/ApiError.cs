namespace SalesManagement.Contracts.Common;

public sealed record ApiError(
    string Code,
    string TraceId,
    IReadOnlyDictionary<string, string[]>? FieldErrors = null);
