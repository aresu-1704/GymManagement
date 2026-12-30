# Changelog

## [2.1.0] - 2026-12-31

### Sửa lỗi
- Sửa lỗi API xác minh trả về `false` với học viên hết hạn trong hôm nay do ngày hết hạn bị lệch múi giờ khi lưu/đọc trên MongoDB Atlas; tương thích dữ liệu cũ đã lưu.

### Tính năng mới
- Thêm chức năng **cộng thêm số ngày vào ngày hết hạn cho tất cả học viên** (bù ngày nghỉ lễ) tại **Cấu hình & Dữ liệu → 3. Cộng ngày hạn cho tất cả học viên**, chỉ tài khoản admin được thực hiện và có bước xác nhận.
- Các ô tìm kiếm ở **Học viên** và **Gia hạn** hỗ trợ tìm theo **họ tên hoặc số điện thoại** (nhập một phần hoặc đầy đủ, có thể có khoảng trắng hoặc tiền tố `+84`).

## [2.0.0] - 2026-12-30

### Thay đổi
- Chuyển toàn bộ lưu trữ từ SQLite cục bộ sang **MongoDB Atlas**; loại bỏ hoàn toàn logic SQLite và không tự động migrate dữ liệu SQLite cũ.
- MongoDB Atlas quản lý ID học viên (`_id` / `ObjectId`); bỏ ID khỏi model `Student`, giao diện, API và file Excel.
- Cấu hình kết nối MongoDB Atlas thủ công tại `%LOCALAPPDATA%\GymManagement\mongodb_config.json` (trường `ConnectionString`, `DatabaseName`).
- Giữ nguyên nhập/xuất Excel: file xuất mới dùng sheet `DSHV` với 5 cột (Họ, Tên, Số điện thoại, Ngày hết hạn, Ngày đăng ký/gia hạn gần nhất), không có cột ID; nhập Excel tự bỏ qua cột ID nếu gặp file cũ.
- Bỏ chức năng cấu hình thay đổi thư mục lưu CSDL trong mục admin; hiển thị trạng thái kết nối MongoDB Atlas.

## [1.6.3] - 2026-12-28

### Thay đổi
- Giảm thời gian relay mở cửa sau khi API xác minh thành công từ **4 giây** xuống **2 giây** trước khi tự động đóng.

## [1.6.2] - 2026-12-28

### Thay đổi
- Giảm thời gian relay mở cửa sau khi API xác minh thành công từ **6 giây** xuống **4 giây** trước khi tự động đóng.

## [1.6.0] - 2026-12-28

### Tính năng mới
- Thêm **danh sách số điện thoại luôn trả về true** cho API xác minh: nếu `phone_number` trùng danh sách thì trả về `true` và mở cửa ngay mà không cần tra CSDL học viên. Có thể nhập/lưu danh sách trong **Cấu hình & Dữ liệu → 4. API xác minh học viên**; lưu tại `api_always_true_phones.txt` và áp dụng ngay.

### Thay đổi
- Tăng thời gian relay mở cửa sau khi API xác minh thành công từ **3 giây** lên **6 giây** trước khi tự động đóng.

## [1.5.2] - 2026-12-25

### Sửa lỗi
- Hỗ trợ module relay USB **HID** (không tạo cổng COM, ví dụ NOYITO/LCUS VID `5131` PID `2007`) bằng output report `[0x00, 0xA0, kênh, trạng thái, checksum]`; hỗ trợ thêm dòng USBRelay HID VID `16C0` PID `05DF` qua feature report.
- Thêm lựa chọn **Kiểu kết nối relay** trong Cấu hình & Dữ liệu: Tự động (ưu tiên USB HID, dự phòng cổng COM serial), USB HID, hoặc Cổng COM serial (CH340); lựa chọn lưu tại `relay_config.json`.
- Hỗ trợ chọn **Kênh 1 / Kênh 2** cho module relay USB 2 kênh và gửi đúng lệnh theo kênh đã chọn (Kênh 2: `A0 02 01 A3` mở, `A0 02 00 A2` đóng); lựa chọn được lưu vào `relay_config.json`.
- Chờ cổng serial ổn định sau khi mở và chờ truyền xong lệnh trước khi đóng cổng, tránh lệnh bị mất trên mạch relay USB CH340.

