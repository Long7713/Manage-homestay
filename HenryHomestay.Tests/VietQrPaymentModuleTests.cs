using HenryHomestay.BLL;

namespace HenryHomestay.Tests;

[Collection("HomestayDb")]
public class VietQrPaymentModuleTests
{
    private readonly SystemService _systemService = new();
    private readonly PaymentService _paymentService = new();
    private readonly BookingService _bookingService = new();
    private readonly RoomService _roomService = new();

    [Fact(DisplayName = "TC_PAY_01: System settings provide VietQR and bank transfer credentials")]
    public void TC_PAY_01_GetSettings_ReturnsValidBankAndQrInfo()
    {
        var cfg = _systemService.GetSettings();
        Assert.False(string.IsNullOrWhiteSpace(cfg.BankName));
        Assert.False(string.IsNullOrWhiteSpace(cfg.BankAccountNumber));
        Assert.False(string.IsNullOrWhiteSpace(cfg.BankAccountHolder));
        Assert.InRange(cfg.DepositPercent, (byte)1, (byte)100);
    }

    [Fact(DisplayName = "TC_PAY_02: New booking creates a pending payment transaction")]
    public void TC_PAY_02_NewBooking_CreatesPendingTransaction()
    {
        var room52 = _roomService.GetRoomByCodeOrId("52")!;
        var bk = _bookingService.CreateBooking(6, room52.Id, DateTime.Today.AddDays(40), DateTime.Today.AddDays(42), 2, 0, 0, 0, "Trần Thị Mai", "0987654321", "maitran@example.com", null, null, "DEPOSIT").Data!;

        var pending = _paymentService.GetPayments(onlyPending: true);
        Assert.Contains(pending, p => p.BookingCode == bk.BookingCode && p.Status == "PENDING");
    }

    [Fact(DisplayName = "TC_PAY_03: Confirming pending payment updates booking paid amount and status")]
    public void TC_PAY_03_ConfirmPayment_UpdatesBookingToConfirmed()
    {
        var room71 = _roomService.GetRoomByCodeOrId("71")!;
        var bk = _bookingService.CreateBooking(7, room71.Id, DateTime.Today.AddDays(45), DateTime.Today.AddDays(47), 2, 0, 0, 0, "Lê Hoàng Nam", "0903111222", "namle@example.com", null, null, "FULL").Data!;

        var tx = _paymentService.GetPayments(onlyPending: true).First(p => p.BookingCode == bk.BookingCode);
        var confirmRes = _paymentService.ConfirmPayment(tx.Id, staffUserId: 1);
        Assert.True(confirmRes.Success);

        var updatedBk = _bookingService.GetBookingByCodeOrId(bk.BookingCode)!;
        Assert.Equal("CONFIRMED", updatedBk.Status);
        Assert.Equal(updatedBk.TotalAmount, updatedBk.PaidAmount);
        Assert.Equal(0m, updatedBk.RemainingAmount);
    }

    [Fact(DisplayName = "TC_PAY_04: Confirming already confirmed payment is rejected")]
    public void TC_PAY_04_DoubleConfirmPayment_ReturnsFail()
    {
        var confirmedTx = _paymentService.GetPayments(onlyPending: false).First(p => p.Status == "CONFIRMED");
        var res = _paymentService.ConfirmPayment(confirmedTx.Id, staffUserId: 1);
        Assert.False(res.Success);
    }

    [Fact(DisplayName = "TC_PAY_05: Confirming payment on cancelled booking is blocked")]
    public void TC_PAY_05_ConfirmCancelledBookingPayment_ReturnsFail()
    {
        var room81 = _roomService.GetRoomByCodeOrId("81")!;
        var bk = _bookingService.CreateBooking(5, room81.Id, DateTime.Today.AddDays(50), DateTime.Today.AddDays(52), 2, 0, 0, 0, "Nguyễn Quốc Huy", "0912345678", "quochuy@example.com", null, null, "FULL").Data!;
        var tx = _paymentService.GetPayments(onlyPending: true).First(p => p.BookingCode == bk.BookingCode);

        _bookingService.CancelBooking(bk.Id, 1);
        var confirmRes = _paymentService.ConfirmPayment(tx.Id, 1);
        Assert.False(confirmRes.Success);
    }
}
