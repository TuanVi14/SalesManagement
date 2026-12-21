using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SalesManagement.Contracts.Common;
using SalesManagement.Contracts.Opening;
using SalesManagement.Core.Domain.Entities;
using SalesManagement.Infrastructure.Administration;
using SalesManagement.Infrastructure.Persistence;

namespace SalesManagement.Api.Opening;

public sealed partial class OpeningService(AppDbContext db, PostingTransaction posting, TimeProvider clock)
{
    public const int MaxRows = 1000;
    private const short Posted = 1;
    private const short CounterType = 8;
    private const string PreviewOperation = "opening-preview";
    private const string PostOperation = "opening-post";

    public async Task<OpeningPreviewResponse> PreviewAsync(OpeningPreviewRequest request, long actorId, Guid key, CancellationToken ct,
        IReadOnlyList<IReadOnlyDictionary<string, string>>? originalFields = null, IReadOnlyList<int>? rowNumbers = null)
    {
        CheckRequest(request.BusinessDate, request.Note, request.Lines);
        if (originalFields is not null && originalFields.Count != request.Lines.Count)
            throw new OperationFailure(422, "invalid_original_fields", "lines");
        if (rowNumbers is not null && rowNumbers.Count != request.Lines.Count)
            throw new OperationFailure(422, "invalid_row_numbers", "lines");
        var storeId = await RequireStoreAsync(ct);
        await RequireAdminAsync(actorId, ct);
        return await posting.ExecuteAsync(storeId, actorId, PreviewOperation, key, new { request, originalFields, rowNumbers }, async transactionCt =>
        {
            await RequireAdminAsync(actorId, transactionCt);
            var validated = await ValidateAsync(storeId, request.BusinessDate, request.Lines, transactionCt);
            var preview = validated.Select((line, index) => line with
            {
                RowNumber = rowNumbers?[index] ?? (originalFields is null ? line.RowNumber : index + 2),
                OriginalFields = originalFields?[index]
            }).ToArray();
            var totals = Totals(preview.Where(row => row.Normalized is not null).Select(row => row.Normalized!), preview.Length);
            if (totals.ErrorCount != 0)
                return new OpeningPreviewResponse(null, preview, totals);

            var now = clock.GetUtcNow().UtcDateTime;
            var batch = new OpeningBatch
            {
                StoreId = storeId,
                BusinessDate = request.BusinessDate,
                Note = Clean(request.Note),
                CreatedByUserId = actorId,
                CreatedAtUtc = now
            };
            db.OpeningBatches.Add(batch);
            await db.SaveChangesAsync(transactionCt);
            var lines = preview.Select(x => x.Normalized!).ToArray();
            db.OpeningLines.AddRange(lines.Select(line => ToEntity(storeId, batch.Id, line)));
            await db.SaveChangesAsync(transactionCt);
            return new OpeningPreviewResponse(ToResponse(batch, lines), preview, totals);
        }, ct, result => result.Batch?.Id.ToString(CultureInfo.InvariantCulture),
            result => result.Batch is null ? 200 : 201);
    }

    public async Task<IReadOnlyList<OpeningPreviewLine>> ValidateOnlyAsync(
        DateOnly date, IReadOnlyList<OpeningLineRequest> lines, long actorId, CancellationToken ct)
    {
        await RequireAdminAsync(actorId, ct);
        var storeId = await RequireStoreAsync(ct);
        return await ValidateAsync(storeId, date, lines, ct);
    }

    public async Task<PagedResult<OpeningBatchResponse>> ListAsync(int page, int pageSize, CancellationToken ct)
    {
        var storeId = await RequireStoreAsync(ct);
        var query = db.OpeningBatches.AsNoTracking().Where(x => x.StoreId == storeId);
        var count = await query.LongCountAsync(ct);
        var batches = await query.OrderByDescending(x => x.Id).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        var batchIds = batches.Select(x => x.Id).ToArray();
        var lines = (await db.OpeningLines.AsNoTracking().Where(x => x.StoreId == storeId && batchIds.Contains(x.BatchId))
            .OrderBy(x => x.Id).ToListAsync(ct)).ToLookup(x => x.BatchId);
        return new PagedResult<OpeningBatchResponse>(batches.Select(batch => ToResponse(batch, lines[batch.Id]
            .Select(ToResponse).ToArray(), includeLines: false)).ToArray(), page, pageSize, count);
    }

