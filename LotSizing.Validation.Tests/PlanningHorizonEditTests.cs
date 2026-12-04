using System.Xml.Linq;
using Xunit;

namespace LotSizing.Validation.Tests;

public sealed class PlanningHorizonEditTests
{
    [Fact]
    public void ShortenedInstanceRestoresTheSameSeriesAfterXmlRoundTrip()
    {
        var root = XElement.Parse("""
            <lotSizingInstance><supplyChain planningHorizon="3">
              <demands><demand><quantities>9</quantities><quantities>8</quantities><quantities>7</quantities></demand></demands>
              <plants><plant><warehouse><capacityConstraint><values>5</values><values>INF</values><values>0</values></capacityConstraint></warehouse></plant></plants>
            </supplyChain></lotSizingInstance>
            """);
        var original = new XElement(root);
        PlanningHorizonEdit.Resize(root, 1);
        Assert.Single(root.Descendants("quantities"));
        Assert.Single(root.Descendants("values"));
        var reopened = XElement.Parse(root.ToString());
        PlanningHorizonEdit.Resize(reopened, 2);
        Assert.Equal("INF", reopened.Descendants("values").Last().Value);
        PlanningHorizonEdit.Resize(reopened, 3);
        Assert.True(XNode.DeepEquals(original, reopened));
    }

    [Fact]
    public void FinanceSeriesKeepTheirSignedValuesAfterHorizonRoundTrip()
    {
        var root = XElement.Parse("""
            <lotSizingInstance><supplyChain planningHorizon="2">
              <periodicOperatingExpenditureBudget><values>1200</values><values>1500</values></periodicOperatingExpenditureBudget>
              <cashFlowPolicy>
                <fixedNetCashFlow>40</fixedNetCashFlow><fixedNetCashFlow>-325.5</fixedNetCashFlow>
                <minimumCashBalance>-80</minimumCashBalance><minimumCashBalance>0</minimumCashBalance>
              </cashFlowPolicy>
            </supplyChain></lotSizingInstance>
            """);
        var original = new XElement(root);
        Assert.Equal(3, PlanningHorizonEdit.CountSeries(root));
        PlanningHorizonEdit.Resize(root, 1);
        Assert.Equal(3, root.Descendants().Count(element => element.Name.LocalName is "values" or "fixedNetCashFlow" or "minimumCashBalance"));
        var reopened = XElement.Parse(root.ToString());
        PlanningHorizonEdit.Resize(reopened, 2);
        Assert.True(XNode.DeepEquals(original, reopened));
        PlanningHorizonEdit.Resize(reopened, 3);
        Assert.Equal("0", reopened.Descendants("values").Last().Value);
        Assert.Equal("0", reopened.Descendants("fixedNetCashFlow").Last().Value);
        Assert.Equal("0", reopened.Descendants("minimumCashBalance").Last().Value);
    }

    [Fact]
    public void IndentedSeriesKeepsOneValuePerLineAfterSavingAndRestoring()
    {
        const string xml = """
            <lotSizingInstance>
              <supplyChain planningHorizon="3">
                <demands>
                  <demand>
                    <quantities>9</quantities>
                    <quantities>8</quantities>
                    <quantities>7</quantities>
                  </demand>
                </demands>
              </supplyChain>
            </lotSizingInstance>
            """;
        var root = XElement.Parse(xml, LoadOptions.PreserveWhitespace);
        var original = root.ToString(SaveOptions.DisableFormatting);

        PlanningHorizonEdit.Resize(root, 1);
        var saved = root.ToString(SaveOptions.DisableFormatting);
        Assert.DoesNotContain(new string('\n', 2), saved);
        var reopened = XElement.Parse(saved, LoadOptions.PreserveWhitespace);
        PlanningHorizonEdit.Resize(reopened, 3);

        Assert.Equal(original, reopened.ToString(SaveOptions.DisableFormatting));
    }

}
