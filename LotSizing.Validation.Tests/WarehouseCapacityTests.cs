using System.Xml.Serialization;
using LotSizingDataModel.Core.PhysicalModel;
using Xunit;

namespace LotSizing.Validation.Tests;

public sealed class WarehouseCapacityTests
{
    [Fact]
    public void MixedCapacityRoundTripsWithZeroAndFinitePeriodsIntact()
    {
        var serializer = new XmlSerializer(typeof(PlantWarehouse));
        using var input = new StringReader("""
            <plantWarehouse name="Stock Lille">
              <capacityConstraint><values>240</values><values>INF</values><values>0</values></capacityConstraint>
            </plantWarehouse>
            """);
        var stock = Assert.IsType<PlantWarehouse>(serializer.Deserialize(input));
        Assert.Equal(240, stock.GetStorageCapacity(1));
        Assert.Null(stock.GetStorageCapacity(2));
        Assert.True(double.IsPositiveInfinity(stock.CapacityConstraint!.GetMaximumCapacity(2)));
        Assert.Equal(0, stock.GetStorageCapacity(3));
        stock.ResizeTimeSeries(4);
        Assert.Null(stock.GetStorageCapacity(4));
        using var saved = new StringWriter();
        serializer.Serialize(saved, stock);
        using var reopened = new StringReader(saved.ToString());
        var loaded = Assert.IsType<PlantWarehouse>(serializer.Deserialize(reopened));
        Assert.Equal(new double?[] { 240, null, 0, null }, Enumerable.Range(1, 4).Select(loaded.GetStorageCapacity));
    }

    [Fact]
    public void NoCapacityMeansUnbounded()
    {
        var stock = new PlantWarehouse("Stock Lille");
        Assert.Null(stock.GetStorageCapacity(1));
    }

    [Fact]
    public void WorkCenterPersistsAnUnlimitedPeriodAndAClosure()
    {
        var serializer = new XmlSerializer(typeof(WorkCenter));
        using var input = new StringReader("""
            <workCenter id="1" name="Assemblage final">
              <capacityConstraint><values>160</values><values>INF</values><values>0</values></capacityConstraint>
            </workCenter>
            """);
        var center = Assert.IsType<WorkCenter>(serializer.Deserialize(input));
        Assert.Null(new WorkCenter().GetProductionCapacity(2));
        Assert.Equal(160, center.GetProductionCapacity(1));
        Assert.Null(center.GetProductionCapacity(2));
        Assert.Equal(0, center.GetProductionCapacity(3));
        center.ResizeTimeSeries(4);
        using var saved = new StringWriter();
        serializer.Serialize(saved, center);
        using var reopened = new StringReader(saved.ToString());
        var loaded = Assert.IsType<WorkCenter>(serializer.Deserialize(reopened));
        Assert.Equal(new double?[] { 160, null, 0, null }, Enumerable.Range(1, 4).Select(loaded.GetProductionCapacity));
    }

    [Theory]
    [InlineData(50, 35, 10, 0, 0)]
    [InlineData(58, 30, 18, 3, 0)]
    [InlineData(50, 45, 10, 0, 5)]
    [InlineData(58, 40, 18, 3, 8)]
    public void IdentifiesIndependentArticleAndWarehouseLimits(double atlas, double others, double required, double articleExcess, double warehouseExcess)
    {
        var article = StorageCapacityCheck.Evaluate(atlas, 40, 15);
        var warehouse = StorageCapacityCheck.Evaluate(atlas + others, 90, 0);
        Assert.Equal(required, article.RequiredAdditional);
        Assert.Equal(articleExcess, article.Excess);
        Assert.Equal(warehouseExcess, warehouse.Excess);
    }
}