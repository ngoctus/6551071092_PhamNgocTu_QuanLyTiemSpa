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

public partial class AppointmentsView : UserControl
{
    private sealed record CustomerOption(Customer Customer)
    {
        public override string ToString() => $"{Customer.FullName} · {Customer.Phone} ({Customer.Points} đ)";
    }

    private sealed record ServiceOption(ServiceItem Service)
    {
        public override string ToString() => $"{Service.Name} ({Service.FormattedPrice})";
    }

    private sealed record StaffOption(StaffMember Staff)
    {
        public override string ToString() => $"{Staff.FullName} — {Staff.Specialty}";
    }

    private sealed record DraftLine(ServiceItem Service, StaffMember Staff);

    private sealed record VoucherOption(CustomerVoucher? Voucher, string Label)
    {
        public override string ToString() => Label;
    }

    private readonly SpaRepository _repo = new();
    private List<Appointment> _allAppointments = [];
    private Appointment? _selectedAppointment;
    private string _statusFilter = "Tất cả";
    private string _searchKeyword = string.Empty;
    private string _sortColumn = string.Empty;
    private bool _sortAscending = true;
    private bool _suppressRewardEvent;
    private bool _isWalkInGuest;
    private bool _confirmCancelArmed;
    private DispatcherTimer? _confirmCancelTimer;
    private readonly List<DraftLine> _draftItems = [];

    public event Action? DataChanged;
    public event Action<bool, string>? NotifyToast;

    public AppointmentsView()
    {
        InitializeComponent();
        RefreshData();
    }

    public void RefreshData(int? selectAppointmentId = null)
    {
        _allAppointments = _repo.GetAppointments();

        if (AppSession.IsTechnician)
        {
            var myStaffId = AppSession.CurrentUser?.StaffId;
            _allAppointments = myStaffId.HasValue
                ? _allAppointments.Where(a => a.Details.Any(d => d.StaffId == myStaffId.Value)).ToList()
                : [];
        }

        if (selectAppointmentId.HasValue)
        {
            _selectedAppointment = _allAppointments.FirstOrDefault(a => a.Id == selectAppointmentId.Value);
        }
        else if (_selectedAppointment != null)
        {
            _selectedAppointment = _allAppointments.FirstOrDefault(a => a.Id == _selectedAppointment.Id);
        }

        _selectedAppointment ??= _allAppointments.FirstOrDefault(a => !a.IsPaid && a.Status != "Đã hủy") ?? _allAppointments.FirstOrDefault();

        UpdateKpisAndFilterCounts();
        RenderAppointmentsList();
        RenderSelectedCheckout();
    }

    public void ApplySearch(string? keyword)
    {
        _searchKeyword = keyword?.Trim() ?? string.Empty;
        RenderAppointmentsList();
    }

    public void OpenCreateMode()
    {
        LoadCreateDropdowns();
        _draftItems.Clear();
        RenderDraftItems();
        CreateStatusBanner.IsVisible = false;
        CheckoutPanel.IsVisible = false;
        CreateAppointmentPanel.IsVisible = true;
    }

