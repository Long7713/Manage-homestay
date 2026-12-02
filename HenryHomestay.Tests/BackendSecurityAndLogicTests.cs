using HenryHomestay.BLL;
using HenryHomestay.Core.Models;
using HenryHomestay.DAL;

namespace HenryHomestay.Tests;

[CollectionDefinition("BackendIsolatedDb", DisableParallelization = true)]
public class BackendIsolatedDbCollection
{
}

[Collection("BackendIsolatedDb")]
public class BackendSecurityAndLogicTests : IDisposable
{
    private readonly string _dbPath;

    public BackendSecurityAndLogicTests()
    {
        _dbPath = Path.Combine(Path.GetTempPath(), $"henry_homestay_test_{Guid.NewGuid():N}.db");
        DatabaseConfigManager.UseIsolatedTestDatabase(_dbPath);
        DbInitializer.Initialize();
    }

    public void Dispose()
    {
        DatabaseConfigManager.ResetTestDatabase();
        try
        {
            if (File.Exists(_dbPath))
                File.Delete(_dbPath);
        }
        catch
        {
            // Ignore locked SQLite file cleanup on Windows
        }
    }

    [Fact]
    public void CancelBooking_RejectsNonOwnerCustomer_AllowsOwnerAndAdmin()
    {
        var bookingService = new BookingService();
        var authService = new AuthService();

        var owner = authService.Login("quochuy@example.com", "123456").Data!;
        var otherCustomer = authService.Login("maitran@example.com", "123456").Data!;
        var booking = bookingService.GetBookingByCodeOrId("HN-270001")!;

        Assert.Equal(owner.Id, booking.UserId);

        // IDOR attempt by another customer must fail
        var idorResult = bookingService.CancelBooking(booking.Id, otherCustomer.Id, "Thử hủy đơn người khác");
        Assert.False(idorResult.Success);
        Assert.Contains("không có quyền", idorResult.Message);

        // Booking remains unchanged
        var stillPending = bookingService.GetBookingByCodeOrId("HN-270001")!;
        Assert.Equal("PENDING_PAYMENT", stillPending.Status);

        // Owner can cancel their own booking
        var ownerResult = bookingService.CancelBooking(booking.Id, owner.Id, "Khách tự hủy");
        Assert.True(ownerResult.Success);
        Assert.Equal("CANCELLED", bookingService.GetBookingByCodeOrId("HN-270001")!.Status);
    }

    [Fact]
    public void CancelBooking_ForbidsCheckedInBooking_AndPreservesRoomNights()
    {
        var bookingService = new BookingService();
        var authService = new AuthService();

        var admin = authService.Login("admin@henry.example", "123456", requireAdminOrStaff: true).Data!;
        var checkedIn = bookingService.GetBookingByCodeOrId("HN-270002")!;
        Assert.Equal("CHECKED_IN", checkedIn.Status);

        var res = bookingService.CancelBooking(checkedIn.Id, admin.Id, "Thử hủy đơn đã nhận phòng");
        Assert.False(res.Success);
        Assert.Contains("CHECKED_IN", res.Message);

        using var db = DatabaseConfigManager.CreateDbContext();
        Assert.True(db.RoomNights.Any(rn => rn.BookingId == checkedIn.Id));
    }

