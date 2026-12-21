using System;
using System.Reflection;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.Windows;
using AcadApp = Autodesk.AutoCAD.ApplicationServices.Application;

namespace AutoCADMepAi.UI
{
    public static class RibbonBuilder
    {
        private const string TabId = "MEPAI_RIBBON_TAB";
        private static bool _initialized;

        public static void Register()
        {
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

            var tab = new RibbonTab
            {
                Title = "MEP/ELV AI",
                Id = TabId
            };

            // Panel 1: Trợ lý AI
            var aiPanelSource = new RibbonPanelSource { Title = "Trợ lý AI" };
            aiPanelSource.Items.Add(CreateLargeButton(
                id: "MEPAI_BTN_CHAT",
                text: "Chat AI\nMEP/ELV",
                command: "MEPAI",
                tooltip: "Mở hoặc ẩn khung Chat AI tích hợp bên phải AutoCAD.",
                bgColor: Color.FromRgb(37, 99, 235),
                glyph: "AI"));
            tab.Panels.Add(new RibbonPanel { Source = aiPanelSource });

            // Panel 2: BOQ & Tính toán kỹ thuật
            var boqPanelSource = new RibbonPanelSource { Title = "BOQ & Tính toán" };
            boqPanelSource.Items.Add(CreateLargeButton(
                id: "MEPAI_BTN_BOQ",
                text: "Bóc BOQ\n(.xlsx)",
                command: "MEPAI_BOQ",
                tooltip: "Bóc khối lượng thiết bị MEP/ELV theo Mapping công ty và xuất file Excel (.xlsx) 3 Sheet có công thức SUM.",
                bgColor: Color.FromRgb(22, 163, 74),
                glyph: "BOQ"));

            boqPanelSource.Items.Add(CreateLargeButton(
                id: "MEPAI_BTN_MAPPING",
                text: "Mapping\nBlock",
                command: "MEPAI_MAPPING",
                tooltip: "Mở file cấu hình Mapping Block chuẩn công ty (Tên Block CAD -> Tên thiết bị BOQ, Hệ thống, ĐVT, Tiền tố Tag).",
                bgColor: Color.FromRgb(124, 58, 237),
                glyph: "MAP"));

            boqPanelSource.Items.Add(CreateLargeButton(
                id: "MEPAI_BTN_LOAD",
                text: "Phụ tải\nTủ điện",
                command: "MEPAI_LOAD",
                tooltip: "Tự lập Bảng phụ tải Tủ điện (Load Schedule - TCVN 9206) ra Excel: công suất, Ks, dòng I_tt, đề xuất CB & tiết diện cáp.",
                bgColor: Color.FromRgb(234, 88, 12),
                glyph: "kW"));

            boqPanelSource.Items.Add(CreateLargeButton(
                id: "MEPAI_BTN_ELVCALC",
                text: "Cấu hình\nhệ ELV",
                command: "MEPAI_ELVCALC",
                tooltip: "Tự tính băng thông Camera, ổ cứng NVR 30 ngày, Switch PoE (+20%), Amply PA và UPS dự phòng ra Excel.",
                bgColor: Color.FromRgb(2, 132, 199),
                glyph: "ELV"));

            boqPanelSource.Items.Add(CreateLargeButton(
                id: "MEPAI_BTN_SPEC",
                text: "Thuyết minh\n(.docx)",
                command: "MEPAI_SPEC",
                tooltip: "Tự động xuất Thuyết minh Thiết kế kỹ thuật Word (.docx) đồng bộ số liệu BOQ, Phụ tải và Cấu hình ELV.",
                bgColor: Color.FromRgb(30, 64, 175),
                glyph: "DOC"));
            tab.Panels.Add(new RibbonPanel { Source = boqPanelSource });

            // Panel 3: Tự động hóa Bản vẽ
            var autoPanelSource = new RibbonPanelSource { Title = "Tự động hóa Bản vẽ" };
            autoPanelSource.Items.Add(CreateLargeButton(
                id: "MEPAI_BTN_AUTOTAG",
                text: "Đánh số\nAuto-Tag",
                command: "MEPAI_AUTOTAG",
                tooltip: "Tự động đánh số thứ tự thiết bị từ trên xuống dưới, trái sang phải (VD: CAM-01, SD-01...).",
                bgColor: Color.FromRgb(217, 119, 6),
                glyph: "TAG"));

            autoPanelSource.Items.Add(CreateLargeButton(
                id: "MEPAI_BTN_BLOCKS",
                text: "Thư viện\nBlock chuẩn",
                command: "MEPAI_BLOCKS",
                tooltip: "Mở Thư viện 12 Block MEP/ELV chuẩn PolaMEP có sẵn Attribute ID và tự gán đúng Layer hệ thống.",
                bgColor: Color.FromRgb(79, 70, 229),
                glyph: "BLK"));

            autoPanelSource.Items.Add(CreateLargeButton(
                id: "MEPAI_BTN_LUX",
                text: "Tính Lux &\nRải đèn",
                command: "MEPAI_LUX",
                tooltip: "Mở bảng tính độ rọi Lux theo TCVN 7114, gợi ý lưới Cột × Hàng và liên kết thẳng sang Rải đèn.",
                bgColor: Color.FromRgb(202, 138, 4),
                glyph: "LUX"));

            autoPanelSource.Items.Add(CreateLargeButton(
                id: "MEPAI_BTN_ARRAY",
                text: "Rải đèn\ntheo phòng",
                command: "MEPAI_ARRAY",
                tooltip: "Rải đèn/thiết bị theo lưới hàng x cột trong phòng (khung chữ nhật hoặc Polyline), tự canh khoảng cách tường và khoảng cách giữa các đèn.",
                bgColor: Color.FromRgb(234, 179, 8),
                glyph: "ĐÈN"));

            autoPanelSource.Items.Add(CreateLargeButton(
                id: "MEPAI_BTN_WIRE",
                text: "Nối dây\ntự động",
                command: "MEPAI_WIRE",
                tooltip: "Tự động nối dây cho nhóm đèn, đầu báo cháy, loa PA, ổ cắm theo đường ngắn nhất (kiểu Cong, Vuông góc 90°, hoặc Thẳng).",
                bgColor: Color.FromRgb(16, 185, 129),
                glyph: "DÂY"));

            autoPanelSource.Items.Add(CreateLargeButton(
                id: "MEPAI_BTN_COVERAGE",
                text: "Vùng phủ\nĐiểm mù",
                command: "MEPAI_COVERAGE",
                tooltip: "Vẽ vùng phủ cho Đầu báo cháy (5.5m), Wi-Fi (12m) hoặc hình quạt góc nhìn Camera (90°/15m) để kiểm tra điểm mù.",
                bgColor: Color.FromRgb(249, 115, 22),
                glyph: "PHỦ"));

            autoPanelSource.Items.Add(CreateLargeButton(
                id: "MEPAI_BTN_LEGEND",
                text: "Vẽ bảng\nLegend",
                command: "MEPAI_LEGEND",
                tooltip: "Tự động vẽ Bảng chú giải ký hiệu thiết bị MEP/ELV có chèn Block thật và tên chuẩn công ty.",
                bgColor: Color.FromRgb(13, 148, 136),
                glyph: "LEG"));

            autoPanelSource.Items.Add(CreateLargeButton(
                id: "MEPAI_BTN_SCHEMATIC",
                text: "Vẽ Sơ đồ\nNguyên lý",
                command: "MEPAI_SCHEMATIC",
                tooltip: "Vẽ tự động sơ đồ nguyên lý hệ thống ELV/MEP (CCTV, LAN, Báo cháy, PA, Tủ điện).",
                bgColor: Color.FromRgb(8, 145, 178),
                glyph: "SĐ"));
            tab.Panels.Add(new RibbonPanel { Source = autoPanelSource });

            // Panel 4: Kiểm soát Hồ sơ & Bàn giao
            var docPanelSource = new RibbonPanelSource { Title = "Kiểm soát Hồ sơ" };
            docPanelSource.Items.Add(CreateLargeButton(
                id: "MEPAI_BTN_QAQC",
                text: "Kiểm tra\nQA/QC",
                command: "MEPAI_QAQC",
                tooltip: "Quét lỗi bản vẽ (Block trùng, sai Layer 0/Defpoints, thiếu Attribute, nét rác dài 0) và khoanh tròn màu đỏ.",
                bgColor: Color.FromRgb(220, 38, 38),
                glyph: "QA"));

            docPanelSource.Items.Add(CreateLargeButton(
                id: "MEPAI_BTN_DIFF",
                text: "So sánh\nRev1/Rev2",
                command: "MEPAI_DIFF",
                tooltip: "So sánh bản vẽ hiện tại với file .dwg cũ (Rev 1): tô Xanh (thêm), Đỏ (xóa), Vàng (dịch vị trí) + xuất Excel chênh lệch.",
                bgColor: Color.FromRgb(147, 51, 234),
                glyph: "DIF"));

            docPanelSource.Items.Add(CreateLargeButton(
                id: "MEPAI_BTN_CLEAN",
                text: "Dọn &\nChuẩn Layer",
                command: "MEPAI_CLEAN",
                tooltip: "1-click đưa Block sai Layer 0/Defpoints về đúng Layer hệ thống theo Mapping + xóa nét vẽ đè trùng (Overkill).",
                bgColor: Color.FromRgb(5, 150, 105),
                glyph: "CLN"));

            docPanelSource.Items.Add(CreateLargeButton(
                id: "MEPAI_BTN_BATCHPDF",
                text: "In PDF\nhàng loạt",
                command: "MEPAI_BATCHPDF",
                tooltip: "Quét tất cả khung tên trong ModelSpace và tự động xuất hàng loạt file PDF đặt theo tên bản vẽ.",
                bgColor: Color.FromRgb(190, 18, 60),
                glyph: "PDF"));

            docPanelSource.Items.Add(CreateLargeButton(
                id: "MEPAI_BTN_CLEARQA",
                text: "Xóa khoanh\nlỗi QA",
                command: "MEPAI_CLEARQA",
                tooltip: "Xóa toàn bộ vòng tròn đánh dấu lỗi trên Layer MEP_AI_QA_ISSUES.",
                bgColor: Color.FromRgb(100, 116, 139),
                glyph: "CLR"));
            tab.Panels.Add(new RibbonPanel { Source = docPanelSource });

            // Panel 5: Thương hiệu Polaris Consultants & Góp ý (bên phải cùng của thanh Ribbon)
            var brandPanelSource = new RibbonPanelSource { Title = "Polaris Consultants" };
            brandPanelSource.Items.Add(new RibbonButton
            {
                Id = "MEPAI_BTN_POLARIS_BRAND",
                Name = "Polaris Consultants",
                Text = "Polaris\nConsultants",
                ShowText = true,
                ShowImage = true,
                Size = RibbonItemSize.Large,
                Orientation = System.Windows.Controls.Orientation.Vertical,
                LargeImage = CreateBrandLogoBadge(32),
                Image = CreateBrandLogoBadge(16),
                ToolTip = "POLARIS CONSULTANTS — Orienting Space – Building Sustainability\nBấm để xem thông tin & gửi góp ý tới contact@polarisconsultants.com.vn",
                CommandParameter = "MEPAI_FEEDBACK",
                CommandHandler = new RibbonCommandHandler()
            });

            brandPanelSource.Items.Add(CreateLargeButton(
                id: "MEPAI_BTN_FEEDBACK",
                text: "Góp ý &\nHỗ trợ",
                command: "MEPAI_FEEDBACK",
                tooltip: "Gửi góp ý tính năng hoặc báo lỗi về email contact@polarisconsultants.com.vn.",
                bgColor: Color.FromRgb(14, 65, 116),
                glyph: "✉"));
            tab.Panels.Add(new RibbonPanel { Source = brandPanelSource });

            ribbon.Tabs.Add(tab);
            _initialized = true;
        }

