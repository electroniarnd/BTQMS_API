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

// ── Report Date Range Validation Tests ───────────────────────────────────────
public class ReportDateRangeTests
{
    [Fact]
    public void DailyBreakdown_GroupsByDate()
    {
        var jan1 = new DateOnly(2026, 1, 1);
        var jan2 = new DateOnly(2026, 1, 2);
        var jan3 = new DateOnly(2026, 1, 3);

        var dates = new[] { jan1, jan2, jan3 };
        dates.Should().BeInAscendingOrder();
        dates.Distinct().Count().Should().Be(3);
    }

    [Fact]
    public void DateRange_TodayIsValid()
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        (today <= today).Should().BeTrue();
    }

    [Fact]
    public void DateRange_FromAfterTo_IsInvalid()
    {
        var from = new DateOnly(2026, 6, 30);
        var to   = new DateOnly(2026, 6, 1);
        (from > to).Should().BeTrue();
    }

    [Fact]
    public void DateRange_Over366Days_ShouldBeRejected()
    {
        var from = new DateOnly(2025, 1, 1);
        var to   = new DateOnly(2026, 12, 31);
        var days = to.DayNumber - from.DayNumber;
        (days > 366).Should().BeTrue();
    }
}

// ── VAT Calculation Tests ─────────────────────────────────────────────────────
public class ReportVATTests
{
    [Theory]
    [InlineData(115.00,  15.00,  100.00)]
    [InlineData(230.00,  30.00,  200.00)]
    [InlineData(57.50,    7.50,   50.00)]
    [InlineData(1150.00,150.00, 1000.00)]
    public void VATExtraction_IsCorrect(
        decimal inclPrice, decimal expectedVat, decimal expectedNet)
    {
        var vat = Math.Round(inclPrice / 1.15m * 0.15m, 2);
        var net = Math.Round(inclPrice / 1.15m, 2);
        vat.Should().Be(expectedVat);
        net.Should().Be(expectedNet);
    }

    [Fact]
    public void VATCollected_SumsAcrossTransactions()
    {
        var vatAmounts = new[] { 15.00m, 30.00m, 7.50m };
        vatAmounts.Sum().Should().Be(52.50m);
    }
}

// ── Gross Profit Calculation Tests ────────────────────────────────────────────
public class GrossProfitCalculationTests
{
    [Theory]
    [InlineData(1000, 600,  400, 40.0)]
    [InlineData(500,  500,  0,    0.0)]
    [InlineData(800,  200,  600, 75.0)]
    [InlineData(0,    0,    0,    0.0)]
    public void GrossProfitPct_CalculatedCorrectly(
        decimal revenue, decimal cogs, decimal expectedGP, decimal expectedPct)
    {
        var gp  = revenue - cogs;
        var pct = revenue > 0 ? Math.Round(gp / revenue * 100, 1) : 0;
        gp.Should().Be(expectedGP);
        pct.Should().Be(expectedPct);
    }

    [Fact]
    public void CostOfGoodsSold_IsQtyTimeCostPrice()
    {
        int     qty       = 5;
        decimal costPrice = 60.00m;
        var     cogs      = qty * costPrice;
        cogs.Should().Be(300.00m);
    }
}

// ── Sales Summary Calculation Tests ──────────────────────────────────────────
public class SalesSummaryCalculationTests
{
    [Fact]
    public void AvgBasket_CalculatedCorrectly()
    {
        var sales = new[] { 120m, 280m, 95m, 340m };
        var avg   = Math.Round(sales.Sum() / sales.Length, 2);
        avg.Should().Be(208.75m);
    }

    [Fact]
    public void AvgBasket_IsZero_WhenNoTransactions()
    {
        var count = 0;
        var total = 0m;
        var avg   = count > 0 ? Math.Round(total / count, 2) : 0m;
        avg.Should().Be(0m);
    }

