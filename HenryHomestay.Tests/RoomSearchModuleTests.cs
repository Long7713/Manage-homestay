using HenryHomestay.BLL;

namespace HenryHomestay.Tests;

[Collection("HomestayDb")]
public class RoomSearchModuleTests
{
    private readonly RoomService _roomService = new();

    [Fact(DisplayName = "TC_SEARCH_01: Load active room list from database")]
    public void TC_SEARCH_01_GetActiveRooms_ReturnsSeededRooms()
    {
        var rooms = _roomService.GetRooms(includeHidden: false);
        Assert.True(rooms.Count >= 6);
        Assert.All(rooms, r => Assert.Equal("ACTIVE", r.Status));
    }

    [Fact(DisplayName = "TC_SEARCH_02: Filter rooms by price range")]
    public void TC_SEARCH_02_FilterByPriceRange_ReturnsMatchingRooms()
    {
        var rooms = _roomService.SearchRooms(null, null, guests: 1, minPrice: 1200000m, maxPrice: 1500000m);
        Assert.NotEmpty(rooms);
        Assert.All(rooms, r => Assert.InRange(r.PricePerNight, 1200000m, 1500000m));
    }

    [Fact(DisplayName = "TC_SEARCH_03: Filter rooms by room type and amenities")]
    public void TC_SEARCH_03_FilterByTypeAndAmenities_ReturnsMatchingRooms()
    {
        var rooms = _roomService.SearchRooms(
            null,
            null,
            guests: 2,
            typeCodes: new List<string> { "studio" },
            amenityCodes: new List<string> { "wifi", "kitchen" });

        Assert.Single(rooms);
        Assert.Equal("71", rooms[0].RoomCode);
    }

    [Fact(DisplayName = "TC_SEARCH_04: Filter with impossible budget returns empty list")]
    public void TC_SEARCH_04_NoMatchingRooms_ReturnsEmptyList()
    {
        var rooms = _roomService.SearchRooms(null, null, guests: 10, minPrice: 9000000m);
        Assert.Empty(rooms);
    }

    [Fact(DisplayName = "TC_SEARCH_05: Search by dates excludes already booked room")]
    public void TC_SEARCH_05_SearchByDates_ExcludesBookedRoom()
    {
        // Room 42 is booked in seed data for (Today + 1) to (Today + 3)
        var ci = DateTime.Today.AddDays(1);
        var co = DateTime.Today.AddDays(3);

        var available = _roomService.SearchRooms(ci, co, guests: 2);
        Assert.DoesNotContain(available, r => r.RoomCode == "42");
    }
}
