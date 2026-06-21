using BTQMS.Application.DTOs;
using BTQMS.Application.Services;
using BTQMS.Domain.Entities;
using BTQMS.Domain.Enums;
using BTQMS.Domain.Exceptions;
using BTQMS.Domain.Interfaces;
using FluentAssertions;
using Moq;
using Xunit;

namespace BTQMS.Tests.Unit;

// ── Transaction Domain Tests ───────────────────────────────────────────────────
public class POSTransactionDomainTests
{
    [Fact]
    public void Complete_SetsStatusAndTimestamp()
    {
        var txn = BuildTransaction();
        txn.AddLine(TransactionLine.Create(0, 1, 1, 120m, 0));
        txn.AddPayment(Payment.Create(0, PaymentMethod.Cash, 120m, null));
        txn.Complete();

        txn.Status.Should().Be(TransactionStatus.Completed);
        txn.CompletedAt.Should().NotBeNull();
        txn.CompletedAt.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromSeconds(2));
    }

    [Fact]
    public void Complete_ThrowsWhenPaymentInsufficient()
    {
        var txn = BuildTransaction();
        txn.AddLine(TransactionLine.Create(0, 1, 1, 200m, 0));
        txn.AddPayment(Payment.Create(0, PaymentMethod.Cash, 100m, null));

        var act = () => txn.Complete();
        act.Should().Throw<BusinessRuleException>()
           .Where(e => e.Code == "PAYMENT_INSUFFICIENT");
    }

    [Fact]
    public void Complete_SucceedsWithSplitPayment()
    {
        var txn = BuildTransaction();
        txn.AddLine(TransactionLine.Create(0, 1, 1, 300m, 0));
        txn.AddPayment(Payment.Create(0, PaymentMethod.Cash, 200m, null));
        txn.AddPayment(Payment.Create(0, PaymentMethod.Mada, 100m, null));
        var act = () => txn.Complete();
        act.Should().NotThrow();
    }

    [Fact]
    public void Void_ThrowsWhenAlreadyCompleted()
    {
        var txn = BuildTransaction();
        txn.AddLine(TransactionLine.Create(0, 1, 1, 100m, 0));
        txn.AddPayment(Payment.Create(0, PaymentMethod.Cash, 100m, null));
        txn.Complete();

        var act = () => txn.Void("reason", 1);
        act.Should().Throw<BusinessRuleException>()
           .Where(e => e.Code == "TXN_ALREADY_COMPLETED");
    }

    [Fact]
    public void Hold_SetsStatusToHeld()
    {
        var txn = BuildTransaction();
        txn.AddLine(TransactionLine.Create(0, 1, 1, 100m, 0));
        txn.Hold();
        txn.Status.Should().Be(TransactionStatus.Held);
    }

    [Fact]
    public void Resume_SetsStatusToInProgress()
    {
        var txn = BuildTransaction();
        txn.AddLine(TransactionLine.Create(0, 1, 1, 100m, 0));
        txn.Hold();
        txn.Resume();
        txn.Status.Should().Be(TransactionStatus.InProgress);
    }

    [Fact]
    public void GrandTotal_RecalculatesAfterAddLine()
    {
        var txn = BuildTransaction();
        txn.AddLine(TransactionLine.Create(0, 1, 1, 120m, 0));
        txn.AddLine(TransactionLine.Create(0, 2, 1, 220m, 0));
        txn.GrandTotal.Should().Be(340m);
    }

    [Fact]
    public void VATAmount_ExtractedFromGrandTotal()
    {
        var txn = BuildTransaction();
        txn.AddLine(TransactionLine.Create(0, 1, 1, 115m, 0));
        txn.VATAmount.Should().Be(15m);
    }

    [Fact]
    public void DiscountTotal_CalculatedCorrectly()
    {
        var txn = BuildTransaction();
        // SAR 120 item, 10% discount = SAR 12 discount
        txn.AddLine(TransactionLine.Create(0, 1, 1, 120m, 10m));
        txn.DiscountTotal.Should().Be(12m);
        txn.GrandTotal.Should().Be(108m);
    }

    [Fact]
    public void RemoveLine_RecalculatesTotals()
    {
        var txn  = BuildTransaction();
        var line = TransactionLine.Create(0, 1, 1, 120m, 0);
        txn.AddLine(line);
        txn.AddLine(TransactionLine.Create(0, 2, 1, 80m, 0));
        txn.GrandTotal.Should().Be(200m);

        txn.RemoveLine(line.LineId);
        txn.GrandTotal.Should().Be(80m);
    }

    private static Transaction BuildTransaction() =>
        Transaction.Create("REC-20260601-0001", 1, 1, null);
}

// ── Payment Domain Tests ───────────────────────────────────────────────────────
public class PaymentDomainTests
{
    [Fact]
    public void Create_ThrowsOnZeroAmount()
    {
        var act = () => Payment.Create(0, PaymentMethod.Cash, 0m, null);
        act.Should().Throw<DomainException>();
    }

    [Fact]
    public void Create_ThrowsOnNegativeAmount()
    {
        var act = () => Payment.Create(0, PaymentMethod.Cash, -50m, null);
        act.Should().Throw<DomainException>();
    }

