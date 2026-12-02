using System.Windows.Forms;
using HenryHomestay.DAL;

namespace HenryHomestay.Admin;

static class Program
{
    [STAThread]
    static void Main()
    {
        ApplicationConfiguration.Initialize();

        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) =>
        {
            MessageBox.Show("Đã xảy ra lỗi không mong muốn trong ứng dụng:\n" + e.Exception.Message,
                "Lỗi hệ thống", MessageBoxButtons.OK, MessageBoxIcon.Error);
        };

        try
        {
            DbInitializer.Initialize();
        }
        catch (Exception ex)
        {
            MessageBox.Show("Cảnh báo khởi tạo CSDL: " + ex.Message, "Thông báo CSDL", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        bool isAfterLogout = false;
        while (true)
        {
            using var loginForm = new LoginForm(isAfterLogout);
            if (loginForm.ShowDialog() != DialogResult.OK || loginForm.LoggedInUser == null)
            {
                break;
            }

            using var mainForm = new MainAdminForm(loginForm.LoggedInUser);
            Application.Run(mainForm);

            if (!mainForm.IsLogoutRequested)
            {
                break;
            }

            isAfterLogout = true;
        }
    }
}
