using HenryHomestay.BLL;

namespace HenryHomestay.Tests;

[Collection("HomestayDb")]
public class AuthModuleTests
{
    private readonly AuthService _authService = new();

    [Fact(DisplayName = "TC_AUTH_01: Validation error when email or password is empty")]
    public void TC_AUTH_01_EmptyCredentials_ReturnsFail()
    {
        var res = _authService.Login("", "");
        Assert.False(res.Success);
        Assert.Contains("đầy đủ", res.Message);
    }

    [Fact(DisplayName = "TC_AUTH_02: Login fails with wrong password or locked account")]
    public void TC_AUTH_02_WrongPasswordOrLockedAccount_ReturnsFail()
    {
        var wrongPwd = _authService.Login("quochuy@example.com", "wrongpass");
        Assert.False(wrongPwd.Success);

        var lockedAcc = _authService.Login("thuylinh@example.com", "123456");
        Assert.False(lockedAcc.Success);
        Assert.Contains("khóa", lockedAcc.Message);
    }

    [Fact(DisplayName = "TC_AUTH_03: Register rejects duplicate email or short password")]
    public void TC_AUTH_03_RegisterValidation_RejectsDuplicateOrShortPassword()
    {
        var shortPwd = _authService.RegisterCustomer("Khách Mới", "new@example.com", "0999888777", "123");
        Assert.False(shortPwd.Success);

        var dupEmail = _authService.RegisterCustomer("Trùng Email", "quochuy@example.com", "0999888666", "123456");
        Assert.False(dupEmail.Success);
    }

    [Fact(DisplayName = "TC_AUTH_04: Successful customer registration and login")]
    public void TC_AUTH_04_RegisterAndLogin_Success()
    {
        var reg = _authService.RegisterCustomer("Trần Minh Tuấn", "tuan.test@example.com", "0911222333", "123456");
        Assert.True(reg.Success);
        Assert.NotNull(reg.Data);

        var login = _authService.Login("tuan.test@example.com", "123456");
        Assert.True(login.Success);
        Assert.Equal("CUSTOMER", login.Data!.Role);
    }

    [Fact(DisplayName = "TC_AUTH_05: Customer profile update and password change")]
    public void TC_AUTH_05_UpdateProfileAndChangePassword_Success()
    {
        var user = _authService.Login("namle@example.com", "123456").Data!;
        var upd = _authService.UpdateProfile(user.Id, "Lê Hoàng Nam Updated", user.Email, user.Phone, "079198007890", new DateTime(1998, 10, 5));
        Assert.True(upd.Success);
        Assert.Equal("Lê Hoàng Nam Updated", upd.Data!.FullName);

        var chg = _authService.ChangePassword(user.Id, "123456", "654321");
        Assert.True(chg.Success);

        // Restore original password
        _authService.ChangePassword(user.Id, "654321", "123456");
    }
}
