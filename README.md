# GlassIsland

Đảo, dock và Alt + Tab kiểu kính cho Windows 11, điều khiển bằng cử chỉ touchpad. Miễn phí, mã nguồn mở, nhẹ (khoảng 200 KB, gần như không tốn CPU lúc rảnh).

*A glass-style island, dock, side panels and Alt+Tab for Windows 11, driven by touchpad gestures. Free and open source. [English below](#english).*

![GlassIsland](docs/cover.jpg)

**[Xem video hướng dẫn](../../releases/latest)** (có giọng đọc và phụ đề tiếng Việt)

## Tải về và cài

1. Vào mục [**Releases**](../../releases/latest), tải tệp `GlassIsland-1.0.1.zip`.
2. Bấm chuột phải vào tệp zip, chọn **Extract All** (Giải nén tất cả).
3. Mở thư mục vừa giải nén, bấm đúp **Cai dat.cmd**.

Không cần quyền quản trị và không tải thêm gì. Video hướng dẫn `GlassIsland-huong-dan.mp4` nằm ở cùng trang Releases.

> **Windows có thể hiện cảnh báo màu xanh (SmartScreen)** vì chương trình chưa có chữ ký số trả phí. Hãy chỉ chạy tiếp nếu bạn tải đúng từ trang này. Bạn có thể đối chiếu mã SHA-256 ghi ở trang Releases, hoặc tự biên dịch từ mã nguồn. Khi cài, bộ cài gỡ nhãn "tải từ Internet" khỏi hai tệp chương trình để Windows không hỏi lại mỗi lần bạn đăng nhập.

**Cần có:** Windows 11 64-bit và touchpad loại chính xác (Precision Touchpad, có trên hầu hết laptop đời mới). Không có touchpad thì vẫn dùng được đảo bằng chuột và Alt + Tab bằng bàn phím, còn dock chỉ tự hiện ở màn hình nền.

## Cách dùng

| Thao tác | Kết quả |
|---|---|
| 3 ngón vuốt xuống | Mở đảo: giờ, nhạc, âm lượng, độ sáng, hẹn giờ. Vuốt thêm lần nữa là Tìm kiếm |
| 3 ngón vuốt xuống khi có thông báo | Mở luôn ứng dụng vừa gửi thông báo |
| 2 ngón vuốt ngang trên đảo đang mở | Lật trang |
| 3 ngón vuốt lên | Hiện dock |
| 3 ngón vuốt trái, phải | Chuyển qua lại giữa các ứng dụng |
| 2 ngón vuốt từ mép phải vào | Bảng điều khiển: Wi-Fi, Bluetooth, CPU, RAM, nguồn |
| 2 ngón vuốt từ trái sang phải | Các ổ đĩa và dung lượng còn trống |
| 4 ngón | Vẫn là của Windows: đa nhiệm và đổi màn hình nền |
| Alt + Tab | Vòng cửa sổ kiểu kính. Shift + Tab hoặc mũi tên để xoay, Esc để thôi |

**Bật tắt từng phần:** bấm chuột phải vào đảo. Ở đó có mục *Ẩn taskbar Windows* (mặc định tắt).

## Gỡ cài đặt

Mở thư mục `GlassIsland` trong thư mục người dùng của bạn (`C:\Users\<tên bạn>\GlassIsland`), bấm đúp **Go cai dat.cmd**. Taskbar và cử chỉ touchpad của Windows trở lại như cũ.

Nếu taskbar bị ẩn mà không tự hiện lại, chạy **Khoi phuc taskbar.cmd** trong cùng thư mục.

## Riêng tư

- Không kết nối mạng, không quảng cáo, không thu thập dữ liệu.
- Để thay Alt + Tab, GlassIsland cần nhận tín hiệu bàn phím. Nó chỉ xử lý Alt, Tab, Shift, Esc và phím mũi tên, không lưu và không gửi đi phím nào. Xem [`src/Switcher.cs`](src/Switcher.cs).
- Thông báo và ảnh thu nhỏ của cửa sổ chỉ nằm trong RAM.
- `bin\log.txt` trên máy bạn ghi lại lúc khởi động, khóa và mở khóa máy, các cử chỉ, tên ứng dụng gửi thông báo và những lúc máy bị khựng (thời gian, RAM còn trống), không ghi nội dung thông báo hay phím bạn gõ.

## Hạn chế

- Mới được thử trên một máy: laptop ASUS, Windows 11, màn hình 1920 × 1080. Máy khác có thể gặp lỗi chưa biết, hãy báo ở mục **Issues**.
- Chỉ hiện trên màn hình chính.
- Khi đang chơi game toàn màn hình hoặc ở ứng dụng chạy quyền quản trị, Alt + Tab là của Windows.
- Giao diện hiện chỉ có tiếng Việt.

## Tự biên dịch

Cần .NET SDK bất kỳ (chỉ mượn trình biên dịch C#).

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
powershell -ExecutionPolicy Bypass -File install.ps1
```

`verify.ps1` biên dịch, chạy các phép thử cử chỉ và vẽ ảnh từng trạng thái với dữ liệu giả.

## Giấy phép

[MIT](LICENSE). Bạn được dùng, sửa và chia sẻ lại thoải mái. Phần mềm được cung cấp nguyên trạng, không kèm bảo hành. Mã nguồn được viết cùng Claude (Anthropic).

Đây là dự án cá nhân, không liên quan đến Apple hay Microsoft.

---

## English

GlassIsland adds a small island at the top of the screen (clock, music, volume, brightness, timer, notifications), a glass dock, a control panel, a drives panel and a ring-style Alt+Tab to Windows 11.

**Install:** download the zip from [Releases](../../releases/latest), extract it, run `Cai dat.cmd`. No administrator rights needed. The program is not code-signed, so SmartScreen may warn you; compare the SHA-256 on the release page or build it yourself with `build.ps1`.

**Gestures:** three fingers down opens the island (or the app behind a notification), up shows the dock, left/right switches apps. Two fingers in from the right edge open the control panel, from left to right the drives. Right-click the island for options.

**Uninstall:** run `Go cai dat.cmd` in `C:\Users\<you>\GlassIsland`.

**Privacy:** no network access and no telemetry. The Alt+Tab replacement needs a keyboard hook; it acts only on Alt, Tab, Shift, Esc and the arrow keys and stores nothing.

**Limits:** tested on one Windows 11 laptop so far, primary screen only, interface in Vietnamese only.
