using System;
using System.Collections.Generic;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AutoCADMepAi.Services;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.Windows;
using AcadApp = Autodesk.AutoCAD.ApplicationServices.Application;

namespace AutoCADMepAi.UI
{
    public static class RibbonBuilder
    {
        private const string TabId = "MEPAI_RIBBON_TAB";
        private static bool _initialized;

        private static readonly List<Action> _localizeActions = new List<Action>();

        // Bảng màu Polaris Navy Accent theo HTML mẫu (#174374 -> #2B6CB0, viền #63B3ED)
        private static readonly Color PolarisStart = Color.FromRgb(0x17, 0x43, 0x74);
        private static readonly Color PolarisEnd = Color.FromRgb(0x2B, 0x6C, 0xB0);
        private static readonly Color PolarisBorder = Color.FromRgb(0x63, 0xB3, 0xED);
        private static readonly Color IconWhite = Color.FromRgb(0xF8, 0xFA, 0xFC);

        public static void Register()
        {
            LocalizationService.LanguageChanged -= OnLanguageChanged;
            LocalizationService.LanguageChanged += OnLanguageChanged;

            if (ComponentManager.Ribbon != null)
            {
                BuildTab();
            }
            else
            {
                ComponentManager.ItemInitialized += OnComponentManagerItemInitialized;
                AcadApp.Idle += OnApplicationIdle;
            }
        }

        private static void OnLanguageChanged(string lang)
        {
            foreach (var act in _localizeActions)
            {
                try { act(); } catch { }
            }
        }

        private static void OnComponentManagerItemInitialized(object sender, RibbonItemEventArgs e)
        {
            if (ComponentManager.Ribbon != null)
            {
                ComponentManager.ItemInitialized -= OnComponentManagerItemInitialized;
                AcadApp.Idle -= OnApplicationIdle;
                BuildTab();
            }
        }

        private static void OnApplicationIdle(object sender, EventArgs e)
        {
            if (ComponentManager.Ribbon != null)
            {
                AcadApp.Idle -= OnApplicationIdle;
                ComponentManager.ItemInitialized -= OnComponentManagerItemInitialized;
                BuildTab();
            }
        }

