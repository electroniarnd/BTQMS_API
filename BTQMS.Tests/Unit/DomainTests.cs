using BTQMS.Application.Services;
using BTQMS.Domain.Entities;
using BTQMS.Domain.Enums;
using BTQMS.Domain.Exceptions;
using FluentAssertions;
using Xunit;

namespace BTQMS.Tests.Unit;

// ── StockLevel tests ──────────────────────────────────────────────────────────
public class StockLevelTests
{
    [Fact]
    public void Receive_IncreasesQtyOnHand()
    {
        var stock = StockLevel.Create(1, 1);
        stock.Receive(10);
        stock.QtyOnHand.Should().Be(10);
    }

    [Fact]
    public void Sell_DecreasesQtyOnHand()
    {
        var stock = StockLevel.Create(1, 1);
        stock.Receive(10);
        stock.Sell(3);
        stock.QtyOnHand.Should().Be(7);
    }

    [Fact]
    public void Sell_ThrowsInsufficientStock_WhenNotEnough()
    {
        var stock = StockLevel.Create(1, 1);
        stock.Receive(2);
        var act = () => stock.Sell(5);
        act.Should().Throw<InsufficientStockException>()
           .Which.Code.Should().Be("INSUFFICIENT_STOCK");
    }

    [Fact]
    public void QtyAvailable_ExcludesReserved()
    {
        var stock = StockLevel.Create(1, 1);
        stock.Receive(10);
        stock.Reserve(3);
        stock.QtyAvailable.Should().Be(7);
    }

    [Fact]
    public void Adjust_SetsQtyToNewValue()
    {
        var stock = StockLevel.Create(1, 1);
        stock.Receive(10);
        stock.Adjust(6);
        stock.QtyOnHand.Should().Be(6);
    }

    [Fact]
    public void Adjust_ThrowsOnNegativeQty()
    {
        var stock = StockLevel.Create(1, 1);
        var act   = () => stock.Adjust(-1);
        act.Should().Throw<DomainException>();
    }
}

// ── TransactionLine tests ──────────────────────────────────────────────────────
public class TransactionLineTests
{
    [Fact]
    public void Create_CalculatesLineTotal_Correctly()
    {
        // SAR 120 × 2 items = SAR 240, 10% discount = SAR 24 off, total = SAR 216
        var line = TransactionLine.Create(1, 1, 2, 120.00m, 10m);
        line.DiscountAmt.Should().Be(24.00m);
        line.LineTotal.Should().Be(216.00m);
    }

    [Fact]
    public void Create_ThrowsOnZeroQty()
    {
        var act = () => TransactionLine.Create(1, 1, 0, 120.00m, 0m);
        act.Should().Throw<DomainException>();
    }

    [Fact]
    public void Create_CalculatesVAT_Correctly()
    {
        // SAR 115 inclusive = SAR 15 VAT
        var line = TransactionLine.Create(1, 1, 1, 115.00m, 0m);
        line.VATAmount.Should().Be(15.00m);
    }
}

// ── VAT helper tests ───────────────────────────────────────────────────────────
public class VatHelperTests
{
    [Theory]
    [InlineData(115.00, 15.00)]
    [InlineData(230.00, 30.00)]
    [InlineData(100.00, 13.04)]
    public void Extract_ReturnsCorrectVAT(decimal inclPrice, decimal expectedVat)
    {
        VatHelper.Extract(inclPrice).Should().Be(expectedVat);
    }

    [Fact]
    public void Net_ReturnsCorrectExVatAmount()
    {
        VatHelper.Net(115.00m).Should().Be(100.00m);
    }
}

// ── Discount service tests ─────────────────────────────────────────────────────
public class DiscountServiceTests
{
    [Theory]
    [InlineData(UserRole.Cashier, 15, 10)]   // Cashier cap is 10%
    [InlineData(UserRole.Manager, 30, 30)]   // Manager cap is 50% — 30% allowed
    [InlineData(UserRole.Owner,   75, 75)]   // Owner cap is 100%
    [InlineData(UserRole.Clerk,   5,  0)]    // Clerk cap is 0%
    public void GetEffective_RespectsRoleCap(UserRole role, decimal requested, decimal expected)
    {
        var result = DiscountService.GetEffective(requested, role);
        result.Should().Be(expected);
    }

    [Fact]
    public void GetEffective_RespectsVariantCap_WhenLowerThanRoleCap()
    {
        // Manager has 50% cap but variant cap is 20%
        var result = DiscountService.GetEffective(30m, UserRole.Manager, variantCap: 20m);
        result.Should().Be(20m);
    }
}

// ── CostService tests ──────────────────────────────────────────────────────────
public class CostServiceTests
{
    [Fact]
    public void WeightedAvg_CalculatesCorrectly()
    {
        // 10 units @ SAR 50 + 5 units @ SAR 80 = SAR 60 avg
        var result = CostService.WeightedAvg(10, 50m, 5, 80m);
        result.Should().Be(60m);
    }

    [Fact]
    public void WeightedAvg_ReturnsNewCost_WhenExistingIsZero()
    {
        var result = CostService.WeightedAvg(0, 0m, 10, 75m);
        result.Should().Be(75m);
    }
}

// ── Transaction domain tests ───────────────────────────────────────────────────
public class TransactionTests
{
    [Fact]
    public void Complete_ThrowsWhenPaymentInsufficient()
    {
        var txn = Transaction.Create("REC-001", 1, 1);
        txn.AddLine(TransactionLine.Create(0, 1, 1, 200m, 0));
        // No payment added
        var act = () => txn.Complete();
        act.Should().Throw<BusinessRuleException>()
           .Which.Code.Should().Be("PAYMENT_INSUFFICIENT");
    }

    [Fact]
    public void Void_ThrowsOnCompletedTransaction()
    {
        var txn = Transaction.Create("REC-002", 1, 1);
        txn.AddLine(TransactionLine.Create(0, 1, 1, 100m, 0));
        txn.AddPayment(Payment.Create(0, PaymentMethod.Cash, 100m));
        txn.Complete();

        var act = () => txn.Void("test", 1);
        act.Should().Throw<BusinessRuleException>()
           .Which.Code.Should().Be("TXN_ALREADY_COMPLETED");
    }

    [Fact]
    public void GrandTotal_CalculatedCorrectly()
    {
        var txn = Transaction.Create("REC-003", 1, 1);
        // SAR 120 + SAR 220 = SAR 340, 0% discount
        txn.AddLine(TransactionLine.Create(0, 1, 1, 120m, 0));
        txn.AddLine(TransactionLine.Create(0, 2, 1, 220m, 0));
        txn.GrandTotal.Should().Be(340m);
    }
}
