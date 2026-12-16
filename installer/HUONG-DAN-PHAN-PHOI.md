# Hướng dẫn phân phối nhiều máy & Tự động cập nhật (Auto-Update)

Hệ thống cập nhật tự động của **AutoCAD MEP/ELV AI v2.1** sử dụng mô hình chuẩn: **GitHub Releases (miễn phí 100%)** hoặc bất kỳ Web Server nào.

---

## Phần 1: Thiết lập kênh cập nhật trên GitHub (chỉ làm 1 lần)

1. Tạo một repository trên GitHub (ví dụ: `ten-ban/autocad-mep-ai-releases`, để chế độ **Public** để mọi máy tải được không cần đăng nhập GitHub).
2. Khi bạn muốn phát hành bản mới (VD `v2.1.0`), chạy lệnh PowerShell sau tại thư mục dự án:
   ```powershell
   .\installer\build-release.ps1 `
     -Version "2.1.0" `
     -DownloadBaseUrl "https://github.com/TEN_CUA_BAN/autocad-mep-ai-releases/releases/download/v2.1.0" `
     -ReleaseNotes "Cập nhật tính năng mới..."
   ```
3. Script sẽ tự tạo sẵn 2 file trong thư mục `releases\v2.1.0\`:
   * `AutoCADMepAi-v2.1.0.zip`
   * `version.json` (đã tính sẵn mã bảo mật `SHA-256`)
4. Lên GitHub repo của bạn:
   * Vào **Releases** → **Draft a new release** → Tag `v2.1.0` → đính kèm file `AutoCADMepAi-v2.1.0.zip` → bấm **Publish release**.
   * Upload file `version.json` lên nhánh `main` của repo.
   * Lấy link raw của `version.json`, có dạng:
     `https://raw.githubusercontent.com/TEN_CUA_BAN/autocad-mep-ai-releases/main/version.json`

---

## Phần 2: Cài đặt lên nhiều máy (1-click `.exe`)

1. Tải và cài **Inno Setup** (miễn phí): https://jrsoftware.org/isdl.php
2. Mở file `installer\AutoCADMepAi-Setup.iss` bằng Inno Setup → bấm **Build → Compile**.
3. Bạn sẽ nhận được 1 file cài đặt duy nhất:
   `releases\v2.1.0\Setup-AutoCAD-MEP-AI-v2.1.0.exe`
4. Gửi file `.exe` đó cho tất cả máy nhân viên / khách hàng:
   * Bấm *Next → Install → Finish* (không cần quyền Admin, tự động nạp vào AutoCAD 2021–2024).
   * Mở AutoCAD → vào tab **MEP/ELV AI** → mở **Cài đặt** → dán link raw `version.json` vào ô **URL cập nhật tự động** → bấm **Lưu cài đặt**.

---

## Phần 3: Khi bạn ra bản mới (VD `v2.2.0`)

1. Đổi `CurrentVersion = "2.2.0"` trong `Services\UpdateService.cs`.
2. Chạy lại `build-release.ps1 -Version "2.2.0" ...`.
3. Upload `AutoCADMepAi-v2.2.0.zip` lên GitHub Releases (`v2.2.0`) và cập nhật file `version.json` mới lên nhánh `main`.
4. **Tất cả các máy đã cài** khi mở AutoCAD lên sẽ tự hiện **thanh màu xanh "Có bản cập nhật mới v2.2.0"** → người dùng bấm **`Cập nhật ngay`** → đóng AutoCAD là máy tự cập nhật trong 2 giây!
