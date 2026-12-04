using System.Xml.Linq;
using Xunit;

namespace LotSizing.Validation.Tests;

public sealed class FinanceDiagnosticsTests
{
    [Fact]
    public void ResolvesBadAmountsAndDelaysToTheExactXmlValues()
    {
        var root = XElement.Parse("""
            <lotSizingInstance><supplyChain planningHorizon="2">
              <periodicOperatingExpenditureBudget><values>1200</values><values>-4</values></periodicOperatingExpenditureBudget>
              <cashFlowPolicy receiptDelayPeriods="1.5">
                <fixedNetCashFlow>-325.5</fixedNetCashFlow><fixedNetCashFlow>NaN</fixedNetCashFlow>
                <minimumCashBalance>-5</minimumCashBalance><minimumCashBalance>0</minimumCashBalance>
              </cashFlowPolicy>
            </supplyChain></lotSizingInstance>
            """);

        var issues = FinanceDiagnostics.Check(root).ToArray();
        Assert.Equal(3, issues.Length);
        Assert.Equal("-4", Assert.IsType<XElement>(GuidedDiagnosticTarget.Resolve(root, issues[0].Path)).Value);
        Assert.Equal("NaN", Assert.IsType<XElement>(GuidedDiagnosticTarget.Resolve(root, issues[1].Path)).Value);
        Assert.Equal("1.5", Assert.IsType<XAttribute>(GuidedDiagnosticTarget.Resolve(root, issues[2].Path)).Value);
    }

    [Fact]
    public void ReportsTheFirstMissingPeriod()
    {
        var root = XElement.Parse("""
            <lotSizingInstance><supplyChain planningHorizon="3">
              <periodicOperatingExpenditureBudget><values>100</values></periodicOperatingExpenditureBudget>
            </supplyChain></lotSizingInstance>
            """);
        var issue = Assert.Single(FinanceDiagnostics.Check(root));
        Assert.Equal("FINANCE.LENGTH", issue.Code);
        Assert.EndsWith(".values[1]", issue.Path);
    }
}
