using System;
using System.Collections.Generic;
using System.Linq;

namespace AutoCADMepAi.Services
{
    /// <summary>
    /// Kho tra cứu nhanh Tiêu chuẩn / Quy chuẩn Việt Nam (TCVN / QCVN) cho kỹ sư MEP/ELV ngay trong AutoCAD.
    /// </summary>
    public static class TcvnKnowledgeService
    {
        private class StandardEntry
        {
            public string Code;
            public string Title;
            public string[] Keywords;
            public string Summary;
        }

        private static readonly List<StandardEntry> Standards = new List<StandardEntry>
        {
            new StandardEntry
            {
                Code = "TCVN 5738:2021",
                Title = "Hệ thống báo cháy tự động — Yêu cầu kỹ thuật",
                Keywords = new[] { "5738", "bao chay", "báo cháy", "dau bao", "đầu báo", "khoi", "khói", "nhiet", "nhiệt", "nut nhan", "nút nhấn", "chuong", "chuông" },
                Summary =
                    "• Đầu báo khói (trần <= 3.5m): diện tích bảo vệ <= 85 m², khoảng cách giữa 2 đầu báo <= 9.0 m, cách tường <= 4.5 m (bán kính bảo vệ thực tế thường lấy ~5.5 m).\n" +
                    "• Đầu báo khói (trần 3.5–6.0m): diện tích <= 70 m², khoảng cách <= 8.5 m, cách tường <= 4.0 m.\n" +
                    "• Đầu báo nhiệt (trần <= 3.5m): diện tích <= 25 m², khoảng cách <= 5.0 m, cách tường <= 2.5 m.\n" +
                    "• Nút nhấn báo cháy khẩn cấp: lắp cao 1.4 m ± 0.2 m so với sàn, khoảng cách giữa 2 nút nhấn <= 45 m (trong nhà), đặt trên lối thoát nạn.\n" +
                    "• Khoảng cách từ đầu báo đến miệng gió điều hòa >= 1.5 m; cách tường/dầm cao > 0.4 m tối thiểu 0.5 m."
            },
            new StandardEntry
            {
                Code = "QCVN 06:2022/BXD",
                Title = "Quy chuẩn kỹ thuật quốc gia về An toàn cháy cho nhà và công trình",
                Keywords = new[] { "qcvn 06", "06", "pccc", "exit", "thoat nan", "thoát nạn", "chong chay", "chống cháy", "cap chong chay", "cáp chống cháy" },
                Summary =
                    "• Đèn chỉ dẫn thoát nạn (EXIT) và chiếu sáng sự cố phải có nguồn dự phòng hoạt động tối thiểu 120 phút (hoặc theo bậc chịu lửa công trình).\n" +
                    "• Độ rọi chiếu sáng sự cố trên lối thoát nạn tối thiểu 1 Lux (tâm lối đi) và tại cầu thang >= 10 Lux.\n" +
                    "• Cáp cấp nguồn cho hệ thống PCCC (bơm chữa cháy, quạt tăng áp/hút khói, báo cháy, đèn EXIT) phải là cáp chống cháy đạt chuẩn duy trì mạch (thường 90–120 phút)."
            },
            new StandardEntry
            {
                Code = "TCVN 7114-1:2008",
                Title = "Chiếu sáng nơi làm việc trong nhà (Độ rọi tiêu chuẩn Lux)",
                Keywords = new[] { "7114", "lux", "do roi", "độ rọi", "chieu sang", "chiếu sáng", "den", "đèn", "van phong", "văn phòng", "hanh lang", "hành lang" },
                Summary =
                    "• Văn phòng làm việc / Phòng thiết kế: 500 Lux (UGR <= 19, Ra >= 80).\n" +
                    "• Phòng họp / Lớp học / Thư viện: 300 – 500 Lux.\n" +
                    "• Hành lang / Cầu thang / Sảnh chờ: 100 – 150 Lux.\n" +
                    "• Nhà vệ sinh / Kho kỹ thuật: 150 – 200 Lux.\n" +
                    "• Nhà xưởng lắp ráp tinh: 500 Lux; Nhà xưởng gia công thường: 300 Lux.\n" +
                    "• Công thức tính số bộ đèn: N = (E × S) / (Φ × UF × MF) — trong đó E là độ rọi (Lux), S diện tích (m²), Φ quang thông 1 bộ đèn (Lumen), UF ≈ 0.65, MF ≈ 0.80."
            },
            new StandardEntry
            {
                Code = "TCVN 9206:2012 & TCVN 9207:2012",
                Title = "Đặt thiết bị điện & đường dẫn điện trong nhà ở và công trình công cộng",
                Keywords = new[] { "9206", "9207", "dien", "điện", "phu tai", "phụ tải", "cb", "mcb", "mccb", "cap", "cáp", "o cam", "ổ cắm", "he so dong thoi", "ks" },
                Summary =
                    "• Mạch chiếu sáng: dây tối thiểu Cu/PVC 1.5 mm², CB 10A (tối đa ~20 đèn hoặc 2000W/nhánh).\n" +
                    "• Mạch ổ cắm: dây tối thiểu Cu/PVC 2.5 mm² + dây tiếp địa PE 2.5 mm², CB 16A–20A (có RCBO/RCD 30mA cho khu ẩm ướt/WC).\n" +
                    "• Độ sụt áp cho phép từ trạm biến áp đến điểm cuối: <= 3% cho chiếu sáng và <= 5% cho động lực.\n" +
                    "• Hệ số đồng thời tham khảo (Ks): Chiếu sáng 0.85–1.0; Ổ cắm 0.5–0.7; Điều hòa 0.75–0.85."
            },
            new StandardEntry
            {
                Code = "TCVN 10251:2013",
                Title = "Hệ thống cáp cấu trúc thông tin trong tòa nhà (LAN / ELV)",
                Keywords = new[] { "10251", "lan", "mang", "mạng", "cat6", "camera", "cctv", "wifi", "wi-fi", "rack", "switch", "poe", "elv" },
                Summary =
                    "• Chiều dài tối đa 1 tuyến cáp đồng Cat5e/Cat6/Cat6A (Permanent Link): <= 90 m (+ 10 m dây nhảy Patch Cord = tổng <= 100 m).\n" +
                    "• Tủ Rack tầng nên bố trí tại vị trí trung tâm sao cho bán kính kéo cáp <= 90 m; đường trục đứng giữa các tủ Rack dùng cáp quang Single-mode/Multi-mode (>= 4FO).\n" +
                    "• Khoảng cách tách song song giữa cáp mạng ELV không chống nhiễu (UTP) và cáp điện lực 220/380V tối thiểu 150–300 mm (hoặc đi máng/ống thép có vách ngăn tiếp địa).\n" +
                    "• Switch PoE nên chọn dư tối thiểu 20% số port và 25% công suất nguồn PoE."
            }
        };

        public static object Lookup(string query)
        {
            var q = (query ?? "").Trim().ToLowerInvariant();
            if (string.IsNullOrWhiteSpace(q))
            {
                return new
                {
                    availableStandards = Standards.Select(s => new { s.Code, s.Title }).ToList(),
                    note = "Nhập từ khóa (VD: TCVN 5738, độ rọi văn phòng, cáp Cat6, chọn dây ổ cắm...) để tra cứu chi tiết."
                };
            }

            var matched = Standards
                .Where(s =>
                    s.Code.ToLowerInvariant().Contains(q) ||
                    s.Title.ToLowerInvariant().Contains(q) ||
                    s.Keywords.Any(k => q.Contains(k) || k.Contains(q)))
                .Select(s => new { s.Code, s.Title, s.Summary })
                .ToList();

            if (matched.Count == 0)
            {
                return new
                {
                    query,
                    matches = Standards.Select(s => new { s.Code, s.Title, s.Summary }).ToList()
                };
            }

            return new { query, matches = matched };
        }
    }
}
