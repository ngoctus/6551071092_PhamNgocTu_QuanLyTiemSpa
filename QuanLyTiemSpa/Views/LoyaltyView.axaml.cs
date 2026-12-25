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

public partial class LoyaltyView : UserControl
{
    private readonly SpaRepository _repo = new();
    private List<Customer> _allCustomers = [];
    private Customer? _selectedCustomer;
    private string _tierFilter = "Tất cả";
    private string _searchKeyword = string.Empty;
    private string _sortColumn = string.Empty;
    private bool _sortAscending = true;
    private int _editingCustomerId;
    private bool _confirmDeleteCustomerArmed;
    private DispatcherTimer? _confirmDeleteCustomerTimer;

    public event Action? DataChanged;
    public event Action<bool, string>? NotifyToast;

    public LoyaltyView()
    {
        InitializeComponent();
        RefreshData();
    }

    public void RefreshData(int? selectCustomerId = null)
    {
        _allCustomers = _repo.GetCustomers();

        if (selectCustomerId.HasValue)
        {
            _selectedCustomer = _allCustomers.FirstOrDefault(c => c.Id == selectCustomerId.Value);
        }
        else if (_selectedCustomer != null)
        {
            _selectedCustomer = _allCustomers.FirstOrDefault(c => c.Id == _selectedCustomer.Id);
        }

        _selectedCustomer ??= _allCustomers.FirstOrDefault();

        UpdateKpisAndPills();
        RenderCustomersList();
        RenderSelectedProfile();
    }

    public void ApplySearch(string? keyword)
    {
        _searchKeyword = keyword?.Trim() ?? string.Empty;
        RenderCustomersList();
    }

    public void OpenCreateCustomerMode()
    {
        _editingCustomerId = 0;
        TxtCustomerFormTitle.Text = "Thêm khách hàng mới";
        TxtCustomerNameInput.Text = string.Empty;
        TxtCustomerPhoneInput.Text = string.Empty;
        CustomerFormStatusBanner.IsVisible = false;
        ProfilePanel.IsVisible = false;
        CustomerFormPanel.IsVisible = true;
    }

    private void UpdateKpisAndPills()
    {
        var total = _allCustomers.Count;
        var diamondCount = _allCustomers.Count(c => c.Tier == "Kim Cương");
        var goldCount = _allCustomers.Count(c => c.Tier == "Hạng Vàng");
        var silverCount = _allCustomers.Count(c => c.Tier == "Hạng Bạc");
        var memberCount = _allCustomers.Count(c => c.Tier == "Thành viên");
        var vipCount = diamondCount + goldCount;
        var vipPct = total == 0 ? 0m : Math.Round(vipCount * 100m / total, 1);
        var totalPoints = _allCustomers.Sum(c => c.Points);
        var totalSpent = _allCustomers.Sum(c => c.TotalSpent);

        TxtKpiTotalCustomers.Text = $"{total} hội viên";
        TxtKpiVipCount.Text = $"{vipCount} hội viên";
        TxtKpiVipPercent.Text = $"Chiếm {vipPct:0.#}% tổng khách hàng";
        TxtKpiTotalPoints.Text = $"{totalPoints:N0} điểm".Replace(',', '.');
        TxtKpiTotalSpent.Text = $"{totalSpent:N0} ₫".Replace(',', '.');

        BtnTierAll.Content = $"Tất cả ({total})";
        BtnTierDiamond.Content = $"Kim Cương ({diamondCount})";
        BtnTierGold.Content = $"Vàng ({goldCount})";
        BtnTierSilver.Content = $"Bạc ({silverCount})";
        BtnTierMember.Content = $"Thành viên ({memberCount})";

        UpdateTierPillStyles();
    }

    private void UpdateTierPillStyles()
    {
        (Button btn, string tag)[] pills =
        [
            (BtnTierAll, "Tất cả"),
            (BtnTierDiamond, "Kim Cương"),
            (BtnTierGold, "Hạng Vàng"),
            (BtnTierSilver, "Hạng Bạc"),
            (BtnTierMember, "Thành viên")
        ];

        foreach (var (btn, tag) in pills)
        {
            var active = tag == _tierFilter;
            btn.Background = Brush.Parse(active ? "#1F1D1B" : "#F7F3EC");
            btn.Foreground = Brush.Parse(active ? "#FAF7F2" : "#6B655E");
            btn.BorderBrush = Brush.Parse(active ? "#1F1D1B" : "#E6DFD5");
            btn.BorderThickness = new Thickness(1);
            btn.FontWeight = active ? FontWeight.SemiBold : FontWeight.Normal;
        }
    }

