# API xác minh học viên (GymManagement Auth API)

API cục bộ được khởi động tự động khi mở ứng dụng **Toàn Gym Sport HD 2.0.0**. Ứng dụng khác trên **cùng một máy** có thể gọi API để kiểm tra học viên còn hạn tập hay không.

## Thông tin chung

| Mục | Giá trị |
| --- | --- |
| Giao thức | HTTP |
| Địa chỉ mặc định | `http://127.0.0.1:5088` |
| Cổng | Mặc định `5088`; nếu bị chiếm sẽ tự thử `5089`–`5098` |
| Phạm vi truy cập | Chỉ loopback (`127.0.0.1`) — cùng máy |
| Định dạng dữ liệu | JSON (UTF-8) |
| Xác thực | Không yêu cầu |
| CORS | Cho phép mọi origin/phương thức/header |

Địa chỉ chính xác đang dùng được hiển thị trong ứng dụng: **Cấu hình & Dữ liệu → 5. API xác minh học viên** (chỉ tài khoản `admin`).

## 1. Xác minh học viên

```http
POST http://127.0.0.1:5088/api/verify
Content-Type: application/json
```

### Request body

```json
{
  "name": "Nguyễn Văn An",
  "phone_number": "0901234567"
}
```

| Trường | Kiểu | Bắt buộc | Mô tả |
| --- | --- | --- | --- |
| `name` | string | Có trong hợp đồng | Tên học viên; API nhận và không dùng để tra cứu |
| `phone_number` | string | Có | Số điện thoại dùng để tra cứu học viên trên MongoDB Atlas |

- Hỗ trợ thêm alias `phoneNumber` cho `phone_number`.
- `phone_number` được so khớp chính xác sau khi bỏ khoảng trắng đầu/cuối.

### Response thành công

`HTTP 200 OK`, `Content-Type: application/json; charset=utf-8`

- `true`: `phone_number` nằm trong **danh sách số luôn trả về true**, hoặc tìm thấy học viên theo `phone_number` **và còn hạn** (ngày hết hạn lớn hơn hoặc bằng hôm nay; học viên hết hạn trong hôm nay vẫn được tính là còn hạn).
- `false`: không nằm trong danh sách số luôn trả về true và học viên **đã hết hạn** hoặc **không tồn tại**.

```json
true
```

```json
false
```

### Danh sách số luôn trả về true

- Nếu `phone_number` trùng một số trong danh sách, API trả về `true` và kích hoạt relay cửa **ngay mà không cần tra CSDL học viên**.
- Danh sách được lưu tại `%LOCALAPPDATA%\GymManagement\api_always_true_phones.txt` (mỗi dòng một số; có thể phân tách bằng dấu phẩy hoặc chấm phẩy; dòng bắt đầu bằng `#` là ghi chú).
- Có thể nhập và lưu danh sách ngay trong **Cấu hình & Dữ liệu → 5. API xác minh học viên** (chỉ tài khoản `admin`). Thay đổi có hiệu lực ngay cho request tiếp theo, không cần khởi động lại ứng dụng.

### Điều khiển relay cửa

- Khi kết quả xác minh là `true`, API kích hoạt relay USB **mở cửa trước khi trả response**.
- Sau khi response đã được gửi xong, hệ thống chờ **2 giây** rồi tự động đóng relay.
- Kết quả `false` hoặc request lỗi không kích hoạt relay.
- Trạng thái cửa hiển thị trên sidebar trái (phía trên thông tin tài khoản và nút Đăng xuất): đèn đỏ **Đang đóng**, đèn xanh **Đang mở**.
- Trong ứng dụng, nhấn **F10** để đóng/mở cửa chủ động.

### Response lỗi

| Mã | Trường hợp | Ví dụ body |
| --- | --- | --- |
| `400 Bad Request` | Thiếu hoặc để trống `phone_number` | `{"error":"Thiếu trường phone_number.","fields":["name","phone_number"]}` |
| `400 Bad Request` | JSON không hợp lệ / không phải object | `{"error":"JSON không hợp lệ."}` |
| `405 Method Not Allowed` | Gọi sai phương thức (ví dụ `GET /api/verify`) | — |
| `500 Internal Server Error` | Không đọc được CSDL MongoDB Atlas hoặc chưa cấu hình kết nối | `{"error":"Không thể xác minh dữ liệu học viên.","detail":"..."}` |

