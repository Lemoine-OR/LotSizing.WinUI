namespace LotSizing.Validation;

/// <summary>Assigns separate ports and routing tracks to visible connections.</summary>
public static class NetworkFlowRoutes
{
    public static IReadOnlyList<NetworkPosition[]> Route(IReadOnlyList<FlowRouteInput> inputs)
    {
        var routes = inputs.Select((input, index) => new RouteEntry(input, index)).ToArray();
        var ports = routes.SelectMany(route => new[]
        {
            new Port(route, true, route.Input.Origin, route.FromRight, route.Input.Destination.CenterY),
            new Port(route, false, route.Input.Destination, route.ToRight, route.Input.Origin.CenterY)
        });
        foreach (var group in ports.GroupBy(port => (port.Box, port.Right)))
        {
            var ordered = group.OrderBy(port => port.OtherY).ThenBy(port => port.Route.Index).ThenBy(port => port.Start).ToArray();
            var margin = Math.Min(14, group.Key.Box.Height / 4);
            for (var index = 0; index < ordered.Length; index++)
            {
                var port = ordered[index];
                var y = port.Box.Y + margin + (port.Box.Height - 2 * margin) * (index + 1) / (ordered.Length + 1);
                var point = new NetworkPosition(port.Right ? port.Box.Right : port.Box.X, y);
                if (port.Start)
                    port.Route.Start = point;
                else
                    port.Route.End = point;
            }
        }

        foreach (var corridor in routes.GroupBy(route => (Math.Min(route.Input.OriginColumn, route.Input.DestinationColumn),
                     Math.Max(route.Input.OriginColumn, route.Input.DestinationColumn), route.Overlaps)))
        {
            var ordered = corridor.OrderBy(route => (route.Start.Y + route.End.Y) / 2).ThenBy(route => route.Index).ToArray();
            var commonLeft = ordered.Max(route => Math.Min(route.Start.X, route.End.X));
            var commonRight = ordered.Min(route => Math.Max(route.Start.X, route.End.X));
            for (var index = 0; index < ordered.Length; index++)
            {
                var route = ordered[index];
                var fraction = (double)(index + 1) / (ordered.Length + 1);
                var start = route.Start;
                var end = route.End;
                if (route.Overlaps)
                {
                    var x = Math.Max(start.X, end.X) + 12 + 6 * index;
                    route.Points = [start, new(x, start.Y), new(x, end.Y), end];
                }
                else if (corridor.Key.Item2 - corridor.Key.Item1 > 1)
                {
                    var offset = Math.Min(Math.Abs(start.X - end.X) / 4, 10 + 4 * index);
                    var first = start.X + (route.FromRight ? offset : -offset);
                    var last = end.X + (route.ToRight ? offset : -offset);
                    var y = Math.Max(6, 48 - 5 * index);
                    route.Points = [start, new(first, start.Y), new(first, y), new(last, y), new(last, end.Y), end];
                }
                else
                {
                    var left = commonRight > commonLeft ? commonLeft : Math.Min(start.X, end.X);
                    var right = commonRight > commonLeft ? commonRight : Math.Max(start.X, end.X);
                    var x = left + (right - left) * fraction;
                    route.Points = [start, new(x, start.Y), new(x, end.Y), end];
                }
            }
        }

        return routes.Select(route => route.Points).ToArray();
    }

    private sealed record Port(RouteEntry Route, bool Start, NetworkBox Box, bool Right, double OtherY);

    private sealed class RouteEntry(FlowRouteInput input, int index)
    {
        public FlowRouteInput Input { get; } = input;
        public int Index { get; } = index;
        public bool Overlaps => Input.Origin.Right >= Input.Destination.X && Input.Destination.Right >= Input.Origin.X;
        public bool FromRight => Input.Destination.Right >= Input.Origin.X;
        public bool ToRight => Input.Origin.Right >= Input.Destination.X;
        public NetworkPosition Start { get; set; } = new(0, 0);
        public NetworkPosition End { get; set; } = new(0, 0);
        public NetworkPosition[] Points { get; set; } = [];
    }
}

public sealed record NetworkBox(double X, double Y, double Width, double Height)
{
    public double Right => X + Width;
    public double CenterY => Y + Height / 2;
}

public sealed record FlowRouteInput(NetworkBox Origin, NetworkBox Destination, int OriginColumn, int DestinationColumn);