        public static void BuildTab()
        {
            if (_initialized) return;
            var ribbon = ComponentManager.Ribbon;
            if (ribbon == null) return;

            foreach (var existing in ribbon.Tabs)
            {
                if (existing.Id == TabId)
                {
                    _initialized = true;
                    return;
                }
            }

            _localizeActions.Clear();

            var tab = new RibbonTab
            {
                Title = "MEP/ELV AI",
                Id = TabId
            };

            // Panel 1: Trợ lý AI
            var p1 = CreatePanel("Trợ lý AI", "AI Assistant");
            p1.Items.Add(CreateVectorButton("MEPAI_BTN_CHAT", "Chat AI\nMEP/ELV", "AI Chat\nMEP/ELV", "MEPAI",
                "Mở khung Chat AI tích hợp bên phải AutoCAD.",
                "Open the embedded AI Chat panel on the right side of AutoCAD.", "chat"));
            tab.Panels.Add(new RibbonPanel { Source = p1 });

            // Panel 2: BOQ & Tính toán
            var p2 = CreatePanel("BOQ & Tính toán", "BOQ & Calc");
            p2.Items.Add(CreateVectorButton("MEPAI_BTN_BOQ", "Bóc BOQ\n(.xlsx)", "Extract BOQ\n(.xlsx)", "MEPAI_BOQ",
                "Bóc khối lượng MEP/ELV theo Mapping công ty và xuất Excel (.xlsx) 3 Sheet.",
                "Extract MEP/ELV quantities using Company Mapping and export a 3-sheet Excel (.xlsx).", "boq"));

            p2.Items.Add(CreateVectorButton("MEPAI_BTN_MAPPING", "Mapping\nBlock", "Block\nMapping", "MEPAI_MAPPING",
                "Mở bảng từ điển Mapping Block chuẩn công ty (tên Block CAD ↔ tên BOQ).",
                "Open the Company Block Mapping dictionary (CAD Block ↔ Standard BOQ name).", "mapping"));

            p2.Items.Add(CreateVectorButton("MEPAI_BTN_LOAD", "Phụ tải\nTủ điện", "Load\nSchedule", "MEPAI_LOAD",
                "Tự lập Bảng phụ tải Tủ điện (TCVN 9206) ra Excel: công suất, Ks, CB & cáp.",
                "Generate an Electrical Load Schedule (.xlsx) with kW, Ks, breaker & cable sizing.", "load"));

            p2.Items.Add(CreateVectorButton("MEPAI_BTN_ELVCALC", "Cấu hình\nhệ ELV", "ELV\nSizing", "MEPAI_ELVCALC",
                "Tính băng thông Camera, ổ cứng NVR 30 ngày, Switch PoE (+20%), Amply PA & UPS.",
                "Calculate CCTV bandwidth, 30-day NVR storage, PoE Switch (+20%), PA Amp & UPS.", "elv"));

            p2.Items.Add(CreateVectorButton("MEPAI_BTN_SPEC", "Thuyết minh\n(.docx)", "Design Spec\n(.docx)", "MEPAI_SPEC",
                "Xuất Thuyết minh Thiết kế Word (.docx) đồng bộ số liệu BOQ, Phụ tải & ELV.",
                "Export a technical Design Specification Word (.docx) synced with BOQ & calculations.", "doc"));
            tab.Panels.Add(new RibbonPanel { Source = p2 });

            // Panel 3: Tự động hóa Bản vẽ
            var p3 = CreatePanel("Tự động hóa Bản vẽ", "Drawing Automation");
            p3.Items.Add(CreateVectorButton("MEPAI_BTN_AUTOTAG", "Đánh số\nAuto-Tag", "Auto\nTagging", "MEPAI_AUTOTAG",
                "Tự động đánh số thiết bị từ trên xuống dưới, trái sang phải (CAM-01, SD-01...).",
                "Automatically number devices top-to-bottom, left-to-right (CAM-01, SD-01...).", "tag"));

            p3.Items.Add(CreateVectorButton("MEPAI_BTN_BLOCKS", "Thư viện\nBlock chuẩn", "Block\nLibrary", "MEPAI_BLOCKS",
                "Mở Thư viện 12 Block MEP/ELV chuẩn Polaris có sẵn Attribute ID & Layer.",
                "Open the 12-device Polaris Standard MEP/ELV Block Library with ID attributes.", "block"));

            p3.Items.Add(CreateVectorButton("MEPAI_BTN_LUX", "Tính Lux &\nRải đèn", "Lux Calc &\nArray", "MEPAI_LUX",
                "Tính độ rọi Lux theo TCVN 7114, gợi ý lưới Cột × Hàng và liên kết sang Rải đèn.",
                "Calculate illuminance (Lux) per TCVN 7114 and launch the Light Array grid.", "lux"));

            p3.Items.Add(CreateVectorButton("MEPAI_BTN_ARRAY", "Rải đèn\ntheo phòng", "Room\nArray", "MEPAI_ARRAY",
                "Rải đèn/thiết bị theo lưới hàng × cột trong phòng (khung chữ nhật hoặc Polyline).",
                "Array lights/devices inside a rectangular or Polyline room boundary.", "array"));

            p3.Items.Add(CreateVectorButton("MEPAI_BTN_WIRE", "Nối dây\ntự động", "Auto\nWiring", "MEPAI_WIRE",
                "Tự động nối dây cho nhóm đèn, đầu báo cháy, loa PA theo đường ngắn nhất.",
                "Auto-connect lights, fire detectors, or speakers using shortest path routing.", "wire"));

            p3.Items.Add(CreateVectorButton("MEPAI_BTN_COVERAGE", "Vùng phủ\nĐiểm mù", "Coverage\nCheck", "MEPAI_COVERAGE",
                "Vẽ vùng phủ Đầu báo cháy (5.5m), Wi-Fi (12m), hình quạt Camera (90°/15m).",
                "Draw coverage circles/cones for Fire Alarm, Wi-Fi AP, and CCTV Cameras.", "coverage"));

            p3.Items.Add(CreateVectorButton("MEPAI_BTN_LEGEND", "Vẽ bảng\nLegend", "Auto\nLegend", "MEPAI_LEGEND",
                "Tự động vẽ Bảng chú giải ký hiệu thiết bị có chèn Block thật.",
                "Automatically draw a Device Legend table with scaled real Block symbols.", "legend"));

            p3.Items.Add(CreateVectorButton("MEPAI_BTN_SCHEMATIC", "Vẽ Sơ đồ\nNguyên lý", "Single-Line\nSchematic", "MEPAI_SCHEMATIC",
                "Vẽ tự động sơ đồ nguyên lý hệ thống ELV/MEP phân cấp.",
                "Automatically generate hierarchical MEP/ELV single-line schematics.", "schematic"));
            tab.Panels.Add(new RibbonPanel { Source = p3 });

            // Panel 4: Kiểm soát Hồ sơ
            var p4 = CreatePanel("Kiểm soát Hồ sơ", "Document Control");
            p4.Items.Add(CreateVectorButton("MEPAI_BTN_QAQC", "Kiểm tra\nQA/QC", "QA/QC\nCheck", "MEPAI_QAQC",
                "Quét lỗi bản vẽ (Block trùng, sai Layer 0/Defpoints, thiếu Attribute, nét rác).",
                "Scan drawing for duplicate blocks, wrong layers, empty attributes & zero-length lines.", "qaqc"));

            p4.Items.Add(CreateVectorButton("MEPAI_BTN_DIFF", "So sánh\nRev1/Rev2", "Compare\nRev1/Rev2", "MEPAI_DIFF",
                "So sánh bản vẽ hiện tại với file .dwg cũ (Xanh: thêm, Đỏ: xóa, Vàng: dịch) + Excel.",
                "Compare current drawing against an older Rev 1 DWG + export Excel diff report.", "diff"));

            p4.Items.Add(CreateVectorButton("MEPAI_BTN_CLEAN", "Dọn &\nChuẩn Layer", "Clean &\nFix Layers", "MEPAI_CLEAN",
                "1-click đưa Block sai Layer về đúng Layer hệ thống + xóa nét vẽ đè trùng.",
                "1-click move misplaced blocks to standard system layers + remove duplicate lines.", "clean"));

            p4.Items.Add(CreateVectorButton("MEPAI_BTN_BATCHPDF", "In PDF\nhàng loạt", "Batch\nPlot PDF", "MEPAI_BATCHPDF",
                "Quét tất cả khung tên trong ModelSpace và tự động xuất hàng loạt file PDF.",
                "Scan all titleblocks in ModelSpace and batch export named PDF sheets.", "pdf"));

            p4.Items.Add(CreateVectorButton("MEPAI_BTN_CLEARQA", "Xóa khoanh\nlỗi QA", "Clear QA\nMarks", "MEPAI_CLEARQA",
                "Xóa toàn bộ vòng tròn đánh dấu lỗi trên Layer MEP_AI_QA_ISSUES.",
                "Clear all QA/QC highlight circles on layer MEP_AI_QA_ISSUES.", "clear"));
            tab.Panels.Add(new RibbonPanel { Source = p4 });

            // Panel 5: Ngôn ngữ VI/EN, Góp ý & Logo to Polaris Consultants (bên phải cùng thanh Ribbon)
            var p5 = CreatePanel("Polaris Consultants", "Polaris Consultants");

            p5.Items.Add(CreateVectorButton("MEPAI_BTN_LANG", "Ngôn ngữ\nVI / EN", "Language\nEN / VI", "MEPAI_LANG",
                "Chuyển đổi ngay giữa Tiếng Việt và Tiếng Anh cho toàn bộ giao diện PolaMEP.",
                "Instantly switch PolaMEP UI between English and Vietnamese.", "lang"));

            p5.Items.Add(CreateVectorButton("MEPAI_BTN_FEEDBACK", "Góp ý &\nHỗ trợ", "Feedback &\nSupport", "MEPAI_FEEDBACK",
                "Gửi góp ý tính năng hoặc báo lỗi về email contact@polarisconsultants.com.vn.",
                "Send feature feedback or bug reports to contact@polarisconsultants.com.vn.", "mail"));

            p5.Items.Add(CreateBigBrandBannerGallery());

            tab.Panels.Add(new RibbonPanel { Source = p5 });

            ribbon.Tabs.Add(tab);
            _initialized = true;
        }

