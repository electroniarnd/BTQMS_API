using BTQMS.Application.Services;
using BTQMS.Domain.Notifications;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using System.Net;
using System.Net.Mail;

namespace BTQMS.Infrastructure.Services;

// ── SMTP Email Service ────────────────────────────────────────────────────────
// Supports Gmail, Outlook/Hotmail, or any SMTP provider.
// Configure in appsettings.json under "Email:SMTP" section.
public class SmtpEmailService : IEmailService
{
    private readonly IConfiguration          _config;
    private readonly ILogger<SmtpEmailService> _logger;

    public SmtpEmailService(IConfiguration config,
        ILogger<SmtpEmailService> logger)
    {
        _config = config;
        _logger = logger;
    }

    public async Task SendReceiptEmailAsync(string toEmail, string receiptNumber,
        decimal amount, byte[] pdfAttachment, CancellationToken ct = default)
    {
        var settings = GetSmtpSettings();

        using var client  = BuildSmtpClient(settings);
        using var message = BuildMessage(
            settings,
            toEmail,
            subject:    $"Your Receipt {receiptNumber} — SAR {amount:F2}",
            htmlBody:   BuildReceiptHtml(receiptNumber, amount),
            attachment: pdfAttachment,
            attachName: $"{receiptNumber}.pdf");

        await client.SendMailAsync(message, ct);

        _logger.LogInformation(
            "Receipt email sent to {Email} for {Receipt}", toEmail, receiptNumber);
    }

    // ── Generic send method (used by EmailNotificationProvider) ──────────────
    public async Task SendAsync(string toEmail, string toName,
        string subject, string htmlBody,
        byte[]? attachment = null, string? attachName = null,
        CancellationToken ct = default)
    {
        var settings = GetSmtpSettings();

        using var client  = BuildSmtpClient(settings);
        using var message = BuildMessage(
            settings, toEmail, subject, htmlBody, attachment, attachName, toName);

        await client.SendMailAsync(message, ct);

        _logger.LogInformation("Email sent to {Email} — {Subject}", toEmail, subject);
    }

    // ── Build SMTP client ─────────────────────────────────────────────────────
    private SmtpClient BuildSmtpClient(SmtpSettings s) =>
        new(s.Host, s.Port)
        {
            EnableSsl   = s.EnableSsl,
            Credentials = new NetworkCredential(s.Username, s.Password),
            DeliveryMethod = SmtpDeliveryMethod.Network,
            Timeout     = 15000   // 15 seconds
        };

    // ── Build email message ───────────────────────────────────────────────────
    private static MailMessage BuildMessage(SmtpSettings settings,
        string toEmail, string subject, string htmlBody,
        byte[]? attachment, string? attachName,
        string? toName = null)
    {
        var from    = new MailAddress(settings.FromEmail, settings.FromName);
        var to      = new MailAddress(toEmail, toName ?? toEmail);
        var message = new MailMessage(from, to)
        {
            Subject    = subject,
            Body       = htmlBody,
            IsBodyHtml = true
        };

        if (attachment != null && attachment.Length > 0 && attachName != null)
        {
            var stream = new MemoryStream(attachment);
            message.Attachments.Add(
                new Attachment(stream, attachName, "application/pdf"));
        }

        return message;
    }

    // ── Read SMTP settings from appsettings ───────────────────────────────────
    private SmtpSettings GetSmtpSettings()
    {
        var host     = _config["Email:SMTP:Host"]
            ?? throw new InvalidOperationException("Email:SMTP:Host not configured.");
        var port     = int.TryParse(_config["Email:SMTP:Port"], out var p) ? p : 587;
        var username = _config["Email:SMTP:Username"]
            ?? throw new InvalidOperationException("Email:SMTP:Username not configured.");
        var password = _config["Email:SMTP:Password"]
            ?? throw new InvalidOperationException("Email:SMTP:Password not configured.");
        var fromEmail = _config["Email:SMTP:FromEmail"] ?? username;
        var fromName  = _config["Email:SMTP:FromName"]  ?? "BTQMS Boutique";
        var enableSsl = bool.TryParse(_config["Email:SMTP:EnableSsl"], out var ssl) && ssl;

        return new SmtpSettings(host, port, username, password,
            fromEmail, fromName, enableSsl);
    }

