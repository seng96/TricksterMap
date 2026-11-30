using TricksterMap.Data;

namespace TricksterMap.Tests.Editing;

public sealed class MonsterSpawnPointPlacementTests
{
    [Fact]
    public void Samples_walkable_unoccupied_cells_in_world_bounds_without_repetition()
    {
        var map = new MapDataInfo { MapSizeX = 25, MapSizeY = 24 };
        var collision = new ConfigLayer
        {
            Type = 1, X = 5, Y = 4, BppX = 8, BppY = 12,
            Data = new byte[] { 0, 1, 2, 0, 0,  0, 0, 1, 0, 0,  1, 1, 1, 0, 0,  0, 0, 0, 0, 0 }
        };
        map.ConfigLayers.Add(collision);
        var existing = new PointObject { Type = 4, Id = 90, X = 1, Y = 1 };
        map.PointObjects.Add(existing);
        var placement = new MonsterSpawnPointPlacement(map, collision);

        Assert.Equal(5, placement.AvailableCells);
        var expected = new[] { (4, 18), (12, 18), (25, 6), (25, 18), (25, 24) };
        var all = placement.Sample(5, new Random(29));
        Assert.Equal(expected, all.Select(p => (p.X, p.Y)).OrderBy(p => p.X).ThenBy(p => p.Y));
        Assert.All(all, p => Assert.True(p.Type == 3 && p.Id == 0 && p.MapId == 0 && p.Options == 0));
        Assert.Same(existing, Assert.Single(map.PointObjects));

        var subset = placement.Sample(3, new Random(8)).Select(p => (p.X, p.Y)).ToArray();
        Assert.Equal(3, subset.Distinct().Count());
        Assert.All(subset, point => Assert.Contains(point, expected));
        Assert.Throws<ArgumentOutOfRangeException>(() => placement.Sample(6, new Random(29)));
    }

    [Fact]
    public void Native_portal_cells_and_existing_type_three_points_limit_available_placement()
    {
        var map = new MapDataInfo { Version = 303, MapSizeX = 63, MapSizeY = 15 };
        var collision = new ConfigLayer { Type = 1, X = 4, Y = 1, BppX = 16, BppY = 16, Data = new byte[4] };
        map.ConfigLayers.Add(collision);
        map.RangeObjects.Add(new RangeObject { Type = 9, Id = 1, Destination = 17, X1 = 16, Y1 = 0, X2 = 32, Y2 = 16 });
        for (int i = 0; i < MonsterSpawnPointPlacement.MonsterPointLimit - 1; i++)
            map.PointObjects.Add(new PointObject { Type = 3, X = 8, Y = 8 });

        var placement = new MonsterSpawnPointPlacement(map, collision);
        Assert.Equal(2, placement.AvailableCells);
        Assert.Equal(1, placement.MaximumCount);
        var added = Assert.Single(placement.Sample(1, new Random(42)));
        Assert.Contains(added.X, new[] { 40, 56 });
        Assert.Throws<ArgumentOutOfRangeException>(() => placement.Sample(2, new Random(42)));
        map.PointObjects.Add(added);

        using var reader = new BinaryReader(new MemoryStream(MapSaveHelper.Serialize(map)));
        var reopened = MapDataLoader.Load(reader);
        Assert.Equal(added.X, reopened.PointObjects.Last().X);
        Assert.Equal(17, Assert.Single(reopened.RangeObjects).Destination);
        Assert.Equal(0, new MonsterSpawnPointPlacement(reopened, reopened.ConfigLayers[0]).MaximumCount);
    }

    [Fact]
    public void No_walkable_cell_or_invalid_step_cannot_produce_a_spawn_point()
    {
        var map = new MapDataInfo { MapSizeX = 15, MapSizeY = 15 };
        var collision = new ConfigLayer { Type = 1, X = 1, Y = 1, BppX = 16, BppY = 16, Data = new byte[] { 1 } };
        map.ConfigLayers.Add(collision);
        var placement = new MonsterSpawnPointPlacement(map, collision);
        Assert.Equal(0, placement.AvailableCells);
        Assert.Throws<ArgumentOutOfRangeException>(() => placement.Sample(1, new Random(1)));
        collision.BppX = 0;
        Assert.Throws<ArgumentException>(() => new MonsterSpawnPointPlacement(map, collision));
    }

    [Fact]
    public void Generic_monster_points_can_share_zero_id_but_npc_keys_still_reject_duplicates()
    {
        var map = new MapDataInfo();
        var service = new PointObjectService();
        service.Add(map, new PointObject { Type = 3, X = 8, Y = 8 });
        service.Add(map, new PointObject { Type = 3, X = 24, Y = 8 });
        service.Update(map, 1, new PointObject { Type = 3, X = 40, Y = 8 });
        Assert.Equal(40, map.PointObjects[1].X);
        service.Add(map, new PointObject { Type = 4, Id = 24 });
        Assert.Throws<InvalidOperationException>(() => service.Add(map, new PointObject { Type = 4, Id = 24 }));
    }
}
