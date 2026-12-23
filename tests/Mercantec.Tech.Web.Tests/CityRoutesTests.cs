using Mercantec.Tech.Contracts.City;
using Mercantec.Tech.Web.Components.CityGame;

namespace Mercantec.Tech.Web.Tests;

public sealed class CityRoutesTests
{
    [Fact]
    public void Standard_route_runs_between_the_centres_of_the_two_frontages()
    {
        var city = CityRules.Create(DateTimeOffset.UnixEpoch);
        Assert.Equal("2,4 3,4 4,4 5,4 6,4", CityRoutes.Find(city.Buildings[0], city.Buildings[1], city.Tiles));
    }

    [Fact]
    public void A_shared_road_needs_only_one_waypoint()
    {
        var from = new CityBuilding(0) { X = 1, Y = 2 };
        var to = new CityBuilding(1) { X = 5, Y = 2 };
        Assert.Equal("4,3", CityRoutes.Find(from, to, [new(4, 3, "road")]));
    }

    [Fact]
    public void A_detour_can_cross_a_district_boundary_without_cutting_corners()
    {
        var from = new CityBuilding(0) { X = 9, Y = 0 };
        var to = new CityBuilding(1) { X = 12, Y = 4 };
        CityTile[] tiles = [new(10, 2, "road"), new(11, 2, "road"), new(12, 2, "road"),
            new(12, 3, "road"), new(13, 3, "road"), new(11, 3, "tree")];

        Assert.Equal("10,2 11,2 12,2 12,3 13,3", CityRoutes.Find(from, to, tiles));
        tiles[2] = new(12, 2, "flower");
        Assert.Null(CityRoutes.Find(from, to, tiles));
    }

    [Fact]
    public void An_unpaved_frontage_centre_keeps_both_endpoints_available()
    {
        var from = new CityBuilding(0) { X = 1, Y = 2 };
        var to = new CityBuilding(1) { X = 5, Y = 2 };
        CityTile[] tiles = [new(1, 4, "road"), new(3, 4, "road"), new(4, 4, "road"), new(5, 4, "road")];
        Assert.Equal("3,4 4,4 5,4", CityRoutes.Find(from, to, tiles));
    }
}
