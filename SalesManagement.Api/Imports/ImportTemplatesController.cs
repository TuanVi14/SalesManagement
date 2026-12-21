using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SalesManagement.Api.Authentication;

namespace SalesManagement.Api.Imports;

[ApiController]
[Route("api/v1/imports/templates")]
[Authorize]
public sealed class ImportTemplatesController : ControllerBase
{
    [HttpGet("{kind}")]
    public IActionResult Download(string kind)
    {
        if (!User.HasClaim(AccessTokens.PermissionClaim, "CatalogRead") &&
            !User.HasClaim(AccessTokens.PermissionClaim, "CatalogWrite"))
            return Forbid();
        if (!ImportTemplates.TryGet(kind, out var content))
            return NotFound();
        return File(content, "text/csv; charset=utf-8", $"salesmanagement-{kind}-v1.csv");
    }
}
