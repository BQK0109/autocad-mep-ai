using System;
using System.Collections.Generic;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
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

        // Bảng màu Polaris Navy Accent (#174374 -> #2B6CB0, viền #63B3ED)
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

        /// <summary>
        /// Gỡ sạch Tab MEP/ELV AI hiện tại để phục vụ Hot-Reload nạp bản Core mới ngay lập tức.
        /// </summary>
        public static void RemoveTab()
        {
            try
            {
                LocalizationService.LanguageChanged -= OnLanguageChanged;
                ComponentManager.ItemInitialized -= OnComponentManagerItemInitialized;
                AcadApp.Idle -= OnApplicationIdle;
                _localizeActions.Clear();

                var ribbon = ComponentManager.Ribbon;
                if (ribbon != null)
                {
                    RibbonTab toRemove = null;
                    foreach (var t in ribbon.Tabs)
                    {
                        if (t.Id == TabId)
                        {
                            toRemove = t;
                            break;
                        }
                    }
                    if (toRemove != null)
                    {
                        ribbon.Tabs.Remove(toRemove);
                    }
                }
            }
            catch { }
            finally
            {
                _initialized = false;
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

            // Panel 2: BOQ & Tính toán Điện / ELV
            var p2 = CreatePanel("BOQ & Điện / ELV", "BOQ & Elec / ELV");
            p2.Items.Add(CreateVectorButton("MEPAI_BTN_BOQ", "Bóc BOQ\n(.xlsx)", "Extract BOQ\n(.xlsx)", "MEPAI_BOQ",
                "Bóc khối lượng MEP/ELV theo Mapping công ty và xuất Excel (.xlsx) 3 Sheet.",
                "Extract MEP/ELV quantities using Company Mapping and export a 3-sheet Excel (.xlsx).", "boq"));

            p2.Items.Add(CreateVectorButton("MEPAI_BTN_COST", "Dự toán\nKhái toán", "Cost\nEstimate", "MEPAI_COST",
                "Lập Bảng Khái toán Dự toán MEP/ELV 1-click (Vật tư + Nhân công + VAT 10%) ra Excel.",
                "1-click MEP/ELV Cost Estimate (.xlsx) with Material, Labor & 10% VAT formulas.", "cost"));

            p2.Items.Add(CreateStackedRow(
                CreateSmallVectorButton("MEPAI_BTN_MAPPING", "Mapping Block", "Block Mapping", "MEPAI_MAPPING",
                    "Mở bảng từ điển Mapping Block & Đơn giá chuẩn công ty.",
                    "Open the Company Block Mapping & Unit Price dictionary.", "mapping"),
                CreateSmallVectorButton("MEPAI_BTN_LOAD", "Phụ tải Tủ điện", "Load Schedule", "MEPAI_LOAD",
                    "Tự lập Bảng phụ tải Tủ điện (TCVN 9206) ra Excel: công suất, Ks, CB & cáp.",
                    "Generate an Electrical Load Schedule (.xlsx) with kW, Ks, breaker & cable sizing.", "load"),
                CreateSmallVectorButton("MEPAI_BTN_ELVCALC", "Cấu hình hệ ELV", "ELV Sizing", "MEPAI_ELVCALC",
                    "Tính băng thông Camera, ổ cứng NVR 30 ngày, Switch PoE (+20%), Amply PA & UPS.",
                    "Calculate CCTV bandwidth, 30-day NVR storage, PoE Switch (+20%), PA Amp & UPS.", "elv")));

            p2.Items.Add(CreateStackedRow(
                CreateSmallVectorButton("MEPAI_BTN_TRAY", "Máng cáp 40%", "Cable Tray", "MEPAI_TRAY",
                    "Tính tiết diện Máng / Thang cáp (lấp đầy ≤ 40% TCVN 9207) & vẽ máng 2 nét trên CAD.",
                    "Size Cable Tray/Ladder (≤ 40% fill) and draw 2-line cable tray on CAD.", "tray"),
                CreateSmallVectorButton("MEPAI_BTN_VDROP", "Tính Sụt áp ΔU%", "Voltage Drop", "MEPAI_VDROP",
                    "Kiểm tra Sụt áp ΔU% (≤ 3%/5%) & ngắn mạch cuối tuyến (đo trực tiếp từ Polyline CAD).",
                    "Check Voltage Drop ΔU% & short-circuit current (measure length directly from CAD).", "vdrop"),
                CreateSmallVectorButton("MEPAI_BTN_SPEC", "Thuyết minh (.docx)", "Design Spec (.docx)", "MEPAI_SPEC",
                    "Xuất Thuyết minh Thiết kế Word (.docx) đồng bộ số liệu BOQ, Phụ tải & ELV.",
                    "Export a technical Design Specification Word (.docx) synced with BOQ & calculations.", "doc")));
            tab.Panels.Add(new RibbonPanel { Source = p2 });

            // Panel 3: Cơ — HVAC / PCCC / Cấp thoát nước
            var pMech = CreatePanel("Cơ: HVAC • PCCC • CTN", "Mech: HVAC • Fire • Plumb");
            pMech.Items.Add(CreateVectorButton("MEPAI_BTN_SPRINKLER", "Rải đầu phun\nSprinkler", "Sprinkler\nArray", "MEPAI_SPRINKLER",
                "Rải lưới đầu phun Sprinkler chữa cháy theo TCVN 7336 (9-12m²/đầu) và tự nối ống nhánh vào ống trục.",
                "Array Fire Sprinkler heads per TCVN 7336 (9-12m²/head) and auto-connect branch/main pipes.", "sprinkler"));

            pMech.Items.Add(CreateVectorButton("MEPAI_BTN_DUCT", "Ống gió\nHVAC", "HVAC\nDuct Sizer", "MEPAI_DUCT",
                "Tính nhanh kích thước ống gió HVAC (CMH, m/s, tổn thất Pa/m) và vẽ ống 2 nét + ghi chú trên CAD.",
                "Calculate HVAC duct dimensions (CMH, m/s, Pa/m) and draw 2-line ducts with labels on CAD.", "duct"));

            pMech.Items.Add(CreateStackedRow(
                CreateSmallVectorButton("MEPAI_BTN_PIPE", "Ống Cấp thoát nước", "Plumbing Pipe Sizer", "MEPAI_PIPE",
                    "Đếm thiết bị vệ sinh → tính lưu lượng & chọn ống cấp PPR / thoát uPVC.",
                    "Count sanitary fixtures → calculate flow rate & PPR/uPVC pipe sizes.", "pipe"),
                CreateSmallVectorButton("MEPAI_BTN_RISER", "Vẽ Trục đứng Riser", "Auto Riser Diagram", "MEPAI_RISER",
                    "Nhập số tầng Hầm + Nổi & hệ thống → tự dựng Sơ đồ Nguyên lý Trục đứng chuẩn cao độ.",
                    "Enter floors & MEP system → auto-draw vertical Riser Diagram with floor elevations.", "riser"),
                CreateSmallVectorButton("MEPAI_BTN_FIRECHECK", "Thẩm duyệt PCCC", "Fire Safety Audit", "MEPAI_FIRECHECK",
                    "Kiểm tra khoảng cách đầu báo cháy, Sprinkler, nút nhấn (≤45m), họng nước (≤60m) + Excel.",
                    "Audit fire detectors, sprinklers, MCPs (≤45m) & hydrants (≤60m) + Excel report.", "firecheck")));
            tab.Panels.Add(new RibbonPanel { Source = pMech });

            // Panel 4: Tự động hóa Bản vẽ
            var p3 = CreatePanel("Tự động hóa Bản vẽ", "Drawing Automation");
            p3.Items.Add(CreateVectorButton("MEPAI_BTN_ARRAY", "Rải đèn\ntheo phòng", "Room\nArray", "MEPAI_ARRAY",
                "Rải đèn/thiết bị theo lưới hàng × cột trong phòng (khung chữ nhật hoặc Polyline).",
                "Array lights/devices inside a rectangular or Polyline room boundary.", "array"));

            p3.Items.Add(CreateVectorButton("MEPAI_BTN_LUX", "Tính Lux &\nRải đèn", "Lux Calc &\nArray", "MEPAI_LUX",
                "Tính độ rọi Lux theo TCVN 7114, gợi ý lưới Cột × Hàng và liên kết sang Rải đèn.",
                "Calculate illuminance (Lux) per TCVN 7114 and launch the Light Array grid.", "lux"));

            p3.Items.Add(CreateVectorButton("MEPAI_BTN_AUTOTAG", "Đánh số\nAuto-Tag", "Auto\nTagging", "MEPAI_AUTOTAG",
                "Tự động đánh số thiết bị từ trên xuống dưới, trái sang phải (CAM-01, SD-01...).",
                "Automatically number devices top-to-bottom, left-to-right (CAM-01, SD-01...).", "tag"));

            p3.Items.Add(CreateVectorButton("MEPAI_BTN_MLEADER", "Ghi chú\nMLeader", "Auto\nMLeader", "MEPAI_MLEADER",
                "Chọn thiết bị → tự bắn mũi tên ghi chú MLeader có sẵn tên theo Mapping + cao độ (H=+2.8m).",
                "Select devices → auto-create MLeader callouts with mapped device names + elevation (H=+2.8m).", "mleader"));

            p3.Items.Add(CreateStackedRow(
                CreateSmallVectorButton("MEPAI_BTN_BLOCKS", "Thư viện Block", "Block Library", "MEPAI_BLOCKS",
                    "Mở Thư viện 12 Block MEP/ELV chuẩn Polaris có sẵn Attribute ID & Layer.",
                    "Open the 12-device Polaris Standard MEP/ELV Block Library.", "block"),
                CreateSmallVectorButton("MEPAI_BTN_WIRE", "Nối dây tự động", "Auto Wiring", "MEPAI_WIRE",
                    "Tự động nối dây cho nhóm đèn, đầu báo cháy, loa PA theo đường ngắn nhất.",
                    "Auto-connect lights, fire detectors, or speakers along shortest path.", "wire"),
                CreateSmallVectorButton("MEPAI_BTN_COVERAGE", "Vùng phủ / Điểm mù", "Coverage Check", "MEPAI_COVERAGE",
                    "Vẽ vùng phủ Đầu báo cháy (5.5m), Wi-Fi (12m), hình quạt Camera (90°/15m).",
                    "Draw coverage circles/cones for Fire Alarm, Wi-Fi AP, and CCTV Cameras.", "coverage")));

            p3.Items.Add(CreateStackedRow(
                CreateSmallVectorButton("MEPAI_BTN_LEGEND", "Vẽ bảng Legend", "Auto Legend", "MEPAI_LEGEND",
                    "Tự động vẽ Bảng chú giải ký hiệu thiết bị có chèn Block thật.",
                    "Automatically draw a Device Legend table with scaled real Block symbols.", "legend"),
                CreateSmallVectorButton("MEPAI_BTN_SCHEMATIC", "Sơ đồ Nguyên lý", "Single-Line Diagram", "MEPAI_SCHEMATIC",
                    "Vẽ tự động sơ đồ nguyên lý hệ thống ELV/MEP phân cấp.",
                    "Automatically generate hierarchical MEP/ELV single-line schematics.", "schematic")));

            tab.Panels.Add(new RibbonPanel { Source = p3 });

            // Panel 5: Kiểm soát & Phối hợp Hồ sơ
            var p4 = CreatePanel("Phối hợp & Bàn giao", "Coord & Handover");
            p4.Items.Add(CreateVectorButton("MEPAI_BTN_SLEEVE", "Đục lỗ mở\nXuyên tường", "Auto\nSleeves", "MEPAI_SLEEVE",
                "Quét ống gió/ống PCCC/máng cáp cắt tường-dầm → đặt ký hiệu SL-01 & xuất Bảng Lỗ mở Excel.",
                "Detect MEP-wall intersections → place sleeve tags (SL-01) & export Opening Schedule Excel.", "sleeve"));

            p4.Items.Add(CreateVectorButton("MEPAI_BTN_CLASH", "Xung đột 2D\nMặt bằng", "2D MEP\nClash", "MEPAI_CLASH",
                "Quét nhanh thiết bị trần (đèn, sprinkler, miệng gió, báo cháy) bị đè nhau hoặc cách < 300mm.",
                "Quick 2D clash check for ceiling devices overlapping or closer than 300mm.", "clash"));

            p4.Items.Add(CreateVectorButton("MEPAI_BTN_DWGLIST", "Danh mục\nBản vẽ", "Drawing\nList", "MEPAI_DWGLIST",
                "Quét khung tên trong 1 file hoặc cả thư mục .dwg → xuất Bảng Mục lục trên CAD & Excel (.xlsx).",
                "Scan titleblocks in current DWG or an entire folder → export CAD Drawing List Table & Excel.", "dwglist"));

            p4.Items.Add(CreateStackedRow(
                CreateSmallVectorButton("MEPAI_BTN_FIXFONT", "Sửa lỗi Font VN", "Fix VN Fonts", "MEPAI_FIXFONT",
                    "Chuyển mã 1-click toàn bộ Text, MText, Attribute lỗi font TCVN3 (.Vn*) / VNI → Unicode.",
                    "1-click convert legacy TCVN3 / VNI Text, MText & Attributes to clean Unicode.", "font"),
                CreateSmallVectorButton("MEPAI_BTN_QAQC", "Kiểm tra QA/QC", "QA/QC Check", "MEPAI_QAQC",
                    "Quét lỗi bản vẽ (Block trùng, sai Layer 0/Defpoints, thiếu Attribute, nét rác).",
                    "Scan drawing for duplicate blocks, wrong layers, empty attributes & zero-length lines.", "qaqc"),
                CreateSmallVectorButton("MEPAI_BTN_BATCHPDF", "In PDF hàng loạt", "Batch Plot PDF", "MEPAI_BATCHPDF",
                    "Quét tất cả khung tên trong ModelSpace và tự động xuất hàng loạt file PDF.",
                    "Scan all titleblocks in ModelSpace and batch export named PDF sheets.", "pdf")));

            p4.Items.Add(CreateStackedRow(
                CreateSmallVectorButton("MEPAI_BTN_DIFF", "So sánh Rev1/Rev2", "Compare Rev1/Rev2", "MEPAI_DIFF",
                    "So sánh bản vẽ hiện tại với file .dwg cũ (Xanh: thêm, Đỏ: xóa, Vàng: dịch) + Excel.",
                    "Compare current drawing against older Rev 1 DWG + export Excel diff report.", "diff"),
                CreateSmallVectorButton("MEPAI_BTN_CLEAN", "Dọn & Chuẩn Layer", "Clean & Fix Layers", "MEPAI_CLEAN",
                    "1-click đưa Block sai Layer về đúng Layer hệ thống + xóa nét vẽ đè trùng.",
                    "1-click move misplaced blocks to standard system layers + remove duplicate lines.", "clean"),
                CreateSmallVectorButton("MEPAI_BTN_CLEARQA", "Xóa khoanh lỗi QA", "Clear QA Marks", "MEPAI_CLEARQA",
                    "Xóa toàn bộ vòng tròn đánh dấu lỗi trên Layer MEP_AI_QA_ISSUES.",
                    "Clear all QA/QC highlight circles on layer MEP_AI_QA_ISSUES.", "clear")));

            tab.Panels.Add(new RibbonPanel { Source = p4 });

            // Panel 6: Polaris Consultants (Góc phải — nút logo POLARIS native 100% luôn hiển thị sắc nét)
            var p5 = CreatePanel("Polaris Consultants", "Polaris Consultants");

            p5.Items.Add(CreateStackedRow(
                CreateSmallVectorButton("MEPAI_BTN_LANG", "Ngôn ngữ VI / EN", "Language EN / VI", "MEPAI_LANG",
                    "Chuyển đổi ngay giữa Tiếng Việt và Tiếng Anh cho toàn bộ giao diện PolaMEP.",
                    "Instantly switch PolaMEP UI between English and Vietnamese.", "lang"),
                CreateSmallVectorButton("MEPAI_BTN_FEEDBACK", "Góp ý & Hỗ trợ", "Feedback & Support", "MEPAI_FEEDBACK",
                    "Gửi góp ý tính năng hoặc báo lỗi về email contact@polarisconsultants.com.vn.",
                    "Send feature feedback or bug reports to contact@polarisconsultants.com.vn.", "mail")));

            // Logo POLARIS nền trắng viền xanh ở sát góc phải cùng của thanh Ribbon
            var brandBtn = new RibbonButton
            {
                Id = "MEPAI_BTN_POLARIS_BRAND",
                Name = "Polaris Consultants",
                Text = "POLARIS\nConsultants",
                ShowText = true,
                ShowImage = true,
                Size = RibbonItemSize.Large,
                Orientation = Orientation.Vertical,
                LargeImage = CreatePolarisLogoCard(32),
                Image = CreatePolarisLogoCard(16),
                ToolTip = "POLARIS CONSULTANTS — Orienting Space – Building Sustainability\nBấm để mở hộp thoại Góp ý & Hỗ trợ (contact@polarisconsultants.com.vn)",
                CommandParameter = "MEPAI_FEEDBACK",
                CommandHandler = new RibbonCommandHandler()
            };
            p5.Items.Add(brandBtn);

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

        private static RibbonRowPanel CreateStackedRow(params RibbonItem[] items)
        {
            var rowPanel = new RibbonRowPanel();
            for (int i = 0; i < items.Length; i++)
            {
                rowPanel.Items.Add(items[i]);
                if (i < items.Length - 1)
                {
                    rowPanel.Items.Add(new RibbonRowBreak());
                }
            }
            return rowPanel;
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
                Orientation = Orientation.Vertical,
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

        private static RibbonButton CreateSmallVectorButton(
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
                Name = textVi,
                Text = LocalizationService.T(textVi, textEn),
                ShowText = true,
                ShowImage = true,
                Size = RibbonItemSize.Standard,
                Orientation = Orientation.Horizontal,
                Image = CreatePolarisVectorIcon(16, iconKey),
                LargeImage = CreatePolarisVectorIcon(32, iconKey),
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
        /// Tạo thẻ logo POLARIS nền trắng viền xanh (#63B3ED) chuẩn 96 DPI — hiển thị 100% ổn định trên mọi bản AutoCAD 2020-2026.
        /// </summary>
        private static ImageSource CreatePolarisLogoCard(int size)
        {
            var logo = LoadPolarisChatLogo();
            var visual = new DrawingVisual();
            using (var dc = visual.RenderOpen())
            {
                double s = size;
                var rect = new Rect(0.5, 0.5, s - 1, s - 1);
                double radius = s * 0.18;
                dc.DrawRoundedRectangle(Brushes.White, new Pen(new SolidColorBrush(PolarisBorder), Math.Max(1.0, s * 0.045)), rect, radius, radius);

                if (logo != null)
                {
                    double pad = s * 0.08;
                    dc.DrawImage(logo, new Rect(pad, pad, s - pad * 2, s - pad * 2));
                }
            }

            var rtb = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(visual);
            rtb.Freeze();
            return rtb;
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
                        dc.DrawRoundedRectangle(null, stroke, new Rect(s * 0.20, s * 0.22, s * 0.60, s * 0.44), s * 0.1, s * 0.1);
                        dc.DrawLine(stroke, new Point(s * 0.34, s * 0.66), new Point(s * 0.26, s * 0.80));
                        dc.DrawLine(stroke, new Point(s * 0.26, s * 0.80), new Point(s * 0.48, s * 0.66));
                        dc.DrawEllipse(whiteBrush, null, new Point(s * 0.38, s * 0.44), s * 0.045, s * 0.045);
                        dc.DrawEllipse(whiteBrush, null, new Point(s * 0.50, s * 0.44), s * 0.045, s * 0.045);
                        dc.DrawEllipse(whiteBrush, null, new Point(s * 0.62, s * 0.44), s * 0.045, s * 0.045);
                        break;

                    case "boq":
                        dc.DrawRoundedRectangle(null, stroke, new Rect(s * 0.20, s * 0.22, s * 0.60, s * 0.56), s * 0.06, s * 0.06);
                        dc.DrawLine(thinStroke, new Point(s * 0.20, s * 0.38), new Point(s * 0.80, s * 0.38));
                        dc.DrawLine(thinStroke, new Point(s * 0.20, s * 0.58), new Point(s * 0.80, s * 0.58));
                        dc.DrawLine(thinStroke, new Point(s * 0.42, s * 0.38), new Point(s * 0.42, s * 0.78));
                        dc.DrawLine(thinStroke, new Point(s * 0.62, s * 0.38), new Point(s * 0.62, s * 0.78));
                        break;

                    case "mapping":
                        dc.DrawLine(stroke, new Point(s * 0.22, s * 0.38), new Point(s * 0.76, s * 0.38));
                        dc.DrawLine(stroke, new Point(s * 0.62, s * 0.26), new Point(s * 0.76, s * 0.38));
                        dc.DrawLine(stroke, new Point(s * 0.62, s * 0.50), new Point(s * 0.76, s * 0.38));
                        dc.DrawLine(stroke, new Point(s * 0.78, s * 0.64), new Point(s * 0.24, s * 0.64));
                        dc.DrawLine(stroke, new Point(s * 0.38, s * 0.52), new Point(s * 0.24, s * 0.64));
                        dc.DrawLine(stroke, new Point(s * 0.38, s * 0.76), new Point(s * 0.24, s * 0.64));
                        break;

                    case "load":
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
                        dc.DrawRoundedRectangle(null, thinStroke, new Rect(s * 0.22, s * 0.20, s * 0.56, s * 0.16), s * 0.04, s * 0.04);
                        dc.DrawRoundedRectangle(null, thinStroke, new Rect(s * 0.22, s * 0.42, s * 0.56, s * 0.16), s * 0.04, s * 0.04);
                        dc.DrawRoundedRectangle(null, thinStroke, new Rect(s * 0.22, s * 0.64, s * 0.56, s * 0.16), s * 0.04, s * 0.04);
                        dc.DrawEllipse(whiteBrush, null, new Point(s * 0.32, s * 0.28), s * 0.035, s * 0.035);
                        dc.DrawEllipse(whiteBrush, null, new Point(s * 0.32, s * 0.50), s * 0.035, s * 0.035);
                        dc.DrawEllipse(whiteBrush, null, new Point(s * 0.32, s * 0.72), s * 0.035, s * 0.035);
                        break;

                    case "doc":
                        dc.DrawRoundedRectangle(null, stroke, new Rect(s * 0.24, s * 0.18, s * 0.52, s * 0.64), s * 0.06, s * 0.06);
                        dc.DrawLine(thinStroke, new Point(s * 0.34, s * 0.36), new Point(s * 0.66, s * 0.36));
                        dc.DrawLine(thinStroke, new Point(s * 0.34, s * 0.50), new Point(s * 0.66, s * 0.50));
                        dc.DrawLine(thinStroke, new Point(s * 0.34, s * 0.64), new Point(s * 0.56, s * 0.64));
                        break;

                    case "sprinkler":
                        // Đầu phun Sprinkler + tia nước phun
                        dc.DrawLine(stroke, new Point(s * 0.50, s * 0.18), new Point(s * 0.50, s * 0.38));
                        dc.DrawLine(stroke, new Point(s * 0.34, s * 0.38), new Point(s * 0.66, s * 0.38));
                        dc.DrawLine(thinStroke, new Point(s * 0.38, s * 0.48), new Point(s * 0.24, s * 0.76));
                        dc.DrawLine(thinStroke, new Point(s * 0.50, s * 0.48), new Point(s * 0.50, s * 0.80));
                        dc.DrawLine(thinStroke, new Point(s * 0.62, s * 0.48), new Point(s * 0.76, s * 0.76));
                        break;

                    case "duct":
                        // Ống gió HVAC 2 nét + mũi tên luồng gió
                        dc.DrawLine(stroke, new Point(s * 0.18, s * 0.32), new Point(s * 0.82, s * 0.32));
                        dc.DrawLine(stroke, new Point(s * 0.18, s * 0.68), new Point(s * 0.82, s * 0.68));
                        dc.DrawLine(thinStroke, new Point(s * 0.26, s * 0.50), new Point(s * 0.72, s * 0.50));
                        dc.DrawLine(thinStroke, new Point(s * 0.60, s * 0.40), new Point(s * 0.72, s * 0.50));
                        dc.DrawLine(thinStroke, new Point(s * 0.60, s * 0.60), new Point(s * 0.72, s * 0.50));
                        break;

                    case "pipe":
                        // Ống cấp thoát nước + giọt nước
                        dc.DrawLine(stroke, new Point(s * 0.18, s * 0.32), new Point(s * 0.62, s * 0.32));
                        dc.DrawLine(stroke, new Point(s * 0.62, s * 0.32), new Point(s * 0.62, s * 0.54));
                        dc.DrawEllipse(whiteBrush, null, new Point(s * 0.62, s * 0.72), s * 0.11, s * 0.11);
                        dc.DrawLine(thinStroke, new Point(s * 0.34, s * 0.22), new Point(s * 0.34, s * 0.42));
                        break;

                    case "mleader":
                        // Mũi tên ghi chú MLeader
                        dc.DrawLine(stroke, new Point(s * 0.22, s * 0.76), new Point(s * 0.46, s * 0.36));
                        dc.DrawLine(stroke, new Point(s * 0.46, s * 0.36), new Point(s * 0.80, s * 0.36));
                        dc.DrawEllipse(whiteBrush, null, new Point(s * 0.22, s * 0.76), s * 0.06, s * 0.06);
                        dc.DrawLine(thinStroke, new Point(s * 0.50, s * 0.52), new Point(s * 0.78, s * 0.52));
                        break;

                    case "dwglist":
                        // Bảng Danh mục Bản vẽ
                        dc.DrawRoundedRectangle(null, stroke, new Rect(s * 0.18, s * 0.20, s * 0.64, s * 0.60), s * 0.06, s * 0.06);
                        dc.DrawLine(thinStroke, new Point(s * 0.18, s * 0.36), new Point(s * 0.82, s * 0.36));
                        dc.DrawLine(thinStroke, new Point(s * 0.34, s * 0.36), new Point(s * 0.34, s * 0.80));
                        dc.DrawLine(thinStroke, new Point(s * 0.42, s * 0.50), new Point(s * 0.74, s * 0.50));
                        dc.DrawLine(thinStroke, new Point(s * 0.42, s * 0.66), new Point(s * 0.74, s * 0.66));
                        break;

                    case "font":
                        dc.DrawLine(stroke, new Point(s * 0.26, s * 0.76), new Point(s * 0.50, s * 0.22));
                        dc.DrawLine(stroke, new Point(s * 0.50, s * 0.22), new Point(s * 0.74, s * 0.76));
                        dc.DrawLine(thinStroke, new Point(s * 0.35, s * 0.58), new Point(s * 0.65, s * 0.58));
                        break;

                    case "tray":
                        dc.DrawLine(stroke, new Point(s * 0.18, s * 0.30), new Point(s * 0.82, s * 0.30));
                        dc.DrawLine(stroke, new Point(s * 0.18, s * 0.70), new Point(s * 0.82, s * 0.70));
                        dc.DrawLine(thinStroke, new Point(s * 0.34, s * 0.30), new Point(s * 0.34, s * 0.70));
                        dc.DrawLine(thinStroke, new Point(s * 0.50, s * 0.30), new Point(s * 0.50, s * 0.70));
                        dc.DrawLine(thinStroke, new Point(s * 0.66, s * 0.30), new Point(s * 0.66, s * 0.70));
                        break;

                    case "vdrop":
                        dc.DrawLine(stroke, new Point(s * 0.22, s * 0.28), new Point(s * 0.76, s * 0.72));
                        dc.DrawLine(stroke, new Point(s * 0.58, s * 0.72), new Point(s * 0.76, s * 0.72));
                        dc.DrawLine(stroke, new Point(s * 0.76, s * 0.54), new Point(s * 0.76, s * 0.72));
                        break;

                    case "riser":
                        dc.DrawLine(stroke, new Point(s * 0.34, s * 0.18), new Point(s * 0.34, s * 0.82));
                        dc.DrawLine(thinStroke, new Point(s * 0.20, s * 0.30), new Point(s * 0.80, s * 0.30));
                        dc.DrawLine(thinStroke, new Point(s * 0.20, s * 0.52), new Point(s * 0.80, s * 0.52));
                        dc.DrawLine(thinStroke, new Point(s * 0.20, s * 0.74), new Point(s * 0.80, s * 0.74));
                        break;

                    case "sleeve":
                        dc.DrawRoundedRectangle(null, stroke, new Rect(s * 0.22, s * 0.22, s * 0.56, s * 0.56), s * 0.05, s * 0.05);
                        dc.DrawLine(thinStroke, new Point(s * 0.22, s * 0.22), new Point(s * 0.78, s * 0.78));
                        dc.DrawLine(thinStroke, new Point(s * 0.78, s * 0.22), new Point(s * 0.22, s * 0.78));
                        break;

                    case "clash":
                        dc.DrawEllipse(null, stroke, new Point(s * 0.40, s * 0.50), s * 0.22, s * 0.22);
                        dc.DrawEllipse(null, stroke, new Point(s * 0.60, s * 0.50), s * 0.22, s * 0.22);
                        break;

                    case "cost":
                        dc.DrawEllipse(null, stroke, new Point(s * 0.50, s * 0.50), s * 0.28, s * 0.28);
                        dc.DrawLine(stroke, new Point(s * 0.50, s * 0.32), new Point(s * 0.50, s * 0.68));
                        dc.DrawLine(thinStroke, new Point(s * 0.40, s * 0.44), new Point(s * 0.60, s * 0.44));
                        dc.DrawLine(thinStroke, new Point(s * 0.40, s * 0.56), new Point(s * 0.60, s * 0.56));
                        break;

                    case "firecheck":
                        dc.DrawRoundedRectangle(null, stroke, new Rect(s * 0.24, s * 0.20, s * 0.52, s * 0.60), s * 0.14, s * 0.14);
                        dc.DrawLine(stroke, new Point(s * 0.36, s * 0.50), new Point(s * 0.46, s * 0.62));
                        dc.DrawLine(stroke, new Point(s * 0.46, s * 0.62), new Point(s * 0.66, s * 0.38));
                        break;

                    case "tag":
                        dc.DrawRoundedRectangle(null, stroke, new Rect(s * 0.20, s * 0.28, s * 0.60, s * 0.44), s * 0.08, s * 0.08);
                        dc.DrawEllipse(whiteBrush, null, new Point(s * 0.32, s * 0.50), s * 0.05, s * 0.05);
                        dc.DrawLine(thinStroke, new Point(s * 0.46, s * 0.44), new Point(s * 0.68, s * 0.44));
                        dc.DrawLine(thinStroke, new Point(s * 0.46, s * 0.56), new Point(s * 0.64, s * 0.56));
                        break;

                    case "block":
                        dc.DrawRoundedRectangle(null, stroke, new Rect(s * 0.22, s * 0.34, s * 0.42, s * 0.44), s * 0.04, s * 0.04);
                        dc.DrawLine(thinStroke, new Point(s * 0.22, s * 0.34), new Point(s * 0.38, s * 0.20));
                        dc.DrawLine(thinStroke, new Point(s * 0.64, s * 0.34), new Point(s * 0.78, s * 0.20));
                        dc.DrawLine(thinStroke, new Point(s * 0.64, s * 0.78), new Point(s * 0.78, s * 0.64));
                        dc.DrawLine(thinStroke, new Point(s * 0.38, s * 0.20), new Point(s * 0.78, s * 0.20));
                        dc.DrawLine(thinStroke, new Point(s * 0.78, s * 0.20), new Point(s * 0.78, s * 0.64));
                        break;

                    case "lux":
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
                        dc.DrawRoundedRectangle(null, thinStroke, new Rect(s * 0.18, s * 0.18, s * 0.64, s * 0.64), s * 0.06, s * 0.06);
                        dc.DrawEllipse(whiteBrush, null, new Point(s * 0.36, s * 0.36), s * 0.075, s * 0.075);
                        dc.DrawEllipse(whiteBrush, null, new Point(s * 0.64, s * 0.36), s * 0.075, s * 0.075);
                        dc.DrawEllipse(whiteBrush, null, new Point(s * 0.36, s * 0.64), s * 0.075, s * 0.075);
                        dc.DrawEllipse(whiteBrush, null, new Point(s * 0.64, s * 0.64), s * 0.075, s * 0.075);
                        break;

                    case "wire":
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
                        dc.DrawEllipse(null, thinStroke, new Point(s * 0.50, s * 0.50), s * 0.30, s * 0.30);
                        dc.DrawEllipse(null, thinStroke, new Point(s * 0.50, s * 0.50), s * 0.17, s * 0.17);
                        dc.DrawEllipse(whiteBrush, null, new Point(s * 0.50, s * 0.50), s * 0.06, s * 0.06);
                        break;

                    case "legend":
                        for (int r = 0; r < 3; r++)
                        {
                            double y = s * (0.28 + r * 0.22);
                            dc.DrawEllipse(whiteBrush, null, new Point(s * 0.28, y), s * 0.055, s * 0.055);
                            dc.DrawLine(stroke, new Point(s * 0.42, y), new Point(s * 0.76, y));
                        }
                        break;

                    case "schematic":
                        dc.DrawRoundedRectangle(null, thinStroke, new Rect(s * 0.38, s * 0.18, s * 0.24, s * 0.18), s * 0.04, s * 0.04);
                        dc.DrawRoundedRectangle(null, thinStroke, new Rect(s * 0.18, s * 0.62, s * 0.24, s * 0.18), s * 0.04, s * 0.04);
                        dc.DrawRoundedRectangle(null, thinStroke, new Rect(s * 0.58, s * 0.62, s * 0.24, s * 0.18), s * 0.04, s * 0.04);
                        dc.DrawLine(thinStroke, new Point(s * 0.50, s * 0.36), new Point(s * 0.50, s * 0.50));
                        dc.DrawLine(thinStroke, new Point(s * 0.30, s * 0.50), new Point(s * 0.70, s * 0.50));
                        dc.DrawLine(thinStroke, new Point(s * 0.30, s * 0.50), new Point(s * 0.30, s * 0.62));
                        dc.DrawLine(thinStroke, new Point(s * 0.70, s * 0.50), new Point(s * 0.70, s * 0.62));
                        break;

                    case "qaqc":
                        dc.DrawEllipse(null, stroke, new Point(s * 0.44, s * 0.44), s * 0.22, s * 0.22);
                        dc.DrawLine(stroke, new Point(s * 0.60, s * 0.60), new Point(s * 0.78, s * 0.78));
                        dc.DrawLine(thinStroke, new Point(s * 0.35, s * 0.44), new Point(s * 0.42, s * 0.52));
                        dc.DrawLine(thinStroke, new Point(s * 0.42, s * 0.52), new Point(s * 0.54, s * 0.37));
                        break;

                    case "diff":
                        dc.DrawRoundedRectangle(null, thinStroke, new Rect(s * 0.18, s * 0.20, s * 0.38, s * 0.48), s * 0.05, s * 0.05);
                        dc.DrawRoundedRectangle(null, stroke, new Rect(s * 0.42, s * 0.32, s * 0.40, s * 0.48), s * 0.05, s * 0.05);
                        break;

                    case "clean":
                        dc.DrawLine(stroke, new Point(s * 0.22, s * 0.34), new Point(s * 0.78, s * 0.34));
                        dc.DrawLine(stroke, new Point(s * 0.22, s * 0.50), new Point(s * 0.78, s * 0.50));
                        dc.DrawLine(stroke, new Point(s * 0.22, s * 0.66), new Point(s * 0.78, s * 0.66));
                        break;

                    case "pdf":
                        dc.DrawRoundedRectangle(null, thinStroke, new Rect(s * 0.28, s * 0.18, s * 0.44, s * 0.22), s * 0.04, s * 0.04);
                        dc.DrawRoundedRectangle(null, stroke, new Rect(s * 0.18, s * 0.38, s * 0.64, s * 0.26), s * 0.05, s * 0.05);
                        dc.DrawRoundedRectangle(null, thinStroke, new Rect(s * 0.30, s * 0.56, s * 0.40, s * 0.24), s * 0.04, s * 0.04);
                        break;

                    case "clear":
                        dc.DrawEllipse(null, thinStroke, new Point(s * 0.50, s * 0.50), s * 0.28, s * 0.28);
                        dc.DrawLine(stroke, new Point(s * 0.38, s * 0.38), new Point(s * 0.62, s * 0.62));
                        dc.DrawLine(stroke, new Point(s * 0.62, s * 0.38), new Point(s * 0.38, s * 0.62));
                        break;

                    case "lang":
                        dc.DrawEllipse(null, stroke, new Point(s * 0.50, s * 0.50), s * 0.28, s * 0.28);
                        dc.DrawEllipse(null, thinStroke, new Point(s * 0.50, s * 0.50), s * 0.13, s * 0.28);
                        dc.DrawLine(thinStroke, new Point(s * 0.22, s * 0.50), new Point(s * 0.78, s * 0.50));
                        break;

                    case "mail":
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

        private static ImageSource LoadPolarisChatLogo()
        {
            try
            {
                var asm = Assembly.GetExecutingAssembly();
                using (var stream = asm.GetManifestResourceStream("AutoCADMepAi.Assets.polaris-chat-logo.png"))
                {
                    if (stream != null)
                    {
                        var bmp = new BitmapImage();
                        bmp.BeginInit();
                        bmp.CacheOption = BitmapCacheOption.OnLoad;
                        bmp.StreamSource = stream;
                        bmp.EndInit();
                        bmp.Freeze();
                        return bmp;
                    }
                }
            }
            catch { }
            return null;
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
