# Monopoly Online - Network Programming Project

Đồ án môn **Lập trình mạng** xây dựng game **Cờ Tỷ Phú online** theo mô hình **Client-Server**. Người chơi chạy Unity client, kết nối tới server qua TCP/IP, tạo phòng, tham gia phòng và chơi cùng nhau trong cùng mạng LAN.

## Tính năng chính

- Chơi nhiều người qua mạng LAN bằng kiến trúc Client-Server.
- Server TCP lắng nghe trên port `8080` mặc định.
- Unity client có màn hình nhập IP server:
  - Máy host bấm `Connect Local`.
  - Máy khác nhập IP máy host rồi bấm `Join LAN`.
- Tạo phòng, tham gia phòng, sẵn sàng và bắt đầu game.
- Gameplay Cờ Tỷ Phú: tung xúc xắc, di chuyển, mua đất, trả tiền, sự kiện, thuế, du lịch, nhà tù và kết thúc ván.
- Hiệu ứng UI cho chuyển tiền, popup ô đất/sự kiện và tài nguyên hình ảnh trong game.

## Công nghệ sử dụng

- **Unity 2022.3.62f3** cho client game.
- **.NET 8** cho server, shared models và client WinForms cũ.
- **TCP Socket** cho giao tiếp mạng.
- **Newtonsoft.Json** cho serialize/deserialize dữ liệu gửi qua mạng.
- **TextMeshPro** và Unity UI cho giao diện.

## Cấu trúc dự án

```text
.
├── Monopoly.Server/          # TCP server, quản lý phòng và gameplay
├── Monopoly.Shared/          # Model, constant và dữ liệu dùng chung
├── Monopoly.Client.Unity/    # Unity client chính để chơi game
├── Monopoly.Client/          # WinForms client cũ / phụ trợ
├── MonopolyGame.sln          # Solution .NET
├── RUN.md                    # Ghi chú chạy LAN ngắn gọn
└── README.md                 # Hướng dẫn dự án
```

## Yêu cầu môi trường

- Git
- .NET SDK 8.0
- Unity Hub
- Unity Editor `2022.3.62f3`
- Windows/macOS/Linux có thể chạy server .NET.
- Windows được khuyến nghị khi build/chạy client WinForms cũ.

## Lấy source bằng Git

Clone repository về máy:

```bash
git clone <repository-url>
cd <repository-folder>
```

Luôn lấy bản mới nhất trước khi chạy hoặc sửa code:

```bash
git checkout main
git pull origin main
```

Kiểm tra trạng thái local:

```bash
git status
```

## Build phần .NET

Restore và build toàn bộ solution:

```bash
dotnet restore MonopolyGame.sln
dotnet build MonopolyGame.sln
```

Nếu chỉ cần kiểm tra server:

```bash
dotnet build Monopoly.Server/Monopoly.Server.csproj
```

Chạy test gameplay server:

```bash
dotnet run --project Monopoly.Server/Monopoly.Server.csproj -- --run-tests
```

## Chạy server

Chạy server với port mặc định `8080`:

```bash
dotnet run --project Monopoly.Server/Monopoly.Server.csproj
```

Server sẽ lắng nghe trên `0.0.0.0:8080`, nghĩa là các máy khác trong cùng mạng LAN có thể kết nối nếu firewall cho phép.

Nếu muốn đổi port:

```bash
dotnet run --project Monopoly.Server/Monopoly.Server.csproj -- --port 8081
```

## Chạy Unity client

1. Mở Unity Hub.
2. Chọn **Open**.
3. Chọn thư mục `Monopoly.Client.Unity`.
4. Mở bằng Unity Editor `2022.3.62f3`.
5. Mở scene cần chạy nếu Unity chưa tự mở.
6. Bấm **Play** trong Unity Editor.

Khi vào game, màn hình kết nối server sẽ hiện:

- Nếu đang chơi trên chính máy chạy server: bấm `Connect Local`.
- Nếu chơi từ máy khác trong LAN: nhập IP máy host, giữ port `8080`, rồi bấm `Join LAN`.

