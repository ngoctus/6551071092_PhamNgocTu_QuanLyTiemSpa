using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using QuanLyTiemSpa.Data;
using QuanLyTiemSpa.Models;

namespace QuanLyTiemSpa.Views;

public partial class AdminUsersView : UserControl
{
    private sealed record RoleOption(UserRole Role, string Label)
    {
        public override string ToString() => Label;
    }

    private sealed record StaffOption(int? StaffId, string Label)
    {
        public override string ToString() => Label;
    }

    private readonly SpaRepository _repo = new();
    private List<UserAccount> _allUsers = [];
    private int _editingUserId;
    private string _searchKeyword = string.Empty;
    private string _sortColumn = string.Empty;
    private bool _sortAscending = true;
    private bool _confirmResetArmed;
    private DispatcherTimer? _confirmResetTimer;

    public event Action? DataChanged;
    public event Action<bool, string>? NotifyToast;

    public AdminUsersView()
    {
        InitializeComponent();
        LoadDropdowns();
        TxtDbPath.Text = DatabaseInitializer.DefaultDbPath;
        DbInfoCard.IsVisible = AppSession.IsAdmin;
        RefreshData();
        StartNewUserForm();
    }

    public void ApplySearch(string? keyword)
    {
        _searchKeyword = keyword?.Trim() ?? string.Empty;
        RenderUsersList();
    }

    public void StartNewUserForm()
    {
        _editingUserId = 0;
        TxtFormTitle.Text = "Thêm tài khoản mới";
        TxtSelectedModeBadge.Text = "TẠO MỚI";
        TxtUsername.Text = string.Empty;
        TxtUsername.IsReadOnly = false;
        TxtFullName.Text = string.Empty;
        TxtPassword.Text = string.Empty;
        TxtPasswordLabel.Text = "Mật khẩu khởi tạo";
        TxtPassword.PlaceholderText = "Ít nhất 4 ký tự...";
        if (CmbRole.ItemsSource is List<RoleOption> roles && roles.Count > 0)
        {
            CmbRole.SelectedItem = roles.FirstOrDefault(r => r.Role == UserRole.Receptionist) ?? roles[0];
        }
        CmbStaff.SelectedIndex = 0;
        UpdateStaffPickerForRole();
        ChkIsActive.IsChecked = true;
        HideStatus();
        RenderUsersList();
    }

    private void UpdateStaffPickerForRole()
    {
        var isTech = (CmbRole.SelectedItem as RoleOption)?.Role == UserRole.Technician;
        CmbStaff.IsEnabled = isTech;
        if (!isTech && CmbStaff.ItemsSource is List<StaffOption> staffList && staffList.Count > 0)
        {
            CmbStaff.SelectedIndex = 0;
        }
    }