    public async Task<OpeningBatchResponse> GetAsync(long id, long actorId, CancellationToken ct)
    {
        await RequireAdminAsync(actorId, ct);
        var storeId = await RequireStoreAsync(ct);
        var batch = await FindBatchAsync(storeId, id, ct);
        var lines = await LoadLinesAsync(storeId, id, ct);
        var preview = await LoadPreviewAsync(batch, ct);
        return ToResponse(batch, lines.Select(ToResponse).ToArray()) with
        {
            ReviewedLines = preview?.Lines.Select(x => x.Original!).ToArray(),
            PreviewLines = preview?.Lines
        };
    }

    public async Task<OpeningBatchResponse> PostAsync(long id, OpeningPostRequest request, long actorId, Guid key, CancellationToken ct)
    {
        if (request.ExpectedVersion is not { Length: 8 })
            throw new OperationFailure(422, "invalid_row_version", "expectedVersion");

        var storeId = await RequireStoreAsync(ct);
        await RequireAdminAsync(actorId, ct);
        return await posting.ExecuteAsync(storeId, actorId, PostOperation, key, new { id, request }, async transactionCt =>
        {
            await RequireAdminAsync(actorId, transactionCt);
            var batch = await FindBatchAsync(storeId, id, transactionCt);
            if (batch.Status != 0)
                throw new OperationFailure(409, "opening_batch_not_draft");
            if (!request.ExpectedVersion.AsSpan().SequenceEqual(batch.RowVersion))
                throw new OperationFailure(409, "stale_row_version", "expectedVersion");
            db.OpeningBatches.Attach(batch);
            db.Entry(batch).Property(x => x.RowVersion).OriginalValue = request.ExpectedVersion;

            var lines = await LoadLinesAsync(storeId, id, transactionCt);
            var storedPreview = await LoadPreviewAsync(batch, transactionCt)
                ?? throw new OperationFailure(409, "opening_preview_unavailable");
            var source = storedPreview.Lines.Select(x => x.Original!).ToArray();
            if (request.ReviewedLines is { } reviewed && !reviewed.SequenceEqual(source))
                throw new OperationFailure(409, "opening_review_mismatch", "reviewedLines");
            var checkedRows = await ValidateAsync(storeId, batch.BusinessDate, source, transactionCt);
            if (checkedRows.Any(row => row.Errors.Count != 0) ||
                !checkedRows.Select(x => x.Normalized).SequenceEqual(lines.Select(ToResponse)) ||
                !checkedRows.Select(x => (x.BaseUnitId, x.FactorToBase))
                    .SequenceEqual(storedPreview.Lines.Select(x => (x.BaseUnitId, x.FactorToBase))))
                throw new OperationFailure(409, "opening_preview_stale", "lines");

            var now = clock.GetUtcNow().UtcDateTime;
            await PostLinesAsync(batch, lines, actorId, now, transactionCt);
            batch.Number = await ReserveNumberAsync(storeId, batch.BusinessDate.Year, transactionCt);
            batch.Status = Posted;
            batch.PostedByUserId = actorId;
            batch.PostedAtUtc = now;
            var correlationId = Guid.TryParseExact(Activity.Current?.TraceId.ToString(), "N", out var traceId) ? traceId : Guid.NewGuid();
            db.AuditLogs.Add(AdministrationAudit.Create(storeId, actorId, "OpeningPosted", "OpeningBatch", batch.Id, correlationId, now));
            await db.SaveChangesAsync(transactionCt);
            return ToResponse(batch, lines.Select(ToResponse).ToArray());
        }, ct, result => result.Id.ToString(CultureInfo.InvariantCulture));
    }

    private async Task<OpeningPreviewResponse?> LoadPreviewAsync(OpeningBatch batch, CancellationToken ct)
    {
        var reference = batch.Id.ToString(CultureInfo.InvariantCulture);
        var result = await db.IdempotencyRequests.AsNoTracking().Where(x => x.StoreId == batch.StoreId &&
            x.UserId == batch.CreatedByUserId && x.Operation == PreviewOperation && x.ResultRef == reference)
            .Select(x => x.ResultJson).SingleOrDefaultAsync(ct);
        return result is null ? null : JsonSerializer.Deserialize<OpeningPreviewResponse>(result, PostingTransaction.JsonOptions);
    }

    private async Task<OpeningBatch> FindBatchAsync(long storeId, long id, CancellationToken ct) =>
        await db.OpeningBatches.AsNoTracking().SingleOrDefaultAsync(x => x.StoreId == storeId && x.Id == id, ct)
        ?? throw new OperationFailure(404, "opening_batch_not_found");

