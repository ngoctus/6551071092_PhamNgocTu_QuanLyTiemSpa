using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Interactivity;
using QuanLyTiemSpa.Data;

namespace QuanLyTiemSpa.Views;

public partial class LoginWindow : Window
{
    private readonly SpaRepository _repo = new();

    public LoginWindow()
    {
        InitializeComponent();
        Opened += (_, _) => TxtUsername.Focus();
    }

    private void OnFillAdminClick(object? sender, RoutedEventArgs e) => FillCredentials("admin", "123456");

    private void OnFillManagerClick(object? sender, RoutedEventArgs e) => FillCredentials("quanly", "123456");

    private void OnFillReceptionistClick(object? sender, RoutedEventArgs e) => FillCredentials("letan", "123456");

    private void OnFillTechnicianClick(object? sender, RoutedEventArgs e) => FillCredentials("ngoc.ktv", "123456");

    private void FillCredentials(string username, string password)
    {
        TxtUsername.Text = username;
        TxtPassword.Text = password;
        ErrorBanner.IsVisible = false;
        BtnLogin.Focus();
    }

    private void OnInputKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            AttemptLogin();
        }
    }

    private void OnLoginClick(object? sender, RoutedEventArgs e) => AttemptLogin();

    private void AttemptLogin()
    {
        var username = TxtUsername.Text?.Trim() ?? string.Empty;
        var password = TxtPassword.Text ?? string.Empty;

        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
        {
            ShowError("Vui lòng nhập đầy đủ tên đăng nhập và mật khẩu.");
            return;
        }

        var (user, errorMessage) = _repo.AuthenticateWithReason(username, password);
        if (user == null)
        {
            ShowError(errorMessage ?? "Sai tên đăng nhập, mật khẩu hoặc tài khoản đang bị khóa.");
            return;
        }

        AppSession.CurrentUser = user;

        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var mainWindow = new MainWindow();
            desktop.MainWindow = mainWindow;
            mainWindow.Show();
        }

        Close();
    }

    private void ShowError(string message)
    {
        TxtError.Text = message;
        ErrorBanner.IsVisible = true;
    }
}