    private void OnRoleSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        UpdateStaffPickerForRole();
    }

    private void LoadDropdowns()
    {
        var roleOptions = new List<RoleOption>();
        if (AppSession.IsAdmin)
        {
            roleOptions.Add(new(UserRole.Admin, "Quản trị viên IT"));
            roleOptions.Add(new(UserRole.Manager, "Quản lý tiệm"));
        }
        roleOptions.Add(new(UserRole.Receptionist, "Lễ tân / Thu ngân"));
        roleOptions.Add(new(UserRole.Technician, "Kỹ thuật viên"));
        CmbRole.ItemsSource = roleOptions;

        ReloadStaffDropdown();
    }

    private void ReloadStaffDropdown(int? preserveStaffId = null)
    {
        var selectedStaffId = preserveStaffId ?? (CmbStaff.SelectedItem as StaffOption)?.StaffId;
        var staffOptions = new List<StaffOption> { new(null, "— Chọn nhân viên (bắt buộc với KTV) —") };
        staffOptions.AddRange(_repo.GetStaff().Select(s => new StaffOption(s.Id, s.Status == "Nghỉ phép" ? $"{s.FullName} (Nghỉ phép)" : s.FullName)));
        CmbStaff.ItemsSource = staffOptions;
        CmbStaff.SelectedItem = staffOptions.FirstOrDefault(s => s.StaffId == selectedStaffId) ?? staffOptions[0];
        UpdateStaffPickerForRole();
    }

    public void RefreshData()
    {
        ReloadStaffDropdown();
        _allUsers = _repo.GetUsers(AppSession.CurrentUser);

        var activeCount = _allUsers.Count(u => u.IsActive);
        TxtTotalUsers.Text = $"{_allUsers.Count} tài khoản";
        TxtActiveUsersSub.Text = $"{activeCount} đang hoạt động";
        TxtAdminManagerCount.Text = $"{_allUsers.Count(u => u.Role is UserRole.Admin or UserRole.Manager)} tài khoản";
        TxtReceptionistCount.Text = $"{_allUsers.Count(u => u.Role == UserRole.Receptionist)} tài khoản";
        TxtTechnicianCount.Text = $"{_allUsers.Count(u => u.Role == UserRole.Technician)} tài khoản";

        RenderUsersList();
    }

    private void RenderUsersList()
    {
        UsersListPanel.Children.Clear();

        IEnumerable<UserAccount> query = string.IsNullOrWhiteSpace(_searchKeyword)
            ? _allUsers
            : _allUsers.Where(u =>
                u.Username.Contains(_searchKeyword, StringComparison.OrdinalIgnoreCase) ||
                u.FullName.Contains(_searchKeyword, StringComparison.OrdinalIgnoreCase) ||
                u.RoleDisplayName.Contains(_searchKeyword, StringComparison.OrdinalIgnoreCase));

        query = (_sortColumn, _sortAscending) switch
        {
            ("Username", true) => query.OrderBy(u => u.Username),
            ("Username", false) => query.OrderByDescending(u => u.Username),
            ("FullName", true) => query.OrderBy(u => u.FullName),
            ("FullName", false) => query.OrderByDescending(u => u.FullName),
            ("Role", true) => query.OrderBy(u => (int)u.Role),
            ("Role", false) => query.OrderByDescending(u => (int)u.Role),
            ("Status", true) => query.OrderByDescending(u => u.IsActive),
            ("Status", false) => query.OrderBy(u => u.IsActive),
            _ => query
        };

        var filtered = query.ToList();
        if (filtered.Count == 0)
        {
            UsersListPanel.Children.Add(new Border
            {
                Padding = new Thickness(16),
                Child = new TextBlock
                {
                    Text = "Không có tài khoản nào khớp từ khóa tìm kiếm.",
                    FontSize = 12,
                    Foreground = Brush.Parse("#9A9288"),
                    HorizontalAlignment = HorizontalAlignment.Center
                }
            });
            return;
        }

        foreach (var user in filtered)
        {
            var isSelected = user.Id == _editingUserId;
            var rowBorder = new Border
            {
                Background = isSelected ? Brush.Parse("#F4ECE0") : Brushes.Transparent,
                BorderBrush = isSelected ? Brush.Parse("#B08D57") : Brush.Parse("#E6DFD5"),
                BorderThickness = isSelected ? new Thickness(3, 1, 1, 1) : new Thickness(0, 0, 0, 1),
                CornerRadius = isSelected ? new CornerRadius(10) : new CornerRadius(0),
                Padding = isSelected ? new Thickness(10, 12) : new Thickness(12, 12),
                Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand)
            };

            var grid = new Grid
            {
                ColumnDefinitions = ColumnDefinitions.Parse("1.1*,1.4*,1.1*,106")
            };

            var txtUser = new TextBlock
            {
                Text = user.Username,
                FontSize = 12,
                FontWeight = isSelected ? FontWeight.Bold : FontWeight.SemiBold,
                Foreground = Brush.Parse("#1F1D1B"),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(txtUser, 0);

            var txtName = new TextBlock
            {
                Text = user.FullName,
                FontSize = 12,
                FontWeight = isSelected ? FontWeight.Bold : FontWeight.Normal,
                Foreground = Brush.Parse("#1F1D1B"),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(txtName, 1);

            var (roleBg, roleFg) = user.Role switch
            {
                UserRole.Admin => ("#1F1D1B", "#B08D57"),
                UserRole.Manager => ("#F5EBD9", "#8C6239"),
                UserRole.Receptionist => ("#EAF4EC", "#2E6F40"),
                _ => ("#FDF3E3", "#9A6B2F")
            };
            var roleBadge = new Border
            {
                Background = Brush.Parse(roleBg),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(8, 4),
                HorizontalAlignment = HorizontalAlignment.Left,
                Child = new TextBlock
                {
                    Text = user.RoleDisplayName,
                    FontSize = 10,
                    FontWeight = FontWeight.SemiBold,
                    Foreground = Brush.Parse(roleFg)
                }
            };
            Grid.SetColumn(roleBadge, 2);

            var statusBadge = new Border
            {
                Background = Brush.Parse(user.IsActive ? "#EAF4EC" : "#FBECEB"),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(8, 4),
                HorizontalAlignment = HorizontalAlignment.Left,
                Child = new TextBlock
                {
                    Text = user.IsActive ? "Hoạt động" : "Đã khóa",
                    FontSize = 10,
                    FontWeight = FontWeight.SemiBold,
                    Foreground = Brush.Parse(user.IsActive ? "#2E6F40" : "#B9382C")
                }
            };
            Grid.SetColumn(statusBadge, 3);

            grid.Children.Add(txtUser);
            grid.Children.Add(txtName);
            grid.Children.Add(roleBadge);
            grid.Children.Add(statusBadge);
            rowBorder.Child = grid;

            rowBorder.PointerPressed += (_, _) => LoadUserToForm(user);
            UsersListPanel.Children.Add(rowBorder);
        }
    }

    private void LoadUserToForm(UserAccount user)
    {
        _editingUserId = user.Id;
        TxtFormTitle.Text = $"Chỉnh sửa: {user.Username}";
        TxtSelectedModeBadge.Text = "CẬP NHẬT";
        TxtUsername.Text = user.Username;
        TxtUsername.IsReadOnly = true;
        TxtFullName.Text = user.FullName;
        TxtPassword.Text = string.Empty;
        TxtPasswordLabel.Text = "Đặt lại mật khẩu mới (để trống nếu giữ nguyên)";
        TxtPassword.PlaceholderText = "Nhập mật khẩu mới nếu cần reset...";
        ChkIsActive.IsChecked = user.IsActive;

        if (CmbRole.ItemsSource is List<RoleOption> roles)
        {
            CmbRole.SelectedItem = roles.FirstOrDefault(r => r.Role == user.Role);
        }

        if (CmbStaff.ItemsSource is List<StaffOption> staffList)
        {
            CmbStaff.SelectedItem = staffList.FirstOrDefault(s => s.StaffId == user.StaffId) ?? staffList[0];
        }
        UpdateStaffPickerForRole();

        HideStatus();
        RenderUsersList();
    }

    private void OnNewUserClick(object? sender, RoutedEventArgs e) => StartNewUserForm();

    private void ResetSampleConfirm()
    {
        _confirmResetArmed = false;
        _confirmResetTimer?.Stop();
        BtnResetSampleData.Content = "Khôi phục dữ liệu mẫu";
        BtnResetSampleData.Background = Brush.Parse("#F3EDE4");
        BtnResetSampleData.Foreground = Brush.Parse("#1F1D1B");
    }

    private void OnResetSampleDataClick(object? sender, RoutedEventArgs e)
    {
        if (!_confirmResetArmed)
        {
            _confirmResetArmed = true;
            BtnResetSampleData.Content = "Bấm lần nữa để xác nhận khôi phục";
            BtnResetSampleData.Background = Brush.Parse("#B9382C");
            BtnResetSampleData.Foreground = Brush.Parse("#FAF7F2");
            _confirmResetTimer?.Stop();
            _confirmResetTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
            _confirmResetTimer.Tick += (_, _) => ResetSampleConfirm();
            _confirmResetTimer.Start();
            return;
        }

        ResetSampleConfirm();
        DatabaseInitializer.ResetToSampleData();
        LoadDropdowns();
        RefreshData();
        StartNewUserForm();
        DataChanged?.Invoke();
        ShowStatus(true, "Đã khôi phục toàn bộ dữ liệu mẫu ban đầu (lịch hẹn, điểm, voucher, hoa hồng).");
    }

    private void OnSaveUserClick(object? sender, RoutedEventArgs e)
    {
        var roleOpt = CmbRole.SelectedItem as RoleOption;
        var staffOpt = CmbStaff.SelectedItem as StaffOption;

        var account = new UserAccount
        {
            Id = _editingUserId,
            Username = TxtUsername.Text?.Trim() ?? string.Empty,
            FullName = TxtFullName.Text?.Trim() ?? string.Empty,
            Role = roleOpt?.Role ?? UserRole.Receptionist,
            StaffId = staffOpt?.StaffId,
            IsActive = ChkIsActive.IsChecked ?? true
        };

        if (_editingUserId != 0 && _editingUserId == AppSession.CurrentUser?.Id && !account.IsActive)
        {
            ShowStatus(false, "Không thể tự khóa tài khoản đang đăng nhập.");
            return;
        }

        var password = string.IsNullOrWhiteSpace(TxtPassword.Text) ? null : TxtPassword.Text;
        var (success, message) = _repo.SaveUser(account, password, AppSession.CurrentUser);
        ShowStatus(success, message);

        if (success)
        {
            RefreshData();
            if (_editingUserId == 0)
            {
                StartNewUserForm();
                ShowStatus(true, message);
            }
        }
    }

    private void OnSortUserPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not TextBlock hdr || hdr.Tag is not string col) return;
        if (_sortColumn == col) _sortAscending = !_sortAscending;
        else { _sortColumn = col; _sortAscending = true; }

        (TextBlock hdr, string col, string label)[] headers =
        [
            (HdrUserUsername, "Username", "TÊN ĐĂNG NHẬP"),
            (HdrUserFullName, "FullName", "HỌ VÀ TÊN"),
            (HdrUserRole, "Role", "VAI TRÒ"),
            (HdrUserStatus, "Status", "TRẠNG THÁI")
        ];
        foreach (var (h, c, label) in headers)
        {
            var active = c == _sortColumn;
            h.Text = active ? $"{label} {(_sortAscending ? "▲" : "▼")}" : label;
            h.Foreground = Brush.Parse(active ? "#1F1D1B" : "#9A9288");
        }
        RenderUsersList();
    }

    private void ShowStatus(bool success, string message)
    {
        StatusBanner.IsVisible = false;
        NotifyToast?.Invoke(success, message);
    }

    private void HideStatus() => StatusBanner.IsVisible = false;
}