        private static RibbonPanelSource CreatePanel(string titleVi, string titleEn)
        {
            var src = new RibbonPanelSource { Title = LocalizationService.T(titleVi, titleEn) };
            _localizeActions.Add(() => src.Title = LocalizationService.T(titleVi, titleEn));
            return src;
        }

        private static RibbonButton CreateVectorButton(
            string id,
            string textVi,
            string textEn,
            string command,
            string tooltipVi,
            string tooltipEn,
            string iconKey)
        {
            var btn = new RibbonButton
            {
                Id = id,
                Name = textVi.Replace("\n", " "),
                Text = LocalizationService.T(textVi, textEn),
                ShowText = true,
                ShowImage = true,
                Size = RibbonItemSize.Large,
                Orientation = System.Windows.Controls.Orientation.Vertical,
                LargeImage = CreatePolarisVectorIcon(32, iconKey),
                Image = CreatePolarisVectorIcon(16, iconKey),
                ToolTip = LocalizationService.T(tooltipVi, tooltipEn),
                CommandParameter = command,
                CommandHandler = new RibbonCommandHandler()
            };

            _localizeActions.Add(() =>
            {
                btn.Text = LocalizationService.T(textVi, textEn);
                btn.ToolTip = LocalizationService.T(tooltipVi, tooltipEn);
            });

            return btn;
        }

