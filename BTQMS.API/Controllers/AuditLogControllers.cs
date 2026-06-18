using BTQMS.Application.DTOs;
using BTQMS.Application.Services;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BTQMS.API.Controllers;

// ── Audit Log Controller ──────────────────────────────────────────────────────
[Route("api/audit-log")]
[Authorize(Roles = "Owner,Manager")]
public class AuditLogController : BmsBaseController
{
    private readonly IAuditLogService _auditSvc;

    public AuditLogController(IAuditLogService auditSvc)
        => _auditSvc = auditSvc;

    /// <summary>
    /// Get audit log entries — filterable by entity, user, action, and date range.
    /// Owner and Manager only.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> Get(
        [FromQuery] string?   entityType,
        [FromQuery] string?   entityId,
        [FromQuery] int?      userId,
        [FromQuery] string?   action,
        [FromQuery] DateTime? from,
        [FromQuery] DateTime? to,
        [FromQuery] int       page     = 1,
        [FromQuery] int       pageSize = 50,
        CancellationToken ct = default)
    {
        if (pageSize > 200) pageSize = 200;

        var query = new AuditLogQueryParams(
            entityType, entityId, userId, action, from, to, page, pageSize);

        var result = await _auditSvc.GetAsync(query, ct);
        return Ok(ApiResponse<PagedResult<AuditLogDto>>.Ok(result));
    }

    /// <summary>
    /// Get audit log for a specific entity — e.g. all changes to Product 5.
    /// </summary>
    [HttpGet("{entityType}/{entityId}")]
    public async Task<IActionResult> GetByEntity(
        string entityType, string entityId,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 50,
        CancellationToken ct = default)
    {
        var query = new AuditLogQueryParams(
            entityType, entityId, null, null, null, null, page, pageSize);

        var result = await _auditSvc.GetAsync(query, ct);
        return Ok(ApiResponse<PagedResult<AuditLogDto>>.Ok(result));
    }

    /// <summary>Get audit log for a specific user.</summary>
    [HttpGet("user/{userId:int}")]
    public async Task<IActionResult> GetByUser(int userId,
        [FromQuery] DateTime? from, [FromQuery] DateTime? to,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 50,
        CancellationToken ct = default)
    {
        var query = new AuditLogQueryParams(
            null, null, userId, null, from, to, page, pageSize);

        var result = await _auditSvc.GetAsync(query, ct);
        return Ok(ApiResponse<PagedResult<AuditLogDto>>.Ok(result));
    }
}