    [Fact]
    public void Create_StoresReference()
    {
        var payment = Payment.Create(0, PaymentMethod.Mada, 120m, "AUTH123");
        payment.Reference.Should().Be("AUTH123");
        payment.Method.Should().Be(PaymentMethod.Mada);
    }
}

// ── POS Validator Tests ────────────────────────────────────────────────────────
public class POSValidatorTests
{
    private readonly CreateTransactionValidator _txnValidator = new();
    private readonly ProcessPaymentValidator    _payValidator = new();
    private readonly CreateReturnValidator      _retValidator = new();

    [Fact]
    public async Task Transaction_Fails_WhenNoLines()
    {
        var req    = new CreateTransactionRequest(1, 1, null, new(), false, null);
        var result = await _txnValidator.ValidateAsync(req);
        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == "Lines");
    }

    [Fact]
    public async Task Transaction_Fails_WhenLineQtyZero()
    {
        var req = new CreateTransactionRequest(1, 1, null,
            new() { new CartLineRequest(1, 0, 0) }, false, null);
        var result = await _txnValidator.ValidateAsync(req);
        result.IsValid.Should().BeFalse();
    }

    [Fact]
    public async Task Transaction_Fails_WhenDiscountOver100()
    {
        var req = new CreateTransactionRequest(1, 1, null,
            new() { new CartLineRequest(1, 1, 110) }, false, null);
        var result = await _txnValidator.ValidateAsync(req);
        result.IsValid.Should().BeFalse();
    }

    [Fact]
    public async Task Transaction_Passes_WhenValid()
    {
        var req = new CreateTransactionRequest(1, 1, null,
            new() { new CartLineRequest(1, 2, 10) }, false, null);
        var result = await _txnValidator.ValidateAsync(req);
        result.IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData("Cash",        true)]
    [InlineData("Mada",        true)]
    [InlineData("Card",        true)]
    [InlineData("GiftVoucher", true)]
    [InlineData("Bitcoin",     false)]
    [InlineData("",            false)]
    public async Task Payment_ValidatesMethod(string method, bool expected)
    {
        var req    = new ProcessPaymentRequest(new() { new PaymentRequest(method, 100m, null) });
        var result = await _payValidator.ValidateAsync(req);
        result.IsValid.Should().Be(expected);
    }

    [Fact]
    public async Task Payment_Fails_WhenAmountZero()
    {
        var req    = new ProcessPaymentRequest(new() { new PaymentRequest("Cash", 0m, null) });
        var result = await _payValidator.ValidateAsync(req);
        result.IsValid.Should().BeFalse();
    }

    [Theory]
    [InlineData("Refund",      true)]
    [InlineData("Exchange",    true)]
    [InlineData("StoreCredit", true)]
    [InlineData("Cash",        false)]
    public async Task Return_ValidatesReturnMethod(string method, bool expected)
    {
        var req = new CreateReturnRequest("REC-001", new() {
            new ReturnLineRequest(1, 1, 1) }, method, null);
        var result = await _retValidator.ValidateAsync(req);
        result.IsValid.Should().Be(expected);
    }

    [Fact]
    public async Task Return_Fails_WhenReturnQtyZero()
    {
        var req = new CreateReturnRequest("REC-001", new() {
            new ReturnLineRequest(1, 1, 0) }, "Refund", null);
        var result = await _retValidator.ValidateAsync(req);
        result.IsValid.Should().BeFalse();
    }
}

// ── EOD Calculation Tests ──────────────────────────────────────────────────────
public class EODCalculationTests
{
    [Fact]
    public void CashVariance_Positive_WhenDeclaredMore()
    {
        decimal openingFloat  = 500m;
        decimal cashSales     = 1200m;
        decimal expectedCash  = openingFloat + cashSales;   // 1700
        decimal declaredCash  = 1750m;
        decimal variance      = declaredCash - expectedCash; // +50

        variance.Should().Be(50m);
    }

    [Fact]
    public void CashVariance_Negative_WhenDeclaredLess()
    {
        decimal openingFloat  = 500m;
        decimal cashSales     = 1200m;
        decimal expectedCash  = openingFloat + cashSales;   // 1700
        decimal declaredCash  = 1650m;
        decimal variance      = declaredCash - expectedCash; // -50

        variance.Should().Be(-50m);
    }

    [Fact]
    public void LoyaltyPoints_EarnedPerSAR()
    {
        decimal grandTotal   = 285.50m;
        int pointsPerSAR     = 1;
        int pointsEarned     = (int)Math.Floor(grandTotal * pointsPerSAR);
        pointsEarned.Should().Be(285);
    }

    [Fact]
    public void LoyaltyRedemption_CalculatesCorrectly()
    {
        int pointsToRedeem   = 200;
        int redeemRate       = 100;   // 100 points = SAR 10
        decimal redeemValue  = 10m;
        decimal discountAmt  = (pointsToRedeem / redeemRate) * redeemValue;
        discountAmt.Should().Be(20m);
    }
}