        /// <summary>
        /// Vẽ icon vector sắc nét trên nền Polaris Navy Gradient (#174374 -> #2B6CB0, viền #63B3ED).
        /// </summary>
        private static ImageSource CreatePolarisVectorIcon(int size, string iconKey)
        {
            var visual = new DrawingVisual();
            using (var dc = visual.RenderOpen())
            {
                double s = size;
                var rect = new Rect(1, 1, s - 2, s - 2);
                double radius = s * 0.22;

                var bgBrush = new LinearGradientBrush(PolarisStart, PolarisEnd, new Point(0, 0), new Point(1, 1));
                var borderPen = new Pen(new SolidColorBrush(PolarisBorder), Math.Max(1.0, s * 0.045));
                dc.DrawRoundedRectangle(bgBrush, borderPen, rect, radius, radius);

                var whiteBrush = new SolidColorBrush(IconWhite);
                var stroke = new Pen(whiteBrush, Math.Max(1.2, s * 0.062))
                {
                    StartLineCap = PenLineCap.Round,
                    EndLineCap = PenLineCap.Round,
                    LineJoin = PenLineJoin.Round
                };
                var thinStroke = new Pen(whiteBrush, Math.Max(1.0, s * 0.045))
                {
                    StartLineCap = PenLineCap.Round,
                    EndLineCap = PenLineCap.Round
                };

                switch (iconKey)
                {
                    case "chat":
                        // Bong bóng chat + ngôi sao nhỏ AI
                        dc.DrawRoundedRectangle(null, stroke, new Rect(s * 0.20, s * 0.22, s * 0.60, s * 0.44), s * 0.1, s * 0.1);
                        dc.DrawLine(stroke, new Point(s * 0.34, s * 0.66), new Point(s * 0.26, s * 0.80));
                        dc.DrawLine(stroke, new Point(s * 0.26, s * 0.80), new Point(s * 0.48, s * 0.66));
                        dc.DrawEllipse(whiteBrush, null, new Point(s * 0.38, s * 0.44), s * 0.045, s * 0.045);
                        dc.DrawEllipse(whiteBrush, null, new Point(s * 0.50, s * 0.44), s * 0.045, s * 0.045);
                        dc.DrawEllipse(whiteBrush, null, new Point(s * 0.62, s * 0.44), s * 0.045, s * 0.045);
                        break;

                    case "boq":
                        // Bảng tính Excel 3 cột x 3 hàng
                        dc.DrawRoundedRectangle(null, stroke, new Rect(s * 0.20, s * 0.22, s * 0.60, s * 0.56), s * 0.06, s * 0.06);
                        dc.DrawLine(thinStroke, new Point(s * 0.20, s * 0.38), new Point(s * 0.80, s * 0.38));
                        dc.DrawLine(thinStroke, new Point(s * 0.20, s * 0.58), new Point(s * 0.80, s * 0.58));
                        dc.DrawLine(thinStroke, new Point(s * 0.42, s * 0.38), new Point(s * 0.42, s * 0.78));
                        dc.DrawLine(thinStroke, new Point(s * 0.62, s * 0.38), new Point(s * 0.62, s * 0.78));
                        break;

                    case "mapping":
                        // Hai mũi tên ánh xạ qua lại
                        dc.DrawLine(stroke, new Point(s * 0.22, s * 0.38), new Point(s * 0.76, s * 0.38));
                        dc.DrawLine(stroke, new Point(s * 0.62, s * 0.26), new Point(s * 0.76, s * 0.38));
                        dc.DrawLine(stroke, new Point(s * 0.62, s * 0.50), new Point(s * 0.76, s * 0.38));
                        dc.DrawLine(stroke, new Point(s * 0.78, s * 0.64), new Point(s * 0.24, s * 0.64));
                        dc.DrawLine(stroke, new Point(s * 0.38, s * 0.52), new Point(s * 0.24, s * 0.64));
                        dc.DrawLine(stroke, new Point(s * 0.38, s * 0.76), new Point(s * 0.24, s * 0.64));
                        break;

                    case "load":
                        // Tia sét điện lực
                        var bolt = new StreamGeometry();
                        using (var ctx = bolt.Open())
                        {
                            ctx.BeginFigure(new Point(s * 0.55, s * 0.16), true, true);
                            ctx.LineTo(new Point(s * 0.26, s * 0.54), true, false);
                            ctx.LineTo(new Point(s * 0.48, s * 0.54), true, false);
                            ctx.LineTo(new Point(s * 0.42, s * 0.84), true, false);
                            ctx.LineTo(new Point(s * 0.74, s * 0.44), true, false);
                            ctx.LineTo(new Point(s * 0.52, s * 0.44), true, false);
                        }
                        dc.DrawGeometry(whiteBrush, null, bolt);
                        break;

                    case "elv":
                        // Tủ mạng / Server 3 tầng
                        dc.DrawRoundedRectangle(null, thinStroke, new Rect(s * 0.22, s * 0.20, s * 0.56, s * 0.16), s * 0.04, s * 0.04);
                        dc.DrawRoundedRectangle(null, thinStroke, new Rect(s * 0.22, s * 0.42, s * 0.56, s * 0.16), s * 0.04, s * 0.04);
                        dc.DrawRoundedRectangle(null, thinStroke, new Rect(s * 0.22, s * 0.64, s * 0.56, s * 0.16), s * 0.04, s * 0.04);
                        dc.DrawEllipse(whiteBrush, null, new Point(s * 0.32, s * 0.28), s * 0.035, s * 0.035);
                        dc.DrawEllipse(whiteBrush, null, new Point(s * 0.32, s * 0.50), s * 0.035, s * 0.035);
                        dc.DrawEllipse(whiteBrush, null, new Point(s * 0.32, s * 0.72), s * 0.035, s * 0.035);
                        break;

                    case "doc":
                        // Trang tài liệu Word
                        dc.DrawRoundedRectangle(null, stroke, new Rect(s * 0.24, s * 0.18, s * 0.52, s * 0.64), s * 0.06, s * 0.06);
                        dc.DrawLine(thinStroke, new Point(s * 0.34, s * 0.36), new Point(s * 0.66, s * 0.36));
                        dc.DrawLine(thinStroke, new Point(s * 0.34, s * 0.50), new Point(s * 0.66, s * 0.50));
                        dc.DrawLine(thinStroke, new Point(s * 0.34, s * 0.64), new Point(s * 0.56, s * 0.64));
                        break;

                    case "tag":
                        // Nhãn Tag + dấu #
                        dc.DrawRoundedRectangle(null, stroke, new Rect(s * 0.20, s * 0.28, s * 0.60, s * 0.44), s * 0.08, s * 0.08);
                        dc.DrawEllipse(whiteBrush, null, new Point(s * 0.32, s * 0.50), s * 0.05, s * 0.05);
                        dc.DrawLine(thinStroke, new Point(s * 0.46, s * 0.44), new Point(s * 0.68, s * 0.44));
                        dc.DrawLine(thinStroke, new Point(s * 0.46, s * 0.56), new Point(s * 0.64, s * 0.56));
                        break;

                    case "block":
                        // Khối lập phương 3D (Block)
                        dc.DrawRoundedRectangle(null, stroke, new Rect(s * 0.22, s * 0.34, s * 0.42, s * 0.44), s * 0.04, s * 0.04);
                        dc.DrawLine(thinStroke, new Point(s * 0.22, s * 0.34), new Point(s * 0.38, s * 0.20));
                        dc.DrawLine(thinStroke, new Point(s * 0.64, s * 0.34), new Point(s * 0.78, s * 0.20));
                        dc.DrawLine(thinStroke, new Point(s * 0.64, s * 0.78), new Point(s * 0.78, s * 0.64));
                        dc.DrawLine(thinStroke, new Point(s * 0.38, s * 0.20), new Point(s * 0.78, s * 0.20));
                        dc.DrawLine(thinStroke, new Point(s * 0.78, s * 0.20), new Point(s * 0.78, s * 0.64));
                        break;

                    case "lux":
                        // Mặt trời / Bóng đèn tỏa sáng
                        dc.DrawEllipse(null, stroke, new Point(s * 0.50, s * 0.50), s * 0.16, s * 0.16);
                        for (int k = 0; k < 8; k++)
                        {
                            double a = k * Math.PI / 4.0;
                            dc.DrawLine(thinStroke,
                                new Point(s * 0.50 + Math.Cos(a) * s * 0.24, s * 0.50 + Math.Sin(a) * s * 0.24),
                                new Point(s * 0.50 + Math.Cos(a) * s * 0.34, s * 0.50 + Math.Sin(a) * s * 0.34));
                        }
                        break;

                    case "array":
                        // Lưới 2x2 đèn trong phòng
                        dc.DrawRoundedRectangle(null, thinStroke, new Rect(s * 0.18, s * 0.18, s * 0.64, s * 0.64), s * 0.06, s * 0.06);
                        dc.DrawEllipse(whiteBrush, null, new Point(s * 0.36, s * 0.36), s * 0.075, s * 0.075);
                        dc.DrawEllipse(whiteBrush, null, new Point(s * 0.64, s * 0.36), s * 0.075, s * 0.075);
                        dc.DrawEllipse(whiteBrush, null, new Point(s * 0.36, s * 0.64), s * 0.075, s * 0.075);
                        dc.DrawEllipse(whiteBrush, null, new Point(s * 0.64, s * 0.64), s * 0.075, s * 0.075);
                        break;

                    case "wire":
                        // Đường dây cong nối 3 điểm
                        var curve = new PathGeometry();
                        var fig = new PathFigure { StartPoint = new Point(s * 0.24, s * 0.70) };
                        fig.Segments.Add(new QuadraticBezierSegment(new Point(s * 0.35, s * 0.20), new Point(s * 0.52, s * 0.50), true));
                        fig.Segments.Add(new QuadraticBezierSegment(new Point(s * 0.68, s * 0.80), new Point(s * 0.76, s * 0.30), true));
                        curve.Figures.Add(fig);
                        dc.DrawGeometry(null, stroke, curve);
                        dc.DrawEllipse(whiteBrush, null, new Point(s * 0.24, s * 0.70), s * 0.065, s * 0.065);
                        dc.DrawEllipse(whiteBrush, null, new Point(s * 0.76, s * 0.30), s * 0.065, s * 0.065);
                        break;

                    case "coverage":
                        // Vòng sóng radar vùng phủ
                        dc.DrawEllipse(null, thinStroke, new Point(s * 0.50, s * 0.50), s * 0.30, s * 0.30);
                        dc.DrawEllipse(null, thinStroke, new Point(s * 0.50, s * 0.50), s * 0.17, s * 0.17);
                        dc.DrawEllipse(whiteBrush, null, new Point(s * 0.50, s * 0.50), s * 0.06, s * 0.06);
                        break;

                    case "legend":
                        // Danh sách chú giải ký hiệu
                        for (int r = 0; r < 3; r++)
                        {
                            double y = s * (0.28 + r * 0.22);
                            dc.DrawEllipse(whiteBrush, null, new Point(s * 0.28, y), s * 0.055, s * 0.055);
                            dc.DrawLine(stroke, new Point(s * 0.42, y), new Point(s * 0.76, y));
                        }
                        break;

                    case "schematic":
                        // Sơ đồ cây phân cấp 1 -> 2
                        dc.DrawRoundedRectangle(null, thinStroke, new Rect(s * 0.38, s * 0.18, s * 0.24, s * 0.18), s * 0.04, s * 0.04);
                        dc.DrawRoundedRectangle(null, thinStroke, new Rect(s * 0.18, s * 0.62, s * 0.24, s * 0.18), s * 0.04, s * 0.04);
                        dc.DrawRoundedRectangle(null, thinStroke, new Rect(s * 0.58, s * 0.62, s * 0.24, s * 0.18), s * 0.04, s * 0.04);
                        dc.DrawLine(thinStroke, new Point(s * 0.50, s * 0.36), new Point(s * 0.50, s * 0.50));
                        dc.DrawLine(thinStroke, new Point(s * 0.30, s * 0.50), new Point(s * 0.70, s * 0.50));
                        dc.DrawLine(thinStroke, new Point(s * 0.30, s * 0.50), new Point(s * 0.30, s * 0.62));
                        dc.DrawLine(thinStroke, new Point(s * 0.70, s * 0.50), new Point(s * 0.70, s * 0.62));
                        break;

                    case "qaqc":
                        // Kính lúp + dấu tích
                        dc.DrawEllipse(null, stroke, new Point(s * 0.44, s * 0.44), s * 0.22, s * 0.22);
                        dc.DrawLine(stroke, new Point(s * 0.60, s * 0.60), new Point(s * 0.78, s * 0.78));
                        dc.DrawLine(thinStroke, new Point(s * 0.35, s * 0.44), new Point(s * 0.42, s * 0.52));
                        dc.DrawLine(thinStroke, new Point(s * 0.42, s * 0.52), new Point(s * 0.54, s * 0.37));
                        break;

                    case "diff":
                        // 2 trang bản vẽ so sánh Rev1 / Rev2
                        dc.DrawRoundedRectangle(null, thinStroke, new Rect(s * 0.18, s * 0.20, s * 0.38, s * 0.48), s * 0.05, s * 0.05);
                        dc.DrawRoundedRectangle(null, stroke, new Rect(s * 0.42, s * 0.32, s * 0.40, s * 0.48), s * 0.05, s * 0.05);
                        break;

                    case "clean":
                        // 3 lớp Layer xếp chồng chuẩn hóa
                        dc.DrawLine(stroke, new Point(s * 0.22, s * 0.34), new Point(s * 0.78, s * 0.34));
                        dc.DrawLine(stroke, new Point(s * 0.22, s * 0.50), new Point(s * 0.78, s * 0.50));
                        dc.DrawLine(stroke, new Point(s * 0.22, s * 0.66), new Point(s * 0.78, s * 0.66));
                        break;

                    case "pdf":
                        // Khung máy in / tờ PDF
                        dc.DrawRoundedRectangle(null, thinStroke, new Rect(s * 0.28, s * 0.18, s * 0.44, s * 0.22), s * 0.04, s * 0.04);
                        dc.DrawRoundedRectangle(null, stroke, new Rect(s * 0.18, s * 0.38, s * 0.64, s * 0.26), s * 0.05, s * 0.05);
                        dc.DrawRoundedRectangle(null, thinStroke, new Rect(s * 0.30, s * 0.56, s * 0.40, s * 0.24), s * 0.04, s * 0.04);
                        break;

                    case "clear":
                        // Dấu X trong vòng tròn xóa đánh dấu
                        dc.DrawEllipse(null, thinStroke, new Point(s * 0.50, s * 0.50), s * 0.28, s * 0.28);
                        dc.DrawLine(stroke, new Point(s * 0.38, s * 0.38), new Point(s * 0.62, s * 0.62));
                        dc.DrawLine(stroke, new Point(s * 0.62, s * 0.38), new Point(s * 0.38, s * 0.62));
                        break;

                    case "lang":
                        // Địa cầu ngôn ngữ VI/EN
                        dc.DrawEllipse(null, stroke, new Point(s * 0.50, s * 0.50), s * 0.28, s * 0.28);
                        dc.DrawEllipse(null, thinStroke, new Point(s * 0.50, s * 0.50), s * 0.13, s * 0.28);
                        dc.DrawLine(thinStroke, new Point(s * 0.22, s * 0.50), new Point(s * 0.78, s * 0.50));
                        break;

                    case "mail":
                        // Phong bì thư góp ý
                        dc.DrawRoundedRectangle(null, stroke, new Rect(s * 0.18, s * 0.26, s * 0.64, s * 0.48), s * 0.06, s * 0.06);
                        dc.DrawLine(thinStroke, new Point(s * 0.20, s * 0.30), new Point(s * 0.50, s * 0.54));
                        dc.DrawLine(thinStroke, new Point(s * 0.80, s * 0.30), new Point(s * 0.50, s * 0.54));
                        break;
                }
            }

            var rtb = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(visual);
            rtb.Freeze();
            return rtb;
        }

