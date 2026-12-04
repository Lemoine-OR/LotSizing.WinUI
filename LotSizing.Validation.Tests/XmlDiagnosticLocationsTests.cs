using Xunit;

namespace LotSizing.Validation.Tests;

public sealed class XmlDiagnosticLocationsTests
{
    [Fact]
    public void InvalidRecoveryYieldPointsToItsValueInTheOriginalXml()
    {
        var xml = "<lotSizingInstance>\r\n  <!-- début\u2028fin -->\r\n  <closedLoopReturnStreams>" +
            "<closedLoopReturnStream id='9' recoveryYield = '9.8' />" +
            "</closedLoopReturnStreams>\r\n</lotSizingInstance>";

        var message = Assert.Single(InstanceXmlValidation.Validate(xml).Messages);
        Assert.True(message.IsBlocking);
        Assert.Equal("RET-RENDEMENT", message.Code);
        var location = Assert.IsType<XmlDiagnosticRange>(new XmlDiagnosticLocations(xml).Find(message.Path));
        Assert.Equal(3, location.Line);
        Assert.Equal("9.8", XmlDiagnosticLocations.NormalizeLineEndings(xml)[location.Start..location.End]);
    }

    [Fact]
    public void MissingValuePointsToTheSectionWithoutHighlightingAnotherValue()
    {
        const string xml = "<lotSizingInstance><supplyChain><planningHorizon>12</planningHorizon></supplyChain></lotSizingInstance>";
        var location = Assert.IsType<XmlDiagnosticRange>(new XmlDiagnosticLocations(xml).Find("instance.supplyChain.planningHorizon.missing"));
        Assert.Equal(location.Start, location.End);
        Assert.Equal(1, location.Line);
    }
}
