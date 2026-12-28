# Ti Toolbox

Tiếng Việt | [English](README.en.md)

Ti Toolbox giúp bạn thiết lập Windows nhanh hơn: cài nhiều ứng dụng một lượt, bật tắt các tính năng của Windows và mở nhanh các trang cài đặt.

[Discord](https://discord.gg/VPP2HYTmg) · [GitHub](https://github.com/VuHoang0504)

![Trang chủ của Ti Toolbox](docs/home.png)

## Tính năng

- **Phần mềm:** chọn trong 251 ứng dụng, chia thành 10 mục như Trình duyệt, Lập trình, Trò chơi, rồi cài tất cả bằng một nút. Có thanh chọn mục, ô tìm kiếm và lọc ứng dụng đã cài.
- **Yêu thích:** đánh dấu sao những ứng dụng hay dùng để tìm lại nhanh. Cần đăng nhập.
- **Cấu hình chung:** 26 công tắc cho Windows Update, tính năng AI, chia sẻ tệp, vị trí, ngủ đông, Game Bar và nhiều mục khác.
- **Tinh chỉnh giao diện:** 28 tùy chọn cho menu Start, menu chuột phải, File Explorer, hiệu ứng chuyển động và màn hình khóa.
- **Cài đặt Windows:** 18 lối tắt tới các trang cài đặt của Windows.
- **Tài khoản:** đăng nhập bằng Google hoặc email để giữ mục yêu thích, giao diện và ngôn ngữ trên mọi máy. Không đăng nhập vẫn dùng được ứng dụng.
- **Ngôn ngữ và giao diện:** tiếng Việt, tiếng Anh, tiếng Trung giản thể; nền sáng hoặc tối.

![Trang cài phần mềm](docs/software.png)

## Yêu cầu

- Windows 11, hoặc Windows 10 phiên bản 2004 trở lên, loại 64-bit.
- Quyền quản trị viên, vì ứng dụng thay đổi cài đặt Windows.
- winget để cài phần mềm. Windows 11 và Windows 10 bản mới đã có sẵn.

## Cách dùng

1. Mở `TiToolbox.exe`. Bản một file dùng được ngay, không cần cài thêm gì; lần đầu mở sẽ lâu hơn vì ứng dụng tự giải nén.
2. Bấm **Yes** khi Windows hỏi quyền quản trị.
3. Đổi ngôn ngữ ở **Settings → Language**.

File `.exe` chưa có chữ ký số, nên Windows SmartScreen có thể cảnh báo khi bạn tải ứng dụng từ Internet. Chỉ chạy bản lấy từ nguồn bạn tin tưởng.

## Lưu ý an toàn

- Đây là phiên bản 0.1.0. Hãy tạo điểm khôi phục Windows trước khi đổi nhiều cài đặt.
- Nếu một thay đổi bị lỗi giữa chừng, ứng dụng trả lại giá trị cũ và báo lý do.
- Ứng dụng hỏi lại trước khi tắt Windows Update, System Restore, Windows Hello và CPU idling.
- Một số thay đổi chỉ có tác dụng sau khi khởi động lại Explorer, đăng xuất hoặc khởi động lại máy. Ứng dụng sẽ nhắc bạn.
- **Khởi động lại Explorer** sẽ đóng các cửa sổ thư mục và dừng việc sao chép tệp đang chạy.

## Dữ liệu của bạn

Nhật ký thay đổi chỉ nằm trên máy bạn, trong `%LOCALAPPDATA%\TiToolbox`.

- **Tài khoản online** (khi bản bạn dùng có cấu hình Firebase): Google Firebase lưu email, mật khẩu đã băm, mục yêu thích, giao diện và ngôn ngữ. Máy bạn giữ một bản sao để dùng khi mất mạng. Đăng nhập bằng Google thì không có mật khẩu nào được lưu. Quên mật khẩu thì đặt lại qua email. Nút **Xóa tài khoản** xóa dữ liệu cả trên mạng và trên máy đang dùng.
- **Tài khoản trên máy** (khi không có cấu hình Firebase): không có gì được gửi đi. Mật khẩu được lưu dưới dạng băm và không khôi phục được nếu quên.

Tài khoản dùng để tách thiết lập của từng người, không phải để bảo vệ dữ liệu trước người khác dùng chung tài khoản Windows.

Xem đầy đủ trong [Chính sách quyền riêng tư](PRIVACY.md).

## Dành cho người phát triển

Viết bằng C#, .NET 10 và WinUI 3. Cần .NET 10 SDK trở lên.

```powershell
dotnet test tests\TiToolbox.Core.Tests                   # chạy test
dotnet build src\TiToolbox                               # Debug: không cần quyền quản trị, nhiều công tắc bị khóa
dotnet publish src\TiToolbox -c Release -o publish       # Release: yêu cầu quyền quản trị
dotnet publish src\TiToolbox -c Release -p:PublishProfile=OneFile   # một file để chia sẻ: dist\TiToolbox.exe
```

Muốn dùng bản trong `publish` trên máy khác thì chép cả thư mục. File trong `dist` đã gồm mọi thứ, kể cả `firebase.json` trên máy bạn lúc build, nên người dùng đăng nhập được ngay.

| Thư mục | Nội dung |
| --- | --- |
| `src\TiToolbox` | Giao diện, danh sách ứng dụng, bản dịch |
| `src\TiToolbox.Core` | Công tắc, cài đặt qua winget, tài khoản |
| `tests\TiToolbox.Core.Tests` | Test tự động |

### Bật tài khoản online (Firebase)

Gói miễn phí **Spark** là đủ, không cần thêm thẻ thanh toán.

1. Tạo dự án tại [console.firebase.google.com](https://console.firebase.google.com).
2. Mở **Authentication → Sign-in method** và bật **Email/Password**.
3. Mở **Firestore Database**, bấm **Create database**, giữ tên `(default)` và chọn **production mode**.
4. Trong Firestore, mở thẻ **Rules**, thay toàn bộ bằng nội dung file `firestore.rules` rồi bấm **Publish**. Đừng bỏ qua bước này: các quy tắc này giữ cho mỗi người chỉ xem được dữ liệu của mình.
5. Mở **Project settings**, thêm một **Web app** nếu chưa có, rồi chép `projectId` và `apiKey` vào `Assets\firebase.json`. Chưa có file này thì sao chép từ `firebase.example.json`.

`apiKey` chỉ cho biết đây là dự án nào nên được phép nằm trong ứng dụng. Không bao giờ đưa file **service account** vào ứng dụng hoặc lên GitHub. Để trống `firebase.json` thì tài khoản nằm trên từng máy.

**Thêm nút "Tiếp tục với Google"** (không bắt buộc):

1. Trong Firebase, mở **Authentication → Sign-in method → Add new provider → Google**, bật lên, chọn email hỗ trợ rồi bấm **Save**.
2. Mở [Google Cloud: Clients](https://console.cloud.google.com/auth/clients), chọn đúng dự án Firebase, bấm **Create client** và chọn loại **Desktop app**.
3. Chép **Client ID** (kết thúc bằng `.apps.googleusercontent.com`) vào `googleClientId`, và **Client secret** vào `googleClientSecret` trong `firebase.json`. Để trống `googleClientId` thì nút không hiện.
4. Ở mục **Audience** của trang đó, trạng thái phải là **In production**. Nếu là **Testing**, chỉ những người bạn thêm vào danh sách thử mới đăng nhập được.

Người dùng đăng nhập trong trình duyệt của họ, nên ứng dụng không thấy mật khẩu Google. Google bắt buộc có Client secret khi đổi mã đăng nhập, nhưng không coi nó là bí mật với loại **Desktop app**, vì ai có ứng dụng cũng đọc được. Dù vậy, đừng đưa `firebase.json` lên GitHub.

### Thêm ứng dụng hoặc đổi link

Sửa file trong `src\TiToolbox\Assets` rồi publish lại, hoặc sửa thẳng bản trong `publish\Assets`.

- `links.json`: link `https://` cho thẻ GitHub và Discord. Để trống thì thẻ hiện "Sắp có".
- `software.json`: danh sách ứng dụng. Tìm id bằng lệnh `winget search <tên>`. `category` là tên mục bằng tiếng Anh, ví dụ `Browsers`.

| Trường | Ý nghĩa |
| --- | --- |
| `name`, `id` | Tên hiển thị và id winget chính xác (bắt buộc) |
| `source` | `winget` (mặc định) hoặc `msstore` |
| `icon` | Tên file PNG trong `Assets\Apps`, không ghi `.png`. Không có thì hiện chữ cái đầu |
| `color` | Màu ô nền phía sau logo hoặc chữ cái, ví dụ `#4285F4` |
| `note` | Dòng mô tả ngắn dưới tên |
| `detect` | Phần đầu của tên trong danh sách ứng dụng đã cài của Windows, khi winget không nhận ra ứng dụng |
| `interactive` | `true` để hiện trình cài đặt của ứng dụng, ví dụ để chọn thành phần của Visual Studio |
| `runDownload` | `true` khi winget chỉ tải trình cài đặt về, như Roblox: Ti Toolbox sẽ mở nó |
| `runAsUser` | `true` cho trình cài đặt không chịu chạy bằng quyền quản trị |

### Thêm công tắc

Thêm một mục vào `src\TiToolbox.Core\Tweaks\TweakCatalog.cs`. `RegistryOperation` nhận giá trị khi bật và khi tắt; `null` nghĩa là không có giá trị đó. Công tắc hiện là tắt khi có một thao tác với `Decides = true` đang ở trạng thái tắt. Với tính năng Windows tắt sẵn, đặt `OffByDefault = true`. `Choices` hiện danh sách lựa chọn thay cho công tắc.

Để thử công tắc mà không thay đổi Windows, đặt hai biến sau rồi mở bản Debug. Cách này chỉ áp dụng cho công tắc dùng registry, không gồm dịch vụ và nguồn điện. Thử xong thì xóa khóa registry đó.

```powershell
$env:TITOOLBOX_SANDBOX = 'Software\TiToolbox.Tests\try'
$env:TITOOLBOX_DATA = "$env:TEMP\TiToolbox.try"
```

### Sửa hoặc thêm bản dịch

Mỗi ngôn ngữ có một file trong `src\TiToolbox\Assets\Languages`, ghép câu tiếng Anh với bản dịch. Câu chưa dịch sẽ hiện bằng tiếng Anh, và test sẽ liệt kê ra. Giữ nguyên các chỗ như `{0}`. Ngôn ngữ mới cần thêm vào `AppLanguage`, `Loc.TagOf` và danh sách ở trang Settings.

Trong code, viết chữ bằng `Loc.T("Text")`; trong XAML, `{services:T Key='Text'}`.

## Ghi công

- Bố cục lấy cảm hứng từ [Atlas Toolbox](https://github.com/Atlas-OS/atlas-toolbox); không dùng code hay hình ảnh của họ.
- Biểu tượng GitHub và Discord ở trang chủ lấy từ [Simple Icons](https://simpleicons.org) (CC0).
- Logo ứng dụng thuộc về chủ sở hữu của chúng. Ti Toolbox không liên kết với các hãng này.
