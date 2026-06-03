using BTQMS.Application.DTOs;
using BTQMS.Application.Services;
using BTQMS.Infrastructure.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BTQMS.API.Controllers;

// ── Base controller ───────────────────────────────────────────────────────────
[ApiController]
[Produces("application/json")]
public abstract class BmsBaseController : ControllerBase
{
    protected int CurrentUserId =>
        int.TryParse(User.FindFirst("sub")?.Value, out var id) ? id : 0;
    protected string CurrentUserRole =>
        User.FindFirst("role")?.Value ?? "";
    protected int CurrentBranchId =>
        int.TryParse(User.FindFirst("branchId")?.Value, out var id) ? id : 1;
}

// ── Auth controller ───────────────────────────────────────────────────────────
[Route("api/auth")]
public class AuthController : BmsBaseController
{
    private readonly IAuthService _auth;
    public AuthController(IAuthService auth) => _auth = auth;

    /// <summary>Login and receive JWT access + refresh tokens.</summary>
    [HttpPost("login")]
    [AllowAnonymous]
    public async Task<IActionResult> Login([FromBody] LoginRequest req,
        CancellationToken ct)
    {
        var result = await _auth.LoginAsync(req, ct);
        return Ok(ApiResponse<LoginResponse>.Ok(result));
    }

    /// <summary>Refresh access token using refresh token cookie.</summary>
    [HttpPost("refresh")]
    [AllowAnonymous]
    public async Task<IActionResult> Refresh([FromBody] RefreshTokenRequest req,
        CancellationToken ct)
    {
        var result = await _auth.RefreshAsync(req.RefreshToken, ct);
        return Ok(ApiResponse<LoginResponse>.Ok(result));
    }

    /// <summary>Logout — invalidate refresh token.</summary>
    [HttpPost("logout")]
    [Authorize]
    public async Task<IActionResult> Logout(CancellationToken ct)
    {
        await _auth.LogoutAsync(CurrentUserId, ct);
        return Ok(ApiResponse<string>.Ok("Logged out."));
    }
}

// ── POS controller ────────────────────────────────────────────────────────────
[Route("api/pos")]
[Authorize]
public class PosController : BmsBaseController
{
    private readonly IPosService _pos;
    public PosController(IPosService pos) => _pos = pos;

    /// <summary>Look up a product variant by barcode — called on every scan.</summary>
    [HttpGet("barcode/{barcode}")]
    public async Task<IActionResult> GetByBarcode(string barcode, CancellationToken ct)
    {
        // Implemented in ProductsController — redirect for clarity
        return NotFound();
    }

    /// <summary>Create a new transaction (open a sale).</summary>
    [HttpPost("transactions")]
    public async Task<IActionResult> CreateTransaction(
        [FromBody] CreateTransactionRequest req, CancellationToken ct)
    {
        var result = await _pos.CreateTransactionAsync(req, ct);
        return CreatedAtAction(nameof(GetTransaction),
            new { txnId = result.TxnId },
            ApiResponse<TransactionDto>.Ok(result));
    }

    /// <summary>Get a transaction by ID.</summary>
    [HttpGet("transactions/{txnId:int}")]
    public IActionResult GetTransaction(int txnId) =>
        Ok();  // TODO: implement

    /// <summary>Process payment and complete the sale.</summary>
    [HttpPost("transactions/{txnId:int}/payment")]
    public async Task<IActionResult> ProcessPayment(int txnId,
        [FromBody] ProcessPaymentRequest req, CancellationToken ct)
    {
        var result = await _pos.ProcessPaymentAsync(txnId, req, ct);
        return Ok(ApiResponse<CompletedSaleDto>.Ok(result));
    }

    /// <summary>Void an open transaction. Manager only.</summary>
    [HttpPost("transactions/{txnId:int}/void")]
    [Authorize(Roles = "Owner,Manager")]
    public async Task<IActionResult> VoidTransaction(int txnId,
        [FromBody] VoidTransactionRequest req, CancellationToken ct)
    {
        await _pos.VoidTransactionAsync(txnId, req.Reason, CurrentUserId, ct);
        return Ok(ApiResponse<string>.Ok("Transaction voided."));
    }
}

public record VoidTransactionRequest(string Reason);

// ── Products controller ───────────────────────────────────────────────────────
[Route("api/products")]
[Authorize]
public class ProductsController : BmsBaseController
{
    // TODO: Inject IProductService
    // Full CRUD: GET /list, GET /{id}, POST /, PUT /{id}, DELETE /{id}
    // GET /variants, POST /variants, GET /by-barcode/{barcode}

    [HttpGet("by-barcode/{barcode}")]
    public IActionResult GetByBarcode(string barcode) =>
        Ok();  // TODO: implement — returns VariantDto with stock level

    [HttpGet]
    public IActionResult GetAll() =>
        Ok();  // TODO: implement

