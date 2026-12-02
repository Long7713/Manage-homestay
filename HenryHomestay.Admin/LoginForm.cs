using System.Drawing;
using System.Windows.Forms;
using HenryHomestay.BLL;
using HenryHomestay.Core.Entities;

namespace HenryHomestay.Admin;

public class LoginForm : Form
{
    private readonly AuthService _authService = new();
    private readonly bool _isAfterLogout;
    private Panel _contentPanel = null!;
    private TextBox _txtAccount = null!;
    private TextBox _txtPassword = null!;
    private Label _lblError = null!;

    public User? LoggedInUser { get; private set; }

    public LoginForm(bool isAfterLogout = false)
    {
        _isAfterLogout = isAfterLogout;

        Text = "Đăng nhập Quản trị | HENRY HOMESTAY";
        Size = new Size(880, 540);
        MinimumSize = new Size(820, 500);
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        BackColor = Color.White;
        Font = new Font("Segoe UI", 10F, FontStyle.Regular);

        BuildUi();

        Load += (_, _) => CenterContent();
        Shown += (_, _) => CenterContent();
        Resize += (_, _) => CenterContent();
    }

    private void CenterContent()
    {
        if (_contentPanel == null) return;
        _contentPanel.Location = new Point(
            Math.Max(0, (ClientSize.Width - _contentPanel.Width) / 2),
            Math.Max(0, (ClientSize.Height - _contentPanel.Height) / 2));
    }

    private void BuildUi()
    {
        const int containerWidth = 540;
        const int containerHeight = 395;
        const int fieldWidth = 380;
        const int fieldLeft = (containerWidth - fieldWidth) / 2;

        _contentPanel = new Panel
        {
            Size = new Size(containerWidth, containerHeight),
            Anchor = AnchorStyles.None,
            BackColor = BackColor
        };
        Controls.Add(_contentPanel);
        CenterContent();

        var lblTitle = new Label
        {
            Text = "Đăng nhập hệ thống",
            Font = new Font("Segoe UI", 21F, FontStyle.Bold),
            ForeColor = Color.FromArgb(27, 28, 28),
            AutoSize = false,
            TextAlign = ContentAlignment.MiddleCenter,
            Size = new Size(containerWidth, 44),
            Location = new Point(0, 8)
        };
        _contentPanel.Controls.Add(lblTitle);

        var lblBrand = new Label
        {
            Text = "HENRY HOMESTAY",
            Font = new Font("Georgia", 26F, FontStyle.Bold),
            ForeColor = Color.FromArgb(27, 28, 28),
            AutoSize = false,
            TextAlign = ContentAlignment.MiddleCenter,
            Size = new Size(containerWidth, 56),
            Location = new Point(0, 60)
        };
        _contentPanel.Controls.Add(lblBrand);

        var lblAcc = new Label
        {
            Text = "Email hoặc Số điện thoại",
            Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
            ForeColor = Color.FromArgb(34, 34, 34),
            AutoSize = true,
            Location = new Point(fieldLeft, 138)
        };
        _contentPanel.Controls.Add(lblAcc);

        _txtAccount = new TextBox
        {
            Location = new Point(fieldLeft, 164),
            Width = fieldWidth,
            Font = new Font("Segoe UI", 11F),
            Text = _isAfterLogout ? "" : "admin@henry.example"
        };
        _contentPanel.Controls.Add(_txtAccount);

        var lblPwd = new Label
        {
            Text = "Mật khẩu",
            Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
            ForeColor = Color.FromArgb(34, 34, 34),
            AutoSize = true,
            Location = new Point(fieldLeft, 212)
        };
        _contentPanel.Controls.Add(lblPwd);

        _txtPassword = new TextBox
        {
            Location = new Point(fieldLeft, 238),
            Width = 324,
            Font = new Font("Segoe UI", 11F),
            UseSystemPasswordChar = true,
            Text = ""
        };
        _contentPanel.Controls.Add(_txtPassword);

        var btnEye = new Button
        {
            Text = "Hiện",
            Location = new Point(fieldLeft + 330, 237),
            Size = new Size(50, 29),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(246, 243, 242),
            ForeColor = Color.FromArgb(34, 34, 34),
            Font = new Font("Segoe UI", 8.5F, FontStyle.Bold),
            Cursor = Cursors.Hand
        };
        btnEye.FlatAppearance.BorderColor = Color.FromArgb(233, 229, 227);
        btnEye.Click += (_, _) =>
        {
            _txtPassword.UseSystemPasswordChar = !_txtPassword.UseSystemPasswordChar;
            btnEye.Text = _txtPassword.UseSystemPasswordChar ? "Hiện" : "Ẩn";
        };
        _contentPanel.Controls.Add(btnEye);

        _lblError = new Label
        {
            Text = "",
            ForeColor = Color.FromArgb(186, 0, 54),
            Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
            MaximumSize = new Size(fieldWidth, 0),
            AutoSize = true,
            Location = new Point(fieldLeft, 276),
            Cursor = Cursors.Default
        };
        _lblError.Click += (_, _) =>
        {
            if (_lblError.Text.StartsWith("Lỗi kết nối CSDL"))
            {
                AdminDialogs.ShowDbConfigDialog(this);
            }
        };
        _contentPanel.Controls.Add(_lblError);

        var btnLogin = new Button
        {
            Text = "ĐĂNG NHẬP HỆ THỐNG",
            Location = new Point(fieldLeft, 326),
            Size = new Size(fieldWidth, 44),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(186, 0, 54),
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 10.5F, FontStyle.Bold),
            Cursor = Cursors.Hand
        };
        btnLogin.FlatAppearance.BorderSize = 0;
        btnLogin.Click += (_, _) => PerformLogin();
        _contentPanel.Controls.Add(btnLogin);

        AcceptButton = btnLogin;
    }

    private void PerformLogin()
    {
        _lblError.Text = "";
        _lblError.Cursor = Cursors.Default;

        if (string.IsNullOrWhiteSpace(_txtAccount.Text) || string.IsNullOrWhiteSpace(_txtPassword.Text))
        {
            _lblError.Text = "Vui lòng nhập tài khoản và mật khẩu.";
            return;
        }

        try
        {
            var res = _authService.Login(_txtAccount.Text, _txtPassword.Text, requireAdminOrStaff: true);
            if (!res.Success || res.Data == null)
            {
                _lblError.Text = res.Message;
                return;
            }

            LoggedInUser = res.Data;
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (Exception ex)
        {
            _lblError.Text = "Lỗi kết nối CSDL: " + ex.Message + "\n(Bấm vào đây để cấu hình kết nối SQL Server/SQLite)";
            _lblError.Cursor = Cursors.Hand;
        }
    }
}