        private static RibbonGallery CreateBigBrandBannerGallery()
        {
            var bannerImg = CreateFullBrandBannerImage(146, 62);

            var gallery = new RibbonGallery
            {
                Id = "MEPAI_POLARIS_BANNER",
                Name = "Polaris Consultants Banner",
                DisplayMode = GalleryDisplayMode.Window,
                RowsInWindowMode = 1,
                ItemWidth = 152,
                ItemHeight = 66,
                MinWidth = 156,
                Width = 156,
                ToolTip = "POLARIS CONSULTANTS — Orienting Space – Building Sustainability\ncontact@polarisconsultants.com.vn"
            };

            // DataTemplate hiển thị trọn vẹn ảnh banner 146x62 không bị thu nhỏ về 32x32
            var template = new DataTemplate();
            var imgFactory = new FrameworkElementFactory(typeof(Image));
            imgFactory.SetBinding(Image.SourceProperty, new Binding("LargeImage"));
            imgFactory.SetValue(Image.WidthProperty, 146.0);
            imgFactory.SetValue(Image.HeightProperty, 62.0);
            imgFactory.SetValue(Image.StretchProperty, Stretch.Uniform);
            imgFactory.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            imgFactory.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            template.VisualTree = imgFactory;
            gallery.ItemTemplate = template;

            var item = new RibbonButton
            {
                Id = "MEPAI_BTN_POLARIS_BANNER_ITEM",
                Name = "Polaris Consultants",
                ShowText = false,
                ShowImage = true,
                LargeImage = bannerImg,
                Image = bannerImg,
                CommandParameter = "MEPAI_FEEDBACK",
                CommandHandler = new RibbonCommandHandler(),
                ToolTip = "POLARIS CONSULTANTS — Orienting Space – Building Sustainability\nBấm để mở hộp thoại Góp ý (contact@polarisconsultants.com.vn)"
            };

            gallery.Items.Add(item);
            gallery.Current = item;
            gallery.CurrentChanged += (s, e) =>
            {
                var doc = AcadApp.DocumentManager.MdiActiveDocument;
                doc?.SendStringToExecute("MEPAI_FEEDBACK ", true, false, false);
            };

            return gallery;
        }