    [HttpPost]
    [Authorize(Roles = "Owner,Manager")]
    public IActionResult Create([FromBody] CreateProductRequest req) =>
        Ok();  // TODO: implement

    [HttpPost("variants")]
    [Authorize(Roles = "Owner,Manager")]
    public IActionResult CreateVariant([FromBody] CreateVariantRequest req) =>
        Ok();  // TODO: implement
}

// ── GRN controller ────────────────────────────────────────────────────────────
[Route("api/grn")]
[Authorize]
public class GrnController : BmsBaseController
{
    private readonly IGrnService _grn;
    public GrnController(IGrnService grn) => _grn = grn;

    /// <summary>Create a new GRN (pending confirmation).</summary>
    [HttpPost]
    [Authorize(Roles = "Owner,Manager,Clerk")]
    public async Task<IActionResult> Create([FromBody] CreateGRNRequest req,
        CancellationToken ct)
    {
        var result = await _grn.CreateAsync(req, ct);
        return CreatedAtAction(nameof(Get),
            new { grnId = result.GRNId },
            ApiResponse<GRNDto>.Ok(result));
    }

    [HttpGet("{grnId:int}")]
    public IActionResult Get(int grnId) =>
        Ok();  // TODO: implement

    /// <summary>Confirm GRN — updates stock levels immediately.</summary>
    [HttpPut("{grnId:int}/confirm")]
    [Authorize(Roles = "Owner,Manager,Clerk")]
    public async Task<IActionResult> Confirm(int grnId, CancellationToken ct)
    {
        var result = await _grn.ConfirmAsync(grnId, CurrentUserId, ct);
        return Ok(ApiResponse<GRNDto>.Ok(result));
    }
}

// ── Stock controller ──────────────────────────────────────────────────────────
[Route("api/stock")]
[Authorize]
public class StockController : BmsBaseController
{
    // TODO: Inject IStockService
    // GET /levels, GET /low-stock, POST /adjustment, POST /stocktake

    [HttpGet("levels")]
    public IActionResult GetLevels([FromQuery] int? branchId) =>
        Ok();  // TODO: implement

    [HttpGet("low-stock")]
    public IActionResult GetLowStock([FromQuery] int? branchId) =>
        Ok();  // TODO: implement

    [HttpPost("adjustment")]
    [Authorize(Roles = "Owner,Manager,Clerk")]
    public IActionResult CreateAdjustment([FromBody] StockAdjustmentRequest req) =>
        Ok();  // TODO: implement
}

// ── Reports controller ────────────────────────────────────────────────────────
[Route("api/reports")]
[Authorize(Roles = "Owner,Manager")]
public class ReportsController : BmsBaseController
{
    // TODO: Inject IReportService

    [HttpGet("sales-summary")]
    public IActionResult SalesSummary(
        [FromQuery] DateOnly from,
        [FromQuery] DateOnly to,
        [FromQuery] int branchId = 1) =>
        Ok();  // TODO: implement

    [HttpGet("stock-on-hand")]
    public IActionResult StockOnHand([FromQuery] int branchId = 1) =>
        Ok();  // TODO: implement

    [HttpGet("vat")]
    public IActionResult VatReport(
        [FromQuery] DateOnly from,
        [FromQuery] DateOnly to) =>
        Ok();  // TODO: implement

    [HttpGet("profit")]
    public IActionResult GrossProfit(
        [FromQuery] DateOnly from,
        [FromQuery] DateOnly to) =>
        Ok();  // TODO: implement
}

// ── Customers controller ──────────────────────────────────────────────────────
[Route("api/customers")]
[Authorize]
public class CustomersController : BmsBaseController
{
    [HttpGet("{phone}")]
    public IActionResult GetByPhone(string phone) =>
        Ok();  // TODO: implement

    [HttpPost]
    public IActionResult Create([FromBody] CreateCustomerRequest req) =>
        Ok();  // TODO: implement
}

// ── Receipts controller ───────────────────────────────────────────────────────
[Route("api/receipts")]
[Authorize]
public class ReceiptsController : BmsBaseController
{
    [HttpGet("{receiptNumber}")]
    public IActionResult Get(string receiptNumber) =>
        Ok();  // TODO: implement

    [HttpGet("{receiptNumber}/pdf")]
    public IActionResult GetPdf(string receiptNumber) =>
        Ok();  // TODO: implement

    [HttpPost("{receiptNumber}/email")]
    public IActionResult SendEmail(string receiptNumber,
        [FromQuery] string email) =>
        Ok();  // TODO: implement
}

// ── Settings controller ───────────────────────────────────────────────────────
[Route("api/settings")]
[Authorize(Roles = "Owner")]
public class SettingsController : BmsBaseController
{
    [HttpGet]
    public IActionResult Get() => Ok();  // TODO: implement

    [HttpPut]
    public IActionResult Update() => Ok();  // TODO: implement
}
