using System;
using System.Collections.Generic;
using System.Globalization;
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

public partial class ServicesStaffView : UserControl
{
    private readonly SpaRepository _repo = new();
    private List<ServiceItem> _allServices = [];
    private List<StaffMember> _allStaff = [];
    private ServiceItem? _selectedService;
    private StaffMember? _selectedStaff;
    private string _categoryFilter = "Tất cả";
    private string _searchKeyword = string.Empty;
    private string _svcSortColumn = string.Empty;
    private bool _svcSortAsc = true;
    private string _staffSortColumn = string.Empty;
    private bool _staffSortAsc = true;
    private int _editingServiceId;
    private int _editingStaffId;
    private bool _confirmDeleteServiceArmed;
    private DispatcherTimer? _confirmDeleteServiceTimer;
    private bool _confirmDeleteStaffArmed;
    private DispatcherTimer? _confirmDeleteStaffTimer;

    public event Action? DataChanged;
    public event Action<bool, string>? NotifyToast;

    public ServicesStaffView()
    {
        InitializeComponent();
        CmbServiceCategory.ItemsSource = new List<string> { "Chăm sóc da", "Tóc & Gội", "Body Spa" };
        CmbStaffStatus.ItemsSource = new List<string> { "Đang rảnh", "Đang làm", "Nghỉ phép" };
        RefreshData();
    }

    public void RefreshData()
    {
        _allServices = _repo.GetServices();
        _allStaff = _repo.GetStaff();

        _selectedService = _selectedService != null
            ? _allServices.FirstOrDefault(s => s.Id == _selectedService.Id)
            : _allServices.FirstOrDefault();
        _selectedService ??= _allServices.FirstOrDefault();

        _selectedStaff = _selectedStaff != null
            ? _allStaff.FirstOrDefault(s => s.Id == _selectedStaff.Id)
            : _allStaff.FirstOrDefault();
        _selectedStaff ??= _allStaff.FirstOrDefault();

        ApplyRoleCapabilities();
        UpdateKpisAndPills();
        RenderServicesList();
        RenderStaffList();

        if (_selectedService != null && _editingServiceId == 0)
        {
            LoadServiceToForm(_selectedService);
        }
        RenderSelectedStaffDetail();
    }

    public void ApplySearch(string? keyword)
    {
        _searchKeyword = keyword?.Trim() ?? string.Empty;
        RenderServicesList();
        RenderStaffList();
    }

    public void OpenNewServiceMode()
    {
        if (!AppSession.IsManager) return;
        OnNewServiceClick(null, new RoutedEventArgs());
    }

    private void ApplyRoleCapabilities()
    {
        var isManager = AppSession.IsManager;

        BtnAddService.IsVisible = isManager;
        ServiceEditorPanel.IsVisible = isManager;
        BtnAddStaff.IsVisible = isManager;
        BtnDeleteStaff.IsVisible = isManager;
        BtnEditStaff.IsVisible = isManager;

        TxtStaffPanelTitle.Text = isManager
            ? "Đội ngũ nhân viên & Hoa hồng"
            : (AppSession.IsTechnician ? "Đội ngũ nhân viên & Hoa hồng cá nhân" : "Đội ngũ nhân viên & Ca làm việc");
        UpdateStaffSortHeaders();
    }

