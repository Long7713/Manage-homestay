using HenryHomestay.BLL;

namespace HenryHomestay.Tests;

[Collection("HomestayDb")]
public class BookingModuleTests
{
    private readonly BookingService _bookingService = new();
    private readonly RoomService _roomService = new();

    [Fact(DisplayName = "TC_BOOK_01: Reject booking when check-out is not after check-in")]
    public void TC_BOOK_01_InvalidDates_ReturnsFail()
    {
        var room = _roomService.GetRoomByCodeOrId("41")!;
        var ci = DateTime.Today.AddDays(20);
        var res = _bookingService.CreateBooking(5, room.Id, ci, ci, 2, 0, 0, 0, "Nguyễn Quốc Huy", "0912345678", "quochuy@example.com", null, null, "FULL");
        Assert.False(res.Success);
    }

    [Fact(DisplayName = "TC_BOOK_02: Reject booking exceeding room max guests or disallowed pets")]
    public void TC_BOOK_02_ExceedGuestsOrDisallowedPets_ReturnsFail()
    {
        var room41 = _roomService.GetRoomByCodeOrId("41")!; // max 4 guests, allow_pets = false
        var ci = DateTime.Today.AddDays(25);
        var co = DateTime.Today.AddDays(27);

        var overGuests = _bookingService.CreateBooking(5, room41.Id, ci, co, 5, 0, 0, 0, "Nguyễn Quốc Huy", "0912345678", "quochuy@example.com", null, null, "FULL");
        Assert.False(overGuests.Success);

        var withPets = _bookingService.CreateBooking(5, room41.Id, ci, co, 2, 0, 0, 1, "Nguyễn Quốc Huy", "0912345678", "quochuy@example.com", null, null, "FULL");
        Assert.False(withPets.Success);
    }

    [Fact(DisplayName = "TC_BOOK_03: Reject double-booking on overlapping dates")]
    public void TC_BOOK_03_OverlappingDates_PreventedByRoomNights()
    {
        var room42 = _roomService.GetRoomByCodeOrId("42")!;
        // Room 42 is already booked Today+1..Today+3
        var res = _bookingService.CreateBooking(5, room42.Id, DateTime.Today.AddDays(1), DateTime.Today.AddDays(3), 2, 0, 0, 0, "Nguyễn Quốc Huy", "0912345678", "quochuy@example.com", null, null, "DEPOSIT");
        Assert.False(res.Success);
        Assert.Contains("đã có khách đặt", res.Message);
    }

    [Fact(DisplayName = "TC_BOOK_04: Create booking with 30% deposit calculates amounts accurately")]
    public void TC_BOOK_04_CreateDepositBooking_CalculatesCorrectDeposit()
    {
        var room41 = _roomService.GetRoomByCodeOrId("41")!; // 1,099,000 / night
        var ci = DateTime.Today.AddDays(30);
        var co = DateTime.Today.AddDays(32); // 2 nights = 2,198,000

        var res = _bookingService.CreateBooking(5, room41.Id, ci, co, 2, 0, 0, 0, "Nguyễn Quốc Huy", "0912345678", "quochuy@example.com", "079201001234", null, "DEPOSIT");
        Assert.True(res.Success);
        Assert.NotNull(res.Data);
        Assert.Equal(2198000m, res.Data!.TotalAmount);
        Assert.Equal(Math.Ceiling(2198000m * 0.30m), res.Data.DepositAmount);
        Assert.Equal("PENDING_PAYMENT", res.Data.Status);
    }

    [Fact(DisplayName = "TC_BOOK_05: Create full payment booking generates unique booking code")]
    public void TC_BOOK_05_CreateFullBooking_GeneratesUniqueCode()
    {
        var room51 = _roomService.GetRoomByCodeOrId("51")!;
        var ci = DateTime.Today.AddDays(35);
        var co = DateTime.Today.AddDays(37);

        var res = _bookingService.CreateBooking(6, room51.Id, ci, co, 2, 0, 0, 0, "Trần Thị Mai", "0987654321", "maitran@example.com", null, null, "FULL");
        Assert.True(res.Success);
        Assert.StartsWith("HN-", res.Data!.BookingCode);
        Assert.Equal(2, res.Data.Nights);
    }
}
