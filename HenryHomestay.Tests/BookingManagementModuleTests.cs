using HenryHomestay.BLL;

namespace HenryHomestay.Tests;

[Collection("HomestayDb")]
public class BookingManagementModuleTests
{
    private readonly BookingService _bookingService = new();
    private readonly PaymentService _paymentService = new();
    private readonly RoomService _roomService = new();

    [Fact(DisplayName = "TC_ORDER_01: Filter bookings by keyword and status")]
    public void TC_ORDER_01_FilterBookings_ReturnsExpectedResults()
    {
        var byCode = _bookingService.GetBookings(keyword: "HN-270002");
        Assert.Single(byCode);
        Assert.Equal("CHECKED_IN", byCode[0].Status);

        var confirmed = _bookingService.GetBookings(status: "CONFIRMED");
        Assert.All(confirmed, b => Assert.Equal("CONFIRMED", b.Status));
    }

    [Fact(DisplayName = "TC_ORDER_02: Update booking dates and room when no clash exists")]
    public void TC_ORDER_02_UpdateScheduleOrRoom_NoClash_Success()
    {
        var room41 = _roomService.GetRoomByCodeOrId("41")!;
        var room51 = _roomService.GetRoomByCodeOrId("51")!;
        var bk = _bookingService.CreateBooking(5, room41.Id, DateTime.Today.AddDays(60), DateTime.Today.AddDays(62), 2, 0, 0, 0, "Nguyễn Quốc Huy", "0912345678", "quochuy@example.com", null, null, "FULL").Data!;

        var upd = _bookingService.UpdateBookingScheduleOrRoom(bk.Id, DateTime.Today.AddDays(63), DateTime.Today.AddDays(66), room51.Id);
        Assert.True(upd.Success);

        var refreshed = _bookingService.GetBookingByCodeOrId(bk.BookingCode)!;
        Assert.Equal("51", refreshed.RoomCode);
        Assert.Equal(3, refreshed.Nights);
    }

    [Fact(DisplayName = "TC_ORDER_03: Reject schedule or room update when dates overlap another booking")]
    public void TC_ORDER_03_UpdateScheduleOrRoom_WithClash_ReturnsFail()
    {
        var room41 = _roomService.GetRoomByCodeOrId("41")!;
        var room42 = _roomService.GetRoomByCodeOrId("42")!;
        var bk = _bookingService.CreateBooking(6, room41.Id, DateTime.Today.AddDays(70), DateTime.Today.AddDays(72), 2, 0, 0, 0, "Trần Thị Mai", "0987654321", "maitran@example.com", null, null, "FULL").Data!;

        // Try moving to room 42 on Today+1..Today+3 (clashes with HN-270001)
        var clash = _bookingService.UpdateBookingScheduleOrRoom(bk.Id, DateTime.Today.AddDays(1), DateTime.Today.AddDays(3), room42.Id);
        Assert.False(clash.Success);
    }

    [Fact(DisplayName = "TC_ORDER_04: Advance booking workflow Confirmed -> Checked-In -> Completed")]
    public void TC_ORDER_04_AdvanceBookingStatus_FullLifecycle()
    {
        var room52 = _roomService.GetRoomByCodeOrId("52")!;
        var bk = _bookingService.CreateBooking(7, room52.Id, DateTime.Today.AddDays(75), DateTime.Today.AddDays(77), 2, 0, 0, 0, "Lê Hoàng Nam", "0903111222", "namle@example.com", null, null, "FULL").Data!;
        var tx = _paymentService.GetPayments(onlyPending: true).First(p => p.BookingCode == bk.BookingCode);
        _paymentService.ConfirmPayment(tx.Id, 1);

        Assert.True(_bookingService.AdvanceBookingStatus(bk.Id, "CHECKED_IN").Success);
        Assert.True(_bookingService.AdvanceBookingStatus(bk.Id, "COMPLETED").Success);

        var done = _bookingService.GetBookingByCodeOrId(bk.BookingCode)!;
        Assert.Equal("COMPLETED", done.Status);
    }

    [Fact(DisplayName = "TC_ORDER_05: Cancel paid booking >= 24h before check-in sets WAITING_REFUND and supports refund")]
    public void TC_ORDER_05_CancelBefore24hAndConfirmRefund_Success()
    {
        var room71 = _roomService.GetRoomByCodeOrId("71")!;
        var bk = _bookingService.CreateBooking(5, room71.Id, DateTime.Today.AddDays(80), DateTime.Today.AddDays(82), 2, 0, 0, 0, "Nguyễn Quốc Huy", "0912345678", "quochuy@example.com", null, null, "DEPOSIT").Data!;
        var tx = _paymentService.GetPayments(onlyPending: true).First(p => p.BookingCode == bk.BookingCode);
        _paymentService.ConfirmPayment(tx.Id, 1);

        var cancelRes = _bookingService.CancelBooking(bk.Id, 1);
        Assert.True(cancelRes.Success);

        var cancelled = _bookingService.GetBookingByCodeOrId(bk.BookingCode)!;
        Assert.Equal("WAITING_REFUND", cancelled.RefundStatus);

        var refundRes = _paymentService.ConfirmRefund(bk.Id, 1);
        Assert.True(refundRes.Success);
        Assert.Equal("REFUNDED", _bookingService.GetBookingByCodeOrId(bk.BookingCode)!.RefundStatus);
    }
}
