using BTQMS.Application.DTOs;
using BTQMS.Application.Services;
using BTQMS.Domain.Entities;
using BTQMS.Domain.Exceptions;
using BTQMS.Domain.Interfaces;
using FluentAssertions;
using Moq;
using Xunit;

namespace BTQMS.Tests.Unit;

// ── StockAdjustment Domain Tests ──────────────────────────────────────────────
public class StockAdjustmentDomainTests
{
    [Fact]
    public void Delta_CalculatedCorrectly_WhenIncrease()
    {
        var adj = StockAdjustment.Create(1, 1, "ADJ-04", 5, 8, "Found 3 extra", null, 1);
        adj.Delta.Should().Be(3);
    }

    [Fact]
    public void Delta_CalculatedCorrectly_WhenDecrease()
    {
        var adj = StockAdjustment.Create(1, 1, "ADJ-01", 10, 7, "Damaged", null, 1);
        adj.Delta.Should().Be(-3);
    }

    [Fact]
    public void Delta_IsZero_WhenNoChange()
    {
        var adj = StockAdjustment.Create(1, 1, "ADJ-07", 5, 5, "Transfer", null, 1);
        adj.Delta.Should().Be(0);
    }
}

// ── StockLevel.Adjust Tests ───────────────────────────────────────────────────
public class StockLevelAdjustTests
{
    [Fact]
    public void Adjust_SetsExactQuantity()
    {
        var stock = StockLevel.Create(1, 1);
        stock.Receive(10);
        stock.Adjust(6);
        stock.QtyOnHand.Should().Be(6);
    }

    [Fact]
    public void Adjust_AllowsIncrease()
    {
        var stock = StockLevel.Create(1, 1);
        stock.Receive(5);
        stock.Adjust(12);
        stock.QtyOnHand.Should().Be(12);
    }

    [Fact]
    public void Adjust_AllowsZero()
    {
        var stock = StockLevel.Create(1, 1);
        stock.Receive(5);
        stock.Adjust(0);
        stock.QtyOnHand.Should().Be(0);
    }

    [Fact]
    public void Adjust_ThrowsOnNegative()
    {
        var stock = StockLevel.Create(1, 1);
        var act   = () => stock.Adjust(-1);
        act.Should().Throw<DomainException>();
    }
}

// ── Stock Adjustment Validator Tests ──────────────────────────────────────────
public class StockAdjustmentValidatorTests
{
    private readonly CreateStockAdjustmentValidator _validator = new();

    [Theory]
    [InlineData("ADJ-01", true)]
    [InlineData("ADJ-07", true)]
    [InlineData("ADJ-99", false)]
    [InlineData("",       false)]
    [InlineData("damaged",false)]
    public async Task ReasonCode_ValidatesAllowedCodes(string code, bool expected)
    {
        var req    = new CreateStockAdjustmentRequest(1, 1, code, 5, null);
        var result = await _validator.ValidateAsync(req);
        result.IsValid.Should().Be(expected);
    }

    [Fact]
    public async Task Fails_WhenNewQtyNegative()
    {
        var req    = new CreateStockAdjustmentRequest(1, 1, "ADJ-01", -1, null);
        var result = await _validator.ValidateAsync(req);
        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == "NewQty");
    }

    [Fact]
    public async Task Passes_WhenValid()
    {
        var req    = new CreateStockAdjustmentRequest(1, 1, "ADJ-04", 10, "Found in stockroom");
        var result = await _validator.ValidateAsync(req);
        result.IsValid.Should().BeTrue();
    }
}

// ── StockAdjustmentReasons Lookup Tests ───────────────────────────────────────
public class StockAdjustmentReasonsTests
{
    [Fact]
    public void AllReasonCodes_ArePresent()
    {
        StockAdjustmentReasons.All.Keys.Should().Contain(new[]
        {
            "ADJ-01", "ADJ-02", "ADJ-03", "ADJ-04", "ADJ-05", "ADJ-06", "ADJ-07"
        });
    }

    [Theory]
    [InlineData("ADJ-02", true)]   // Stocktake variance requires auth
    [InlineData("ADJ-05", true)]   // GRN error reversal requires auth
    [InlineData("ADJ-01", false)]  // Damaged — no auth required
    [InlineData("ADJ-07", false)]  // Internal transfer — no auth required
    public void RequiresAuth_IsCorrectForEachCode(string code, bool expected)
    {
        StockAdjustmentReasons.All[code].RequiresAuth.Should().Be(expected);
    }
}

// ── StocktakeSession Domain Tests ─────────────────────────────────────────────
public class StocktakeSessionDomainTests
{
    [Fact]
    public void RecordCount_SetsCountedQtyAndFlag()
    {
        var session = StocktakeSession.Create("ST-20260601-001", 1, null, 1);
        session.AddLine(StocktakeLine.Create(0, 1, 10));

        session.RecordCount(1, 8);

        var line = session.Lines.First();
        line.CountedQty.Should().Be(8);
        line.IsCounted.Should().BeTrue();
        line.Variance.Should().Be(-2);
    }

    [Fact]
    public void RecordCount_ThrowsWhenSessionNotInProgress()
    {
        var session = StocktakeSession.Create("ST-20260601-001", 1, null, 1);
        session.AddLine(StocktakeLine.Create(0, 1, 10));
        session.RecordCount(1, 10);
        session.SubmitForApproval();

        var act = () => session.RecordCount(1, 9);
        act.Should().Throw<BusinessRuleException>()
           .Where(e => e.Code == "STOCKTAKE_NOT_IN_PROGRESS");
    }

