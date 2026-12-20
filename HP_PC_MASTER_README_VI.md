# HP PC MASTER 5.0 – SMART TOTAL OPTIMIZER

Ứng dụng Windows WPF dựa trên mã nguồn Falco, được định hướng thành công cụ giám sát, phân tích và tối ưu Windows bằng tiếng Việt.

## Cấu trúc
- `src/Falco.App/`: ứng dụng WPF chính.
- `src/Falco.App/Services/DiskIntelligenceService.cs`: phân tích dung lượng ổ C và dọn dẹp theo danh sách cho phép.
- `src/Falco.App/Views/DiskIntelligenceWindow.xaml`: giao diện phân tích ổ C.
- `migration/HP-PC-MASTER-4.3/`: mã nguồn HP PC MASTER WinForms cũ để tham chiếu, không được biên dịch vào ứng dụng WPF.
- `lib/LibreHardwareMonitor/`: thư viện giám sát phần cứng của dự án nền.

## Tính năng kế thừa
- Bảng tổng quan và giám sát CPU, GPU, RAM, nhiệt độ, ổ đĩa, mạng (tùy cảm biến và quyền hệ thống).
- Các trang tối ưu, phân tích, ứng dụng, dọn dẹp của Falco.
- Chuyển giao diện sáng/tối và cấu hình người dùng.
- Tiếng Việt là ngôn ngữ mặc định; có thể chuyển sang tiếng Anh.

## Phân tích ổ C
Mở **Dọn dẹp → Phân tích toàn diện ổ C**:
- Thống kê thư mục cấp cao ở ổ hệ thống.
- Quét một số thư mục cache/tạm được định danh.
- Liệt kê tệp cá nhân lớn để người dùng xem xét.
- Phân loại rủi ro và khuyến nghị.
- Chỉ cho phép xóa các nhóm cache/tạm nằm trong danh sách cho phép; các tệp cá nhân và thư mục hệ thống không có nút xóa.
- Xóa nội dung bên trong thư mục được duyệt, không xóa chính thư mục gốc; chuyển vào Thùng rác khi Windows hỗ trợ.
- Bỏ qua mục bị khóa, thiếu quyền hoặc là reparse point/symlink.

### Giới hạn cần biết
- Kích thước thư mục được tính bằng cách duyệt tệp và có thể mất vài phút. Giới hạn số tệp để tránh quét vô hạn; kết quả thư mục lớn là ước tính nếu chạm giới hạn.
- Dọn cache có thể khiến ứng dụng phải tạo lại cache hoặc tải lại thành phần.
- Dung lượng thực tế chỉ xác nhận sau khi quét lại; mục chuyển vào Thùng rác chưa giải phóng dung lượng cho đến khi Thùng rác được làm trống.
- Không có phần mềm nào có thể đảm bảo xóa được mọi tệp đang được Windows hoặc ứng dụng sử dụng. Mục bị khóa sẽ được bỏ qua.
- Không xóa thủ công `C:\Windows`, `Program Files`, `ProgramData`, `Users`, `pagefile.sys`, `hiberfil.sys`, `swapfile.sys`, dữ liệu hồ sơ trình duyệt, dữ liệu Zalo hoặc tệp cá nhân.

## Build trên GitHub
Workflow `.github/workflows/build-hp-pc-master.yml` chạy trên `windows-latest`, cài .NET 8 và publish bản Windows x64 self-contained. Mở tab **Actions**, chọn workflow **Build HP PC MASTER**, bấm **Run workflow**. Sau khi hoàn tất, tải artifact `HP-PC-MASTER-Windows-x64`.

## Build cục bộ trên Windows
Cài .NET 8 SDK, mở PowerShell tại thư mục gốc dự án và chạy:

```powershell
dotnet restore .\src\Falco.App\Falco.App.csproj
dotnet publish .\src\Falco.App\Falco.App.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true
```