## [1.5.1] - 2026-12-25

### Sửa lỗi
- Cập nhật phiên bản ứng dụng lên `1.5.1` để hiển thị và kiểm tra cập nhật đúng với bản phát hành. Bản `1.5.0` trước đó vẫn mang số phiên bản `1.4.0` nên ứng dụng hiển thị `1.4.0` và luôn báo cần cập nhật lên `1.5.0`.

## [1.5.0] - 2026-12-25

### Tính năng mới
- Thêm mục **5. Cổng COM relay USB** trong Cấu hình & Dữ liệu để chọn cổng COM kết nối relay (hoặc tự động phát hiện) và làm mới danh sách cổng COM. Lựa chọn được lưu vào `relay_config.json` và áp dụng ngay cho relay USB/API xác minh.

## [1.4.0] - 2026-12-25

### Tính năng mới
- Gia hạn học viên bắt đầu từ ngày sau ngày hết hạn hiện tại (ví dụ hết hạn 22/12, gia hạn 1 tháng bắt đầu 23/12 và kết thúc 23/1); học viên đã quá hạn vẫn tính từ hôm nay.
- Áp dụng khuyến mãi khi gia hạn và thêm học viên mới theo gói: 3 tháng tặng 1 tháng, 6 tháng tặng 3 tháng, 12 tháng tặng 6 tháng.
- Thêm module điều khiển relay USB riêng (`RelayService`): mặc định giao tiếp cổng serial USB (có thể tùy chỉnh cổng/baud/lệnh hex qua `relay_config.json`).
- API xác minh học viên: khi trả về `true`, tự động mở relay cửa trước khi phản hồi và đóng relay sau 3 giây kể từ khi gửi xong response.
- Sidebar trái hiển thị trạng thái cửa theo relay (đèn đỏ **Đang đóng**, đèn xanh **Đang mở**) phía trên thông tin tài khoản và nút Đăng xuất.
- Hỗ trợ phím **F10** để đóng/mở cửa chủ động trong ứng dụng.
- Thêm API cục bộ chạy khi mở ứng dụng: `POST http://127.0.0.1:5088/api/verify` nhận JSON `{ "name": "...", "phone_number": "..." }`, trả về `true` nếu học viên theo số điện thoại tồn tại và còn hạn, ngược lại `false`. Nếu cổng 5088 bị chiếm sẽ tự thử cổng 5089–5098.
- Ứng dụng và API tiếp tục chạy ngầm khi đóng cửa sổ hoặc Alt+F4: cửa sổ ẩn xuống khay hệ thống (system tray), có menu **Mở ứng dụng** / **Thoát ứng dụng**.
- Thêm tùy chọn **Khởi động cùng Windows** trong mục Cấu hình & Dữ liệu (ghi vào Registry `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`).
- Bổ sung mục hiển thị trạng thái, địa chỉ và ví dụ gọi API xác minh trong trang Cấu hình & Dữ liệu.

## [1.3.0] - 2026-12-24

### Thay đổi
- Chuyển nguồn dữ liệu chính từ file Excel sang CSDL SQLite (`GymManagement.db`), mặc định lưu tại `%LOCALAPPDATA%\GymManagement` và tự động nhập dữ liệu từ file Excel cũ ở lần tạo CSDL đầu tiên.
- Thêm tài khoản nhân viên **ToanGym** bên cạnh tài khoản **admin**; đổi mật khẩu tài khoản admin.
- Phân quyền: tài khoản **ToanGym** chỉ xem tổng quan, thống kê, thêm học viên và gia hạn; tài khoản **admin** có thêm quyền sửa/xóa học viên, cấu hình nơi lưu CSDL, nhập và xuất Excel.
- Thêm mục thứ 5 **Cấu hình & Dữ liệu** dưới mục Thống kê (chỉ admin thấy): đổi thư mục lưu CSDL, đặt lại mặc định, nhập từ Excel (có xác nhận) và xuất ra Excel.
- Bỏ nút chọn file Excel khỏi thanh tiêu đề; file Excel chỉ còn dùng để nhập/xuất dữ liệu.
- Mặc định màn hình đăng nhập điền sẵn tài khoản **ToanGym** thay vì admin.
- Thêm lớp bảo vệ mật khẩu cấp 2 gồm 4 chữ số (`4354`): khi thêm, sửa thông tin, xóa hoặc gia hạn học viên sẽ hiện panel nhập 4 ô số và chỉ thực hiện thao tác sau khi nhập đúng.

