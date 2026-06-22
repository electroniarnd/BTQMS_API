using BTQMS.Application.Services;
using QRCoder;

namespace BTQMS.Infrastructure.Services;

// ── QR Code Image Generator ───────────────────────────────────────────────────
// Converts the Base64 TLV string from ZatcaService into a scannable QR PNG image
public interface IQrImageService
{
    byte[] GenerateQrImage(string base64Data, int pixelsPerModule = 10);
}

public class QrImageService : IQrImageService
{
    public byte[] GenerateQrImage(string base64Data, int pixelsPerModule = 10)
    {
        using var qrGenerator = new QRCodeGenerator();
        using var qrCodeData  = qrGenerator.CreateQrCode(base64Data, QRCodeGenerator.ECCLevel.M);
        using var qrCode      = new PngByteQRCode(qrCodeData);
        return qrCode.GetGraphic(pixelsPerModule);
    }
}

// ── Updated ZATCA Service (Sprint 5) ──────────────────────────────────────────
// Same TLV encoding as Sprint 0, exposed via IZatcaService.
// This is a re-export / confirmation that ZatcaService from Sprint 0 already
// satisfies the interface used here. No changes needed if Sprint 0 file exists —
// included here for completeness.
/*
ZatcaService.GenerateQrCode(sellerName, vatNumber, invoiceDate, total, vatAmount)
returns the Base64 TLV string — this is what gets passed into
IQrImageService.GenerateQrImage() to produce the scannable PNG.
*/
