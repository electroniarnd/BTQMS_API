namespace BTQMS.Application.Services;

// ── Barcode Generator ─────────────────────────────────────────────────────────
// Generates internal EAN-13 barcodes with prefix 200 (internal use range).
// Format: 200 + 9 digits + 1 check digit = 13 digits total.

public interface IBarcodeService
{
    /// <summary>Generate a unique EAN-13 barcode with internal prefix 200.</summary>
    Task<string> GenerateAsync(CancellationToken ct = default);

    /// <summary>Validate EAN-13 check digit.</summary>
    bool IsValidEan13(string barcode);

    /// <summary>Calculate EAN-13 check digit for a 12-digit base.</summary>
    int CalculateCheckDigit(string twelveDigits);
}

public class BarcodeService : IBarcodeService
{
    private readonly BTQMS.Domain.Interfaces.IProductVariantRepository _variants;
    private static readonly Random _rng = new();

    public BarcodeService(BTQMS.Domain.Interfaces.IProductVariantRepository variants)
        => _variants = variants;

    public async Task<string> GenerateAsync(CancellationToken ct = default)
    {
        // Retry up to 10 times to find a unique barcode
        for (int attempt = 0; attempt < 10; attempt++)
        {
            // 200 + 9 random digits = 12 digits base
            var nineDigits = _rng.NextInt64(100_000_000L, 999_999_999L).ToString("D9");
            var base12     = $"200{nineDigits}";
            var check      = CalculateCheckDigit(base12);
            var barcode    = $"{base12}{check}";

            // Check uniqueness
            var exists = await _variants.BarcodeExistsAsync(barcode, null, ct);
            if (!exists) return barcode;
        }

        throw new InvalidOperationException(
            "Could not generate a unique barcode after 10 attempts.");
    }

    public bool IsValidEan13(string barcode)
    {
        if (string.IsNullOrWhiteSpace(barcode) || barcode.Length != 13) return false;
        if (!barcode.All(char.IsDigit)) return false;

        var expectedCheck = CalculateCheckDigit(barcode[..12]);
        return int.Parse(barcode[12].ToString()) == expectedCheck;
    }

    public int CalculateCheckDigit(string twelveDigits)
    {
        if (twelveDigits.Length != 12)
            throw new ArgumentException("Must be exactly 12 digits.", nameof(twelveDigits));

        // EAN-13 check digit algorithm:
        // Sum of digits at odd positions × 1 + even positions × 3
        // Check digit = (10 - (sum % 10)) % 10
        var sum = 0;
        for (int i = 0; i < 12; i++)
        {
            var digit    = int.Parse(twelveDigits[i].ToString());
            var multiplier = (i % 2 == 0) ? 1 : 3;
            sum += digit * multiplier;
        }

        return (10 - (sum % 10)) % 10;
    }
}