## Bản quyền
Falco được phân phối theo GPL-3.0. Giữ nguyên LICENSE và các thông báo bản quyền/thư viện bên thứ ba. Khi phân phối bản sửa đổi, tuân thủ điều khoản GPL-3.0.

## Quản lý và gỡ ứng dụng (bản cập nhật 5.0.1)
Mở **Ứng dụng**:
- Quét ứng dụng Desktop (Win32) và ứng dụng Microsoft Store/UWP của tài khoản Windows hiện tại.
- Tìm theo tên, nhà phát hành hoặc loại ứng dụng; chọn một ứng dụng rồi bấm **Gỡ ứng dụng đã chọn**.
- Lệnh gỡ gọi trình gỡ cài đặt chính thức của nhà phát hành; ứng dụng MSI được chuyển tham số `/I` sang `/X` khi cần.
- Một số thành phần Windows thiết yếu (Start Menu, Shell Experience, Windows Security, Store, runtime/framework...) bị khóa không cho gỡ qua công cụ.
- Microsoft Edge được hiển thị nếu Windows công bố trong danh sách ứng dụng. Nếu Windows/nhà phát hành không cho gỡ, công cụ không xóa cưỡng bức thư mục, registry hoặc WebView; việc gỡ có thể không được hỗ trợ trên một số phiên bản Windows.
- Với Store/UWP, thao tác chỉ gỡ gói của người dùng đang đăng nhập; không xóa gói provisioned cho mọi tài khoản.

## Thao tác một chạm
- **Dọn tệp tạm an toàn · 1 chạm**: dọn thư mục Temp người dùng và thumbnail cache; bỏ qua tệp đang được sử dụng. Không đụng Downloads, tài liệu cá nhân hoặc Thùng rác.
- Các cấu hình tối ưu sẵn có vẫn hoạt động theo nhóm; những thay đổi có rủi ro cao hoặc cần quyền quản trị sẽ tiếp tục được kiểm soát riêng.
- Gỡ ứng dụng luôn yêu cầu người dùng chọn ứng dụng và xác nhận; không có chế độ tự gỡ hàng loạt âm thầm.

## Trạng thái kiểm thử
XAML đã được kiểm tra cú pháp XML. Môi trường tạo gói hiện tại không có .NET SDK/Windows runtime nên chưa thể xác nhận build hoặc chạy thực tế. Hãy chạy workflow GitHub Actions trên Windows trước khi cài đặt; kiểm tra thử trong máy ảo/điểm khôi phục trước khi dùng chức năng gỡ ứng dụng hệ thống.


## Giám sát RAM tự động (5.0.2)

Trong trang Tối ưu, mục “LUÔN LUÔN TỐI ƯU MÁY TÍNH CỦA BẠN” cho phép quét tiến trình dùng RAM và chọn rõ những ứng dụng nền được phép tự đóng. Bộ giám sát chỉ hoạt động khi HP PC MASTER đang chạy; kiểm tra mỗi 30 giây và chỉ kích hoạt khi RAM đạt từ 90%, tiến trình được chọn dùng từ 600 MB, không có cửa sổ chính và không phải tiến trình hệ thống/ứng dụng được bảo vệ. Không tự chọn ứng dụng nào mặc định. Trình duyệt phổ biến, Zalo, Office, IDE và ADB được đưa vào danh sách bảo vệ.

Lưu ý: đóng tiến trình có thể làm mất dữ liệu chưa lưu. Hãy chỉ chọn ứng dụng nền mà bạn hiểu rõ. Bản mã nguồn cần được build và kiểm thử trên Windows trước khi sử dụng thực tế.


## Theo dõi nhiệt độ CPU (5.0.3)
Trang Tổng quan hiển thị nhiệt độ CPU theo °C, màu cảnh báo theo ngưỡng 65/80/90°C và trạng thái không đọc được khi cảm biến không được hệ thống cung cấp. Dữ liệu lấy từ LibreHardwareMonitor/ACPI; không tạo nhiệt độ giả.