    [Fact]
    public void SubmitRemainingPayment_EnforcesOwnershipDuplicatesAndBalancePayment()
    {
        var bookingService = new BookingService();
        var paymentService = new PaymentService();
        var authService = new AuthService();

        var owner = authService.Login("namle@example.com", "123456").Data!;
        var other = authService.Login("maitran@example.com", "123456").Data!;
        var admin = authService.Login("admin@henry.example", "123456", requireAdminOrStaff: true).Data!;

        // HN-270003 belongs to Lê Hoàng Nam, CONFIRMED, DEPOSIT (paid 30%, remaining > 0)
        var bk = bookingService.GetBookingByCodeOrId("HN-270003")!;
        Assert.Equal(owner.Id, bk.UserId);
        Assert.True(bk.RemainingAmount > 0);

        // Non-owner customer rejected
        var idorRes = paymentService.SubmitRemainingPayment(bk.Id, other.Id);
        Assert.False(idorRes.Success);
        Assert.Contains("không có quyền", idorRes.Message);

        // Owner submits remaining payment
        var submitRes = paymentService.SubmitRemainingPayment(bk.Id, owner.Id);
        Assert.True(submitRes.Success);

        // Duplicate submission while PENDING exists must be rejected
        var dupRes = paymentService.SubmitRemainingPayment(bk.Id, owner.Id);
        Assert.False(dupRes.Success);
        Assert.Contains("chờ xác nhận", dupRes.Message);

        // Verify created BALANCE payment and TypeDisplay/MethodDisplay
        var pending = paymentService.GetPayments(onlyPending: true)
            .FirstOrDefault(p => p.BookingId == bk.Id);
        Assert.NotNull(pending);
        Assert.Equal("BALANCE", pending!.Type);
        Assert.Equal(bk.RemainingAmount, pending.Amount);
        Assert.Equal("Thanh toán phần còn lại", pending.TypeDisplay);
        Assert.Equal("Thanh toán phần còn lại", pending.MethodDisplay);

        // Confirming payment settles the booking balance
        var confirmRes = paymentService.ConfirmPayment(pending.Id, admin.Id);
        Assert.True(confirmRes.Success);

        var settled = bookingService.GetBookingByCodeOrId("HN-270003")!;
        Assert.Equal(settled.TotalAmount, settled.PaidAmount);
        Assert.Equal(0m, settled.RemainingAmount);
    }

    [Fact]
    public void CreateBooking_EnforcesMaxGuestsWhenAdultsIsZero()
    {
        var roomService = new RoomService();
        var bookingService = new BookingService();
        var authService = new AuthService();

        var customer = authService.Login("quochuy@example.com", "123456").Data!;
        var studio71 = roomService.GetRoomByCodeOrId("71")!;
        Assert.Equal((byte)2, studio71.MaxGuests);

        // adults=0 coerces to 1 -> effective total = 1 + 2 = 3 > MaxGuests(2)
        var res = bookingService.CreateBooking(
            customer.Id,
            studio71.Id,
            DateTime.Today.AddDays(30),
            DateTime.Today.AddDays(32),
            adults: 0,
            children: 2,
            infants: 0,
            pets: 0,
            guestName: customer.FullName,
            guestPhone: customer.Phone,
            guestEmail: customer.Email,
            guestCccd: customer.Cccd,
            guestDob: customer.DateOfBirth,
            paymentOption: "FULL");

        Assert.False(res.Success);
        Assert.Contains("tối đa", res.Message);
    }

    [Fact]
    public void ToggleUserLock_AndSaveStaff_ProtectLastActiveAdmin()
    {
        var userService = new UserService();
        var authService = new AuthService();

        var admin = authService.Login("admin@henry.example", "123456", requireAdminOrStaff: true).Data!;
        var customer = authService.Login("quochuy@example.com", "123456").Data!;

        // Locking sole active ADMIN must fail
        var lockRes = userService.ToggleUserLock(admin.Id);
        Assert.False(lockRes.Success);

        // Demoting sole active ADMIN to STAFF must fail
        var demoteRes = userService.SaveStaff(
            admin.Id,
            admin.FullName,
            "Lễ tân",
            admin.Phone,
            admin.Email,
            admin.HireDate ?? DateTime.Today);
        Assert.False(demoteRes.Success);

        // Updating a CUSTOMER via SaveStaff must fail
        var promoteCustomerRes = userService.SaveStaff(
            customer.Id,
            customer.FullName,
            "Quản lý",
            customer.Phone,
            customer.Email,
            DateTime.Today);
        Assert.False(promoteCustomerRes.Success);

        // Password shorter than 6 characters must fail
        var shortPwdRes = userService.SaveStaff(
            null,
            "Nhân Viên Test",
            "Lễ tân",
            "0999888777",
            "staff.test@henry.example",
            DateTime.Today,
            password: "123");
        Assert.False(shortPwdRes.Success);
    }