    private void UpdateKpisAndPills()
    {
        var avgCommission = _allServices.Count == 0 ? 0m : _allServices.Average(s => s.CommissionPercent);
        var freeStaff = _allStaff.Count(s => s.Status == "Đang rảnh");
        var busyStaff = _allStaff.Count(s => s.Status == "Đang làm");
        var totalTurns = _allStaff.Sum(s => s.ServiceCount);
        var totalCommission = _allStaff.Sum(s => s.TotalCommission);

        TxtKpiTotalServices.Text = $"{_allServices.Count} dịch vụ";
        TxtKpiTotalStaff.Text = $"{_allStaff.Count} nhân viên";
        TxtKpiStaffStatusSub.Text = $"{freeStaff} đang rảnh · {busyStaff} đang làm";
        TxtKpi3Value.Text = $"{avgCommission:0.#}%";

        if (AppSession.IsManager)
        {
            TxtKpi4Label.Text = "TỔNG HOA HỒNG TÍCH LŨY";
            TxtKpi4Value.Text = $"{totalCommission:N0} ₫".Replace(',', '.');
            TxtKpi4Sub.Text = $"Tính trên {totalTurns} lượt phục vụ";
        }
        else if (AppSession.IsTechnician)
        {
            var myStaff = _allStaff.FirstOrDefault(s => s.Id == AppSession.CurrentUser?.StaffId);
            TxtKpi4Label.Text = "HOA HỒNG CỦA TÔI";
            TxtKpi4Value.Text = myStaff != null ? myStaff.FormattedCommission : "0 ₫";
            TxtKpi4Sub.Text = myStaff != null ? $"Tính trên {myStaff.ServiceCount} lượt phục vụ" : "Chưa gắn hồ sơ KTV";
        }
        else
        {
            TxtKpi4Label.Text = "TỔNG LƯỢT PHỤC VỤ";
            TxtKpi4Value.Text = $"{totalTurns} lượt";
            TxtKpi4Sub.Text = "Cập nhật tự động theo hóa đơn";
        }

        UpdateCategoryPillStyles();
    }

    private void UpdateCategoryPillStyles()
    {
        (Button btn, string tag)[] pills =
        [
            (BtnCatAll, "Tất cả"),
            (BtnCatSkin, "Chăm sóc da"),
            (BtnCatHair, "Tóc & Gội"),
            (BtnCatBody, "Body Spa")
        ];

        foreach (var (btn, tag) in pills)
        {
            var active = tag == _categoryFilter;
            btn.Background = Brush.Parse(active ? "#1F1D1B" : "#F7F3EC");
            btn.Foreground = Brush.Parse(active ? "#FAF7F2" : "#6B655E");
            btn.BorderBrush = Brush.Parse(active ? "#1F1D1B" : "#E6DFD5");
            btn.BorderThickness = new Thickness(1);
            btn.FontWeight = active ? FontWeight.SemiBold : FontWeight.Normal;
        }
    }