### Ví dụ

**curl**

```bash
curl -X POST http://127.0.0.1:5088/api/verify \
  -H "Content-Type: application/json" \
  -d '{"name":"Nguyễn Văn An","phone_number":"0901234567"}'
```

**JavaScript (fetch)**

```js
const res = await fetch("http://127.0.0.1:5088/api/verify", {
  method: "POST",
  headers: { "Content-Type": "application/json" },
  body: JSON.stringify({ name: "Nguyễn Văn An", phone_number: "0901234567" }),
});
const valid = await res.json(); // true | false
```

**Python**

```python
import requests

res = requests.post(
    "http://127.0.0.1:5088/api/verify",
    json={"name": "Nguyễn Văn An", "phone_number": "0901234567"},
    timeout=3,
)
valid = res.json()  # True | False
```

## 2. Kiểm tra tình trạng API

```http
GET http://127.0.0.1:5088/api/health
```

```json
{"status":"ok","service":"GymManagement Auth API","port":5088}
```

## Ghi chú vận hành

- Dữ liệu học viên được lưu trên **MongoDB Atlas** (kết nối cấu hình thủ công trong `%LOCALAPPDATA%\GymManagement\mongodb_config.json` với các trường `ConnectionString`, `DatabaseName`). API truy vấn dữ liệu mới nhất từ MongoDB Atlas tại mỗi lần gọi nên phản ánh ngay thay đổi thêm/sửa/xóa/gia hạn trong ứng dụng.
- ID học viên do MongoDB quản lý (`_id` / `ObjectId`); ứng dụng, UI, API và file Excel không sử dụng ID.
- Relay USB hỗ trợ cả module **USB HID** (không tạo cổng COM) và module **serial CH340**. HID mặc định nhận dạng NOYITO/LCUS VID `5131` PID `2007` (output report `Report ID 0` + 4 byte lệnh: Kênh 1 mở `A0 01 01 A2`, đóng `A0 01 00 A1`; Kênh 2 mở `A0 02 01 A3`, đóng `A0 02 00 A2`) và dòng USBRelay VID `16C0` PID `05DF` / VID `0519` PID `2018` (feature report `FF`/`FD`). Có thể chọn **Kiểu kết nối relay** (Tự động ưu tiên HID, USB HID, hoặc Cổng COM serial), **Kênh 1 / Kênh 2**, cổng COM và làm mới thiết bị tại **Cấu hình & Dữ liệu → 6. Kết nối & kênh relay USB**; lựa chọn được lưu vào `relay_config.json` và áp dụng ngay.
- Module serial CH340 dùng cổng serial (mặc định `9600 8N1`); nếu có nhiều cổng hoặc module dùng lệnh khác, tạo file cấu hình tùy chọn `%LOCALAPPDATA%\GymManagement\relay_config.json`:
  ```json
  {
    "connection": "auto",
    "port": "COM3",
    "channel": 2,
    "baudRate": 9600
  }
  ```
  `"connection"` nhận `"auto"` (mặc định, ưu tiên HID rồi đến cổng COM), `"hid"` hoặc `"serial"`. Có thể để `"port": "auto"` (hoặc bỏ trống) để tự nhận cổng USB. `"channel"` mặc định là `1`; nếu có `openCommandHex`/`closeCommandHex` tùy chỉnh thì lệnh tùy chỉnh được ưu tiên hơn lệnh theo kênh (áp dụng cho cả HID output report và serial).
- Khi đóng cửa sổ bằng nút X hoặc `Alt+F4`, ứng dụng chỉ ẩn xuống khay hệ thống; **ứng dụng và API vẫn tiếp tục chạy ngầm**.
- Nhấp biểu tượng ở khay hệ thống để **Mở ứng dụng** hoặc chọn **Thoát ứng dụng** để dừng hẳn API và thoát tiến trình.
- Có thể bật **Khởi động cùng Windows** trong **Cấu hình & Dữ liệu → 4. Khởi động cùng Windows** (ghi vào `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`).