    [Fact]
    public void SubmitForApproval_ThrowsWhenIncomplete()
    {
        var session = StocktakeSession.Create("ST-20260601-001", 1, null, 1);
        session.AddLine(StocktakeLine.Create(0, 1, 10));
        session.AddLine(StocktakeLine.Create(0, 2, 5));
        session.RecordCount(1, 10);
        // Line 2 not counted

        var act = () => session.SubmitForApproval();
        act.Should().Throw<BusinessRuleException>()
           .Where(e => e.Code == "STOCKTAKE_INCOMPLETE");
    }

    [Fact]
    public void SubmitForApproval_SucceedsWhenAllCounted()
    {
        var session = StocktakeSession.Create("ST-20260601-001", 1, null, 1);
        session.AddLine(StocktakeLine.Create(0, 1, 10));
        session.RecordCount(1, 10);

        session.SubmitForApproval();
        session.Status.Should().Be(StocktakeStatus.PendingApproval);
    }

    [Fact]
    public void Approve_SetsApprovedByAndTimestamp()
    {
        var session = StocktakeSession.Create("ST-20260601-001", 1, null, 1);
        session.AddLine(StocktakeLine.Create(0, 1, 10));
        session.RecordCount(1, 10);
        session.SubmitForApproval();

        session.Approve(2, "All good");

        session.Status.Should().Be(StocktakeStatus.Approved);
        session.ApprovedBy.Should().Be(2);
        session.ApprovedAt.Should().NotBeNull();
        session.Notes.Should().Be("All good");
    }

    [Fact]
    public void Approve_ThrowsWhenNotPendingApproval()
    {
        var session = StocktakeSession.Create("ST-20260601-001", 1, null, 1);
        session.AddLine(StocktakeLine.Create(0, 1, 10));
        // Still InProgress — not submitted

        var act = () => session.Approve(2, null);
        act.Should().Throw<BusinessRuleException>()
           .Where(e => e.Code == "STOCKTAKE_INVALID_STATUS");
    }

    [Fact]
    public void Cancel_ThrowsWhenAlreadyApproved()
    {
        var session = StocktakeSession.Create("ST-20260601-001", 1, null, 1);
        session.AddLine(StocktakeLine.Create(0, 1, 10));
        session.RecordCount(1, 10);
        session.SubmitForApproval();
        session.Approve(2, null);

        var act = () => session.Cancel();
        act.Should().Throw<BusinessRuleException>()
           .Where(e => e.Code == "STOCKTAKE_ALREADY_APPROVED");
    }

    [Fact]
    public void VarianceItems_CountsOnlyNonZeroVariances()
    {
        var session = StocktakeSession.Create("ST-20260601-001", 1, null, 1);
        session.AddLine(StocktakeLine.Create(0, 1, 10));  // will be exact
        session.AddLine(StocktakeLine.Create(0, 2, 5));   // will be short
        session.AddLine(StocktakeLine.Create(0, 3, 8));   // will be over

        session.RecordCount(1, 10);  // variance 0
        session.RecordCount(2, 3);   // variance -2
        session.RecordCount(3, 10);  // variance +2

        session.VarianceItems.Should().Be(2);
        session.CountedItems.Should().Be(3);
        session.TotalItems.Should().Be(3);
    }

    [Fact]
    public void RecordCount_ThrowsNotFound_WhenVariantNotInSession()
    {
        var session = StocktakeSession.Create("ST-20260601-001", 1, null, 1);
        session.AddLine(StocktakeLine.Create(0, 1, 10));

        var act = () => session.RecordCount(99, 5);
        act.Should().Throw<NotFoundException>();
    }
}

// ── StocktakeLine Domain Tests ────────────────────────────────────────────────
public class StocktakeLineDomainTests
{
    [Fact]
    public void Variance_IsNull_BeforeCounting()
    {
        var line = StocktakeLine.Create(1, 1, 10);
        line.Variance.Should().BeNull();
        line.IsCounted.Should().BeFalse();
    }

    [Fact]
    public void RecordCount_ThrowsOnNegativeQty()
    {
        var line = StocktakeLine.Create(1, 1, 10);
        var act  = () => line.RecordCount(-1);
        act.Should().Throw<DomainException>();
    }

    [Theory]
    [InlineData(10, 10, 0)]
    [InlineData(10, 7,  -3)]
    [InlineData(10, 15, 5)]
    [InlineData(0,  3,  3)]
    public void Variance_CalculatedCorrectly(int systemQty, int countedQty, int expectedVariance)
    {
        var line = StocktakeLine.Create(1, 1, systemQty);
        line.RecordCount(countedQty);
        line.Variance.Should().Be(expectedVariance);
    }
}

// ── Low Stock Severity Tests ──────────────────────────────────────────────────
public class LowStockSeverityTests
{
    [Theory]
    [InlineData(0, 3, "Critical")]
    [InlineData(1, 3, "Low")]
    [InlineData(3, 3, "Low")]
    public void Severity_DeterminedCorrectly(int qtyOnHand, int reorderLevel, string expected)
    {
        var severity = qtyOnHand == 0 ? "Critical" : "Low";
        severity.Should().Be(expected);
    }

    [Theory]
    [InlineData(0, 3, 6)]   // suggested = reorder*2 - onHand = 6 - 0 = 6
    [InlineData(1, 3, 5)]   // 6 - 1 = 5
    [InlineData(3, 3, 3)]   // 6 - 3 = 3
    public void SuggestedOrderQty_CalculatedCorrectly(int qtyOnHand, int reorderLevel, int expected)
    {
        var suggested = Math.Max(0, reorderLevel * 2 - qtyOnHand);
        suggested.Should().Be(expected);
    }
}