    private void UpdateKpisAndFilterCounts()
    {
        var activeAppts = _allAppointments.Where(a => a.Status != "Đã hủy").ToList();
        var total = activeAppts.Count;
        var pending = activeAppts.Count(a => a.Status == "Chờ phục vụ");
        var inProgress = activeAppts.Count(a => a.Status == "Đang làm");
        var done = activeAppts.Count(a => a.Status == "Hoàn thành");
        var cancelled = _allAppointments.Count(a => a.Status == "Đã hủy");
        var paidAppts = activeAppts.Where(a => a.IsPaid).ToList();
        var revenue = paidAppts.Sum(a => a.TotalAmount);
        var paidCommission = paidAppts.Sum(a => a.TotalCommission);
        var totalCommission = activeAppts.Sum(a => a.TotalCommission);

        TxtKpiTotal.Text = $"{total} lượt";
        TxtKpiTotalSub.Text = cancelled > 0
            ? $"{pending} chờ · {done} xong · {cancelled} hủy"
            : $"{pending} chờ · {done} hoàn thành";
        TxtKpiInProgress.Text = $"{inProgress} khách";
        TxtKpiInProgressSub.Text = $"{done} lượt đã xong trong ngày";

        if (AppSession.IsTechnician)
        {
            var myStaffId = AppSession.CurrentUser?.StaffId;
            var myCommission = paidAppts
                .SelectMany(a => a.Details)
                .Where(d => d.StaffId == myStaffId)
                .Sum(d => d.CommissionAmount);
            TxtKpiRevenueLabel.Text = "HOA HỒNG CỦA TÔI";
            TxtKpiRevenue.Text = FormatMoney(myCommission);
            TxtKpiRevenueSub.Text = $"Từ {paidAppts.Count} lịch đã thanh toán";

            TxtKpiCard4Label.Text = "TIẾN ĐỘ PHỤC VỤ";
            TxtKpiCard4Value.Text = $"{done} / {total} lượt";
            TxtKpiCard4Sub.Text = $"{pending + inProgress} lịch chưa xong";
        }
        else if (AppSession.IsAdmin)
        {
            var memberCount = activeAppts.Count(a => a.IsMember);
            var walkInCount = total - memberCount;
            TxtKpiRevenueLabel.Text = "HỘI VIÊN / VÃNG LAI";
            TxtKpiRevenue.Text = $"{memberCount} / {walkInCount}";
            TxtKpiRevenueSub.Text = "Ẩn doanh thu theo phân quyền IT";

            TxtKpiCard4Label.Text = "HÓA ĐƠN ĐÃ THU";
            TxtKpiCard4Value.Text = $"{paidAppts.Count} / {total} đơn";
            TxtKpiCard4Sub.Text = $"{total - paidAppts.Count} đơn chờ thanh toán";
        }
        else
        {
            TxtKpiRevenueLabel.Text = "DOANH THU ĐÃ THU";
            TxtKpiRevenue.Text = FormatMoney(revenue);
            TxtKpiRevenueSub.Text = $"Từ {paidAppts.Count} hóa đơn đã thanh toán";

            if (AppSession.IsManager)
            {
                TxtKpiCard4Label.Text = "HOA HỒNG ĐÃ CHỐT";
                TxtKpiCard4Value.Text = FormatMoney(paidCommission);
                TxtKpiCard4Sub.Text = $"Dự kiến cả ngày: {FormatMoney(totalCommission)}";
            }
            else
            {
                TxtKpiCard4Label.Text = "HÓA ĐƠN ĐÃ THU";
                TxtKpiCard4Value.Text = $"{paidAppts.Count} / {total} đơn";
                TxtKpiCard4Sub.Text = $"{total - paidAppts.Count} đơn chờ thanh toán";
            }
        }

        BtnFilterAll.Content = $"Tất cả ({_allAppointments.Count})";
        BtnFilterPending.Content = $"Chờ ({pending})";
        BtnFilterInProgress.Content = $"Đang làm ({inProgress})";
        BtnFilterDone.Content = $"Xong ({done})";
        BtnFilterCancelled.Content = $"Hủy ({cancelled})";

        UpdateFilterPillStyles();
    }

    private void UpdateFilterPillStyles()
    {
        (Button btn, string tag)[] pills =
        [
            (BtnFilterAll, "Tất cả"),
            (BtnFilterPending, "Chờ phục vụ"),
            (BtnFilterInProgress, "Đang làm"),
            (BtnFilterDone, "Hoàn thành"),
            (BtnFilterCancelled, "Đã hủy")
        ];

        foreach (var (btn, tag) in pills)
        {
            var active = tag == _statusFilter;
            btn.Background = Brush.Parse(active ? "#1F1D1B" : "#F7F3EC");
            btn.Foreground = Brush.Parse(active ? "#FAF7F2" : "#6B655E");
            btn.BorderBrush = Brush.Parse(active ? "#1F1D1B" : "#E6DFD5");
            btn.BorderThickness = new Thickness(1);
            btn.FontWeight = active ? FontWeight.SemiBold : FontWeight.Normal;
        }
    }