    [Fact]
    public void AdvanceBookingStatus_ValidatesTransitions_AndReconcilesLedgerOnComplete()
    {
        var bookingService = new BookingService();

        // Cannot reactivate CANCELLED booking
        var cancelled = bookingService.GetBookingByCodeOrId("HN-270005")!;
        Assert.False(bookingService.AdvanceBookingStatus(cancelled.Id, "CONFIRMED").Success);
        Assert.False(bookingService.AdvanceBookingStatus(cancelled.Id, "CHECKED_IN").Success);

        // Cannot jump CONFIRMED -> COMPLETED directly
        var depositBooking = bookingService.GetBookingByCodeOrId("HN-270003")!;
        Assert.False(bookingService.AdvanceBookingStatus(depositBooking.Id, "COMPLETED").Success);

        // Valid transition: CONFIRMED -> CHECKED_IN -> COMPLETED
        Assert.True(bookingService.AdvanceBookingStatus(depositBooking.Id, "CHECKED_IN").Success);
        Assert.True(bookingService.AdvanceBookingStatus(depositBooking.Id, "COMPLETED").Success);

        var completed = bookingService.GetBookingByCodeOrId("HN-270003")!;
        Assert.Equal("COMPLETED", completed.Status);
        Assert.Equal(completed.TotalAmount, completed.PaidAmount);

        using var db = DatabaseConfigManager.CreateDbContext();
        decimal confirmedPaidLedger = db.Payments
            .Where(p => p.BookingId == completed.Id && p.Status == "CONFIRMED" && p.Type != "REFUND")
            .ToList()
            .Sum(p => p.Amount);
        Assert.Equal(completed.TotalAmount, confirmedPaidLedger);
    }

    [Fact]
    public void PhoneNormalization_PreventsDuplicateRegistrationAndLockedUserBypass()
    {
        var authService = new AuthService();
        var bookingService = new BookingService();
        var roomService = new RoomService();

        // Login with formatted phone works against normalized DB phone
        var loginRes = authService.Login("0912-345.678", "123456");
        Assert.True(loginRes.Success);

        // Registering same phone with spaces must fail
        var dupReg = authService.RegisterCustomer("Trùng SĐT", "newmail@example.com", "0912 345 678", "123456");
        Assert.False(dupReg.Success);

        // Locked customer Đỗ Thùy Linh (0977888999) cannot bypass lock using formatted phone + new email
        var room = roomService.GetRoomByCodeOrId("41")!;
        var bypassRes = bookingService.CreateBooking(
            userId: null,
            roomId: room.Id,
            checkIn: DateTime.Today.AddDays(40),
            checkOut: DateTime.Today.AddDays(42),
            adults: 2,
            children: 0,
            infants: 0,
            pets: 0,
            guestName: "Đỗ Thùy Linh",
            guestPhone: "0977 888 999",
            guestEmail: "otheremail@example.com",
            guestCccd: "079197006543",
            guestDob: null,
            paymentOption: "FULL",
            requireCccd: true);

        Assert.False(bypassRes.Success);
        Assert.Contains("bị khóa", bypassRes.Message);
    }

    [Fact]
    public void OverdueHold_AutoExpiresAndBlocksPaymentConfirmation()
    {
        var roomService = new RoomService();
        var bookingService = new BookingService();
        var paymentService = new PaymentService();
        var authService = new AuthService();

        var customer = authService.Login("quochuy@example.com", "123456").Data!;
        var admin = authService.Login("admin@henry.example", "123456", requireAdminOrStaff: true).Data!;
        var room = roomService.GetRoomByCodeOrId("41")!;

        var created = bookingService.CreateBooking(
            customer.Id,
            room.Id,
            DateTime.Today.AddDays(50),
            DateTime.Today.AddDays(52),
            2, 0, 0, 0,
            customer.FullName,
            customer.Phone,
            customer.Email,
            customer.Cccd,
            customer.DateOfBirth,
            "FULL");
        Assert.True(created.Success);

        long paymentId;
        using (var db = DatabaseConfigManager.CreateDbContext())
        {
            var bk = db.Bookings.First(b => b.Id == created.Data!.Id);
            bk.ExpiresAt = DateTime.Now.AddMinutes(-5);
            paymentId = db.Payments.First(p => p.BookingId == bk.Id).Id;
            db.SaveChanges();
        }

        // ConfirmPayment must auto-expire and reject confirmation
        var confirmRes = paymentService.ConfirmPayment(paymentId, admin.Id);
        Assert.False(confirmRes.Success);

        var expiredBk = bookingService.GetBookingByCodeOrId(id: created.Data!.Id)!;
        Assert.Equal("CANCELLED", expiredBk.Status);

        using (var db = DatabaseConfigManager.CreateDbContext())
        {
            Assert.False(db.RoomNights.Any(rn => rn.BookingId == expiredBk.Id));
            Assert.Equal("CANCELLED", db.Payments.First(p => p.Id == paymentId).Status);
        }
    }

