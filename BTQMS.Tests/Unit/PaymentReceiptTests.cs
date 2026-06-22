using BTQMS.Application.DTOs;
using BTQMS.Application.Services;
using BTQMS.Domain.Exceptions;
using FluentAssertions;
using Moq;
using Xunit;

namespace BTQMS.Tests.Unit;

// ── Payment Gateway Service Tests ─────────────────────────────────────────────
public class PaymentGatewayServiceTests
{
    private readonly Mock<IPaymentGatewayProvider> _provider = new();
    private readonly IPaymentGatewayService        _svc;

    public PaymentGatewayServiceTests()
    {
        _provider.Setup(p => p.ProviderName).Returns("TestProvider");
        _svc = new PaymentGatewayService(_provider.Object,
            new Microsoft.Extensions.Logging.Abstractions.NullLogger<PaymentGatewayService>());
    }

    [Fact]
    public async Task AuthorizePaymentAsync_ThrowsOnZeroAmount()
    {
        var req = new PaymentGatewayRequest(1, "Mada", 0m, "SAR", "REC-001", null, null);
        var act = async () => await _svc.AuthorizePaymentAsync(req);
        await act.Should().ThrowAsync<DomainException>();
    }

    [Fact]
    public async Task AuthorizePaymentAsync_ReturnsApproved_WhenProviderApproves()
    {
        _provider.Setup(p => p.ChargeAsync(It.IsAny<PaymentGatewayRequest>(), default))
                 .ReturnsAsync(new PaymentGatewayResponse(
                     true, "AUTH123", "RRN456", "1234", "Mada", null, "GW-001"));

        var req    = new PaymentGatewayRequest(1, "Mada", 150m, "SAR", "REC-001", null, null);
        var result = await _svc.AuthorizePaymentAsync(req);

        result.IsApproved.Should().BeTrue();
        result.AuthCode.Should().Be("AUTH123");
    }

    [Fact]
    public async Task AuthorizePaymentAsync_ReturnsDeclined_WhenProviderDeclines()
    {
        _provider.Setup(p => p.ChargeAsync(It.IsAny<PaymentGatewayRequest>(), default))
                 .ReturnsAsync(new PaymentGatewayResponse(
                     false, "", null, null, null, "Insufficient funds", ""));

        var req    = new PaymentGatewayRequest(1, "Mada", 500m, "SAR", "REC-002", null, null);
        var result = await _svc.AuthorizePaymentAsync(req);

        result.IsApproved.Should().BeFalse();
        result.DeclineReason.Should().Be("Insufficient funds");
    }

    [Fact]
    public async Task RefundPaymentAsync_CallsProviderRefund()
    {
        _provider.Setup(p => p.RefundAsync("GW-001", 100m, default))
                 .ReturnsAsync(true);

        var result = await _svc.RefundPaymentAsync("GW-001", 100m);
        result.Should().BeTrue();
        _provider.Verify(p => p.RefundAsync("GW-001", 100m, default), Times.Once);
    }
}

// ── Manual Terminal Provider Tests ────────────────────────────────────────────
public class ManualTerminalProviderTests
{
    private readonly ManualTerminalProvider _provider = new();

    [Fact]
    public async Task ChargeAsync_Approves_WhenReferenceProvided()
    {
        var req = new PaymentGatewayRequest(1, "Mada", 200m, "SAR", "AUTH998877", null, null);
        var result = await _provider.ChargeAsync(req, default);

        result.IsApproved.Should().BeTrue();
        result.AuthCode.Should().Be("AUTH998877");
        result.GatewayReference.Should().StartWith("MANUAL-");
    }

    [Fact]
    public async Task ChargeAsync_Declines_WhenReferenceMissing()
    {
        var req = new PaymentGatewayRequest(1, "Mada", 200m, "SAR", "", null, null);
        var result = await _provider.ChargeAsync(req, default);

        result.IsApproved.Should().BeFalse();
        result.DeclineReason.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task RefundAsync_AlwaysReturnsTrue_ForManualProvider()
    {
        var result = await _provider.RefundAsync("MANUAL-ABC123", 50m, default);
        result.Should().BeTrue();
    }

    [Fact]
    public void ProviderName_IsManualTerminalEntry()
    {
        _provider.ProviderName.Should().Be("Manual Terminal Entry");
    }
}

// ── Send Receipt Validator Tests ──────────────────────────────────────────────
public class SendReceiptValidatorTests
{
    private readonly SendReceiptValidator _validator = new();