    private void RenderServicesList()
    {
        ServicesListPanel.Children.Clear();

        IEnumerable<ServiceItem> query = _allServices;
        if (_categoryFilter != "Tất cả")
        {
            query = query.Where(s => s.Category == _categoryFilter);
        }

        if (!string.IsNullOrWhiteSpace(_searchKeyword))
        {
            query = query.Where(s =>
                s.Name.Contains(_searchKeyword, StringComparison.OrdinalIgnoreCase) ||
                s.Category.Contains(_searchKeyword, StringComparison.OrdinalIgnoreCase));
        }

        query = (_svcSortColumn, _svcSortAsc) switch
        {
            ("Name", true) => query.OrderBy(s => s.Name),
            ("Name", false) => query.OrderByDescending(s => s.Name),
            ("Duration", true) => query.OrderBy(s => s.DurationMinutes),
            ("Duration", false) => query.OrderByDescending(s => s.DurationMinutes),
            ("Price", true) => query.OrderBy(s => s.Price),
            ("Price", false) => query.OrderByDescending(s => s.Price),
            ("Commission", true) => query.OrderBy(s => s.CommissionPercent),
            ("Commission", false) => query.OrderByDescending(s => s.CommissionPercent),
            _ => query
        };

        var serviceList = query.ToList();
        if (serviceList.Count == 0)
        {
            ServicesListPanel.Children.Add(new Border
            {
                Padding = new Thickness(14),
                Child = new TextBlock
                {
                    Text = "Không có dịch vụ nào khớp bộ lọc hiện tại.",
                    FontSize = 12,
                    Foreground = Brush.Parse("#9A9288"),
                    HorizontalAlignment = HorizontalAlignment.Center
                }
            });
            return;
        }

        foreach (var svc in serviceList)
        {
            var isSelected = _selectedService?.Id == svc.Id;
            var row = new Border
            {
                Background = isSelected ? Brush.Parse("#F4ECE0") : Brushes.Transparent,
                BorderBrush = isSelected ? Brush.Parse("#B08D57") : Brush.Parse("#E6DFD5"),
                BorderThickness = new Thickness(isSelected ? 1 : 0, isSelected ? 1 : 0, isSelected ? 1 : 0, 1),
                CornerRadius = isSelected ? new CornerRadius(8) : new CornerRadius(0),
                Padding = new Thickness(12, 10),
                Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand)
            };

            var grid = new Grid { ColumnDefinitions = ColumnDefinitions.Parse("1.8*,72,96,76") };

            var txtName = new TextBlock
            {
                Text = svc.Name,
                FontSize = 12,
                FontWeight = isSelected ? FontWeight.Bold : FontWeight.Normal,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            Grid.SetColumn(txtName, 0);

            var txtDur = new TextBlock
            {
                Text = svc.DurationDisplay,
                FontSize = 12,
                Foreground = Brush.Parse("#6B655E"),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(txtDur, 1);

            var txtPrice = new TextBlock
            {
                Text = $"{svc.Price:N0}".Replace(',', '.'),
                FontSize = 12,
                FontWeight = FontWeight.SemiBold,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(txtPrice, 2);

            var commBadge = new Border
            {
                Background = Brush.Parse("#F5EBD9"),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(8, 3),
                HorizontalAlignment = HorizontalAlignment.Left,
                Child = new TextBlock
                {
                    Text = svc.CommissionDisplay,
                    FontSize = 11,
                    FontWeight = FontWeight.SemiBold,
                    Foreground = Brush.Parse("#8C6239")
                }
            };
            Grid.SetColumn(commBadge, 3);

            grid.Children.Add(txtName);
            grid.Children.Add(txtDur);
            grid.Children.Add(txtPrice);
            grid.Children.Add(commBadge);
            row.Child = grid;

            row.PointerPressed += (_, _) =>
            {
                _selectedService = svc;
                ServiceStatusBanner.IsVisible = false;
                LoadServiceToForm(svc);
                RenderServicesList();
            };

            ServicesListPanel.Children.Add(row);
        }
    }

    private void LoadServiceToForm(ServiceItem svc)
    {
        _editingServiceId = svc.Id;
        TxtServiceFormTitle.Text = "Chỉnh sửa nhanh dịch vụ đang chọn";
        TxtServiceName.Text = svc.Name;
        CmbServiceCategory.SelectedItem = svc.Category;
        TxtServiceDuration.Text = svc.DurationMinutes.ToString(CultureInfo.InvariantCulture);
        TxtServicePrice.Text = svc.Price.ToString("0", CultureInfo.InvariantCulture);
        TxtServiceCommission.Text = svc.CommissionPercent.ToString("0.##", CultureInfo.InvariantCulture);
        BtnDeleteService.IsEnabled = true;
        ResetDeleteServiceConfirm();
    }

    private void OnNewServiceClick(object? sender, RoutedEventArgs e)
    {
        _editingServiceId = 0;
        TxtServiceFormTitle.Text = "Thêm dịch vụ mới";
        TxtServiceName.Text = string.Empty;
        CmbServiceCategory.SelectedIndex = 0;
        TxtServiceDuration.Text = "60";
        TxtServicePrice.Text = string.Empty;
        TxtServiceCommission.Text = "15";
        BtnDeleteService.IsEnabled = false;
        ResetDeleteServiceConfirm();
        ServiceStatusBanner.IsVisible = false;
    }

    private void ResetDeleteServiceConfirm()
    {
        _confirmDeleteServiceArmed = false;
        _confirmDeleteServiceTimer?.Stop();
        BtnDeleteService.Content = "Xóa dịch vụ";
        BtnDeleteService.Background = Brush.Parse("#FBECEB");
        BtnDeleteService.Foreground = Brush.Parse("#B9382C");
    }

    private void ResetDeleteStaffConfirm()
    {
        _confirmDeleteStaffArmed = false;
        _confirmDeleteStaffTimer?.Stop();
        BtnDeleteStaff.Content = "Xóa nhân viên";
        BtnDeleteStaff.Background = Brush.Parse("#F3EDE4");
        BtnDeleteStaff.Foreground = Brush.Parse("#B9382C");
    }

    private void OnSaveServiceClick(object? sender, RoutedEventArgs e)
    {
        if (!int.TryParse(TxtServiceDuration.Text?.Trim(), out var duration) ||
            !decimal.TryParse(TxtServicePrice.Text?.Trim().Replace(".", ""), NumberStyles.Any, CultureInfo.InvariantCulture, out var price) ||
            !decimal.TryParse(TxtServiceCommission.Text?.Trim().Replace(",", "."), NumberStyles.Any, CultureInfo.InvariantCulture, out var commission))
        {
            ShowServiceStatus(false, "Thời gian, giá dịch vụ và % hoa hồng phải là số hợp lệ.");
            return;
        }

        var item = new ServiceItem
        {
            Id = _editingServiceId,
            Name = TxtServiceName.Text?.Trim() ?? string.Empty,
            Category = CmbServiceCategory.SelectedItem as string ?? "Chăm sóc da",
            DurationMinutes = duration,
            Price = price,
            CommissionPercent = commission
        };

        var (success, message) = _repo.SaveService(item, AppSession.CurrentUser);
        ShowServiceStatus(success, message);
        if (success)
        {
            RefreshData();
            DataChanged?.Invoke();
        }
    }

    private void OnDeleteServiceClick(object? sender, RoutedEventArgs e)
    {
        if (_editingServiceId == 0) return;

        if (!_confirmDeleteServiceArmed)
        {
            _confirmDeleteServiceArmed = true;
            BtnDeleteService.Content = "Xác nhận xóa?";
            BtnDeleteService.Background = Brush.Parse("#B9382C");
            BtnDeleteService.Foreground = Brush.Parse("#FAF7F2");
            _confirmDeleteServiceTimer?.Stop();
            _confirmDeleteServiceTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
            _confirmDeleteServiceTimer.Tick += (_, _) => ResetDeleteServiceConfirm();
            _confirmDeleteServiceTimer.Start();
            return;
        }

        ResetDeleteServiceConfirm();
        var (success, message) = _repo.DeleteService(_editingServiceId, AppSession.CurrentUser);
        ShowServiceStatus(success, message);
        if (success)
        {
            _selectedService = null;
            _editingServiceId = 0;
            RefreshData();
            DataChanged?.Invoke();
        }
    }

    private void RenderStaffList()
    {
        StaffListPanel.Children.Clear();

        IEnumerable<StaffMember> query = _allStaff;
        if (!string.IsNullOrWhiteSpace(_searchKeyword))
        {
            query = query.Where(s =>
                s.FullName.Contains(_searchKeyword, StringComparison.OrdinalIgnoreCase) ||
                s.Specialty.Contains(_searchKeyword, StringComparison.OrdinalIgnoreCase));
        }

        var isManager = AppSession.IsManager;
        query = (_staffSortColumn, _staffSortAsc) switch
        {
            ("Name", true) => query.OrderBy(s => s.FullName),
            ("Name", false) => query.OrderByDescending(s => s.FullName),
            ("Specialty", true) => query.OrderBy(s => s.Specialty),
            ("Specialty", false) => query.OrderByDescending(s => s.Specialty),
            ("Count", true) => query.OrderBy(s => s.ServiceCount),
            ("Count", false) => query.OrderByDescending(s => s.ServiceCount),
            ("Commission", true) => isManager ? query.OrderBy(s => s.TotalCommission) : query.OrderBy(s => s.Phone),
            ("Commission", false) => isManager ? query.OrderByDescending(s => s.TotalCommission) : query.OrderByDescending(s => s.Phone),
            ("Status", true) => query.OrderBy(s => s.Status),
            ("Status", false) => query.OrderByDescending(s => s.Status),
            _ => query
        };

        var staffList = query.ToList();
        if (staffList.Count == 0)
        {
            StaffListPanel.Children.Add(new Border
            {
                Padding = new Thickness(14),
                Child = new TextBlock
                {
                    Text = "Không có nhân viên nào khớp từ khóa hiện tại.",
                    FontSize = 12,
                    Foreground = Brush.Parse("#9A9288"),
                    HorizontalAlignment = HorizontalAlignment.Center
                }
            });
            return;
        }

        foreach (var st in staffList)
        {
            var isSelected = _selectedStaff?.Id == st.Id;
            var row = new Border
            {
                Background = isSelected ? Brush.Parse("#F4ECE0") : Brushes.Transparent,
                BorderBrush = isSelected ? Brush.Parse("#B08D57") : Brush.Parse("#E6DFD5"),
                BorderThickness = new Thickness(isSelected ? 1 : 0, isSelected ? 1 : 0, isSelected ? 1 : 0, 1),
                CornerRadius = isSelected ? new CornerRadius(8) : new CornerRadius(0),
                Padding = new Thickness(12, 11),
                Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand)
            };

            var grid = new Grid { ColumnDefinitions = ColumnDefinitions.Parse("1.3*,1.1*,56,104,84") };

            var txtName = new TextBlock
            {
                Text = st.FullName,
                FontSize = 12,
                FontWeight = isSelected ? FontWeight.Bold : FontWeight.Normal,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(txtName, 0);

            var txtSpec = new TextBlock
            {
                Text = st.Specialty,
                FontSize = 12,
                Foreground = Brush.Parse("#6B655E"),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(txtSpec, 1);

            var txtCount = new TextBlock
            {
                Text = st.ServiceCount.ToString(),
                FontSize = 12,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(txtCount, 2);

            var canSeeRowCommission = isManager || (AppSession.IsTechnician && st.Id == AppSession.CurrentUser?.StaffId);
            var txtCol4 = new TextBlock
            {
                Text = canSeeRowCommission ? st.FormattedCommission : st.Phone,
                FontSize = 12,
                FontWeight = canSeeRowCommission ? FontWeight.SemiBold : FontWeight.Normal,
                Foreground = Brush.Parse(canSeeRowCommission ? "#8C6D46" : "#6B655E"),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(txtCol4, 3);

            var (stBg, stFg) = st.Status switch
            {
                "Đang rảnh" => ("#EAF4EC", "#2E6F40"),
                "Đang làm" => ("#FDF3E3", "#9A6B2F"),
                "Nghỉ phép" => ("#FBECEB", "#B9382C"),
                _ => ("#F7F3EC", "#6B655E")
            };
            var statusBadge = new Border
            {
                Background = Brush.Parse(stBg),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(7, 3),
                HorizontalAlignment = HorizontalAlignment.Left,
                Child = new TextBlock
                {
                    Text = st.Status,
                    FontSize = 10,
                    FontWeight = FontWeight.SemiBold,
                    Foreground = Brush.Parse(stFg)
                }
            };
            Grid.SetColumn(statusBadge, 4);

            grid.Children.Add(txtName);
            grid.Children.Add(txtSpec);
            grid.Children.Add(txtCount);
            grid.Children.Add(txtCol4);
            grid.Children.Add(statusBadge);
            row.Child = grid;

            row.PointerPressed += (_, _) =>
            {
                _selectedStaff = st;
                StaffStatusBanner.IsVisible = false;
                StaffEditorPanel.IsVisible = false;
                StaffDetailCard.IsVisible = true;
                RenderStaffList();
                RenderSelectedStaffDetail();
            };

            StaffListPanel.Children.Add(row);
        }
    }

    private void RenderSelectedStaffDetail()
    {
        var st = _selectedStaff;
        if (st == null)
        {
            TxtStaffInitials.Text = "NV";
            TxtSelectedStaffName.Text = "Chưa chọn nhân viên";
            TxtSelectedStaffSub.Text = "—";
            TxtSelectedStaffCount.Text = "0 lượt";
            TxtSelectedStaffCommission.Text = "0 ₫";
            BtnToggleStaffStatus.IsVisible = false;
            BtnEditStaff.IsEnabled = false;
            BtnDeleteStaff.IsEnabled = false;
            ResetDeleteStaffConfirm();
            return;
        }

        BtnEditStaff.IsEnabled = true;
        BtnDeleteStaff.IsEnabled = true;

        TxtStaffInitials.Text = st.Initials;
        TxtSelectedStaffName.Text = st.FullName;
        TxtSelectedStaffSub.Text = $"{st.Specialty} · SĐT: {st.Phone}";
        TxtSelectedStaffCount.Text = $"{st.ServiceCount} lượt";
        TxtSelectedStaffCommission.Text = st.FormattedCommission;
        var isOnLeave = string.Equals(st.Status, "Nghỉ phép", StringComparison.OrdinalIgnoreCase);
        BtnToggleStaffStatus.Content = isOnLeave
            ? "Đang nghỉ phép"
            : (st.Status == "Đang rảnh" ? "Chuyển: Đang làm" : "Chuyển: Đang rảnh");
        BtnToggleStaffStatus.IsEnabled = !isOnLeave;

        var isOwnProfile = AppSession.IsTechnician && st.Id == AppSession.CurrentUser?.StaffId;
        CardStaffCommissionDetail.IsVisible = AppSession.IsManager || isOwnProfile;
        BtnToggleStaffStatus.IsVisible = AppSession.IsManager || AppSession.IsReceptionist || isOwnProfile;
        ResetDeleteStaffConfirm();
    }

    private void OnToggleStaffStatusClick(object? sender, RoutedEventArgs e)
    {
        if (_selectedStaff == null) return;
        _selectedStaff.Status = _selectedStaff.Status == "Đang rảnh" ? "Đang làm" : "Đang rảnh";
        var (success, message) = _repo.SaveStaff(_selectedStaff, AppSession.CurrentUser);
        ShowStaffStatus(success, success ? $"Đã cập nhật trạng thái {_selectedStaff.FullName}: {_selectedStaff.Status}" : message);
        if (success)
        {
            RefreshData();
            DataChanged?.Invoke();
        }
    }

    private void OnNewStaffClick(object? sender, RoutedEventArgs e)
    {
        _editingStaffId = 0;
        TxtStaffFormTitle.Text = "Thêm nhân viên mới";
        TxtStaffNameInput.Text = string.Empty;
        TxtStaffSpecialtyInput.Text = string.Empty;
        TxtStaffPhoneInput.Text = string.Empty;
        CmbStaffStatus.SelectedIndex = 0;
        StaffDetailCard.IsVisible = false;
        StaffEditorPanel.IsVisible = true;
    }

    private void OnOpenEditStaffClick(object? sender, RoutedEventArgs e)
    {
        if (_selectedStaff == null) return;
        _editingStaffId = _selectedStaff.Id;
        TxtStaffFormTitle.Text = $"Chỉnh sửa: {_selectedStaff.FullName}";
        TxtStaffNameInput.Text = _selectedStaff.FullName;
        TxtStaffSpecialtyInput.Text = _selectedStaff.Specialty;
        TxtStaffPhoneInput.Text = _selectedStaff.Phone;
        CmbStaffStatus.SelectedItem = _selectedStaff.Status;
        StaffDetailCard.IsVisible = false;
        StaffEditorPanel.IsVisible = true;
    }

    private void OnCancelStaffFormClick(object? sender, RoutedEventArgs e)
    {
        StaffEditorPanel.IsVisible = false;
        StaffDetailCard.IsVisible = true;
    }

    private void OnSaveStaffClick(object? sender, RoutedEventArgs e)
    {
        var staff = new StaffMember
        {
            Id = _editingStaffId,
            FullName = TxtStaffNameInput.Text?.Trim() ?? string.Empty,
            Specialty = TxtStaffSpecialtyInput.Text?.Trim() ?? string.Empty,
            Phone = TxtStaffPhoneInput.Text?.Trim() ?? string.Empty,
            Status = CmbStaffStatus.SelectedItem as string ?? "Đang rảnh"
        };

        var (success, message) = _repo.SaveStaff(staff, AppSession.CurrentUser);
        ShowStaffStatus(success, message);
        if (success)
        {
            StaffEditorPanel.IsVisible = false;
            StaffDetailCard.IsVisible = true;
            RefreshData();
            DataChanged?.Invoke();
        }
    }

    private void OnDeleteStaffClick(object? sender, RoutedEventArgs e)
    {
        if (_selectedStaff == null) return;

        if (!_confirmDeleteStaffArmed)
        {
            _confirmDeleteStaffArmed = true;
            BtnDeleteStaff.Content = "Xác nhận xóa?";
            BtnDeleteStaff.Background = Brush.Parse("#B9382C");
            BtnDeleteStaff.Foreground = Brush.Parse("#FAF7F2");
            _confirmDeleteStaffTimer?.Stop();
            _confirmDeleteStaffTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
            _confirmDeleteStaffTimer.Tick += (_, _) => ResetDeleteStaffConfirm();
            _confirmDeleteStaffTimer.Start();
            return;
        }

        ResetDeleteStaffConfirm();
        var (success, message) = _repo.DeleteStaff(_selectedStaff.Id, AppSession.CurrentUser);
        ShowStaffStatus(success, message);
        if (success)
        {
            _selectedStaff = null;
            RefreshData();
            DataChanged?.Invoke();
        }
    }

    private void OnSortServicePressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not TextBlock hdr || hdr.Tag is not string col) return;
        if (_svcSortColumn == col) _svcSortAsc = !_svcSortAsc;
        else { _svcSortColumn = col; _svcSortAsc = true; }

        (TextBlock hdr, string col, string label)[] headers =
        [
            (HdrSvcName, "Name", "TÊN DỊCH VỤ"),
            (HdrSvcDuration, "Duration", "THỜI GIAN"),
            (HdrSvcPrice, "Price", "GIÁ (VNĐ)"),
            (HdrSvcCommission, "Commission", "HOA HỒNG")
        ];
        foreach (var (h, c, label) in headers)
        {
            var active = c == _svcSortColumn;
            h.Text = active ? $"{label} {(_svcSortAsc ? "▲" : "▼")}" : label;
            h.Foreground = Brush.Parse(active ? "#1F1D1B" : "#9A9288");
        }
        RenderServicesList();
    }

    private void OnSortStaffPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not TextBlock hdr || hdr.Tag is not string col) return;
        if (_staffSortColumn == col) _staffSortAsc = !_staffSortAsc;
        else { _staffSortColumn = col; _staffSortAsc = true; }

        UpdateStaffSortHeaders();
        RenderStaffList();
    }

    private void UpdateStaffSortHeaders()
    {
        var col4Label = AppSession.IsManager ? "HOA HỒNG" : "LIÊN HỆ";
        (TextBlock hdr, string col, string label)[] headers =
        [
            (HdrStaffName, "Name", "NHÂN VIÊN"),
            (HdrStaffSpecialty, "Specialty", "CHUYÊN MÔN"),
            (HdrStaffCount, "Count", "LƯỢT"),
            (TxtStaffColCommission, "Commission", col4Label),
            (HdrStaffStatus, "Status", "TRẠNG THÁI")
        ];
        foreach (var (h, c, label) in headers)
        {
            var active = c == _staffSortColumn;
            h.Text = active ? $"{label} {(_staffSortAsc ? "▲" : "▼")}" : label;
            h.Foreground = Brush.Parse(active ? "#1F1D1B" : "#9A9288");
        }
    }

    private void OnCatAllClick(object? sender, RoutedEventArgs e) => SetCategoryFilter("Tất cả");
    private void OnCatSkinClick(object? sender, RoutedEventArgs e) => SetCategoryFilter("Chăm sóc da");
    private void OnCatHairClick(object? sender, RoutedEventArgs e) => SetCategoryFilter("Tóc & Gội");
    private void OnCatBodyClick(object? sender, RoutedEventArgs e) => SetCategoryFilter("Body Spa");

    private void SetCategoryFilter(string cat)
    {
        _categoryFilter = cat;
        UpdateCategoryPillStyles();
        RenderServicesList();
    }

    private void ShowServiceStatus(bool success, string message)
    {
        ServiceStatusBanner.IsVisible = false;
        NotifyToast?.Invoke(success, message);
    }

    private void ShowStaffStatus(bool success, string message)
    {
        StaffStatusBanner.IsVisible = false;
        NotifyToast?.Invoke(success, message);
    }
}
