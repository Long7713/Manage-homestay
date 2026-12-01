# Bản control: HENRY Homestay

Dành cho dev sẽ sửa code. Số dòng theo nhánh `main` ngày 01/12/2026. Nội dung có được từ đọc code, **chưa chạy ứng dụng để kiểm chứng**.

## 1. Đọc trước

- **Code thật nằm trong `HenryHomestay/`.** Các file HTML ở gốc repo và `assets/` là bản mẫu giao diện tĩnh cũ. `admin/` là bản quản trị giả lập (lưu trên trình duyệt), vẫn mở được qua `/admin` của web và không có đăng nhập. `StayEase/` (trên `main`) là một project khác. Sửa các chỗ này không đổi hệ thống thật.
- **Làm từ `main`.** Nhánh `van-viet` có cùng mã nguồn nhưng còn theo dõi file build.
- `README.md` trên `main` còn dấu xung đột merge và mô tả thiết kế cũ (MySQL, Docker). `HENRY` trong code dùng SQL Server. `HenryHomestay/HUONG-DAN-DO-AN.md` gần đúng hơn, nhưng nhắc phân hệ "Tổng quan & xuất CSV" mà thanh điều hướng hiện không có.
- Không có project test.

## 2. Chạy

Cần .NET 10 SDK, Windows (cho ứng dụng quản trị). SQL Server không bắt buộc.

```bat
dotnet build HenryHomestay/HenryHomestay.slnx
HenryHomestay\1-Chay-Web-NguoiDung.bat          :: web, http://localhost:5188
HenryHomestay\2-Chay-App-QuanTri-Desktop.bat    :: WinForms, phải build trước
```

Chạy từ Visual Studio thì web dùng cổng 5035.

| Tài khoản (mật khẩu `123456`) | Vai trò |
|---|---|
| admin@henry.example | ADMIN |
| bich.le@henry.example | STAFF |
| quochuy@example.com | Khách |

### CSDL

- Cấu hình ở `HenryHomestay/dbconfig.json`. `Provider: "Auto"` thử vài instance SQL Server **song song**, cái nào trả lời trước thì dùng; không có thì dùng file `HenryHomestayShared.db` (SQLite).
- Máy có nhiều instance thì web và WinForms có thể nối vào hai CSDL khác nhau. Dữ liệu không đồng bộ thì đặt `Provider: "SqlServer"` với chuỗi kết nối cố định.
- Không có migration (`EnsureCreated`). **Đổi entity thì phải xóa CSDL để tạo lại**, mất dữ liệu đang có.
- Dữ liệu mẫu chỉ nạp khi CSDL trống; ngày của đơn mẫu tính theo ngày nạp.

## 3. Bản đồ

```mermaid
flowchart LR
  B[Trình duyệt<br/>Templates + JS] -->|HTML, data.js, /api| W[Web<br/>HomestayWebController]
  A[Admin WinForms] --> S
  W --> S[BLL<br/>6 service]
  S --> D[DAL<br/>HenryDbContext]
  D --> DB[(SQL Server / SQLite)]
  C[Core: entity, DTO] -.dùng bởi.- W & A & S & D
```

Web và WinForms **không gọi nhau**. Điểm chung duy nhất là BLL, DAL và CSDL.

| Phần | File chính | Việc |
|---|---|---|
| Core | [DomainEntities.cs](HenryHomestay/HenryHomestay.Core/Entities/DomainEntities.cs), [AppDtos.cs](HenryHomestay/HenryHomestay.Core/Models/AppDtos.cs) | 13 entity, DTO, nhãn trạng thái |
| DAL | [HenryDbContext.cs](HenryHomestay/HenryHomestay.DAL/HenryDbContext.cs), [DatabaseConfigManager.cs](HenryHomestay/HenryHomestay.DAL/DatabaseConfigManager.cs), [DbInitializer.cs](HenryHomestay/HenryHomestay.DAL/DbInitializer.cs) | Khóa, quan hệ; chọn CSDL; dữ liệu mẫu |
| BLL | [HomestayServices.cs](HenryHomestay/HenryHomestay.BLL/HomestayServices.cs) | Toàn bộ nghiệp vụ, một file |
| Web | [HomestayWebController.cs](HenryHomestay/HenryHomestay.Web/Controllers/HomestayWebController.cs), `Templates/`, `wwwroot/assets/js/` | Trang, `data.js`, API |
| Admin | [LoginForm.cs](HenryHomestay/HenryHomestay.Admin/LoginForm.cs), [MainAdminForm.cs](HenryHomestay/HenryHomestay.Admin/MainAdminForm.cs), [AdminDialogs.cs](HenryHomestay/HenryHomestay.Admin/AdminDialogs.cs) | Đăng nhập, 6 màn hình, hộp thoại |