        private static ImageSource CreateFullBrandBannerImage(int width, int height)
        {
            try
            {
                var asm = Assembly.GetExecutingAssembly();
                using (var stream = asm.GetManifestResourceStream("AutoCADMepAi.Assets.polaris-brand.png"))
                {
                    if (stream != null)
                    {
                        var logo = new BitmapImage();
                        logo.BeginInit();
                        logo.CacheOption = BitmapCacheOption.OnLoad;
                        logo.StreamSource = stream;
                        logo.EndInit();
                        logo.Freeze();

                        // Render độ phân giải 2x (HiDPI) cho cực sắc nét
                        int pxW = width * 2;
                        int pxH = height * 2;
                        var visual = new DrawingVisual();
                        using (var dc = visual.RenderOpen())
                        {
                            var rect = new Rect(2, 2, pxW - 4, pxH - 4);
                            dc.DrawRoundedRectangle(
                                Brushes.White,
                                new Pen(new SolidColorBrush(PolarisBorder), 2.5),
                                rect, 14, 14);

                            double padX = 12, padY = 8;
                            double availW = pxW - padX * 2;
                            double availH = pxH - padY * 2;
                            double scale = Math.Min(availW / logo.PixelWidth, availH / logo.PixelHeight);
                            double w = logo.PixelWidth * scale;
                            double h = logo.PixelHeight * scale;
                            dc.DrawImage(logo, new Rect((pxW - w) / 2.0, (pxH - h) / 2.0, w, h));
                        }

                        var rtb = new RenderTargetBitmap(pxW, pxH, 192, 192, PixelFormats.Pbgra32);
                        rtb.Render(visual);
                        rtb.Freeze();
                        return rtb;
                    }
                }
            }
            catch { }

            return CreateBrandLogoBadge(32);
        }