IP server đã kết nối thành công sẽ được lưu lại, lần sau game sẽ tự điền sẵn.

## Chơi trên cùng mạng LAN

### Trên máy host

1. Chạy server:

   ```powershell
   dotnet run --project Monopoly.Server/Monopoly.Server.csproj
   ```

2. Lấy IPv4 của máy host:

   ```powershell
   ipconfig
   ```

   Ví dụ IP LAN: `192.168.1.4`.

3. Mở firewall cho port `8080` bằng Windows Terminal chạy quyền Administrator:

   ```powershell
   netsh advfirewall firewall add rule name="Monopoly Server TCP 8080" dir=in action=allow protocol=TCP localport=8080 profile=private
   ```

4. Mở Unity client trên máy host và bấm `Connect Local`.

### Trên máy client khác

1. Kết nối cùng Wi-Fi/LAN với máy host.
2. Mở game Unity client.
3. Nhập IP máy host, ví dụ `192.168.1.4`.
4. Giữ port `8080`.
5. Bấm `Join LAN`.

Nếu không kết nối được, kiểm tra từ máy client:

```powershell
Test-NetConnection 192.168.1.4 -Port 8080
```

Nếu `TcpTestSucceeded: True` thì client đã thấy server.

## Cách chơi cơ bản

1. Chạy server trước.
2. Mỗi người chơi mở Unity client và kết nối tới server.
3. Đăng nhập hoặc vào game theo flow hiện có.
4. Một người tạo phòng.
5. Người chơi khác tham gia phòng.
6. Host bắt đầu ván khi người chơi đã sẵn sàng.
7. Trong game, người chơi lần lượt tung xúc xắc, di chuyển, mua tài sản, trả tiền, xử lý sự kiện và cạnh tranh đến khi ván kết thúc.

## Build game để gửi cho máy khác

Trong Unity:

1. Mở `File > Build Settings`.
2. Chọn target platform phù hợp:
   - Windows: build ra `.exe` và thư mục data đi kèm.
   - macOS: cần cài Mac Build Support hoặc build trực tiếp trên máy Mac.
3. Bấm **Build**.
4. Gửi **cả folder build**, không gửi riêng file `.exe`.

Máy nhận game vẫn cần kết nối được tới server qua LAN hoặc IP server được nhập trong màn hình kết nối.

## Quy trình Git khuyến nghị

Trước khi sửa code:

```bash
git checkout main
git pull origin main
git status
```

Sau khi sửa xong:

```bash
git status
git add <file-can-commit>
git commit -m "feat: describe your change"
git push origin main
```

Không nên commit các file sinh tự động hoặc build tạm như:

- `.tmp/`
- `.codex/`
- `Library/`
- `Temp/`
- `obj/`
- `bin/`
- Folder build Unity như `Client_2/`

Với file Unity, nên commit cả file asset và file `.meta` tương ứng.

## Lỗi thường gặp

### Client không kết nối được server

- Kiểm tra server đang chạy.
- Kiểm tra máy host và client cùng mạng LAN.
- Kiểm tra IP máy host nhập đúng chưa.
- Mở firewall cho port `8080`.
- Dùng `Test-NetConnection <host-ip> -Port 8080` để kiểm tra.

### Unity thiếu package hoặc lỗi TextMeshPro

- Mở project bằng đúng Unity version `2022.3.62f3`.
- Chờ Unity import lại asset.
- Kiểm tra package `com.unity.nuget.newtonsoft-json`, TextMeshPro và Unity UI.

### Build macOS không có trong Unity trên Windows

- Cài thêm module **Mac Build Support** trong Unity Hub, hoặc clone project sang máy Mac và build trực tiếp bằng Unity trên macOS.

## Thành viên thực hiện

- **Hồ Lê Anh Trường** - 24521892
- **Trần Đình Thi** - 24521656
- **Nguyễn Hoàng Nam** - 24521111
