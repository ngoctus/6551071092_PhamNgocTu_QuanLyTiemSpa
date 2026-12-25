using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using QuanLyTiemSpa.Data;
using QuanLyTiemSpa.Models;
using QuanLyTiemSpa.Views;

namespace QuanLyTiemSpa;

public partial class MainWindow : Window
{
    private readonly AppointmentsView _appointmentsView = new();
    private readonly ServicesStaffView _servicesStaffView = new();
    private readonly LoyaltyView _loyaltyView = new();
    private AdminUsersView? _adminUsersView;
    private DispatcherTimer? _toastTimer;
    private bool _suppressSearchEvent;

    public MainWindow()
    {
        InitializeComponent();
        TxtTodayDate.Text = $"Hôm nay · {DateTime.Now:dd/MM/yyyy}";

        _appointmentsView.DataChanged += SyncAllViews;
        _servicesStaffView.DataChanged += SyncAllViews;
        _loyaltyView.DataChanged += SyncAllViews;

        _appointmentsView.NotifyToast += ShowToast;
        _servicesStaffView.NotifyToast += ShowToast;
        _loyaltyView.NotifyToast += ShowToast;

        ApplySessionHeader();

        if (AppSession.IsAdmin)
        {
            ShowAdminUsers();
        }
        else
        {
            ShowAppointments();
        }
    }

