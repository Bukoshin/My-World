namespace NpcSim;

public static class Population
{
    public static List<NpcRecord> Create(int count, NavGrid grid, int seed)
    {
        var rng = new Random(seed);
        var jobs = Enum.GetValues<Job>();
        var list = new List<NpcRecord>(count);
        for (var i = 0; i < count; i++)
        {
            int x, z, tries = 0;
            do { x = grid.MinX + rng.Next(grid.Size); z = grid.MinZ + rng.Next(grid.Size); }
            while (grid.StandHeight(x, z) == NavGrid.NoGround && ++tries < 50);
            list.Add(new NpcRecord
            {
                Id = i, Name = $"NPC-{i}", Job = jobs[i % jobs.Length], Home = i % 20,
                X = x, Z = z, Gold = 100, Goods = rng.Next(5),
            });
            list[^1].Memories.Add(new Memory(0, "born", i, 1));
        }
        return list;
    }

    /// <summary>Fingerprint of everything that must survive tier switches (not position: active NPCs move).</summary>
    public static (int Count, int DistinctIds, long Gold, long Memories) Fingerprint(IReadOnlyList<NpcRecord> npcs) =>
        (npcs.Count, npcs.Select(n => n.Id).Distinct().Count(), npcs.Sum(n => n.Gold), npcs.Sum(n => (long)n.Memories.Count));
}
