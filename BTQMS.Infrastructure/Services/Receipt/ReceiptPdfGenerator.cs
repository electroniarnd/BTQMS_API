using BTQMS.Application.DTOs;
using BTQMS.Application.Services;
using BTQMS.Domain.Entities;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace BTQMS.Infrastructure.Services;

// ── Receipt PDF Generator (QuestPDF) ──────────────────────────────────────────
// Generates an 80mm thermal-printer-style receipt as PDF.
// Bilingual: Arabic store name + English/Arabic line items + ZATCA QR.
public class ReceiptPdfGenerator
{
    private const float RECEIPT_WIDTH_MM = 80f;

    static ReceiptPdfGenerator()
    {
        QuestPDF.Settings.License = LicenseType.Community;
    }

    public byte[] Generate(ReceiptDto receipt, byte[] qrCodeImage)
    {
        var document = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(RECEIPT_WIDTH_MM, 297, Unit.Millimetre); // height auto-grows visually
                page.Margin(8, Unit.Millimetre);
                page.DefaultTextStyle(x => x.FontSize(9).FontFamily("Arial"));

                page.Content().Column(col =>
                {
                    // ── Header ────────────────────────────────────────────────
                    col.Item().AlignCenter().Text(receipt.BoutiqueName)
                        .FontSize(14).Bold().FontColor("#AD1457");
                    col.Item().AlignCenter().Text(receipt.BoutiqueNameAr)
                        .FontSize(12).FontColor("#AD1457");
                    col.Item().AlignCenter().Text($"VAT: {receipt.VATRegistrationNumber}")
                        .FontSize(8).FontColor(Colors.Grey.Darken1);

                    col.Item().PaddingVertical(6).LineHorizontal(1).LineColor(Colors.Grey.Lighten1);

                    // ── Transaction info ──────────────────────────────────────
                    col.Item().Row(row =>
                    {
                        row.RelativeItem().Text(receipt.ReceiptNumber).FontSize(8).FontColor(Colors.Grey.Darken2);
                        row.RelativeItem().AlignRight().Text(
                            receipt.TransactionDate.ToString("dd MMM yyyy HH:mm")).FontSize(8);
                    });
                    col.Item().Text($"Cashier: {receipt.CashierName}").FontSize(8).FontColor(Colors.Grey.Darken1);

                    if (!string.IsNullOrEmpty(receipt.CustomerName))
                        col.Item().Text($"Customer: {receipt.CustomerName}").FontSize(8);

                    if (receipt.IsOffline)
                        col.Item().PaddingTop(2).Background(Colors.Orange.Lighten4)
                            .Padding(3).Text("OFFLINE TRANSACTION").FontSize(7).Bold()
                            .FontColor(Colors.Orange.Darken3);

                    if (receipt.IsReturn)
                        col.Item().PaddingTop(2).Background(Colors.Red.Lighten4)
                            .Padding(3).Text("RETURN RECEIPT").FontSize(7).Bold()
                            .FontColor(Colors.Red.Darken3);

                    col.Item().PaddingVertical(4).LineHorizontal(0.5f).LineColor(Colors.Grey.Lighten2);

                    // ── Line items ────────────────────────────────────────────
                    foreach (var line in receipt.Lines)
                    {
                        col.Item().PaddingTop(2).Column(item =>
                        {
                            item.Item().Text($"{line.ProductName}").FontSize(9).Bold();
                            if (!string.IsNullOrEmpty(line.ProductNameAr))
                                item.Item().Text(line.ProductNameAr).FontSize(8);
                            item.Item().Text($"{line.Color} / {line.Size}")
                                .FontSize(7).FontColor(Colors.Grey.Darken1);

                            item.Item().Row(r =>
                            {
                                r.RelativeItem().Text(
                                    $"{line.Qty} x SAR {line.UnitPrice:F2}").FontSize(8);
                                if (line.DiscountPct > 0)
                                    r.RelativeItem().AlignCenter().Text(
                                        $"-{line.DiscountPct:F0}%").FontSize(8)
                                        .FontColor(Colors.Green.Darken1);
                                r.RelativeItem().AlignRight().Text(
                                    $"SAR {line.LineTotal:F2}").FontSize(9).Bold();
                            });
                        });
                    }

                    col.Item().PaddingVertical(4).LineHorizontal(0.5f).LineColor(Colors.Grey.Lighten2);

                    // ── Totals ────────────────────────────────────────────────
                    col.Item().Row(r =>
                    {
                        r.RelativeItem().Text("Subtotal").FontSize(8);
                        r.RelativeItem().AlignRight().Text($"SAR {receipt.SubTotal:F2}").FontSize(8);
                    });

                    if (receipt.DiscountTotal > 0)
                        col.Item().Row(r =>
                        {
                            r.RelativeItem().Text("Discount").FontSize(8).FontColor(Colors.Green.Darken1);
                            r.RelativeItem().AlignRight().Text(
                                $"-SAR {receipt.DiscountTotal:F2}").FontSize(8)
                                .FontColor(Colors.Green.Darken1);
                        });

                    col.Item().Row(r =>
                    {
                        r.RelativeItem().Text("VAT (15% incl.)").FontSize(8).FontColor(Colors.Grey.Darken1);
                        r.RelativeItem().AlignRight().Text($"SAR {receipt.VATAmount:F2}").FontSize(8);
                    });

                    col.Item().PaddingVertical(3).LineHorizontal(1).LineColor(Colors.Grey.Darken1);

                    col.Item().Row(r =>
                    {
                        r.RelativeItem().Text("TOTAL").FontSize(13).Bold();
                        r.RelativeItem().AlignRight().Text(
                            $"SAR {receipt.GrandTotal:F2}").FontSize(13).Bold()
                            .FontColor("#AD1457");
                    });

                    // ── Payments ──────────────────────────────────────────────
                    col.Item().PaddingTop(4).Column(payCol =>
                    {
                        foreach (var p in receipt.Payments)
                        {
                            payCol.Item().Row(r =>
                            {
                                var label = p.CardLast4 != null
                                    ? $"{p.Method} ****{p.CardLast4}" : p.Method;
                                r.RelativeItem().Text(label).FontSize(8);
                                r.RelativeItem().AlignRight().Text(
                                    $"SAR {p.Amount:F2}").FontSize(8);
                            });
                        }

                        if (receipt.Change > 0)
                            payCol.Item().Row(r =>
                            {
                                r.RelativeItem().Text("Change").FontSize(8).Bold();
                                r.RelativeItem().AlignRight().Text(
                                    $"SAR {receipt.Change:F2}").FontSize(8).Bold();
                            });
                    });

                    col.Item().PaddingVertical(6).LineHorizontal(0.5f).LineColor(Colors.Grey.Lighten2);

                    // ── ZATCA QR Code ─────────────────────────────────────────
                    col.Item().AlignCenter().Width(35, Unit.Millimetre)
                        .Height(35, Unit.Millimetre).Image(qrCodeImage);
                    col.Item().AlignCenter().PaddingTop(2)
                        .Text("ZATCA E-Invoice").FontSize(6).FontColor(Colors.Grey.Darken1);

                    col.Item().PaddingVertical(4).LineHorizontal(0.5f).LineColor(Colors.Grey.Lighten2);

                    // ── Footer — bilingual return policy ─────────────────────
                    col.Item().AlignCenter().Text(receipt.ReturnPolicyAr)
                        .FontSize(7).FontColor(Colors.Grey.Darken2);
                    col.Item().AlignCenter().PaddingTop(2).Text(receipt.ReturnPolicyEn)
                        .FontSize(7).FontColor(Colors.Grey.Darken2);

                    col.Item().PaddingTop(8).AlignCenter()
                        .Text("شكراً لزيارتكم  ·  Thank you for shopping with us")
                        .FontSize(8).Italic().FontColor("#AD1457");
                });
            });
        });

        return document.GeneratePdf();
    }
}