    public void ShowToast(bool success, string message)
    {
        ToastBanner.Background = Brush.Parse(success ? "#EAF4EC" : "#FBECEB");
        ToastBanner.BorderBrush = Brush.Parse(success ? "#B8D8C0" : "#E5B7B2");
        TxtToastMessage.Foreground = Brush.Parse(success ? "#2E6F40" : "#B9382C");
        TxtToastMessage.Text = message;
        ToastBanner.IsVisible = true;

        _toastTimer?.Stop();
        _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3.5) };
        _toastTimer.Tick += (_, _) =>
        {
            ToastBanner.IsVisible = false;
            _toastTimer?.Stop();
        };
        _toastTimer.Start();
    }

    private void OnDismissToastPressed(object? sender, PointerPressedEventArgs e)
    {
        ToastBanner.IsVisible = false;
        _toastTimer?.Stop();
    }

    private void SyncAllViews()
    {
        _appointmentsView.RefreshData();
        _servicesStaffView.RefreshData();
        _loyaltyView.RefreshData();
        _adminUsersView?.RefreshData();
    }

    private void ApplySessionHeader()
    {
        var user = AppSession.CurrentUser;
        if (user == null) return;

        TxtCurrentUserName.Text = user.FullName;
        TxtCurrentUserRole.Text = user.RoleDisplayName;

        var (bg, fg) = user.Role switch
        {
            UserRole.Admin => ("#1F1D1B", "#B08D57"),
            UserRole.Manager => ("#F5EBD9", "#8C6239"),
            UserRole.Receptionist => ("#EAF4EC", "#2E6F40"),
            _ => ("#FDF3E3", "#9A6B2F")
        };
        RoleBadge.Background = Brush.Parse(bg);
        TxtCurrentUserRole.Foreground = Brush.Parse(fg);

        BtnNavLoyalty.IsVisible = AppSession.IsManager || AppSession.IsReceptionist;
        BtnNavAdminUsers.IsVisible = AppSession.CanManageAccounts;
    }

    private void OnNavAppointmentsClick(object? sender, RoutedEventArgs e) => ShowAppointments();

    private void OnNavServicesStaffClick(object? sender, RoutedEventArgs e) => ShowServicesStaff();

    private void OnNavLoyaltyClick(object? sender, RoutedEventArgs e) => ShowLoyalty();

    private void OnNavAdminUsersClick(object? sender, RoutedEventArgs e) => ShowAdminUsers();

    private void OnSearchTextChanged(object? sender, TextChangedEventArgs e)
    {
        if (_suppressSearchEvent) return;
        var keyword = TxtSearch.Text;
        if (MainContent.Content == _appointmentsView)
        {
            _appointmentsView.ApplySearch(keyword);
        }
        else if (MainContent.Content == _servicesStaffView)
        {
            _servicesStaffView.ApplySearch(keyword);
        }
        else if (MainContent.Content == _loyaltyView)
        {
            _loyaltyView.ApplySearch(keyword);
        }
        else if (MainContent.Content == _adminUsersView && _adminUsersView != null)
        {
            _adminUsersView.ApplySearch(keyword);
        }
    }

    private void OnPrimaryActionClick(object? sender, RoutedEventArgs e)
    {
        if (MainContent.Content == _appointmentsView)
        {
            _appointmentsView.OpenCreateMode();
        }
        else if (MainContent.Content == _servicesStaffView)
        {
            _servicesStaffView.OpenNewServiceMode();
        }
        else if (MainContent.Content == _loyaltyView)
        {
            _loyaltyView.OpenCreateCustomerMode();
        }
        else if (MainContent.Content == _adminUsersView && _adminUsersView != null)
        {
            _adminUsersView.StartNewUserForm();
        }
    }

    private void OnLogoutClick(object? sender, RoutedEventArgs e)
    {
        AppSession.CurrentUser = null;
        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var loginWindow = new LoginWindow();
            desktop.MainWindow = loginWindow;
            loginWindow.Show();
        }
        Close();
    }

    private void ClearSearchSafely()
    {
        _suppressSearchEvent = true;
        TxtSearch.Text = string.Empty;
        _suppressSearchEvent = false;
        _appointmentsView.ApplySearch(string.Empty);
        _servicesStaffView.ApplySearch(string.Empty);
        _loyaltyView.ApplySearch(string.Empty);
        _adminUsersView?.ApplySearch(string.Empty);
    }

    private void ShowAppointments()
    {
        _appointmentsView.RefreshData();
        MainContent.Content = _appointmentsView;
        TxtPageTitle.Text = "Lịch hẹn & Thanh toán";
        TxtPageSubtitle.Text = AppSession.IsTechnician
            ? "Theo dõi lịch hẹn được phân công và cập nhật tiến độ phục vụ"
            : (AppSession.IsAdmin
                ? "Chế độ chỉ xem danh sách lịch hẹn toàn hệ thống"
                : "Điều phối lịch hẹn, chỉ định kỹ thuật viên và tính điểm – hoa hồng");
        ClearSearchSafely();
        TxtSearch.PlaceholderText = "Tìm tên khách, SĐT, mã lịch...";
        BtnPrimaryAction.Content = "+ Tạo lịch hẹn";
        BtnPrimaryAction.IsVisible = AppSession.IsManager || AppSession.IsReceptionist;
        SetActiveNav(BtnNavAppointments);
    }

    private void ShowServicesStaff()
    {
        _servicesStaffView.RefreshData();
        MainContent.Content = _servicesStaffView;
        TxtPageTitle.Text = "Dịch vụ & Nhân viên";
        TxtPageSubtitle.Text = AppSession.IsManager
            ? "Thiết lập bảng giá, tỷ lệ % hoa hồng và theo dõi thu nhập nhân viên"
            : "Tra cứu bảng giá dịch vụ và điều phối ca làm việc nhân viên";
        ClearSearchSafely();
        TxtSearch.PlaceholderText = "Tìm tên dịch vụ, nhân viên...";
        BtnPrimaryAction.Content = "+ Thêm dịch vụ";
        BtnPrimaryAction.IsVisible = AppSession.IsManager;
        SetActiveNav(BtnNavServicesStaff);
    }

    private void ShowLoyalty()
    {
        _loyaltyView.RefreshData();
        MainContent.Content = _loyaltyView;
        TxtPageTitle.Text = "Khách hàng thân thiết";
        TxtPageSubtitle.Text = "Theo dõi hạng thành viên, điểm tích lũy và lịch sử quy đổi ưu đãi";
        ClearSearchSafely();
        TxtSearch.PlaceholderText = "Tìm tên hội viên, số điện thoại...";
        BtnPrimaryAction.Content = "+ Thêm khách hàng";
        BtnPrimaryAction.IsVisible = AppSession.IsManager || AppSession.IsReceptionist;
        SetActiveNav(BtnNavLoyalty);
    }

    private void ShowAdminUsers()
    {
        if (_adminUsersView == null)
        {
            _adminUsersView = new AdminUsersView();
            _adminUsersView.DataChanged += SyncAllViews;
            _adminUsersView.NotifyToast += ShowToast;
        }
        else
        {
            _adminUsersView.RefreshData();
        }
        MainContent.Content = _adminUsersView;
        TxtPageTitle.Text = "Quản trị tài khoản & Hệ thống";
        TxtPageSubtitle.Text = "Cấp tài khoản đăng nhập nội bộ, phân vai trò và kiểm tra cơ sở dữ liệu";
        ClearSearchSafely();
        TxtSearch.PlaceholderText = "Tìm username, họ tên, vai trò...";
        BtnPrimaryAction.Content = "+ Tạo tài khoản";
        BtnPrimaryAction.IsVisible = AppSession.CanManageAccounts;
        SetActiveNav(BtnNavAdminUsers);
    }

    private void SetActiveNav(Button activeButton)
    {
        Button[] navButtons = [BtnNavAppointments, BtnNavServicesStaff, BtnNavLoyalty, BtnNavAdminUsers];
        foreach (var btn in navButtons)
        {
            btn.Classes.Clear();
            btn.Classes.Add(btn == activeButton ? "navActive" : "nav");
        }
    }
}