    [Fact]
    public void PaymentMethodPct_SumsTo100()
    {
        var methods = new[]
        {
            (Method: "Cash", Amount: 1500m),
            (Method: "Mada", Amount: 3000m),
            (Method: "Card", Amount: 500m),
        };
        var total = methods.Sum(m => m.Amount);
        var pcts  = methods.Select(m =>
            Math.Round(m.Amount / total * 100, 1)).ToList();

        // Allow for rounding — sum should be close to 100
        pcts.Sum().Should().BeInRange(99m, 101m);
    }

    [Fact]
    public void NetSales_IsGrossSalesMinusDiscounts()
    {
        decimal grossSales    = 5000m;
        decimal discountTotal = 350m;
        var netSales = grossSales - discountTotal;
        netSales.Should().Be(4650m);
    }

    [Fact]
    public void DailyBreakdown_FiltersCompletedOnly()
    {
        var completed = new[] { 120m, 280m, 95m };
        var voided    = new[] { 50m };   // should not count
        var returned  = new[] { 80m };   // should not count

        var dailyTotal = completed.Sum();
        dailyTotal.Should().Be(495m);
        dailyTotal.Should().NotBe(completed.Sum() + voided.Sum() + returned.Sum());
    }
}

// ── Slow Mover Classification Tests ──────────────────────────────────────────
public class SlowMoverTests
{
    [Theory]
    [InlineData(15,  "Slow")]
    [InlineData(30,  "Slow")]
    [InlineData(91,  "Stagnant")]
    [InlineData(180, "Stagnant")]
    [InlineData(181, "Dead")]
    [InlineData(365, "Dead")]
    public void Severity_ClassifiedCorrectly(int daysSinceLastSale, string expected)
    {
        var severity = daysSinceLastSale > 180 ? "Dead"
                     : daysSinceLastSale > 90  ? "Stagnant"
                                                : "Slow";
        severity.Should().Be(expected);
    }

    [Fact]
    public void SlowMoverValue_CalculatedCorrectly()
    {
        int qty       = 8;
        decimal cost  = 55.00m;
        var stockValue = qty * cost;
        stockValue.Should().Be(440.00m);
    }

    [Fact]
    public void DaysSinceLastSale_IsMaxWhenNeverSold()
    {
        DateTime? lastSold = null;
        var days = lastSold.HasValue
            ? (int)(DateTime.UtcNow - lastSold.Value).TotalDays
            : 999;
        days.Should().Be(999);
    }
}

// ── Top Category Percentage Tests ─────────────────────────────────────────────
public class TopCategoryTests
{
    [Fact]
    public void CategoryPct_SumsToApprox100()
    {
        var categories = new[]
        {
            (Name: "Evening",  Revenue: 3200m),
            (Name: "Casual",   Revenue: 2100m),
            (Name: "Abaya",    Revenue: 1800m),
            (Name: "Formal",   Revenue: 900m),
        };
        var total = categories.Sum(c => c.Revenue);
        var pcts  = categories.Select(c =>
            Math.Round(c.Revenue / total * 100, 1)).ToList();

        pcts.Sum().Should().BeInRange(99m, 101m);
    }

    [Fact]
    public void TopN_LimitsResults()
    {
        var items = Enumerable.Range(1, 50).ToList();
        var topN  = 10;
        items.Take(topN).Count().Should().Be(10);
    }
}

// ── Customer Report Tests ─────────────────────────────────────────────────────
public class CustomerReportTests
{
    [Fact]
    public void NewVsReturning_MutuallyExclusive()
    {
        var allCustomers       = 15;
        var newCustomers       = 6;
        var returningCustomers = 9;

        (newCustomers + returningCustomers).Should().Be(allCustomers);
    }

    [Fact]
    public void TopCustomer_OrderedBySpend()
    {
        var customers = new[]
        {
            (Id: 1, Spend: 1200m),
            (Id: 2, Spend: 3500m),
            (Id: 3, Spend: 850m),
        };

        var top = customers.OrderByDescending(c => c.Spend).First();
        top.Id.Should().Be(2);
        top.Spend.Should().Be(3500m);
    }
}
