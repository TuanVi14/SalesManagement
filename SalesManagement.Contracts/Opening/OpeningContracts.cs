namespace SalesManagement.Contracts.Opening;

public enum OpeningKind : short
{
    Stock = 1,
    Receivable = 2,
    Payable = 3,
    Cash = 4
}

public sealed record OpeningLineRequest(
    OpeningKind Kind, long? ProductId = null, long? WarehouseId = null, long? UnitId = null,
    decimal? QuantityEntered = null, long? PartnerId = null, long? CashAccountId = null,
    decimal ValueVnd = 0, DateOnly? DueDate = null, string? SourceRef = null);

public sealed record OpeningPreviewRequest(DateOnly BusinessDate, string? Note, IReadOnlyList<OpeningLineRequest> Lines);
public sealed record OpeningPostRequest(byte[] ExpectedVersion, IReadOnlyList<OpeningLineRequest>? ReviewedLines = null);

public sealed record OpeningLineResponse(
    OpeningKind Kind, long? ProductId, long? WarehouseId, decimal? QuantityBase,
    long? PartnerId, long? CashAccountId, decimal ValueVnd, DateOnly? DueDate, string? SourceRef);

public sealed record OpeningLineError(string Field, string Code);

public sealed record OpeningPreviewLine(
    int RowNumber, OpeningLineRequest? Original, OpeningLineResponse? Normalized,
    decimal? FactorToBase, IReadOnlyList<OpeningLineError> Errors,
    IReadOnlyDictionary<string, string>? OriginalFields = null, long? BaseUnitId = null);

public sealed record OpeningTotals(
    int LineCount, int ValidCount, int ErrorCount, decimal StockQuantityBase, decimal StockValueVnd,
    decimal ReceivableVnd, decimal PayableVnd, decimal CashVnd);

public sealed record OpeningBatchResponse(
    long Id, string? Number, DateOnly BusinessDate, short Status, string? Note, byte[] RowVersion,
    DateTime CreatedAtUtc, DateTime? PostedAtUtc, IReadOnlyList<OpeningLineResponse> Lines, OpeningTotals Totals,
    IReadOnlyList<OpeningLineRequest>? ReviewedLines = null,
    IReadOnlyList<OpeningPreviewLine>? PreviewLines = null);

public sealed record OpeningPreviewResponse(
    OpeningBatchResponse? Batch, IReadOnlyList<OpeningPreviewLine> Lines, OpeningTotals Totals);

public sealed record OpeningReconciliationLine(
    OpeningLineResponse Expected, decimal OpeningLedgerQuantity, decimal OpeningLedgerValue,
    decimal LedgerQuantity, decimal LedgerValue, decimal ProjectionQuantity, decimal ProjectionValue, bool Matches);

public sealed record OpeningReconciliationResponse(long BatchId, bool Matches, IReadOnlyList<OpeningReconciliationLine> Lines);