    // ── HTML body builders ────────────────────────────────────────────────────
    private static string BuildReceiptHtml(string receiptNumber, decimal amount) => $@"
<!DOCTYPE html>
<html>
<head>
  <meta charset='utf-8'>
  <style>
    body {{ font-family: Arial, sans-serif; background: #f9f9f9; margin: 0; padding: 20px; }}
    .card {{ background: #fff; border-radius: 8px; max-width: 480px;
             margin: 0 auto; padding: 32px; box-shadow: 0 2px 8px rgba(0,0,0,0.08); }}
    .header {{ text-align: center; margin-bottom: 24px; }}
    .logo {{ color: #AD1457; font-size: 24px; font-weight: bold; }}
    .receipt-num {{ color: #666; font-size: 14px; margin-top: 4px; }}
    .amount {{ text-align: center; font-size: 32px; font-weight: bold;
               color: #AD1457; margin: 20px 0; }}
    .message {{ color: #444; font-size: 15px; line-height: 1.6; }}
    .ar {{ text-align: right; direction: rtl; color: #666;
           font-size: 14px; margin-top: 16px; }}
    .footer {{ text-align: center; color: #999; font-size: 12px; margin-top: 24px; }}
    hr {{ border: none; border-top: 1px solid #eee; margin: 20px 0; }}
  </style>
</head>
<body>
  <div class='card'>
    <div class='header'>
      <div class='logo'>BTQMS Boutique</div>
      <div class='receipt-num'>Receipt #{receiptNumber}</div>
    </div>
    <div class='amount'>SAR {amount:F2}</div>
    <hr/>
    <div class='message'>
      Thank you for your purchase! Your receipt is attached as a PDF.
    </div>
    <div class='ar'>
      شكراً لزيارتكم! إيصالك مرفق بصيغة PDF.
    </div>
    <hr/>
    <div class='footer'>
      This is an automated email — please do not reply.
    </div>
  </div>
</body>
</html>";

    private record SmtpSettings(
        string Host, int Port, string Username, string Password,
        string FromEmail, string FromName, bool EnableSsl);
}

// ── Updated Email Notification Provider ──────────────────────────────────────
// Now uses SmtpEmailService instead of AzureEmailService
public class SmtpEmailNotificationProvider : INotificationProvider
{
    private readonly SmtpEmailService        _smtpSvc;
    private readonly IConfiguration          _config;
    private readonly ILogger<SmtpEmailNotificationProvider> _logger;

    public NotificationChannel Channel   => NotificationChannel.Email;
    public bool                IsEnabled =>
        !string.IsNullOrWhiteSpace(_config["Email:SMTP:Host"]) &&
        !string.IsNullOrWhiteSpace(_config["Email:SMTP:Username"]) &&
        !string.IsNullOrWhiteSpace(_config["Email:SMTP:Password"]);

    public SmtpEmailNotificationProvider(
        SmtpEmailService smtpSvc,
        IConfiguration config,
        ILogger<SmtpEmailNotificationProvider> logger)
    {
        _smtpSvc = smtpSvc;
        _config  = config;
        _logger  = logger;
    }

    public async Task<ChannelResult> SendAsync(NotificationRequest request,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.ToEmail))
            return Fail("Email address is required.");

        try
        {
            await _smtpSvc.SendAsync(
                request.ToEmail,
                request.ToName ?? request.ToEmail,
                request.Subject,
                request.Body,
                request.Attachment,
                request.AttachmentName,
                ct);

            _logger.LogInformation(
                "SMTP email sent to {Email} — {Subject}",
                request.ToEmail, request.Subject);

            return new ChannelResult
            {
                Channel   = Channel,
                IsSuccess = true,
                MessageId = Guid.NewGuid().ToString("N")[..12]
            };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex,
                "SMTP email failed to {Email}", request.ToEmail);
            return Fail(ex.Message);
        }
    }

    private ChannelResult Fail(string error) => new()
    {
        Channel = Channel, IsSuccess = false, Error = error
    };
}
