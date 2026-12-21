namespace SalesManagement.Contracts.Imports;

public sealed record ImportError(string Field, string Code);
public sealed record ImportRowResult(int RowNo, IReadOnlyDictionary<string, string> Original,
    IReadOnlyDictionary<string, string> Normalized, IReadOnlyList<ImportError> Errors);
public sealed record ImportResult(long Id, string Kind, string Status, byte[] RowVersion,
    int TotalRows, int ValidRows, int ErrorRows, int DuplicateRows, int CreateRows, int UpdateRows,
    IReadOnlyList<ImportRowResult> Rows);
public sealed record ImportCommitRequest(byte[] RowVersion);