    [Fact]
    public void RoomService_AndUpdateBooking_EnforceValidationAndVisibility()
    {
        var roomService = new RoomService();
        var bookingService = new BookingService();

        // Invalid date range returns empty list
        var invalidSearch = roomService.SearchRooms(DateTime.Today.AddDays(5), DateTime.Today.AddDays(5));
        Assert.Empty(invalidSearch);

        // SaveRoom rejects price <= 0 and invalid roomTypeId
        Assert.False(roomService.SaveRoom(null, "99", "Phòng 0đ", 1, 30, "Queen", "View", "", 2, false, 0, "ACTIVE", "photo-02.jpg", null).Success);
        Assert.False(roomService.SaveRoom(null, "99", "Phòng lỗi loại", 9999, 30, "Queen", "View", "", 2, false, 500000, "ACTIVE", "photo-02.jpg", null).Success);

        // Hidden room is excluded by default from GetRoomByCodeOrId, visible with includeHidden=true
        var room51 = roomService.GetRoomByCodeOrId("51")!;
        Assert.True(roomService.ToggleRoomVisibility(room51.Id).Success);
        Assert.Null(roomService.GetRoomByCodeOrId("51"));
        Assert.NotNull(roomService.GetRoomByCodeOrId("51", includeHidden: true));

        // UpdateBookingScheduleOrRoom rejects hidden room
        var bk = bookingService.GetBookingByCodeOrId("HN-270007")!;
        var hiddenRes = bookingService.UpdateBookingScheduleOrRoom(bk.Id, DateTime.Today.AddDays(20), DateTime.Today.AddDays(22), room51.Id);
        Assert.False(hiddenRes.Success);

        // UpdateBookingScheduleOrRoom rejects reducing total below already PaidAmount
        var r42 = roomService.GetRoomByCodeOrId("42")!;
        var reduceRes = bookingService.UpdateBookingScheduleOrRoom(bk.Id, DateTime.Today.AddDays(20), DateTime.Today.AddDays(21), r42.Id);
        Assert.False(reduceRes.Success);
    }