    private void RenderCustomersList()
    {
        CustomersListPanel.Children.Clear();

        IEnumerable<Customer> query = _allCustomers;
        if (_tierFilter != "Tất cả")
        {
            query = query.Where(c => c.Tier == _tierFilter);
        }

        if (!string.IsNullOrWhiteSpace(_searchKeyword))
        {
            query = query.Where(c =>
                c.FullName.Contains(_searchKeyword, StringComparison.OrdinalIgnoreCase) ||
                c.Phone.Contains(_searchKeyword, StringComparison.OrdinalIgnoreCase));
        }

        query = (_sortColumn, _sortAscending) switch
        {
            ("Name", true) => query.OrderBy(c => c.FullName),
            ("Name", false) => query.OrderByDescending(c => c.FullName),
            ("Phone", true) => query.OrderBy(c => c.Phone),
            ("Phone", false) => query.OrderByDescending(c => c.Phone),
            ("Tier", true) => query.OrderBy(c => GetTierRank(c.Tier)).ThenBy(c => c.TotalSpent),
            ("Tier", false) => query.OrderByDescending(c => GetTierRank(c.Tier)).ThenByDescending(c => c.TotalSpent),
            ("Points", true) => query.OrderBy(c => c.Points),
            ("Points", false) => query.OrderByDescending(c => c.Points),
            ("Spent", true) => query.OrderBy(c => c.TotalSpent),
            ("Spent", false) => query.OrderByDescending(c => c.TotalSpent),
            _ => query
        };

        var list = query.ToList();
        if (list.Count == 0)
        {
            CustomersListPanel.Children.Add(new Border
            {
                Padding = new Thickness(16),
                Child = new TextBlock
                {
                    Text = "Không tìm thấy hội viên nào phù hợp.",
                    FontSize = 12,
                    Foreground = Brush.Parse("#9A9288"),
                    HorizontalAlignment = HorizontalAlignment.Center
                }
            });
            return;
        }

        foreach (var customer in list)
        {
            var isSelected = _selectedCustomer?.Id == customer.Id;
            var row = new Border
            {
                Background = isSelected ? Brush.Parse("#F4ECE0") : Brushes.Transparent,
                BorderBrush = isSelected ? Brush.Parse("#B08D57") : Brush.Parse("#E6DFD5"),
                BorderThickness = isSelected ? new Thickness(3, 1, 1, 1) : new Thickness(0, 0, 0, 1),
                CornerRadius = isSelected ? new CornerRadius(10) : new CornerRadius(0),
                Padding = isSelected ? new Thickness(10, 12) : new Thickness(12, 12),
                Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand)
            };

            var grid = new Grid { ColumnDefinitions = ColumnDefinitions.Parse("1.3*,1.1*,94,96,104") };

            var txtName = new TextBlock
            {
                Text = customer.FullName,
                FontSize = 12,
                FontWeight = isSelected ? FontWeight.Bold : FontWeight.Normal,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(txtName, 0);

            var txtPhone = new TextBlock
            {
                Text = customer.Phone,
                FontSize = 12,
                Foreground = Brush.Parse("#6B655E"),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(txtPhone, 1);

            var (tierBg, tierFg) = customer.Tier switch
            {
                "Kim Cương" => ("#1F1D1B", "#B08D57"),
                "Hạng Vàng" => ("#F5EBD9", "#8C6239"),
                _ => ("#F7F3EC", "#6B655E")
            };
            var tierBadge = new Border
            {
                Background = Brush.Parse(tierBg),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(8, 3),
                HorizontalAlignment = HorizontalAlignment.Left,
                Child = new TextBlock
                {
                    Text = customer.Tier,
                    FontSize = 10,
                    FontWeight = FontWeight.SemiBold,
                    Foreground = Brush.Parse(tierFg)
                }
            };
            Grid.SetColumn(tierBadge, 2);

            var txtPoints = new TextBlock
            {
                Text = customer.PointsDisplay,
                FontSize = 12,
                FontWeight = isSelected ? FontWeight.Bold : FontWeight.SemiBold,
                Foreground = Brush.Parse("#8C6D46"),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(txtPoints, 3);

            var txtSpent = new TextBlock
            {
                Text = customer.FormattedTotalSpent,
                FontSize = 12,
                FontWeight = isSelected ? FontWeight.Bold : FontWeight.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(txtSpent, 4);

            grid.Children.Add(txtName);
            grid.Children.Add(txtPhone);
            grid.Children.Add(tierBadge);
            grid.Children.Add(txtPoints);
            grid.Children.Add(txtSpent);
            row.Child = grid;

            row.PointerPressed += (_, _) =>
            {
                _selectedCustomer = customer;
                LoyaltyStatusBanner.IsVisible = false;
                ProfilePanel.IsVisible = true;
                CustomerFormPanel.IsVisible = false;
                RenderCustomersList();
                RenderSelectedProfile();
            };

            CustomersListPanel.Children.Add(row);
        }
    }

    private void RenderSelectedProfile()
    {
        var customer = _selectedCustomer;
        PointHistoryPanel.Children.Clear();

        if (customer == null)
        {
            TxtCardTier.Text = "AURA PRIVÉ";
            TxtCardName.Text = "Chưa chọn hội viên";
            TxtCardPhone.Text = "SĐT: —";
            TxtCardPoints.Text = "0 điểm";
            TxtCardSpent.Text = "Tổng chi: 0 ₫";
            BtnRedeem500.IsEnabled = false;
            BtnRedeem1000.IsEnabled = false;
            UnusedVouchersBox.IsVisible = false;
            ManagerLoyaltyBox.IsVisible = false;
            ResetDeleteCustomerConfirm();
            return;
        }

        TxtCardTier.Text = $"AURA PRIVÉ · {customer.Tier.ToUpperInvariant()}";
        TxtCardName.Text = customer.FullName;
        TxtCardPhone.Text = $"SĐT: {customer.Phone}";
        TxtCardPoints.Text = customer.PointsDisplay;
        TxtCardSpent.Text = $"Tổng chi: {customer.FormattedTotalSpent}";

        BtnRedeem500.IsEnabled = customer.Points >= 500;
        BtnRedeem1000.IsEnabled = customer.Points >= 1000;

        var unusedVouchers = _repo.GetCustomerVouchers(customer.Id, onlyUnused: true);
        if (unusedVouchers.Count > 0)
        {
            UnusedVouchersBox.IsVisible = true;
            TxtUnusedVouchersSummary.Text = string.Join(" · ", unusedVouchers.Select(v => $"{v.Title} (-{v.FormattedDiscount})"));
        }
        else
        {
            UnusedVouchersBox.IsVisible = false;
        }

        ManagerLoyaltyBox.IsVisible = AppSession.IsManager;
        ResetDeleteCustomerConfirm();

        var allHistory = _repo.GetPointTransactions(customer.Id);
        var history = allHistory.Take(8).ToList();
        if (history.Count == 0)
        {
            PointHistoryPanel.Children.Add(new TextBlock
            {
                Text = "Chưa có lịch sử tích hoặc đổi điểm.",
                FontSize = 12,
                Foreground = Brush.Parse("#9A9288")
            });
            return;
        }

        foreach (var item in history)
        {
            var row = new Border
            {
                Padding = new Thickness(4, 8),
                BorderBrush = Brush.Parse("#E6DFD5"),
                BorderThickness = new Thickness(0, 0, 0, 1)
            };

            var grid = new Grid { ColumnDefinitions = ColumnDefinitions.Parse("*,Auto") };
            var left = new StackPanel
            {
                Children =
                {
                    new TextBlock { Text = item.Description, FontSize = 12, FontWeight = FontWeight.SemiBold },
                    new TextBlock { Text = item.DateDisplay, FontSize = 11, Foreground = Brush.Parse("#9A9288") }
                }
            };
            var delta = new TextBlock
            {
                Text = item.PointsDeltaDisplay,
                FontSize = 12,
                FontWeight = FontWeight.Bold,
                Foreground = Brush.Parse(item.PointsDelta >= 0 ? "#2E6F40" : "#B9382C"),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(delta, 1);

            grid.Children.Add(left);
            grid.Children.Add(delta);
            row.Child = grid;
            PointHistoryPanel.Children.Add(row);
        }

        if (allHistory.Count > history.Count)
        {
            PointHistoryPanel.Children.Add(new TextBlock
            {
                Text = $"Đang hiển thị {history.Count} / {allHistory.Count} giao dịch gần nhất.",
                FontSize = 11,
                FontStyle = FontStyle.Italic,
                Foreground = Brush.Parse("#9A9288"),
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 2, 0, 0)
            });
        }
    }

    private void OnRedeem500Click(object? sender, RoutedEventArgs e)
        => RedeemPoints(500, 100_000m, "Voucher giảm trực tiếp 100.000 ₫");

    private void OnRedeem1000Click(object? sender, RoutedEventArgs e)
        => RedeemPoints(1000, 350_000m, "Voucher ưu đãi dịch vụ 350.000 ₫");

    private void OnAdjustPointsClick(object? sender, RoutedEventArgs e)
    {
        if (_selectedCustomer == null) return;

        var rawDelta = TxtAdjustPointsDelta.Text?.Trim().Replace(" ", "") ?? string.Empty;
        if (!int.TryParse(rawDelta, out var delta) || delta == 0)
        {
            ShowLoyaltyStatus(false, "Vui lòng nhập số điểm điều chỉnh nguyên khác 0 (ví dụ: +100 hoặc -50).");
            return;
        }

        var reason = TxtAdjustPointsReason.Text?.Trim() ?? string.Empty;
        var (success, message) = _repo.AdjustCustomerPoints(_selectedCustomer.Id, delta, reason, AppSession.CurrentUser);
        ShowLoyaltyStatus(success, message);
        if (success)
        {
            TxtAdjustPointsDelta.Text = string.Empty;
            TxtAdjustPointsReason.Text = string.Empty;
            RefreshData(_selectedCustomer.Id);
            DataChanged?.Invoke();
        }
    }

    private void ResetDeleteCustomerConfirm()
    {
        _confirmDeleteCustomerArmed = false;
        _confirmDeleteCustomerTimer?.Stop();
        BtnDeleteCustomer.Content = "Xóa hội viên";
        BtnDeleteCustomer.Background = Brush.Parse("#FBECEB");
        BtnDeleteCustomer.Foreground = Brush.Parse("#B9382C");
    }

    private void OnDeleteCustomerClick(object? sender, RoutedEventArgs e)
    {
        if (_selectedCustomer == null) return;

        if (!_confirmDeleteCustomerArmed)
        {
            _confirmDeleteCustomerArmed = true;
            BtnDeleteCustomer.Content = "Bấm lần nữa để xác nhận xóa";
            BtnDeleteCustomer.Background = Brush.Parse("#B9382C");
            BtnDeleteCustomer.Foreground = Brush.Parse("#FAF7F2");
            _confirmDeleteCustomerTimer?.Stop();
            _confirmDeleteCustomerTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
            _confirmDeleteCustomerTimer.Tick += (_, _) => ResetDeleteCustomerConfirm();
            _confirmDeleteCustomerTimer.Start();
            return;
        }

        ResetDeleteCustomerConfirm();
        var (success, message) = _repo.DeleteCustomer(_selectedCustomer.Id, AppSession.CurrentUser);
        ShowLoyaltyStatus(success, message);
        if (success)
        {
            _selectedCustomer = null;
            RefreshData();
            DataChanged?.Invoke();
        }
    }

    private static int GetTierRank(string tier) => tier switch
    {
        "Thành viên" => 1,
        "Hạng Bạc" => 2,
        "Hạng Vàng" => 3,
        "Kim Cương" => 4,
        _ => 0
    };

    private void RedeemPoints(int cost, decimal discountAmount, string rewardTitle)
    {
        if (_selectedCustomer == null) return;

        var (success, message) = _repo.RedeemRewardPoints(_selectedCustomer.Id, cost, discountAmount, rewardTitle, AppSession.CurrentUser);
        ShowLoyaltyStatus(success, message);
        if (success)
        {
            RefreshData(_selectedCustomer.Id);
            DataChanged?.Invoke();
        }
    }

    private void OnAddCustomerClick(object? sender, RoutedEventArgs e) => OpenCreateCustomerMode();

    private void OnEditCustomerClick(object? sender, RoutedEventArgs e)
    {
        if (_selectedCustomer == null) return;
        _editingCustomerId = _selectedCustomer.Id;
        TxtCustomerFormTitle.Text = "Chỉnh sửa thông tin hội viên";
        TxtCustomerNameInput.Text = _selectedCustomer.FullName;
        TxtCustomerPhoneInput.Text = _selectedCustomer.Phone;
        CustomerFormStatusBanner.IsVisible = false;
        ProfilePanel.IsVisible = false;
        CustomerFormPanel.IsVisible = true;
    }

    private void OnCancelCustomerFormClick(object? sender, RoutedEventArgs e)
    {
        CustomerFormPanel.IsVisible = false;
        ProfilePanel.IsVisible = true;
    }

    private void OnSaveCustomerClick(object? sender, RoutedEventArgs e)
    {
        var customer = new Customer
        {
            Id = _editingCustomerId,
            FullName = TxtCustomerNameInput.Text?.Trim() ?? string.Empty,
            Phone = TxtCustomerPhoneInput.Text?.Trim() ?? string.Empty,
            Points = _editingCustomerId == 0 ? 0 : (_selectedCustomer?.Points ?? 0),
            TotalSpent = _editingCustomerId == 0 ? 0m : (_selectedCustomer?.TotalSpent ?? 0m)
        };

        var (success, message) = _repo.SaveCustomer(customer, AppSession.CurrentUser);
        if (!success)
        {
            CustomerFormStatusBanner.Background = Brush.Parse("#FBECEB");
            TxtCustomerFormStatus.Foreground = Brush.Parse("#B9382C");
            TxtCustomerFormStatus.Text = message;
            CustomerFormStatusBanner.IsVisible = true;
            return;
        }

        CustomerFormPanel.IsVisible = false;
        ProfilePanel.IsVisible = true;
        RefreshData(_editingCustomerId == 0 ? null : _editingCustomerId);
        ShowLoyaltyStatus(true, message);
        DataChanged?.Invoke();
    }

    private void OnSortCustomerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not TextBlock hdr || hdr.Tag is not string col) return;
        if (_sortColumn == col) _sortAscending = !_sortAscending;
        else { _sortColumn = col; _sortAscending = true; }

        (TextBlock hdr, string col, string label)[] headers =
        [
            (HdrCustName, "Name", "KHÁCH HÀNG"),
            (HdrCustPhone, "Phone", "SỐ ĐIỆN THOẠI"),
            (HdrCustTier, "Tier", "HẠNG"),
            (HdrCustPoints, "Points", "ĐIỂM HIỆN TẠI"),
            (HdrCustSpent, "Spent", "TỔNG CHI TIÊU")
        ];
        foreach (var (h, c, label) in headers)
        {
            var active = c == _sortColumn;
            h.Text = active ? $"{label} {(_sortAscending ? "▲" : "▼")}" : label;
            h.Foreground = Brush.Parse(active ? "#1F1D1B" : "#9A9288");
        }
        RenderCustomersList();
    }

    private void OnTierAllClick(object? sender, RoutedEventArgs e) => SetTierFilter("Tất cả");
    private void OnTierDiamondClick(object? sender, RoutedEventArgs e) => SetTierFilter("Kim Cương");
    private void OnTierGoldClick(object? sender, RoutedEventArgs e) => SetTierFilter("Hạng Vàng");
    private void OnTierSilverClick(object? sender, RoutedEventArgs e) => SetTierFilter("Hạng Bạc");
    private void OnTierMemberClick(object? sender, RoutedEventArgs e) => SetTierFilter("Thành viên");

    private void SetTierFilter(string tier)
    {
        _tierFilter = tier;
        UpdateTierPillStyles();
        RenderCustomersList();
    }

    private void ShowLoyaltyStatus(bool success, string message)
    {
        LoyaltyStatusBanner.IsVisible = false;
        NotifyToast?.Invoke(success, message);
    }
}
