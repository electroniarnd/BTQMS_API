using BTQMS.Domain.Notifications;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace BTQMS.Application.DTOs
{
    public record SendNotificationRequest(
        string? ToEmail,
        string? ToPhone,
        string? ToName,
        List<string> Channels,    // "Email" | "SMS" | "WhatsApp"
        NotificationType Type,
        string Subject,
        string Body
    );

    public record NotificationResultDto(
        bool Success,
        List<ChannelResultDto> Results
    );

    public record ChannelResultDto(
        string Channel,
        bool IsSuccess,
        string? MessageId,
        string? Error,
        DateTime SentAt
    );

    public record NotificationLogDto(
        int LogId,
        string Type,
        string Channel,
        string? ToAddress,
        string Subject,
        bool IsSuccess,
        string? Error,
        DateTime CreatedAt
    );

    public record SendReceiptNotificationRequest(
        string? ToEmail,
        string? ToPhone,
        string? CustomerName,
        bool SendEmail = true,
        bool SendSMS = true
    );

}
