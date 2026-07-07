using BTQMS.Application.Services;
using BTQMS.Domain.Notifications;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using System.Net.Http.Json;

namespace BTQMS.Infrastructure.Services;

// ── Email Notification Provider ───────────────────────────────────────────────
// Uses Azure Communication Services (already wired in Sprint 5)
public class EmailNotificationProvider : INotificationProvider
{
    private readonly IEmailService             _emailSvc;
    private readonly IConfiguration            _config;
    private readonly ILogger<EmailNotificationProvider> _logger;

    public NotificationChannel Channel   => NotificationChannel.Email;
    public bool IsEnabled => true;
    //    !string.IsNullOrWhiteSpace(
    //        _config["Azure:CommunicationServices:ConnectionString"]) &&
    //    !_config["Azure:CommunicationServices:ConnectionString"]!
    //        .StartsWith("REPLACE");

    public EmailNotificationProvider(IEmailService emailSvc,
        IConfiguration config,
        ILogger<EmailNotificationProvider> logger)
    {
        _emailSvc = emailSvc;
        _config   = config;
        _logger   = logger;
    }

    public async Task<ChannelResult> SendAsync(NotificationRequest request,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.ToEmail))
            return Fail("Email address is required.");

        try
        {
            await _emailSvc.SendReceiptEmailAsync(
                request.ToEmail,
                request.Subject,
                0m,                   // amount not needed — subject already has it
                request.Attachment ?? Array.Empty<byte>(),
                ct);

            _logger.LogInformation(
                "Email sent to {Email} — {Subject}", request.ToEmail, request.Subject);

            return new ChannelResult
            {
                Channel   = Channel,
                IsSuccess = true,
                MessageId = Guid.NewGuid().ToString("N")[..12]
            };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Email failed to {Email}", request.ToEmail);
            return Fail(ex.Message);
        }
    }

    private ChannelResult Fail(string error) => new()
    {
        Channel = Channel, IsSuccess = false, Error = error
    };
}

// ── SMS Notification Provider ─────────────────────────────────────────────────
// Uses Taqnyat (Saudi SMS gateway — most common for KSA boutiques)
// Can swap to Unifonic, Twilio, or any other provider by changing this class only
public class SMSNotificationProvider : INotificationProvider
{
    private readonly IConfiguration          _config;
    private readonly ILogger<SMSNotificationProvider> _logger;
    private readonly HttpClient              _http;

    public NotificationChannel Channel   => NotificationChannel.SMS;
    public bool                IsEnabled =>
        !string.IsNullOrWhiteSpace(_config["SMS:Taqnyat:Token"]) &&
        !_config["SMS:Taqnyat:Token"]!.StartsWith("REPLACE");

    public SMSNotificationProvider(IConfiguration config,
        IHttpClientFactory httpFactory,
        ILogger<SMSNotificationProvider> logger)
    {
        _config = config;
        _logger = logger;
        _http   = httpFactory.CreateClient("Taqnyat");
    }

    public async Task<ChannelResult> SendAsync(NotificationRequest request,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.ToPhone))
            return Fail("Phone number is required.");

        var token   = _config["SMS:Taqnyat:Token"]!;
        var sender  = _config["SMS:Taqnyat:SenderName"] ?? "BTQMS";
        var phone   = FormatPhone(request.ToPhone);

        try
        {
            var payload = new
            {
                recipients = new[] { phone },
                body       = request.Body,
                sender     = sender
            };

            _http.DefaultRequestHeaders.Clear();
            _http.DefaultRequestHeaders.Add("Authorization", $"Bearer {token}");

            var response = await _http.PostAsJsonAsync(
                "https://api.taqnyat.sa/v1/messages", payload, ct);

            if (response.IsSuccessStatusCode)
            {
                var content = await response.Content.ReadAsStringAsync(ct);
                _logger.LogInformation(
                    "SMS sent to {Phone} via Taqnyat", phone);

                return new ChannelResult
                {
                    Channel   = Channel,
                    IsSuccess = true,
                    MessageId = content
                };
            }

            var error = await response.Content.ReadAsStringAsync(ct);
            _logger.LogWarning("SMS failed to {Phone}: {Error}", phone, error);
            return Fail($"Taqnyat error: {response.StatusCode} — {error}");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "SMS failed to {Phone}", phone);
            return Fail(ex.Message);
        }
    }

    // Normalise to E.164 format for Saudi numbers
    // +966501234567 or 0501234567 or 501234567 → +966501234567
    private static string FormatPhone(string phone)
    {
        phone = phone.Trim().Replace(" ", "").Replace("-", "");
        if (phone.StartsWith("+")) return phone;
        if (phone.StartsWith("00966")) return "+" + phone[2..];
        if (phone.StartsWith("966"))   return "+" + phone;
        if (phone.StartsWith("0"))     return "+966" + phone[1..];
        return "+966" + phone;
    }

    private ChannelResult Fail(string error) => new()
    {
        Channel = Channel, IsSuccess = false, Error = error
    };
}

// ── WhatsApp Provider (Phase 2 stub) ─────────────────────────────────────────
// Ready to implement when WhatsApp Business API is provisioned
public class WhatsAppNotificationProvider : INotificationProvider
{
    public NotificationChannel Channel   => NotificationChannel.WhatsApp;
    public bool                IsEnabled => false; // Enable in Phase 2

    public Task<ChannelResult> SendAsync(NotificationRequest request,
        CancellationToken ct = default)
    {
        return Task.FromResult(new ChannelResult
        {
            Channel   = Channel,
            IsSuccess = false,
            Error     = "WhatsApp provider not yet implemented — Phase 2."
        });
    }
}
