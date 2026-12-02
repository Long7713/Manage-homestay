using HenryHomestay.BLL;

namespace HenryHomestay.Tests;

[Collection("HomestayDb")]
public class HomestayAdminModuleTests
{
    private readonly AuthService _authService = new();
    private readonly RoomService _roomService = new();
    private readonly UserService _userService = new();
    private readonly SystemService _systemService = new();
    private readonly BookingService _bookingService = new();

    [Fact(DisplayName = "TC_ADMIN_01: Admin login allows ADMIN/STAFF and blocks CUSTOMER on Desktop")]
    public void TC_ADMIN_01_DesktopLoginRoleCheck_WorksProperly()
    {
        var adminRes = _authService.Login("admin@henry.example", "123456", requireAdminOrStaff: true);
        Assert.True(adminRes.Success);
        Assert.Equal("ADMIN", adminRes.Data!.Role);

        var customerRes = _authService.Login("quochuy@example.com", "123456", requireAdminOrStaff: true);
        Assert.False(customerRes.Success);
    }

    [Fact(DisplayName = "TC_ADMIN_02: Add new room and toggle visibility syncs with Web room list")]
    public void TC_ADMIN_02_CreateRoomAndToggleVisibility_SyncsWithWeb()
    {
        var rtId = _roomService.GetRoomTypes().First().Id;
        var addRes = _roomService.SaveRoom(null, "99", "Garden Villa 99", rtId, 55, "1 giường King", "Sân vườn", "Phòng test", 4, true, 1800000m, "ACTIVE", "photo-09.jpg", new List<string> { "wifi", "aircon" });
        Assert.True(addRes.Success);

        var created = _roomService.GetRoomByCodeOrId("99")!;
        Assert.Contains(_roomService.GetRooms(includeHidden: false), r => r.RoomCode == "99");

        _roomService.ToggleRoomVisibility(created.Id);
        Assert.DoesNotContain(_roomService.GetRooms(includeHidden: false), r => r.RoomCode == "99");

        // Cleanup
        _roomService.DeleteRoom(created.Id);
    }

    [Fact(DisplayName = "TC_ADMIN_03: Add and lock/unlock staff member")]
    public void TC_ADMIN_03_StaffManagement_AddAndLock_Success()
    {
        var addStaff = _userService.SaveStaff(null, "Vũ Minh Khôi", "Lễ tân", "0944555666", "khoi.staff@henry.example", DateTime.Today);
        Assert.True(addStaff.Success);

        var staff = _userService.GetStaffMembers("khoi.staff").First();
        Assert.Equal("STAFF", staff.Role);

        _userService.ToggleUserLock(staff.Id);
        Assert.False(_authService.Login("khoi.staff@henry.example", "123456", requireAdminOrStaff: true).Success);
    }

    [Fact(DisplayName = "TC_ADMIN_04: Locking customer prevents Web login and booking creation")]
    public void TC_ADMIN_04_LockCustomer_BlocksLoginAndBooking()
    {
        var c = _userService.GetCustomers("minhanh@example.com").First();
        var lockRes = _userService.ToggleUserLock(c.Id);
        Assert.True(lockRes.Success);

        Assert.Null(_authService.GetUserById(c.Id));
        var room = _roomService.GetRoomByCodeOrId("41")!;
        var bkRes = _bookingService.CreateBooking(c.Id, room.Id, DateTime.Today.AddDays(90), DateTime.Today.AddDays(92), 2, 0, 0, 0, c.FullName, c.Phone, c.Email, c.Cccd, null, "FULL");
        Assert.False(bkRes.Success);

        // Unlock back
        _userService.ToggleUserLock(c.Id);
    }

    [Fact(DisplayName = "TC_ADMIN_05: Save system settings updates QR path, bank info, and deposit rate")]
    public void TC_ADMIN_05_SystemSettingsUpdate_PersistsAndSyncs()
    {
        var save = _systemService.SaveSettings("Vietcombank", "1029384756", "HENRY HOMESTAY", "0909111222", 40, "assets/images/payment-qr-test.jpg", 1);
        Assert.True(save.Success);

        var cfg = _systemService.GetSettings();
        Assert.Equal("Vietcombank", cfg.BankName);
        Assert.Equal("assets/images/payment-qr-test.jpg", cfg.QrCodeUrl);
        Assert.Equal(40, cfg.DepositPercent);

        _systemService.ResetDefaultSettings();
    }
}