        private static ImageSource CreateBrandLogoBadge(int size)
        {
            try
            {
                var asm = Assembly.GetExecutingAssembly();
                using (var stream = asm.GetManifestResourceStream("AutoCADMepAi.Assets.polaris-icon.png"))
                {
                    if (stream != null)
                    {
                        var logo = new BitmapImage();
                        logo.BeginInit();
                        logo.CacheOption = BitmapCacheOption.OnLoad;
                        logo.StreamSource = stream;
                        logo.EndInit();
                        logo.Freeze();

                        var visual = new DrawingVisual();
                        using (var dc = visual.RenderOpen())
                        {
                            var rect = new Rect(0.5, 0.5, size - 1, size - 1);
                            var radius = size * 0.20;
                            dc.DrawRoundedRectangle(
                                Brushes.White,
                                new Pen(new SolidColorBrush(PolarisBorder), Math.Max(1.0, size * 0.045)),
                                rect, radius, radius);

                            double pad = size * 0.12;
                            double avail = size - pad * 2;
                            double scale = Math.Min(avail / logo.PixelWidth, avail / logo.PixelHeight);
                            double w = logo.PixelWidth * scale;
                            double h = logo.PixelHeight * scale;
                            dc.DrawImage(logo, new Rect((size - w) / 2.0, (size - h) / 2.0, w, h));
                        }

                        var rtb = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
                        rtb.Render(visual);
                        rtb.Freeze();
                        return rtb;
                    }
                }
            }
            catch { }

            return CreatePolarisVectorIcon(size, "chat");
        }

        private class RibbonCommandHandler : ICommand
        {
            public bool CanExecute(object parameter) => true;

            public event EventHandler CanExecuteChanged
            {
                add { }
                remove { }
            }

            public void Execute(object parameter)
            {
                if (parameter is RibbonButton btn && btn.CommandParameter is string cmd && !string.IsNullOrWhiteSpace(cmd))
                {
                    var doc = AcadApp.DocumentManager.MdiActiveDocument;
                    doc?.SendStringToExecute(cmd + " ", true, false, false);
                }
            }
        }
    }
}