    private Task<List<OpeningLine>> LoadLinesAsync(long storeId, long id, CancellationToken ct) =>
        db.OpeningLines.AsNoTracking().Where(x => x.StoreId == storeId && x.BatchId == id).OrderBy(x => x.Id).ToListAsync(ct);

    private async Task<long> RequireStoreAsync(CancellationToken ct) =>
        (await AdministrationStore.FindAsync(db, ct))?.Id ?? throw new OperationFailure(503, "single_store_required");

    public async Task RequireAdminAsync(long userId, CancellationToken ct)
    {
        var isAdmin = await (from user in db.Users
                            join userRole in db.UserRoles on user.Id equals userRole.UserId
                            join role in db.Roles on userRole.RoleId equals role.Id
                            where user.Id == userId && user.IsActive && !user.MustChangePassword && role.Code == "Admin"
                            select userRole).AnyAsync(ct);
        if (!isAdmin)
            throw new OperationFailure(403, "opening_admin_required");
    }

    private async Task<string> ReserveNumberAsync(long storeId, int year, CancellationToken ct)
    {
        var counter = await db.DocumentCounters.SingleOrDefaultAsync(x =>
            x.StoreId == storeId && x.DocType == CounterType && x.BusinessYear == year, ct);
        if (counter is null)
        {
            counter = new DocumentCounter { StoreId = storeId, DocType = CounterType, BusinessYear = (short)year };
            db.DocumentCounters.Add(counter);
        }

        var sequence = counter.NextNumber;
        if (sequence == long.MaxValue)
            throw new OperationFailure(409, "opening_number_exhausted");
        counter.NextNumber++;
        return FormattableString.Invariant($"SD-{year:D4}-{sequence:D6}");
    }

    private void CheckRequest(DateOnly businessDate, string? note, IReadOnlyList<OpeningLineRequest>? lines)
    {
        var vietnamToday = DateOnly.FromDateTime(clock.GetUtcNow().ToOffset(TimeSpan.FromHours(7)).DateTime);
        if (businessDate == default || businessDate > vietnamToday)
            throw new OperationFailure(422, "invalid_business_date", "businessDate");
        if (Clean(note)?.Length > 1000)
            throw new OperationFailure(422, "value_too_long", "note");
        if (lines is null || lines.Count is 0 or > MaxRows)
            throw new OperationFailure(422, "invalid_opening_line_count", "lines");
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static OpeningTotals Totals(IEnumerable<OpeningLineResponse> valid, int lineCount)
    {
        var lines = valid.ToArray();
        return new OpeningTotals(lineCount, lines.Length, lineCount - lines.Length,
            lines.Sum(x => x.QuantityBase ?? 0), lines.Where(x => x.Kind == OpeningKind.Stock).Sum(x => x.ValueVnd),
            lines.Where(x => x.Kind == OpeningKind.Receivable).Sum(x => x.ValueVnd),
            lines.Where(x => x.Kind == OpeningKind.Payable).Sum(x => x.ValueVnd),
            lines.Where(x => x.Kind == OpeningKind.Cash).Sum(x => x.ValueVnd));
    }

    private static OpeningBatchResponse ToResponse(OpeningBatch batch, IReadOnlyList<OpeningLineResponse> lines,
        bool includeLines = true) =>
        new(batch.Id, batch.Number, batch.BusinessDate, batch.Status, batch.Note, batch.RowVersion,
            DateTime.SpecifyKind(batch.CreatedAtUtc, DateTimeKind.Utc),
            batch.PostedAtUtc is { } posted ? DateTime.SpecifyKind(posted, DateTimeKind.Utc) : null,
            includeLines ? lines : [], Totals(lines, lines.Count));

    private static OpeningLineResponse ToResponse(OpeningLine line) =>
        new((OpeningKind)line.Kind, line.ProductId, line.WarehouseId, line.QuantityBase, line.PartnerId,
            line.CashAccountId, line.ValueVnd, line.DueDate, line.SourceRef);

    private static OpeningLine ToEntity(long storeId, long batchId, OpeningLineResponse line) =>
        new()
        {
            StoreId = storeId, BatchId = batchId, Kind = (short)line.Kind, ProductId = line.ProductId,
            WarehouseId = line.WarehouseId, QuantityBase = line.QuantityBase, PartnerId = line.PartnerId,
            CashAccountId = line.CashAccountId, ValueVnd = line.ValueVnd, DueDate = line.DueDate, SourceRef = line.SourceRef
        };
}
