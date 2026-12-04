using Xunit;

namespace LotSizing.Validation.Tests;

public sealed class NetworkFlowRoutesTests
{
    [Fact]
    public void HubUsesDistinctPortsAndTracksForParallelAndReturningFlows()
    {
        var hub = new NetworkBox(550, 200, 204, 80);
        var paris = new NetworkBox(815, 140, 204, 80);
        var bordeaux = new NetworkBox(815, 256, 204, 80);
        var routes = NetworkFlowRoutes.Route(
        [
            new(hub, paris, 2, 3), new(hub, paris, 2, 3), new(paris, hub, 3, 2),
            new(hub, bordeaux, 2, 3), new(hub, bordeaux, 2, 3)
        ]);
        var hubPorts = routes.Select((route, index) => index == 2 ? route[^1] : route[0]).ToArray();
        Assert.All(hubPorts, port => Assert.Equal(hub.Right, port.X));
        Assert.Equal(5, hubPorts.Select(port => port.Y).Distinct().Count());
        Assert.Equal(5, routes.Select(route => route[1].X).Distinct().Count());
        Assert.All(routes, route => Assert.InRange(route[1].X, hub.Right, paris.X));
        Assert.Equal(paris.X, routes[2][0].X);
        Assert.Equal(hub.Right, routes[2][^1].X);
    }
}