        private static RibbonButton CreateLargeButton(
            string id,
            string text,
            string command,
            string tooltip,
            Color bgColor,
            string glyph)
        {
            return new RibbonButton
            {
                Id = id,
                Name = text.Replace("\n", " "),
                Text = text,
                ShowText = true,
                ShowImage = true,
                Size = RibbonItemSize.Large,
                Orientation = System.Windows.Controls.Orientation.Vertical,
                LargeImage = CreateBadgeIcon(32, bgColor, glyph),
                Image = CreateBadgeIcon(16, bgColor, glyph),
                ToolTip = tooltip,
                CommandParameter = command,
                CommandHandler = new RibbonCommandHandler()
            };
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
                                new Pen(new SolidColorBrush(Color.FromRgb(14, 65, 116)), Math.Max(1.0, size * 0.04)),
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
            catch
            {
                // Fallback to badge
            }

            return CreateBadgeIcon(size, Color.FromRgb(14, 65, 116), "PC");
        }

        private static ImageSource CreateBadgeIcon(int size, Color bgColor, string glyph)
        {
            var visual = new DrawingVisual();
            using (var dc = visual.RenderOpen())
            {
                var rect = new Rect(1, 1, size - 2, size - 2);
                var radius = size * 0.22;
                var bgBrush = new SolidColorBrush(bgColor);
                var borderPen = new Pen(new SolidColorBrush(Color.FromArgb(200, 255, 255, 255)), Math.Max(1.0, size * 0.04));
                dc.DrawRoundedRectangle(bgBrush, borderPen, rect, radius, radius);

                double fontSize = glyph.Length >= 3 ? size * 0.30 : size * 0.38;
                var formattedText = new FormattedText(
                    glyph,
                    System.Globalization.CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight,
                    new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal),
                    fontSize,
                    Brushes.White,
                    1.0);

                var textOrigin = new Point(
                    (size - formattedText.Width) / 2.0,
                    (size - formattedText.Height) / 2.0);
                dc.DrawText(formattedText, textOrigin);
            }

            var rtb = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(visual);
            rtb.Freeze();
            return rtb;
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