## [1.2.1] - 2026-12-24

### Sửa lỗi
- Sửa lỗi `System.InvalidCastException: Could not convert .` khi nhập/chọn ngày trên giao diện (thay các ô `CalendarDatePicker` dễ lỗi bằng bộ nhập ngày riêng).
- Bộ nhập ngày mới gồm **3 ô Ngày / Tháng / Năm**, được điền sẵn ngày hiện tại (hoặc ngày gợi ý) nên khi thêm học viên chỉ cần sửa ô **Ngày** nếu trùng tháng/năm.
- Tự chọn toàn bộ nội dung ô khi bấm vào để nhập nhanh; chỉ chấp nhận chữ số và tự kiểm tra ngày hợp lệ (ví dụ không cho 31/02).
- Ngày kết thúc vẫn tự động cộng theo gói tập khi đổi ngày bắt đầu hoặc đổi gói.

## [1.2.0] - 2026-12-24

### Tính năng mới
- Giao diện thêm học viên chỉ cần nhập **ngày bắt đầu**; ngày kết thúc được tự động tính theo gói tập.
- Bổ sung nút chọn nhanh gói **1 tháng, 3 tháng, 6 tháng, 12 tháng**; ngày kết thúc tự cộng thêm số tháng tương ứng.
- Hiển thị rõ ngày kết thúc dự kiến ngay khi chọn ngày bắt đầu/gói tập.
- Đổi các ô chọn ngày sang loại có thể **nhập trực tiếp** theo định dạng `dd/MM/yyyy` hoặc chọn từ lịch (áp dụng cả phần gia hạn).

## [1.1.1] - 2026-12-24

### Sửa lỗi
- Khi mở ứng dụng, cửa sổ tự động chuyển sang chế độ toàn màn hình (full screen) như khi nhấn F11.
- Hỗ trợ nhấn F11 để bật/tắt chế độ toàn màn hình.

## [1.1.0] - 2026-12-24

### Thay đổi
- Đổi biểu tượng ứng dụng và biểu tượng trên thanh tiêu đề sang logo phòng gym (`Assets/Images/logo.ico`).
- Đổi tên ứng dụng thành **Toàn Gym Sport HD** (tiêu đề cửa sổ, tên sản phẩm, phím tắt và bộ cài).
- Số phiên bản ở góc dưới bên phải giao diện được lấy tự động từ phiên bản ứng dụng.
- Cập nhật ảnh logo trên màn hình đăng nhập và sidebar sang `Assets/Images/logo.jpg`.
- Phát hành bộ cài Windows `ToanGymSportHD-Setup-1.1.0.exe`: cho phép chọn thư mục cài đặt, tạo shortcut **Toàn Gym Sport HD** ngoài màn hình chính và menu Start, có trình gỡ cài đặt.
- Loại bỏ file `.pdb` khỏi các gói phát hành.

## [1.0.0] - 2026-12-24

### Tính năng
- Đăng nhập admin cho phần mềm quản lý phòng gym.
- Tổng quan: thống kê học viên, học viên còn hạn/hết hạn/hết hạn hôm nay, đăng ký – gia hạn trong tháng, danh sách cần chú ý và hoạt động gần đây.
- Quản lý học viên: thêm, sửa, xóa, tìm kiếm, theo dõi hạn tập.
- Gia hạn học viên theo số tháng hoặc đến ngày cụ thể.
- Thống kê & học viên quá hạn theo tháng/năm.
- Chọn file Excel dữ liệu qua hộp thoại chọn file và ghi nhớ file đã chọn.
- Giao diện nền mờ cho màn hình đăng nhập (độ mờ co giãn theo kích thước cửa sổ) và ảnh nền menu.
- Tự động kiểm tra phiên bản mới qua GitHub Releases công khai và hiển thị thông báo yêu cầu cập nhật.
- Hiển thị số phiên bản ở góc dưới bên phải mọi giao diện.

### Phát hành
- Quy trình GitHub Actions tự động build gói cài đặt cho Windows, macOS (ARM64/x64) và Linux khi push tag `v*`.
