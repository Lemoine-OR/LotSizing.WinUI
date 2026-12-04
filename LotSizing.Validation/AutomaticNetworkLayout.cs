namespace LotSizing.Validation;

/// <summary>Orders sites by their links while keeping each plant and its warehouse in the same block.</summary>
public static class AutomaticNetworkLayout
{
    public const double PlantWarehouseGap = 22;
    private sealed record Block(SupplySite Main, SupplySite? Warehouse);
    private sealed record Link(Block Left, Block Right, int LeftColumn, int RightColumn);

    public static IReadOnlyDictionary<SupplySite, NetworkPosition> Arrange(GuidedSupplyNetwork network, double cardHeight)
    {
        var columns = Enumerable.Range(0, 4).Select(_ => new List<Block>()).ToArray();
        var blocks = new Dictionary<SupplySite, Block>();
        var warehouses = network.Sites.Where(site => site.Kind == SiteKind.PlantWarehouse)
            .ToDictionary(site => site.Owner);
        var byBlock = new Dictionary<Block, int>();
        foreach (var site in network.Sites.Where(site => site.Kind != SiteKind.PlantWarehouse))
        {
            var warehouse = site.Kind == SiteKind.Plant ? warehouses.GetValueOrDefault(site.Record) : null;
            var block = new Block(site, warehouse);
            var column = Column(site);
            blocks.Add(site, block);
            byBlock.Add(block, column);
            columns[column].Add(block);
            if (warehouse is not null)
                blocks.Add(warehouse, block);
        }

        var links = network.Flows.Where(flow => flow.Kind != FlowKind.Ownership)
            .Select(flow => (From: blocks[flow.Origin], To: blocks[flow.Destination]))
            .Where(edge => byBlock[edge.From] != byBlock[edge.To])
            .Select(edge => byBlock[edge.From] < byBlock[edge.To]
                ? new Link(edge.From, edge.To, byBlock[edge.From], byBlock[edge.To])
                : new Link(edge.To, edge.From, byBlock[edge.To], byBlock[edge.From]))
            .Distinct().ToArray();

        var neighbors = links.SelectMany(link => new[] { (Site: link.Left, Neighbor: link.Right), (Site: link.Right, Neighbor: link.Left) })
            .ToLookup(edge => edge.Site, edge => edge.Neighbor);
        var best = columns.Select(column => column.ToArray()).ToArray();
        var score = Crossings(links, Ranks(columns));
        for (var pass = 0; pass < 6; pass++)
        {
            var forward = pass % 2 == 0;
            var order = forward ? Enumerable.Range(1, 3) : Enumerable.Range(0, 3).Reverse();
            foreach (var column in order)
            {
                var ranks = Ranks(columns);
                columns[column] = columns[column].OrderBy(block =>
                {
                    var opposite = neighbors[block].Where(neighbor => forward ? byBlock[neighbor] < column : byBlock[neighbor] > column)
                        .Select(neighbor => (ranks[neighbor] + .5) / columns[byBlock[neighbor]].Count).ToArray();
                    return opposite.Length > 0 ? opposite.Average() : (ranks[block] + .5) / columns[column].Count;
                }).ToList();
            }
            var candidate = Crossings(links, Ranks(columns));
            if (candidate < score)
            {
                score = candidate;
                best = columns.Select(column => column.ToArray()).ToArray();
            }
        }

        // Keep a wider aisle between blocks than between a plant and its warehouse.
        const double blockGap = 46;
        const double top = 62;
        var spans = best.Select(column => column.Sum(block => block.Warehouse is null
                ? cardHeight + blockGap : 2 * cardHeight + PlantWarehouseGap + blockGap)).ToArray();
        var tallest = spans.Max();
        var result = new Dictionary<SupplySite, NetworkPosition>();
        for (var column = 0; column < best.Length; column++)
        {
            var y = top + (tallest - spans[column]) / 2;
            var x = 26 + 263 * column;
            foreach (var block in best[column])
            {
                result.Add(block.Main, new(x, y));
                y += cardHeight;
                if (block.Warehouse is not null)
                {
                    y += PlantWarehouseGap;
                    result.Add(block.Warehouse, new(x, y));
                    y += cardHeight;
                }
                y += blockGap;
            }
        }
        return result;
    }

    public static int Column(SupplySite site) => site.Kind switch
    {
        SiteKind.Supplier => 0,
        SiteKind.Plant or SiteKind.PlantWarehouse => 1,
        SiteKind.StandaloneWarehouse => 2,
        _ => 3
    };

    private static Dictionary<Block, int> Ranks(List<Block>[] columns) =>
        columns.SelectMany(column => column.Select((block, rank) => (block, rank))).ToDictionary(pair => pair.block, pair => pair.rank);

    private static long Crossings(IEnumerable<Link> links, Dictionary<Block, int> ranks)
    {
        long count = 0;
        foreach (var pair in links.GroupBy(link => (link.LeftColumn, link.RightColumn)))
        {
            var ordered = pair.OrderBy(link => ranks[link.Left]).ThenBy(link => ranks[link.Right]).ToArray();
            // Count inversions on the far column. Shared endpoints do not count.
            var fenwick = new int[ordered.Max(link => ranks[link.Right]) + 2];
            for (var index = 0; index < ordered.Length; index++)
            {
                var position = ranks[ordered[index].Right] + 1;
                var preceding = 0;
                for (var cell = position; cell > 0; cell -= cell & -cell)
                    preceding += fenwick[cell];
                count += index - preceding;
                for (var cell = position; cell < fenwick.Length; cell += cell & -cell)
                    fenwick[cell]++;
            }
        }
        return count;
    }
}