    private void RenderAppointmentsList()
    {
        AppointmentsListPanel.Children.Clear();

        IEnumerable<Appointment> query = _allAppointments;
        if (_statusFilter != "Tất cả")
        {
            query = query.Where(a => a.Status == _statusFilter);
        }

        if (!string.IsNullOrWhiteSpace(_searchKeyword))
        {
            query = query.Where(a =>
                a.Code.Contains(_searchKeyword, StringComparison.OrdinalIgnoreCase) ||
                a.CustomerName.Contains(_searchKeyword, StringComparison.OrdinalIgnoreCase) ||
                a.CustomerPhone.Contains(_searchKeyword, StringComparison.OrdinalIgnoreCase) ||
                a.ServicesSummary.Contains(_searchKeyword, StringComparison.OrdinalIgnoreCase) ||
                a.StaffSummary.Contains(_searchKeyword, StringComparison.OrdinalIgnoreCase));
        }

        query = (_sortColumn, _sortAscending) switch
        {
            ("Time", true) => query.OrderBy(a => a.ScheduledAt).ThenBy(a => a.Id),
            ("Time", false) => query.OrderByDescending(a => a.ScheduledAt).ThenByDescending(a => a.Id),
            ("Customer", true) => query.OrderBy(a => a.CustomerName),
            ("Customer", false) => query.OrderByDescending(a => a.CustomerName),
            ("Service", true) => query.OrderBy(a => a.ServicesSummary),
            ("Service", false) => query.OrderByDescending(a => a.ServicesSummary),
            ("Staff", true) => query.OrderBy(a => a.StaffSummary),
            ("Staff", false) => query.OrderByDescending(a => a.StaffSummary),
            ("Status", true) => query.OrderBy(a => a.Status),
            ("Status", false) => query.OrderByDescending(a => a.Status),
            ("Total", true) => query.OrderBy(a => a.TotalAmount),
            ("Total", false) => query.OrderByDescending(a => a.TotalAmount),
            _ => query.OrderBy(a => a.ScheduledAt)
        };

        var list = query.ToList();
        if (list.Count == 0)
        {
            AppointmentsListPanel.Children.Add(new Border
            {
                Padding = new Thickness(16),
                Child = new TextBlock
                {
                    Text = "Không có lịch hẹn nào khớp bộ lọc hiện tại.",
                    FontSize = 12,
                    Foreground = Brush.Parse("#9A9288"),
                    HorizontalAlignment = HorizontalAlignment.Center
                }
            });
            return;
        }

        foreach (var appt in list)
        {
            var isSelected = _selectedAppointment?.Id == appt.Id;
            var row = new Border
            {
                Background = isSelected ? Brush.Parse("#F4ECE0") : Brushes.Transparent,
                BorderBrush = isSelected ? Brush.Parse("#B08D57") : Brush.Parse("#E6DFD5"),
                BorderThickness = isSelected ? new Thickness(3, 1, 1, 1) : new Thickness(0, 0, 0, 1),
                CornerRadius = isSelected ? new CornerRadius(10) : new CornerRadius(0),
                Padding = isSelected ? new Thickness(10, 12) : new Thickness(12, 12),
                Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand)
            };

            var grid = new Grid { ColumnDefinitions = ColumnDefinitions.Parse("64,1.2*,1.5*,1.1*,96,74") };

            var txtTime = new TextBlock
            {
                Text = appt.TimeDisplay,
                FontSize = 12,
                FontWeight = isSelected ? FontWeight.Bold : FontWeight.SemiBold,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(txtTime, 0);

            var txtCust = new TextBlock
            {
                Text = appt.CustomerName,
                FontSize = 12,
                FontWeight = isSelected ? FontWeight.Bold : FontWeight.Normal,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            Grid.SetColumn(txtCust, 1);

            var txtSvc = new TextBlock
            {
                Text = appt.ServicesSummary,
                FontSize = 12,
                Foreground = Brush.Parse(isSelected ? "#1F1D1B" : "#6B655E"),
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            Grid.SetColumn(txtSvc, 2);

            var txtStaff = new TextBlock
            {
                Text = appt.StaffSummary,
                FontSize = 12,
                Foreground = Brush.Parse(isSelected ? "#1F1D1B" : "#6B655E"),
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            Grid.SetColumn(txtStaff, 3);

            var (stBg, stFg) = appt.Status switch
            {
                "Hoàn thành" => ("#EAF4EC", "#2E6F40"),
                "Đang làm" => ("#FDF3E3", "#9A6B2F"),
                "Đã hủy" => ("#FBECEB", "#B9382C"),
                _ => ("#F5EBD9", "#8C6239")
            };
            var statusBadge = new Border
            {
                Background = Brush.Parse(stBg),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(8, 4),
                HorizontalAlignment = HorizontalAlignment.Left,
                Child = new TextBlock
                {
                    Text = appt.Status,
                    FontSize = 10,
                    FontWeight = FontWeight.SemiBold,
                    Foreground = Brush.Parse(stFg)
                }
            };
            Grid.SetColumn(statusBadge, 4);

            var priceStack = new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                Children =
                {
                    new TextBlock
                    {
                        Text = appt.FormattedTotal,
                        FontSize = 12,
                        FontWeight = isSelected ? FontWeight.Bold : FontWeight.SemiBold,
                        HorizontalAlignment = HorizontalAlignment.Right
                    },
                    new TextBlock
                    {
                        Text = appt.Status == "Đã hủy" ? "Đã hủy" : (appt.IsPaid ? "Đã thu" : "Chưa thu"),
                        FontSize = 10,
                        FontWeight = appt.IsPaid || appt.Status == "Đã hủy" ? FontWeight.SemiBold : FontWeight.Normal,
                        Foreground = Brush.Parse(appt.Status == "Đã hủy" ? "#B9382C" : (appt.IsPaid ? "#2E6F40" : "#9A9288")),
                        HorizontalAlignment = HorizontalAlignment.Right
                    }
                }
            };
            Grid.SetColumn(priceStack, 5);

            grid.Children.Add(txtTime);
            grid.Children.Add(txtCust);
            grid.Children.Add(txtSvc);
            grid.Children.Add(txtStaff);
            grid.Children.Add(statusBadge);
            grid.Children.Add(priceStack);
            row.Child = grid;

            row.PointerPressed += (_, _) =>
            {
                _selectedAppointment = appt;
                CheckoutStatusBanner.IsVisible = false;
                CheckoutPanel.IsVisible = true;
                CreateAppointmentPanel.IsVisible = false;
                RenderAppointmentsList();
                RenderSelectedCheckout();
            };

            AppointmentsListPanel.Children.Add(row);
        }
    }

    private void RenderSelectedCheckout()
    {
        var appt = _selectedAppointment;
        if (appt == null)
        {
            TxtApptCode.Text = "—";
            TxtCustomerName.Text = "Chưa có lịch hẹn";
            TxtCustomerPhone.Text = "Hãy tạo lịch hẹn mới";
            SelectedServicesPanel.Children.Clear();
            BtnCheckout.IsEnabled = false;
            BtnNextStatus.IsEnabled = false;
            BtnCompleteAppointment.IsEnabled = false;
            BtnCancelAppointment.IsVisible = false;
            return;
        }

        var isCancelled = appt.Status == "Đã hủy";
        var isCompleted = appt.Status == "Hoàn thành";
        var canCheckout = AppSession.IsManager || AppSession.IsReceptionist;
        var myStaffId = AppSession.CurrentUser?.StaffId;

        TxtApptCode.Text = appt.Code;
        TxtCustomerName.Text = appt.CustomerName;
        TxtCustomerPhone.Text = appt.IsMember
            ? $"SĐT: {appt.CustomerPhone}"
            : (appt.CustomerPhone == "Không để lại SĐT" ? "Khách ghé trực tiếp · Không để lại SĐT" : $"SĐT: {appt.CustomerPhone}");
        TxtCustomerBadge.Text = appt.IsMember
            ? $"{appt.CustomerTier} · {appt.CustomerPoints:N0} đ".Replace(',', '.')
            : "Khách vãng lai";

        SelectedServicesPanel.Children.Clear();
        foreach (var d in appt.Details)
        {
            var showLineCommission = AppSession.IsManager || (AppSession.IsTechnician && d.StaffId == myStaffId);
            var svcCard = new Border
            {
                Background = Brushes.White,
                BorderBrush = Brush.Parse("#E6DFD5"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(12)
            };

            var stack = new StackPanel { Spacing = 4 };
            var top = new Grid { ColumnDefinitions = ColumnDefinitions.Parse("*,Auto") };
            var nameTxt = new TextBlock { Text = d.ServiceName, FontSize = 13, FontWeight = FontWeight.SemiBold };
            var priceTxt = new TextBlock { Text = d.FormattedPrice, FontSize = 13, FontWeight = FontWeight.SemiBold };
            Grid.SetColumn(priceTxt, 1);
            top.Children.Add(nameTxt);
            top.Children.Add(priceTxt);

            var subText = showLineCommission
                ? $"KTV: {d.StaffName} · Hoa hồng {d.CommissionPercent:0.##}% ({d.FormattedCommission})"
                : $"KTV thực hiện: {d.StaffName}";
            stack.Children.Add(top);
            stack.Children.Add(new TextBlock { Text = subText, FontSize = 11, Foreground = Brush.Parse("#8C6D46") });
            svcCard.Child = stack;

            SelectedServicesPanel.Children.Add(svcCard);
        }

        RowCommissionSummary.IsVisible = AppSession.IsManager || AppSession.IsTechnician;
        TxtCommissionSummary.Text = AppSession.IsTechnician
            ? FormatMoney(appt.Details.Where(d => d.StaffId == myStaffId).Sum(d => d.CommissionAmount))
            : FormatMoney(appt.TotalCommission);

        _suppressRewardEvent = true;
        var canRedeem = canCheckout && !isCancelled && appt.IsMember && !appt.IsPaid && appt.CustomerPoints >= SpaRepository.RedeemPointsRequired;
        ChkUseRewardPoints.IsEnabled = canRedeem;
        ChkUseRewardPoints.IsChecked = appt.IsMember && (appt.IsPaid ? appt.UseRewardPoints : (appt.UseRewardPoints && canRedeem));

        VoucherPickerBox.IsVisible = true;
        if (canCheckout && !isCancelled && appt.IsMember && !appt.IsPaid && appt.CustomerId.HasValue)
        {
            var unusedVouchers = _repo.GetCustomerVouchers(appt.CustomerId.Value, onlyUnused: true);
            if (unusedVouchers.Count > 0)
            {
                var options = new List<VoucherOption> { new(null, $"— Chọn voucher (có {unusedVouchers.Count} voucher) —") };
                options.AddRange(unusedVouchers.Select(v => new VoucherOption(v, $"{v.Title} (-{v.FormattedDiscount})")));
                CmbAvailableVoucher.ItemsSource = options;
                CmbAvailableVoucher.SelectedIndex = 0;
                CmbAvailableVoucher.IsEnabled = true;
            }
            else
            {
                CmbAvailableVoucher.ItemsSource = new List<VoucherOption> { new(null, "Chọn voucher (chưa có voucher khả dụng)") };
                CmbAvailableVoucher.SelectedIndex = 0;
                CmbAvailableVoucher.IsEnabled = false;
            }
        }
        else if (!appt.IsMember)
        {
            CmbAvailableVoucher.ItemsSource = new List<VoucherOption> { new(null, "Chọn voucher (khách vãng lai không áp dụng)") };
            CmbAvailableVoucher.SelectedIndex = 0;
            CmbAvailableVoucher.IsEnabled = false;
        }
        else if (isCancelled)
        {
            CmbAvailableVoucher.ItemsSource = new List<VoucherOption> { new(null, "Chọn voucher (lịch hẹn đã hủy)") };
            CmbAvailableVoucher.SelectedIndex = 0;
            CmbAvailableVoucher.IsEnabled = false;
        }
        else if (!canCheckout)
        {
            CmbAvailableVoucher.ItemsSource = new List<VoucherOption> { new(null, "Chỉ Lễ tân / Quản lý thao tác thanh toán") };
            CmbAvailableVoucher.SelectedIndex = 0;
            CmbAvailableVoucher.IsEnabled = false;
        }
        else
        {
            CmbAvailableVoucher.ItemsSource = new List<VoucherOption> { new(null, "Chọn voucher (hóa đơn đã thanh toán)") };
            CmbAvailableVoucher.SelectedIndex = 0;
            CmbAvailableVoucher.IsEnabled = false;
        }
        _suppressRewardEvent = false;

        UpdateCheckoutTotalsPreview();

        BtnCheckout.IsVisible = canCheckout;
        if (appt.IsPaid)
        {
            BtnCheckout.IsEnabled = false;
            BtnCheckout.Content = "✓ Đã thanh toán";
            BtnCheckout.Background = Brush.Parse("#EAF4EC");
            BtnCheckout.Foreground = Brush.Parse("#2E6F40");
        }
        else if (isCancelled)
        {
            BtnCheckout.IsEnabled = false;
            BtnCheckout.Content = "Đã hủy lịch";
            BtnCheckout.Background = Brush.Parse("#FBECEB");
            BtnCheckout.Foreground = Brush.Parse("#B9382C");
        }
        else
        {
            BtnCheckout.IsEnabled = canCheckout;
            BtnCheckout.Content = appt.Status == "Chờ phục vụ" ? "Thanh toán trước" : "Thanh toán";
            BtnCheckout.Background = Brush.Parse("#F3EDE4");
            BtnCheckout.Foreground = Brush.Parse("#1F1D1B");
        }

        BtnNextStatus.IsVisible = !AppSession.IsAdmin;
        BtnNextStatus.IsEnabled = !AppSession.IsAdmin && !isCompleted && !isCancelled;
        BtnNextStatus.Content = isCancelled
            ? "Đã hủy"
            : (isCompleted
                ? "Đã xong"
                : (appt.Status == "Chờ phục vụ" ? "Bắt đầu làm" : "Quay lại chờ"));

        BtnCompleteAppointment.IsVisible = canCheckout;
        BtnCompleteAppointment.IsEnabled = canCheckout && !isCompleted && !isCancelled;
        BtnCompleteAppointment.Content = isCancelled ? "Lịch hẹn đã hủy" : (isCompleted ? "✓ Đã hoàn thành" : "Hoàn thành dịch vụ");

        BtnCancelAppointment.IsVisible = AppSession.IsManager && !appt.IsPaid && !isCompleted && !isCancelled;
        ResetCancelConfirm();
    }

    private void ResetCancelConfirm()
    {
        _confirmCancelArmed = false;
        _confirmCancelTimer?.Stop();
        BtnCancelAppointment.Content = "Hủy lịch hẹn";
        BtnCancelAppointment.Background = Brush.Parse("#FBECEB");
        BtnCancelAppointment.Foreground = Brush.Parse("#B9382C");
    }

    private void UpdateCheckoutTotalsPreview()
    {
        var appt = _selectedAppointment;
        if (appt == null) return;

        var subtotal = appt.SubtotalAmount;
        var usePoints = ChkUseRewardPoints.IsChecked == true;

        decimal discount;
        int usedPoints;
        if (appt.IsPaid)
        {
            discount = appt.DiscountAmount;
            usedPoints = appt.UsedPoints;
        }
        else
        {
            var selectedVoucher = (CmbAvailableVoucher.SelectedItem as VoucherOption)?.Voucher;
            var voucherDiscount = selectedVoucher?.DiscountAmount ?? 0m;
            usedPoints = usePoints && appt.CustomerPoints >= SpaRepository.RedeemPointsRequired
                ? SpaRepository.RedeemPointsRequired
                : 0;
            var pointsDiscount = usedPoints > 0 ? SpaRepository.RedeemDiscountAmount : 0m;
            discount = Math.Min(voucherDiscount + pointsDiscount, subtotal);
        }

        var finalTotal = Math.Max(0m, subtotal - discount);
        var earnedPoints = appt.IsMember ? (int)(finalTotal / SpaRepository.EarnPointPerAmount) : 0;
        var projectedBalance = appt.IsPaid
            ? appt.CustomerPoints
            : appt.CustomerPoints - usedPoints + earnedPoints;

        TxtDiscountPreview.Text = discount > 0 ? $"-{FormatMoney(discount)}" : "0 ₫";
        TxtDiscountSummary.Text = discount > 0 ? $"-{FormatMoney(discount)}" : "0 ₫";
        TxtSubtotalLabel.Text = $"Tạm tính ({appt.Details.Count} dịch vụ)";
        TxtSubtotalAmount.Text = FormatMoney(subtotal);
        TxtFinalTotal.Text = FormatMoney(finalTotal);

        if (!appt.IsMember)
        {
            TxtPointsPreview.Text = "Khách vãng lai — không áp dụng tích & đổi điểm thưởng.";
        }
        else if (appt.IsPaid)
        {
            TxtPointsPreview.Text = $"Hóa đơn đã thanh toán · Điểm hiện tại của khách: {appt.CustomerPoints:N0} điểm".Replace(',', '.');
        }
        else if (appt.CustomerPoints < SpaRepository.RedeemPointsRequired)
        {
            TxtPointsPreview.Text = $"Có {appt.CustomerPoints} điểm (cần 500 để đổi trực tiếp). Điểm mới tính trên tiền sau giảm: +{earnedPoints} điểm.";
        }
        else
        {
            TxtPointsPreview.Text = $"Tối đa 1 ưu đãi/hóa đơn · Điểm mới tính trên tiền sau giảm: +{earnedPoints} điểm (còn {projectedBalance:N0} điểm)".Replace(',', '.');
        }
    }

    private void OnUseRewardPointsChanged(object? sender, RoutedEventArgs e)
    {
        if (_suppressRewardEvent) return;
        if (ChkUseRewardPoints.IsChecked == true && CmbAvailableVoucher.SelectedIndex > 0)
        {
            _suppressRewardEvent = true;
            CmbAvailableVoucher.SelectedIndex = 0;
            _suppressRewardEvent = false;
        }
        UpdateCheckoutTotalsPreview();
    }

    private void OnVoucherSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_suppressRewardEvent) return;
        if (CmbAvailableVoucher.SelectedIndex > 0 && ChkUseRewardPoints.IsChecked == true)
        {
            _suppressRewardEvent = true;
            ChkUseRewardPoints.IsChecked = false;
            _suppressRewardEvent = false;
        }
        UpdateCheckoutTotalsPreview();
    }

    private void OnAdvanceStatusClick(object? sender, RoutedEventArgs e)
    {
        if (_selectedAppointment == null || _selectedAppointment.Status is "Hoàn thành" or "Đã hủy") return;

        var nextStatus = _selectedAppointment.Status == "Chờ phục vụ" ? "Đang làm" : "Chờ phục vụ";
        var (success, message) = _repo.UpdateAppointmentStatus(_selectedAppointment.Id, nextStatus, AppSession.CurrentUser);
        ShowCheckoutStatus(success, message);
        if (success)
        {
            RefreshData(_selectedAppointment.Id);
            DataChanged?.Invoke();
        }
    }

    private void OnCompleteAppointmentClick(object? sender, RoutedEventArgs e)
    {
        if (_selectedAppointment == null || _selectedAppointment.Status is "Hoàn thành" or "Đã hủy") return;

        var (success, message) = _repo.UpdateAppointmentStatus(_selectedAppointment.Id, "Hoàn thành", AppSession.CurrentUser);
        ShowCheckoutStatus(success, message);
        if (success)
        {
            RefreshData(_selectedAppointment.Id);
            DataChanged?.Invoke();
        }
    }

    private void OnCancelAppointmentClick(object? sender, RoutedEventArgs e)
    {
        if (_selectedAppointment == null) return;

        if (!_confirmCancelArmed)
        {
            _confirmCancelArmed = true;
            BtnCancelAppointment.Content = "Bấm lần nữa để xác nhận hủy";
            BtnCancelAppointment.Background = Brush.Parse("#B9382C");
            BtnCancelAppointment.Foreground = Brush.Parse("#FAF7F2");
            _confirmCancelTimer?.Stop();
            _confirmCancelTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
            _confirmCancelTimer.Tick += (_, _) => ResetCancelConfirm();
            _confirmCancelTimer.Start();
            return;
        }

        ResetCancelConfirm();
        var (success, message) = _repo.CancelAppointment(_selectedAppointment.Id, AppSession.CurrentUser);
        ShowCheckoutStatus(success, message);
        if (success)
        {
            RefreshData(_selectedAppointment.Id);
            DataChanged?.Invoke();
        }
    }

    private void OnCheckoutClick(object? sender, RoutedEventArgs e)
    {
        if (_selectedAppointment == null) return;

        var usePoints = ChkUseRewardPoints.IsChecked == true;
        var voucherId = (CmbAvailableVoucher.SelectedItem as VoucherOption)?.Voucher?.Id;
        var (success, message) = _repo.CheckoutAppointment(_selectedAppointment.Id, usePoints, voucherId, AppSession.CurrentUser);
        ShowCheckoutStatus(success, message);

        if (success)
        {
            RefreshData(_selectedAppointment.Id);
            DataChanged?.Invoke();
        }
    }

    // =========================================================================
    // CREATE APPOINTMENT FLOW
    // =========================================================================

    private void LoadCreateDropdowns()
    {
        var customers = _repo.GetCustomers();
        CmbNewCustomer.ItemsSource = customers.Select(c => new CustomerOption(c)).ToList();
        if (customers.Count > 0) CmbNewCustomer.SelectedIndex = 0;

        TxtWalkInName.Text = string.Empty;
        TxtWalkInPhone.Text = string.Empty;
        ChkStartImmediately.IsChecked = false;
        SetGuestType(isWalkIn: false);

        var times = new List<string>();
        for (var h = 8; h <= 19; h++)
        {
            times.Add($"{h:00}:00");
            times.Add($"{h:00}:30");
        }
        CmbNewTime.ItemsSource = times;
        CmbNewTime.SelectedItem = "14:00";

        var services = _repo.GetServices();
        CmbNewService.ItemsSource = services.Select(s => new ServiceOption(s)).ToList();
        if (services.Count > 0) CmbNewService.SelectedIndex = 0;

        var staff = _repo.GetStaff().Where(st => !string.Equals(st.Status, "Nghỉ phép", StringComparison.OrdinalIgnoreCase)).ToList();
        CmbNewStaff.ItemsSource = staff.Select(st => new StaffOption(st)).ToList();
        if (staff.Count > 0) CmbNewStaff.SelectedIndex = 0;
        else ShowCreateStatus(false, "Hiện không có KTV đang làm việc (tất cả đang nghỉ phép).");
    }

    private void OnSelectMemberModeClick(object? sender, RoutedEventArgs e) => SetGuestType(isWalkIn: false);

    private void OnSelectWalkInModeClick(object? sender, RoutedEventArgs e) => SetGuestType(isWalkIn: true);

    private void SetGuestType(bool isWalkIn)
    {
        _isWalkInGuest = isWalkIn;
        CmbNewCustomer.IsVisible = !isWalkIn;
        WalkInInputsPanel.IsVisible = isWalkIn;

        BtnGuestMember.Background = Brush.Parse(!isWalkIn ? "#1F1D1B" : "#F7F3EC");
        BtnGuestMember.Foreground = Brush.Parse(!isWalkIn ? "#FAF7F2" : "#6B655E");
        BtnGuestMember.BorderBrush = Brush.Parse(!isWalkIn ? "#1F1D1B" : "#E6DFD5");
        BtnGuestMember.BorderThickness = new Thickness(1);

        BtnGuestWalkIn.Background = Brush.Parse(isWalkIn ? "#1F1D1B" : "#F7F3EC");
        BtnGuestWalkIn.Foreground = Brush.Parse(isWalkIn ? "#FAF7F2" : "#6B655E");
        BtnGuestWalkIn.BorderBrush = Brush.Parse(isWalkIn ? "#1F1D1B" : "#E6DFD5");
        BtnGuestWalkIn.BorderThickness = new Thickness(1);
    }

    private void OnUseCurrentTimeClick(object? sender, RoutedEventArgs e)
    {
        var nowStr = DateTime.Now.ToString("HH:mm");
        var items = (CmbNewTime.ItemsSource as List<string>)?.ToList() ?? [];
        if (!items.Contains(nowStr))
        {
            items.Insert(0, nowStr);
            CmbNewTime.ItemsSource = items;
        }
        CmbNewTime.SelectedItem = nowStr;
        ChkStartImmediately.IsChecked = true;
    }

    private void OnAddDraftItemClick(object? sender, RoutedEventArgs e)
    {
        if (CmbNewService.SelectedItem is not ServiceOption svcOpt || CmbNewStaff.SelectedItem is not StaffOption stOpt)
            return;

        _draftItems.Add(new DraftLine(svcOpt.Service, stOpt.Staff));
        CreateStatusBanner.IsVisible = false;
        RenderDraftItems();
    }

    private void RenderDraftItems()
    {
        DraftItemsPanel.Children.Clear();
        if (_draftItems.Count == 0)
        {
            DraftItemsPanel.Children.Add(new TextBlock
            {
                Text = "Chưa có dịch vụ nào. Hãy chọn dịch vụ & KTV ở trên rồi bấm Thêm.",
                FontSize = 11,
                Foreground = Brush.Parse("#9A9288")
            });
            TxtDraftSubtotal.Text = "0 ₫";
            return;
        }

        foreach (var line in _draftItems.ToList())
        {
            var card = new Border
            {
                Background = Brushes.White,
                BorderBrush = Brush.Parse("#E6DFD5"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(10, 8)
            };

            var grid = new Grid { ColumnDefinitions = ColumnDefinitions.Parse("*,Auto,Auto"), ColumnSpacing = 8 };
            var info = new StackPanel
            {
                Children =
                {
                    new TextBlock { Text = line.Service.Name, FontSize = 12, FontWeight = FontWeight.SemiBold },
                    new TextBlock { Text = $"KTV: {line.Staff.FullName}", FontSize = 11, Foreground = Brush.Parse("#6B655E") }
                }
            };
            var price = new TextBlock
            {
                Text = line.Service.FormattedPrice,
                FontSize = 12,
                FontWeight = FontWeight.SemiBold,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(price, 1);

            var removeBtn = new Button
            {
                Content = "✕",
                Background = Brush.Parse("#FBECEB"),
                Foreground = Brush.Parse("#B9382C"),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(8, 4),
                FontSize = 11
            };
            Grid.SetColumn(removeBtn, 2);
            removeBtn.Click += (_, _) =>
            {
                _draftItems.Remove(line);
                RenderDraftItems();
            };

            grid.Children.Add(info);
            grid.Children.Add(price);
            grid.Children.Add(removeBtn);
            card.Child = grid;
            DraftItemsPanel.Children.Add(card);
        }

        TxtDraftSubtotal.Text = FormatMoney(_draftItems.Sum(x => x.Service.Price));
    }

    private void OnCancelCreateClick(object? sender, RoutedEventArgs e)
    {
        CreateAppointmentPanel.IsVisible = false;
        CheckoutPanel.IsVisible = true;
    }

    private void OnSaveAppointmentClick(object? sender, RoutedEventArgs e)
    {
        int? customerId = null;
        string? walkInName = null;
        string? walkInPhone = null;

        if (!_isWalkInGuest)
        {
            if (CmbNewCustomer.SelectedItem is not CustomerOption custOpt)
            {
                ShowCreateStatus(false, "Vui lòng chọn hội viên hoặc chuyển sang Khách vãng lai.");
                return;
            }
            customerId = custOpt.Customer.Id;
        }
        else
        {
            walkInName = TxtWalkInName.Text?.Trim();
            walkInPhone = TxtWalkInPhone.Text?.Trim();
        }

        if (_draftItems.Count == 0)
        {
            ShowCreateStatus(false, "Vui lòng thêm ít nhất 1 dịch vụ vào lịch hẹn.");
            return;
        }

        var timeStr = CmbNewTime.SelectedItem as string ?? DateTime.Now.ToString("HH:mm");
        var parts = timeStr.Split(':');
        var scheduled = DateTime.Today.AddHours(int.Parse(parts[0])).AddMinutes(int.Parse(parts[1]));
        var initialStatus = ChkStartImmediately.IsChecked == true ? "Đang làm" : "Chờ phục vụ";

        var items = _draftItems.Select(x => (x.Service.Id, x.Staff.Id)).ToList();
        var (success, message, newId) = _repo.CreateAppointment(
            customerId,
            walkInName,
            walkInPhone,
            scheduled,
            initialStatus,
            items,
            AppSession.CurrentUser?.Id,
            AppSession.CurrentUser);

        if (!success)
        {
            ShowCreateStatus(false, message);
            return;
        }

        CreateAppointmentPanel.IsVisible = false;
        CheckoutPanel.IsVisible = true;
        RefreshData(newId);
        ShowCheckoutStatus(true, message);
        DataChanged?.Invoke();
    }

    private void OnSortColumnPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not TextBlock hdr || hdr.Tag is not string col) return;

        if (_sortColumn == col)
        {
            _sortAscending = !_sortAscending;
        }
        else
        {
            _sortColumn = col;
            _sortAscending = true;
        }

        UpdateSortHeaders();
        RenderAppointmentsList();
    }

    private void UpdateSortHeaders()
    {
        (TextBlock hdr, string col, string label)[] headers =
        [
            (HdrSortTime, "Time", "GIỜ"),
            (HdrSortCustomer, "Customer", "KHÁCH HÀNG"),
            (HdrSortService, "Service", "DỊCH VỤ"),
            (HdrSortStaff, "Staff", "NHÂN VIÊN"),
            (HdrSortStatus, "Status", "TRẠNG THÁI"),
            (HdrSortTotal, "Total", "TIỀN")
        ];

        foreach (var (hdr, col, label) in headers)
        {
            var active = col == _sortColumn;
            hdr.Text = active ? $"{label} {(_sortAscending ? "▲" : "▼")}" : label;
            hdr.Foreground = Brush.Parse(active ? "#1F1D1B" : "#9A9288");
        }
    }

    private void OnFilterAllClick(object? sender, RoutedEventArgs e) => SetFilter("Tất cả");
    private void OnFilterPendingClick(object? sender, RoutedEventArgs e) => SetFilter("Chờ phục vụ");
    private void OnFilterInProgressClick(object? sender, RoutedEventArgs e) => SetFilter("Đang làm");
    private void OnFilterDoneClick(object? sender, RoutedEventArgs e) => SetFilter("Hoàn thành");
    private void OnFilterCancelledClick(object? sender, RoutedEventArgs e) => SetFilter("Đã hủy");

    private void SetFilter(string filter)
    {
        _statusFilter = filter;
        UpdateFilterPillStyles();
        RenderAppointmentsList();
    }

    private void ShowCheckoutStatus(bool success, string message)
    {
        CheckoutStatusBanner.IsVisible = false;
        NotifyToast?.Invoke(success, message);
    }

    private void ShowCreateStatus(bool success, string message)
    {
        CreateStatusBanner.Background = Brush.Parse(success ? "#EAF4EC" : "#FBECEB");
        TxtCreateStatus.Foreground = Brush.Parse(success ? "#2E6F40" : "#B9382C");
        TxtCreateStatus.Text = message;
        CreateStatusBanner.IsVisible = true;
    }

    private static string FormatMoney(decimal amount) => $"{amount:N0} ₫".Replace(',', '.');
}
