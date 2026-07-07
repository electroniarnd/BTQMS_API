namespace BTQMS.Domain.Notifications;

// ── Notification Channel Enum ─────────────────────────────────────────────────
public enum NotificationChannel
{
    Email     = 1,
    SMS       = 2,
    WhatsApp  = 3,   // Phase 2
    Push      = 4,   // Phase 2
}

// ── Notification Type Enum ────────────────────────────────────────────────────
public enum NotificationType
{
    // Customer-facing
    SaleReceipt           = 1,   // Bill after sale — SMS summary + Email PDF
    ReturnConfirmation    = 2,   // Return processed
    LoyaltyPointsEarned   = 3,   // Points earned after purchase
    LoyaltyPointsExpiring = 4,   // Points expiring reminder (Phase 2)

    // Staff / Owner
    LowStockAlert         = 10,  // Variant below reorder level
    DailyEODSummary       = 11,  // End of day report email to owner
    NewUserCreated        = 12,  // New staff account created
    UserLocked            = 13,  // Staff account locked after failed attempts
}

// ── Notification Request ──────────────────────────────────────────────────────
public class NotificationRequest
{
    public NotificationType        Type       { get; init; }
    public List<NotificationChannel> Channels { get; init; } = new();
    public string?                 ToEmail    { get; init; }
    public string?                 ToPhone    { get; init; }   // E.164 e.g. +966501234567
    public string?                 ToName     { get; init; }
    public string                  Subject    { get; init; }   = "";
    public string                  Body       { get; init; }   = "";  // plain text / HTML
    public string?                 BodyAr     { get; init; }          // Arabic version
    public byte[]?                 Attachment { get; init; }          // PDF bytes
    public string?                 AttachmentName { get; init; }
    public Dictionary<string, string> Metadata { get; init; } = new();
}

// ── Notification Result ───────────────────────────────────────────────────────
public class NotificationResult
{
    public bool                           Success  { get; init; }
    public List<ChannelResult>            Results  { get; init; } = new();
    public string?                        Error    { get; init; }
}

public class ChannelResult
{
    public NotificationChannel Channel    { get; init; }
    public bool                IsSuccess  { get; init; }
    public string?             MessageId  { get; init; }   // provider reference
    public string?             Error      { get; init; }
    public DateTime            SentAt     { get; init; } = DateTime.UtcNow;
}

// ── Notification Log Entity ───────────────────────────────────────────────────
// Stored in DB for audit and retry purposes
public class NotificationLog
{
    public int                 LogId          { get; private set; }
    public NotificationType    Type           { get; private set; }
    public NotificationChannel Channel        { get; private set; }
    public string?             ToAddress      { get; private set; }  // email or phone
    public string              Subject        { get; private set; }  = "";
    public bool                IsSuccess      { get; private set; }
    public string?             ProviderMsgId  { get; private set; }
    public string?             ErrorMessage   { get; private set; }
    public int?                RelatedTxnId   { get; private set; }
    public DateTime            CreatedAt      { get; private set; } = DateTime.UtcNow;

    public static NotificationLog Create(
        NotificationType type, NotificationChannel channel,
        string? toAddress, string subject,
        bool isSuccess, string? providerMsgId,
        string? errorMessage, int? relatedTxnId = null) =>
        new()
        {
            Type          = type,
            Channel       = channel,
            ToAddress     = toAddress,
            Subject       = subject,
            IsSuccess     = isSuccess,
            ProviderMsgId = providerMsgId,
            ErrorMessage  = errorMessage,
            RelatedTxnId  = relatedTxnId
        };
}
