using BTQMS.Application.DTOs;
using BTQMS.Domain.Exceptions;
using BTQMS.Domain.Interfaces;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace BTQMS.Application.Services;

// ── Payment Gateway Service ───────────────────────────────────────────────────
// Integrates with the acquiring bank's card terminal / payment gateway.
// Q7 (acquiring bank) is still TBD per project decisions — this is built as an
// abstraction so any gateway (Mada, Geidea, PayTabs, Moyasar, etc.) can be
// plugged in via IPaymentGatewayProvider without changing calling code.
public interface IPaymentGatewayService
{
    Task<PaymentGatewayResponse> AuthorizePaymentAsync(
        PaymentGatewayRequest req, CancellationToken ct = default);
    Task<bool> RefundPaymentAsync(
        string gatewayReference, decimal amount, CancellationToken ct = default);
}

// ── Provider abstraction — swap implementation once bank is selected ─────────
public interface IPaymentGatewayProvider
{
    string ProviderName { get; }
    Task<PaymentGatewayResponse> ChargeAsync(PaymentGatewayRequest req, CancellationToken ct);
    Task<bool> RefundAsync(string gatewayReference, decimal amount, CancellationToken ct);
}

public class PaymentGatewayService : IPaymentGatewayService
{
    private readonly IPaymentGatewayProvider          _provider;
    private readonly ILogger<PaymentGatewayService>   _logger;

    public PaymentGatewayService(IPaymentGatewayProvider provider,
        ILogger<PaymentGatewayService> logger)
    {
        _provider = provider;
        _logger   = logger;
    }

    public async Task<PaymentGatewayResponse> AuthorizePaymentAsync(
        PaymentGatewayRequest req, CancellationToken ct = default)
    {
        if (req.Amount <= 0)
            throw new DomainException("Payment amount must be greater than zero.");

        _logger.LogInformation(
            "Authorizing {Method} payment of SAR {Amount} via {Provider} for {Reference}",
            req.Method, req.Amount, _provider.ProviderName, req.MerchantReference);

        var response = await _provider.ChargeAsync(req, ct);

        if (!response.IsApproved)
        {
            _logger.LogWarning(
                "Payment declined for {Reference}: {Reason}",
                req.MerchantReference, response.DeclineReason);
        }

        return response;
    }

    public async Task<bool> RefundPaymentAsync(string gatewayReference,
        decimal amount, CancellationToken ct = default)
    {
        _logger.LogInformation(
            "Refunding SAR {Amount} for gateway reference {Reference}",
            amount, gatewayReference);

        return await _provider.RefundAsync(gatewayReference, amount, ct);
    }
}

// ── Manual / Standalone Terminal Provider (Phase 1 default) ──────────────────
// For boutiques using a standalone bank-provided Mada terminal (not integrated).
// Cashier manually enters the authorisation code printed on the terminal slip.
// This is the recommended Phase 1 approach until Q7 (acquiring bank) is finalised
// and a proper payment gateway SDK/API integration is built.
public class ManualTerminalProvider : IPaymentGatewayProvider
{
    public string ProviderName => "Manual Terminal Entry";

    public Task<PaymentGatewayResponse> ChargeAsync(PaymentGatewayRequest req,
        CancellationToken ct)
    {
        // No actual gateway call — the cashier has already run the card on a
        // standalone terminal and is recording the printed auth code via the
        // POS payment screen's "Reference" field. This provider simply
        // validates the reference was supplied and "approves" the record.
        if (string.IsNullOrWhiteSpace(req.MerchantReference))
            return Task.FromResult(new PaymentGatewayResponse(
                false, "", null, null, null,
                "Authorisation code is required for manual terminal entry.",
                ""));

        return Task.FromResult(new PaymentGatewayResponse(
            IsApproved:       true,
            AuthCode:         req.MerchantReference,
            RRN:              null,
            CardLast4:        null,
            CardScheme:       req.Method,
            DeclineReason:    null,
            GatewayReference: $"MANUAL-{Guid.NewGuid():N}"[..16]));
    }

    public Task<bool> RefundAsync(string gatewayReference, decimal amount,
        CancellationToken ct)
    {
        // Manual refunds are processed on the physical terminal by the cashier.
        // This just confirms the refund was recorded in BTQMS.
        return Task.FromResult(true);
    }
}

// ── Example: Moyasar Provider (commented reference implementation) ───────────
// Uncomment and configure once the acquiring bank / gateway is selected (Q7).
/*
public class MoyasarPaymentProvider : IPaymentGatewayProvider
{
    private readonly HttpClient    _http;
    private readonly IConfiguration _config;

    public string ProviderName => "Moyasar";

    public MoyasarPaymentProvider(HttpClient http, IConfiguration config)
    {
        _http   = http;
        _config = config;
    }

    public async Task<PaymentGatewayResponse> ChargeAsync(
        PaymentGatewayRequest req, CancellationToken ct)
    {
        var apiKey = _config["PaymentGateway:Moyasar:SecretKey"];
        _http.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue(
                "Basic", Convert.ToBase64String(
                    System.Text.Encoding.UTF8.GetBytes($"{apiKey}:")));

        var payload = new
        {
            amount       = (int)(req.Amount * 100), // halalas
            currency     = req.CurrencyCode,
            description  = req.MerchantReference,
            source       = new { type = "creditcard" } // populated by terminal SDK
        };

        var response = await _http.PostAsJsonAsync(
            "https://api.moyasar.com/v1/payments", payload, ct);

        // Parse response, map to PaymentGatewayResponse...
        throw new NotImplementedException("Configure once Moyasar is selected.");
    }

    public Task<bool> RefundAsync(string gatewayReference, decimal amount,
        CancellationToken ct) => throw new NotImplementedException();
}
*/
