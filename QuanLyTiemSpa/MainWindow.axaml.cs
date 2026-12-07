using Avalonia.Controls;
using Avalonia.Interactivity;
using QuanLyTiemSpa.Views;

namespace QuanLyTiemSpa;

public partial class MainWindow : Window
{
    private readonly AppointmentsView _appointmentsView = new();
    private readonly ServicesStaffView _servicesStaffView = new();
    private readonly LoyaltyView _loyaltyView = new();

    public MainWindow()
    {
        InitializeComponent();
        ShowAppointments();
    }

    private void OnNavAppointmentsClick(object? sender, RoutedEventArgs e) => ShowAppointments();

    private void OnNavServicesStaffClick(object? sender, RoutedEventArgs e) => ShowServicesStaff();

    private void OnNavLoyaltyClick(object? sender, RoutedEventArgs e) => ShowLoyalty();

    private void ShowAppointments()
    {
        MainContent.Content = _appointmentsView;
        TxtPageTitle.Text = "Lịch hẹn & Thanh toán";
        TxtPageSubtitle.Text = "Điều phối lịch hẹn, chỉ định kỹ thuật viên và tính điểm – hoa hồng";
        TxtSearch.PlaceholderText = "Tìm tên khách, SĐT, mã lịch...";
        BtnPrimaryAction.Content = "+ Tạo lịch hẹn";
        SetActiveNav(BtnNavAppointments);
    }

    private void ShowServicesStaff()
    {
        MainContent.Content = _servicesStaffView;
        TxtPageTitle.Text = "Dịch vụ & Nhân viên";
        TxtPageSubtitle.Text = "Thiết lập bảng giá, tỷ lệ % hoa hồng và theo dõi thu nhập nhân viên";
        TxtSearch.PlaceholderText = "Tìm tên dịch vụ, nhân viên...";
        BtnPrimaryAction.Content = "+ Thêm dịch vụ";
        SetActiveNav(BtnNavServicesStaff);
    }

    private void ShowLoyalty()
    {
        MainContent.Content = _loyaltyView;
        TxtPageTitle.Text = "Khách hàng thân thiết";
        TxtPageSubtitle.Text = "Theo dõi hạng thành viên, điểm tích lũy và lịch sử quy đổi ưu đãi";
        TxtSearch.PlaceholderText = "Tìm tên hội viên, số điện thoại...";
        BtnPrimaryAction.Content = "+ Thêm khách hàng";
        SetActiveNav(BtnNavLoyalty);
    }

    private void SetActiveNav(Button activeButton)
    {
        Button[] navButtons = [BtnNavAppointments, BtnNavServicesStaff, BtnNavLoyalty];
        foreach (var btn in navButtons)
        {
            btn.Classes.Clear();
            btn.Classes.Add(btn == activeButton ? "navActive" : "nav");
        }
    }
}