    [Fact]
    public void BookingPaymentHoldWorkflow_RequiresCccd_Holds15Minutes_TransfersToWaitingConfirmation_AndConfirms()
    {
        var authService = new AuthService();
        var roomService = new RoomService();
        var bookingService = new BookingService();
        var paymentService = new PaymentService();

        var customer = authService.Login("quochuy@example.com", "123456").Data!;
        var admin = authService.Login("admin@henry.example", "123456", requireAdminOrStaff: true).Data!;
        var room = roomService.GetRoomByCodeOrId("41")!;

        // 1. Missing or invalid CCCD must be rejected
        var missingCccd = bookingService.StartBookingPayment(
            customer.Id, room.Id, DateTime.Today.AddDays(60), DateTime.Today.AddDays(62),
            2, 0, 0, 0, customer.FullName, customer.Phone, customer.Email, "", customer.DateOfBirth, "DEPOSIT");
        Assert.False(missingCccd.Success);
        Assert.Contains("căn cước công dân", missingCccd.Message);

        var shortCccd = bookingService.CreateBooking(
            customer.Id, room.Id, DateTime.Today.AddDays(60), DateTime.Today.AddDays(62),
            2, 0, 0, 0, customer.FullName, customer.Phone, customer.Email, "12345", customer.DateOfBirth, "FULL", requireCccd: true);
        Assert.False(shortCccd.Success);

        // 2. StartBookingPayment places room and booking in PENDING_PAYMENT with 15-minute hold
        var holdRes = bookingService.StartBookingPayment(
            customer.Id, room.Id, DateTime.Today.AddDays(60), DateTime.Today.AddDays(62),
            2, 0, 0, 0, customer.FullName, customer.Phone, customer.Email, "079201001234", customer.DateOfBirth, "DEPOSIT");
        Assert.True(holdRes.Success);
        var holdBk = holdRes.Data!;
        Assert.Equal("PENDING_PAYMENT", holdBk.Status);
        Assert.Equal("Đang chờ thanh toán", holdBk.StatusDisplay);
        Assert.NotNull(holdBk.ExpiresAt);
        var remainingMinutes = (holdBk.ExpiresAt!.Value - DateTime.Now).TotalMinutes;
        Assert.InRange(remainingMinutes, 13.5, 15.5);

        var heldRoom = roomService.GetRoomByCodeOrId("41")!;
        Assert.Equal("PENDING_PAYMENT", heldRoom.Status);

        // No pending payment created before customer clicks "Xác nhận thanh toán"
        Assert.Empty(paymentService.GetPayments(onlyPending: true).Where(p => p.BookingId == holdBk.Id));

        // 3. ConfirmCustomerTransfer sets WAITING_CONFIRMATION, restores room to ACTIVE, and queues PENDING payment
        var transferRes = bookingService.ConfirmCustomerTransfer(holdBk.Id, customer.Id);
        Assert.True(transferRes.Success);
        Assert.Equal("WAITING_CONFIRMATION", transferRes.Data!.Status);
        Assert.Equal("Chờ xác nhận", transferRes.Data.StatusDisplay);
        Assert.Null(transferRes.Data.ExpiresAt);

        var restoredRoom = roomService.GetRoomByCodeOrId("41")!;
        Assert.Equal("ACTIVE", restoredRoom.Status);

        var pendingPay = paymentService.GetPayments(onlyPending: true).Single(p => p.BookingId == holdBk.Id);

        // 4. Admin confirms payment -> CONFIRMED
        var adminConfirm = paymentService.ConfirmPayment(pendingPay.Id, admin.Id);
        Assert.True(adminConfirm.Success);

        var confirmedBk = bookingService.GetBookingByCodeOrId(id: holdBk.Id)!;
        Assert.Equal("CONFIRMED", confirmedBk.Status);
        Assert.Equal("Đã xác nhận", confirmedBk.StatusDisplay);
        Assert.True(confirmedBk.PaidAmount > 0);
    }

    [Fact]
    public void BookingPaymentHold_15MinuteExpiry_RestoresRoomStatusAndBlocksTransfer()
    {
        var authService = new AuthService();
        var roomService = new RoomService();
        var bookingService = new BookingService();

        var customer = authService.Login("quochuy@example.com", "123456").Data!;
        var room = roomService.GetRoomByCodeOrId("71")!;

        var holdRes = bookingService.StartBookingPayment(
            customer.Id, room.Id, DateTime.Today.AddDays(70), DateTime.Today.AddDays(72),
            2, 0, 0, 0, customer.FullName, customer.Phone, customer.Email, "079201001234", customer.DateOfBirth, "FULL");
        Assert.True(holdRes.Success);
        var bkId = holdRes.Data!.Id;

        using (var db = DatabaseConfigManager.CreateDbContext())
        {
            var bk = db.Bookings.First(b => b.Id == bkId);
            bk.ExpiresAt = DateTime.Now.AddMinutes(-1);
            db.SaveChanges();
        }

        var confirmAfterExpiry = bookingService.ConfirmCustomerTransfer(bkId, customer.Id);
        Assert.False(confirmAfterExpiry.Success);

        var restoredRoom = roomService.GetRoomByCodeOrId("71")!;
        Assert.Equal("ACTIVE", restoredRoom.Status);

        var expiredBk = bookingService.GetBookingByCodeOrId(id: bkId)!;
        Assert.Equal("CANCELLED", expiredBk.Status);
    }
}