### Service

| Service | Dòng | Hàm chính |
|---|---|---|
| AuthService | [8](HenryHomestay/HenryHomestay.BLL/HomestayServices.cs#L8) | Login, RegisterCustomer, UpdateProfile, ChangePassword |
| RoomService | [125](HenryHomestay/HenryHomestay.BLL/HomestayServices.cs#L125) | GetRooms, SaveRoom, ToggleRoomVisibility, DeleteRoom, ToggleSavedRoom |
| BookingService | [379](HenryHomestay/HenryHomestay.BLL/HomestayServices.cs#L379) | CreateBooking, UpdateBookingScheduleOrRoom, AdvanceBookingStatus, CancelBooking |
| PaymentService | [816](HenryHomestay/HenryHomestay.BLL/HomestayServices.cs#L816) | GetPayments, ConfirmPayment, ConfirmRefund |
| UserService | [914](HenryHomestay/HenryHomestay.BLL/HomestayServices.cs#L914) | GetCustomers, GetStaffMembers, SaveStaff, ToggleUserLock |
| SystemService | [1022](HenryHomestay/HenryHomestay.BLL/HomestayServices.cs#L1022) | GetSettings, SaveSettings, SubmitContactInquiry |

`SearchRooms` và `GetDashboardStats` hiện không được gọi.

### Web: dữ liệu đi thế nào

1. Mỗi trang là HTML tĩnh trong `Templates/`; controller chèn thêm `data.js` và `henry-live.js` nếu thiếu. Razor View không được dùng.
2. [`/assets/js/data.js`](HenryHomestay/HenryHomestay.Web/Controllers/HomestayWebController.cs#L274) sinh từ CSDL mỗi lần tải: phòng, đêm đã đặt, người dùng, đơn của họ, thông tin thanh toán.
3. [`henry-live.js`](HenryHomestay/HenryHomestay.Web/wwwroot/assets/js/henry-live.js) gắn dữ liệu thật vào giao diện và gọi API. Nó ghi đè hành vi mẫu của các file `legacy-*.js`, `booking.js`, `profile.js`. **Sửa file mẫu mà không thấy đổi thì tìm trong `henry-live.js`.**

| API (POST) | Dòng | Gọi |
|---|---|---|
| /api/auth/login, register, logout | [416](HenryHomestay/HenryHomestay.Web/Controllers/HomestayWebController.cs#L416) | AuthService |
| /api/profile/update, password | [454](HenryHomestay/HenryHomestay.Web/Controllers/HomestayWebController.cs#L454) | AuthService |
| /api/rooms/toggle-saved | [482](HenryHomestay/HenryHomestay.Web/Controllers/HomestayWebController.cs#L482) | ToggleSavedRoom |
| /api/bookings/create | [512](HenryHomestay/HenryHomestay.Web/Controllers/HomestayWebController.cs#L512) | CreateBooking |
| /api/bookings/cancel | [564](HenryHomestay/HenryHomestay.Web/Controllers/HomestayWebController.cs#L564) | CancelBooking |
| /api/contact/submit | [576](HenryHomestay/HenryHomestay.Web/Controllers/HomestayWebController.cs#L576) | SubmitContactInquiry |

## 4. Dữ liệu

| Nhóm | Bảng |
|---|---|
| Tài khoản | users, saved_rooms, contact_inquiries |
| Phòng | rooms, room_types, amenities, room_amenities, room_images |
| Đặt phòng | bookings, booking_rooms, room_nights, payments |
| Cấu hình | system_settings (1 dòng) |

- `room_nights` khóa chính (room_id, stay_date): chốt chặn đặt trùng ở CSDL.
- `booking_rooms` giữ giá lúc đặt. Schema cho nhiều phòng, code chỉ tạo một.
- Trạng thái đơn: `PENDING_PAYMENT → CONFIRMED → CHECKED_IN → COMPLETED`; hủy được ở mọi trạng thái trước `COMPLETED`.
- Hoàn tiền: `NONE`, `WAITING_REFUND`, `NO_REFUND`, `REFUNDED`.
- Trạng thái và vai trò là **chuỗi viết tay** ở nhiều nơi, không có enum. Đổi tên thì tìm trên toàn solution, gồm cả JS.

## 5. Năm luồng chính

### 5.1 Đặt phòng và xác nhận tiền
[henry-live.js:336](HenryHomestay/HenryHomestay.Web/wwwroot/assets/js/henry-live.js#L336) chuyển sang trang đặt → [:545](HenryHomestay/HenryHomestay.Web/wwwroot/assets/js/henry-live.js#L545) gửi API → [controller:512](HenryHomestay/HenryHomestay.Web/Controllers/HomestayWebController.cs#L512) → [CreateBooking:487](HenryHomestay/HenryHomestay.BLL/HomestayServices.cs#L487) (kiểm tra, tính tiền ở server, ghi đơn, đêm, giao dịch `PENDING`) → khách chuyển khoản ngoài hệ thống, gọi báo mã đơn → [WinForms:1047](HenryHomestay/HenryHomestay.Admin/MainAdminForm.cs#L1047) → [ConfirmPayment:847](HenryHomestay/HenryHomestay.BLL/HomestayServices.cs#L847) → đơn `CONFIRMED`.

Nhân viên tạo đơn hộ dùng cùng CreateBooking ([AdminDialogs.cs:766](HenryHomestay/HenryHomestay.Admin/AdminDialogs.cs#L766)).

### 5.2 Đăng nhập và phân quyền
Web: [Login:10](HenryHomestay/HenryHomestay.BLL/HomestayServices.cs#L10) → cookie `HenryUserId` 7 ngày → mỗi yêu cầu đọc ở [GetCurrentUserId:33](HenryHomestay/HenryHomestay.Web/Controllers/HomestayWebController.cs#L33), tài khoản khóa thì xóa cookie. JS chỉ xem cookie có tồn tại không.

WinForms: cùng hàm Login với `requireAdminOrStaff: true`; hai màn Nhân viên và Cấu hình chặn ở [NavigateTo:335](HenryHomestay/HenryHomestay.Admin/MainAdminForm.cs#L335). Chức vụ "Quản lý" thành ADMIN, còn lại STAFF.

### 5.3 Hủy và hoàn tiền
Khách (web) hoặc nhân viên → [CancelBooking:765](HenryHomestay/HenryHomestay.BLL/HomestayServices.cs#L765): đổi trạng thái, xóa `room_nights`, hủy giao dịch chờ. Đã trả tiền và còn ≥ 24 giờ trước 14:00 ngày nhận → `WAITING_REFUND`, nếu không `NO_REFUND`. Nhân viên chuyển tiền rồi bấm xác nhận → [ConfirmRefund:875](HenryHomestay/HenryHomestay.BLL/HomestayServices.cs#L875).

### 5.4 Đổi lịch, nhận và trả phòng (chỉ WinForms)
[UpdateBookingScheduleOrRoom:655](HenryHomestay/HenryHomestay.BLL/HomestayServices.cs#L655) tính lại tiền theo giá hiện tại. [AdvanceBookingStatus:748](HenryHomestay/HenryHomestay.BLL/HomestayServices.cs#L748) đổi trạng thái; `COMPLETED` ghi nhận đã thu đủ.

### 5.5 Quản lý phòng và cấu hình
WinForms → [SaveRoom:247](HenryHomestay/HenryHomestay.BLL/HomestayServices.cs#L247) / [SaveSettings:1030](HenryHomestay/HenryHomestay.BLL/HomestayServices.cs#L1030) → web thấy khi tải lại. Ảnh phòng và QR được [chép vào](HenryHomestay/HenryHomestay.Admin/AdminDialogs.cs#L47) `HenryHomestay.Web/wwwroot/assets/images`, nên hai ứng dụng cần chung thư mục solution.

## 6. Sửa chỗ này thì đụng đâu

| Muốn sửa | Phải xem |
|---|---|
| Thêm trường cho đơn | entity → xóa CSDL → CreateBookingDto → CreateBooking (cả lời gọi ở AdminDialogs) → JS gửi → BookingSummaryDto → `data.js` → nơi hiển thị |
| Thêm trường cho phòng | entity → xóa CSDL → SaveRoom và form phòng → RoomDisplayDto → `data.js` → `rooms.js` → DbInitializer |
| Quy tắc phòng trống | `data.js` bookedNights, [rooms.js:4](HenryHomestay/HenryHomestay.Web/wwwroot/assets/js/rooms.js#L4), CreateBooking (xét `room_nights`), UpdateBookingScheduleOrRoom (xét **bảng bookings**), CancelBooking |
| Tỷ lệ cọc | SaveSettings, CreateBooking, đổi lịch (dùng tỷ lệ đã lưu trong đơn), chữ "30%" viết cứng trên giao diện và trong DbInitializer |
| Mốc hủy, thời gian giữ phòng | Cột trong system_settings; WinForms chưa có ô sửa |
| Cách đăng nhập web | Hai chỗ ghi cookie ([426, 440](HenryHomestay/HenryHomestay.Web/Controllers/HomestayWebController.cs#L426)), GetCurrentUserId, các file JS đọc cookie: components, henry-live, legacy-detail-2, legacy-navigation |

## 7. Lỗi và điểm yếu đã biết

| Mức | Vấn đề | Chỗ | Hướng sửa |
|---|---|---|---|
| Cao | Cookie là mã người dùng trần, giả mạo được | [controller:426](HenryHomestay/HenryHomestay.Web/Controllers/HomestayWebController.cs#L426) | Cookie Authentication, hoặc bảo vệ bằng Data Protection đã khai báo |
| Cao | Hủy đơn không kiểm tra chủ đơn | [controller:564](HenryHomestay/HenryHomestay.Web/Controllers/HomestayWebController.cs#L564) | So user_id của đơn ở API web, vẫn cho nhân viên hủy |
| Cao | Mật khẩu lưu nguyên văn | [Login:10](HenryHomestay/HenryHomestay.BLL/HomestayServices.cs#L10) | PasswordHasher; sửa cả đăng ký, đổi mật khẩu, SaveStaff, tạo khách hộ, dữ liệu mẫu |
| Cao | Khách do nhân viên tạo hộ có mật khẩu `123456` | [:561](HenryHomestay/HenryHomestay.BLL/HomestayServices.cs#L561) | Mật khẩu ngẫu nhiên hoặc buộc đặt lại |
| Cao | Tạo đơn, đổi lịch ghi nhiều lần, không transaction | [:612](HenryHomestay/HenryHomestay.BLL/HomestayServices.cs#L612), [:710](HenryHomestay/HenryHomestay.BLL/HomestayServices.cs#L710) | Bọc transaction, bắt DbUpdateException |
| Vừa | Nút "thanh toán số tiền còn lại" gọi API tạo đơn mới | [henry-live.js:587](HenryHomestay/HenryHomestay.Web/wwwroot/assets/js/henry-live.js#L587) | Đơn đã có thì không tạo; cần quyết định cách thu phần còn lại |
| Vừa | Đơn quá hạn giữ phòng không tự hủy | `expires_at` | Tác vụ nền gọi CancelBooking |
| Vừa | Chuyển trạng thái và phân quyền chỉ chặn ở giao diện | [:748](HenryHomestay/HenryHomestay.BLL/HomestayServices.cs#L748) | Kiểm tra trong BLL |
| Vừa | Đơn đã nhận phòng vẫn hủy và sửa được | [:765](HenryHomestay/HenryHomestay.BLL/HomestayServices.cs#L765) | Chốt quy tắc rồi chặn trong BLL |
| Thấp | Mã giao dịch không UNIQUE; mã đơn, mã giao dịch sinh bằng đếm dòng | [HenryDbContext.cs:127](HenryHomestay/HenryHomestay.DAL/HenryDbContext.cs#L127) | Thêm chỉ mục duy nhất, xử lý trùng |
| Thấp | Trang tìm phòng không lọc thú cưng, không sắp xếp giá | [rooms.js:13](HenryHomestay/HenryHomestay.Web/wwwroot/assets/js/rooms.js#L13) | Thêm bộ lọc |
| Thấp | Khách chưa đăng nhập bấm lưu phòng vẫn báo "đã lưu" (chỉ lưu trên trình duyệt) | `rooms.js` | Yêu cầu đăng nhập |
| Thấp | Đường dẫn dự phòng viết cứng `D:\Csharp` | [DatabaseConfigManager.cs](HenryHomestay/HenryHomestay.DAL/DatabaseConfigManager.cs) | Bỏ |

## 8. Kiểm tra sau khi sửa

Chưa có test tự động, tối thiểu chạy tay trên CSDL mới:

1. Build không lỗi.
2. Khách đăng nhập, đặt phòng cọc 30% → đơn "Chờ xác nhận".
3. Đặt lại đúng phòng, đúng ngày → bị từ chối.
4. WinForms xác nhận tiền → web hiện "Đã xác nhận".
5. Hủy trước 24 giờ → chờ hoàn tiền → WinForms xác nhận hoàn; phòng trống trở lại.
6. Đổi ngày, nhận phòng, trả phòng trên WinForms.
7. STAFF không vào được Nhân viên và Cấu hình; tài khoản khóa không đăng nhập được.
