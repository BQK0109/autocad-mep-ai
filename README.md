# AutoCAD 2023 MEP/ELV AI Assistant (v1.2)

Plugin tích hợp **Khung Chat AI trực tiếp bên trong AutoCAD 2023** cho kỹ sư Tư vấn Thiết kế MEP / ELV, hỗ trợ đổi linh hoạt giữa **Gemini**, **OpenAI** và **Claude**.

## Điểm nổi bật bản v1.2
1. **Bóc khối lượng BOQ thông minh:** Đếm Block, Dynamic Block và cả Nested Block/Xref; mặc định tự lọc bỏ Layer kiến trúc/khung tên; có nút **Mở file Excel (BOQ)** ngay dưới câu trả lời.
2. **Kiểm tra lỗi QA/QC tốc độ cao:** Tối ưu thuật toán lưới tọa độ O(N) chống khựng trên bản vẽ lớn, khoanh tròn màu đỏ trên Layer `MEP_AI_QA_ISSUES`, kèm nút **Zoom lỗi 1/N → Lỗi tiếp** ngay trong khung Chat.
3. **Vẽ Sơ đồ nguyên lý chuyên nghiệp:** Khung viền đôi, phân màu theo cấp thiết bị (Trung tâm → Tủ tầng/Switch → Thiết bị cuối), chấm đầu nối dây, tự động Zoom vào sơ đồ vừa vẽ, `Ctrl+Z` hoàn tác trong 1 bước.
4. **Giao diện Markdown đẹp:** Hiển thị chữ in đậm, danh sách, bảng có kẻ ô gọn gàng.
5. **Tự động nạp khi mở AutoCAD (không cần `NETLOAD`):** Chạy 1 lần file `CaiDat-TuDongNap-AutoCAD2023.bat`.

## Cách cài đặt tự động nạp (Khuyên dùng)
1. **Tắt AutoCAD 2023** nếu đang mở.
2. Nhấp đúp file [CaiDat-TuDongNap-AutoCAD2023.bat](CaiDat-TuDongNap-AutoCAD2023.bat) để tự động cài gói `.bundle` vào `%APPDATA%\Autodesk\ApplicationPlugins\AutoCADMepAi.bundle`.
3. Mở lại **AutoCAD 2023** (nếu hiện hỏi bảo mật lần đầu thì chọn **Always Load**) → gõ lệnh **`MEPAI`** là dùng ngay!
