using System.Globalization;
using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SalesManagement.Api.Catalog;
using SalesManagement.Api.Opening;
using SalesManagement.Contracts.Imports;

namespace SalesManagement.Api.Imports;

[ApiController]
[Route("api/v1/imports")]
public sealed class ImportController(ImportService service) : ControllerBase
{
    private long Actor => long.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), NumberStyles.None,
        CultureInfo.InvariantCulture, out var id) ? id : throw new OperationFailure(401, "invalid_session");

    [HttpPost]
    [Authorize(Policy = "CatalogWrite")]
    [RequestSizeLimit(ImportFileReader.MaxFileBytes + 65536)]
    public async Task<IActionResult> Preview([FromForm] string kind, [FromForm] IFormFile file, CancellationToken ct)
    {
        try
        {
            if (file is null || file.Length is <= 0 or > ImportFileReader.MaxFileBytes)
                throw new OperationFailure(422, "invalid_file", "file");
            await using var input = file.OpenReadStream();
            using var memory = new MemoryStream();
            await input.CopyToAsync(memory, ct);
            if (memory.Length > ImportFileReader.MaxFileBytes)
                throw new OperationFailure(422, "invalid_file", "file");
            var prefix = System.Text.Encoding.UTF8.GetBytes("import-v1:" + kind + ":");
            using var digest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            digest.AppendData(prefix);
            digest.AppendData(memory.ToArray());
            var hash = Convert.ToHexString(digest.GetHashAndReset());
            memory.Position = 0;
            var rows = await ImportFileReader.ReadAsync(memory, ct);
            return Ok(await service.CreateAsync(kind, hash, rows, Actor, ct));
        }
        catch (InvalidDataException) { return Error(422, "invalid_file", "file"); }
        catch (System.Xml.XmlException) { return Error(422, "invalid_file", "file"); }
        catch (OperationFailure error) { return Error(error.Status, error.Code, error.Field); }
        catch (CatalogFailure error) { return Error(error.Status, error.Code, error.Field); }
    }

    [HttpGet("{id:long}")]
    [Authorize(Policy = "CatalogRead")]
    public async Task<IActionResult> Get(long id, CancellationToken ct)
    {
        try { return Ok(await service.GetAsync(id, ct)); }
        catch (OperationFailure error) { return Error(error.Status, error.Code, error.Field); }
    }

    [HttpGet]
    [Authorize(Policy = "CatalogRead")]
    public async Task<IActionResult> List([FromQuery] int page = 1, [FromQuery] int pageSize = 50,
        CancellationToken ct = default)
    {
        if (page is < 1 or > 1000000 || pageSize is < 1 or > 200)
            return Error(422, "invalid_pagination", "page");
        try { return Ok(await service.ListAsync(page, pageSize, ct)); }
        catch (OperationFailure error) { return Error(error.Status, error.Code, error.Field); }
    }

    [HttpPost("{id:long}/commit")]
    [Authorize(Policy = "CatalogWrite")]
    public async Task<IActionResult> Commit(long id, [FromHeader(Name = "Idempotency-Key")] string key,
        ImportCommitRequest request, CancellationToken ct)
    {
        try
        {
            if (!Guid.TryParse(key, out var parsed) || parsed == Guid.Empty)
                throw new OperationFailure(422, "idempotency_key_required", "idempotencyKey");
            return Ok(await service.CommitAsync(id, request, parsed, Actor, ct));
        }
        catch (OperationFailure error) { return Error(error.Status, error.Code, error.Field); }
        catch (CatalogFailure error) { return Error(error.Status, error.Code, error.Field); }
    }

    private IActionResult Error(int status, string code, string? field)
    {
        var values = new Dictionary<string, object?> { ["code"] = code };
        if (field is not null) values["fieldErrors"] = new Dictionary<string, string[]> { [field] = [code] };
        return Problem(statusCode: status, extensions: values);
    }
}
