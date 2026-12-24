namespace Lite.Conformance.Harness;

/// <summary>A stable zero-based shard selection applied after paths are sorted.</summary>
internal readonly record struct ShardSpec(int Index, int Count)
{
    public static ShardSpec All => new(0, 1);

    public static bool TryParse(string value, out ShardSpec shard)
    {
        shard = All;
        var parts = value.Split('/', StringSplitOptions.TrimEntries);
        if (parts.Length != 2 ||
            !int.TryParse(parts[0], out var index) ||
            !int.TryParse(parts[1], out var count) ||
            count < 1 || index < 0 || index >= count)
            return false;
        shard = new ShardSpec(index, count);
        return true;
    }

    public IEnumerable<T> Apply<T>(IEnumerable<T> source)
    {
        if (Count == 1) return source;
        var index = Index;
        var count = Count;
        return source.Where((_, position) => position % count == index);
    }

    /// <summary>This shard's paths under a split balanced by expected duration: the longest path
    /// goes first, each to the shard with the least work so far. Every tie breaks on path or shard
    /// index, so separate runners compute the same split. The result keeps the input order.</summary>
    public IReadOnlyList<string> ApplyWeighted(IReadOnlyList<string> paths, Func<string, long> weight)
    {
        if (Count == 1) return paths;
        var load = new PriorityQueue<int, (long Work, int Shard)>();
        for (var i = 0; i < Count; i++) load.Enqueue(i, (0, i));
        var mine = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (path, cost) in paths.Select(path => (Path: path, Cost: weight(path)))
                     .OrderByDescending(item => item.Cost).ThenBy(item => item.Path, StringComparer.Ordinal))
        {
            load.TryDequeue(out var shard, out var key);
            if (shard == Index) mine.Add(path);
            load.Enqueue(shard, (key.Work + cost, shard));
        }
        return paths.Where(mine.Contains).ToArray();
    }

    public override string ToString() => $"{Index}/{Count}";
}
