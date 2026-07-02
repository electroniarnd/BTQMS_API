using BTQMS.Application.DTOs;
using BTQMS.Application.Services;
using BTQMS.Domain.Interfaces;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BTQMS.API.Controllers;


// ── Customers Controller ──────────────────────────────────────────────────────
[Route("api/customers")]
[Authorize]
public class CustomersControllerV2 : BmsBaseController
{
    private readonly ICustomerService _customerSvc;

    public CustomersControllerV2(ICustomerService customerSvc)
        => _customerSvc = customerSvc;

    /// <summary>
    /// Get all customers — paginated.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> GetAll(
        [FromQuery] string? search,
        [FromQuery] int     page     = 1,
        [FromQuery] int     pageSize = 50,
        CancellationToken ct = default)
    {
        var result = await _customerSvc.GetAllAsync(search, page, pageSize, ct);
        return Ok(ApiResponse<PagedResult<CustomerDto>>.Ok(result));
    }

    /// <summary>
    /// Get customer by phone number — primary POS loyalty lookup.
    /// </summary>
    [HttpGet("by-phone/{phone}")]
    public async Task<IActionResult> GetByPhone(string phone, CancellationToken ct)
    {
        var result = await _customerSvc.GetByPhoneSearchAsync(phone, ct);
        return Ok(ApiResponse<IEnumerable<CustomerDto>>.Ok(result));
    }

    /// <summary>
    /// Get customer by ID.
    /// </summary>
    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetById(int id, CancellationToken ct)
    {
        var result = await _customerSvc.GetByIdAsync(id, ct);
        return Ok(ApiResponse<CustomerDto>.Ok(result));
    }

    /// <summary>
    /// Create a new customer / enrol in loyalty programme.
    /// </summary>
    [HttpPost]
    public async Task<IActionResult> Create(
        [FromBody] CreateCustomerRequest req, CancellationToken ct)
    {
        var result = await _customerSvc.CreateAsync(req, ct);
        return CreatedAtAction(nameof(GetById), new { id = result.CustomerId },
            ApiResponse<CustomerDto>.Ok(result));
    }

    /// <summary>
    /// Update customer details.
    /// </summary>
    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id,
        [FromBody] UpdateCustomerRequest req, CancellationToken ct)
    {
        var result = await _customerSvc.UpdateAsync(id, req, ct);
        return Ok(ApiResponse<CustomerDto>.Ok(result));
    }

    /// <summary>
    /// Get customer loyalty points balance and history.
    /// </summary>
    [HttpGet("{id:int}/loyalty")]
    public async Task<IActionResult> GetLoyalty(int id, CancellationToken ct)
    {
        var result = await _customerSvc.GetLoyaltyAsync(id, ct);
        return Ok(ApiResponse<CustomerLoyaltyDto>.Ok(result));
    }

    /// <summary>
    /// Redeem loyalty points at POS.
    /// </summary>
    [HttpPost("{id:int}/loyalty/redeem")]
    public async Task<IActionResult> RedeemPoints(int id,
        [FromBody] RedeemPointsRequest req, CancellationToken ct)
    {
        var result = await _customerSvc.RedeemPointsAsync(id, req.Points, ct);
        return Ok(ApiResponse<CustomerLoyaltyDto>.Ok(result));
    }
}