    [Theory]
    [InlineData("Email", true)]
    [InlineData("Print", true)]
    [InlineData("Both",  true)]
    [InlineData("Fax",   false)]
    public async Task Channel_ValidatesAllowedValues(string channel, bool expectedChannelValid)
    {
        var req    = new SendReceiptRequest("REC-001", "test@email.com", null, channel);
        var result = await _validator.ValidateAsync(req);
        var channelError = result.Errors.Any(e => e.PropertyName == "Channel");
        channelError.Should().Be(!expectedChannelValid);
    }

    [Fact]
    public async Task Fails_WhenEmailChannelButNoEmail()
    {
        var req    = new SendReceiptRequest("REC-001", null, null, "Email");
        var result = await _validator.ValidateAsync(req);
        result.IsValid.Should().BeFalse();
    }

    [Fact]
    public async Task Fails_WhenEmailInvalid()
    {
        var req    = new SendReceiptRequest("REC-001", "notanemail", null, "Email");
        var result = await _validator.ValidateAsync(req);
        result.IsValid.Should().BeFalse();
    }

    [Fact]
    public async Task Passes_WhenPrintChannelWithNoEmail()
    {
        var req    = new SendReceiptRequest("REC-001", null, null, "Print");
        var result = await _validator.ValidateAsync(req);
        result.IsValid.Should().BeTrue();
    }

    [Fact]
    public async Task Passes_WhenValidEmailChannel()
    {
        var req    = new SendReceiptRequest("REC-001", "hind@boutique.sa", null, "Email");
        var result = await _validator.ValidateAsync(req);
        result.IsValid.Should().BeTrue();
    }
}

// ── ZATCA QR Image Tests ──────────────────────────────────────────────────────
public class QrImageServiceTests
{
    [Fact]
    public void GenerateQrImage_ReturnsNonEmptyPngBytes()
    {
        var svc    = new BTQMS.Infrastructure.Services.QrImageService();
        var sample = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes("test-tlv-data"));

        var image = svc.GenerateQrImage(sample);

        image.Should().NotBeNull();
        image.Length.Should().BeGreaterThan(0);

        // PNG file signature check: 89 50 4E 47
        image[0].Should().Be(0x89);
        image[1].Should().Be(0x50);
        image[2].Should().Be(0x4E);
        image[3].Should().Be(0x47);
    }
}

// ── Receipt calculation tests (change, refund VAT) ────────────────────────────
public class ReceiptCalculationTests
{
    [Fact]
    public void Change_CalculatedCorrectly_WhenCashOverpaid()
    {
        decimal grandTotal   = 235.50m;
        decimal cashTendered = 250m;
        var change = Math.Max(0, cashTendered - grandTotal);
        change.Should().Be(14.50m);
    }

    [Fact]
    public void Change_IsZero_WhenExactPayment()
    {
        decimal grandTotal   = 200m;
        decimal cashTendered = 200m;
        var change = Math.Max(0, cashTendered - grandTotal);
        change.Should().Be(0m);
    }

    [Fact]
    public void Change_IsZero_WhenNonCashPayment()
    {
        decimal cashTendered = 0m; // no cash component
        decimal grandTotal   = 300m;
        var change = Math.Max(0, cashTendered - grandTotal);
        change.Should().Be(0m);
    }

    [Theory]
    [InlineData(115.00, 15.00)]
    [InlineData(57.50,   7.50)]
    public void RefundVAT_ExtractedCorrectly(decimal refundAmount, decimal expectedVat)
    {
        var vat = VatHelper.Extract(refundAmount);
        vat.Should().Be(expectedVat);
    }
}
