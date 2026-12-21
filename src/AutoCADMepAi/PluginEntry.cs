using System;
using System.Diagnostics;
using System.Drawing;
using AutoCADMepAi.Services;
using AutoCADMepAi.Services.Cad;
using AutoCADMepAi.UI;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.Runtime;
using Autodesk.AutoCAD.Windows;

[assembly: ExtensionApplication(typeof(AutoCADMepAi.PluginEntry))]
[assembly: CommandClass(typeof(AutoCADMepAi.PluginEntry))]

namespace AutoCADMepAi
{
    public class PluginEntry : IExtensionApplication
    {
        private static PaletteSet _paletteSet;
        private static ChatPanel _chatControl;
        private static readonly Guid PaletteGuid = new Guid("7E4A6D21-9A2B-4E11-8B84-9E5C1D2A2023");

        public void Initialize()
        {
            UpdateService.CleanupOldVersionFolders();
            RibbonBuilder.Register();
            var doc = Application.DocumentManager.MdiActiveDocument;
            doc?.Editor.WriteMessage("\n[PolaMEP AI v3.5] Đã nạp tab 'MEP/ELV AI' (Polaris Consultants)! Hỗ trợ AutoCAD 2020-2026.\n");
        }

        public void Terminate()
        {
            if (_paletteSet != null)
            {
                _paletteSet.Dispose();
                _paletteSet = null;
                _chatControl = null;
            }
        }

        private static ChatPanel EnsurePanelOpen()
        {
            if (_paletteSet == null)
            {
                _paletteSet = new PaletteSet("MEP/ELV AI Assistant", PaletteGuid)
                {
                    Style = PaletteSetStyles.ShowAutoHideButton |
                            PaletteSetStyles.ShowCloseButton |
                            PaletteSetStyles.ShowPropertiesMenu,
                    MinimumSize = new Size(340, 500),
                    Size = new Size(440, 740),
                    DockEnabled = DockSides.Left | DockSides.Right
                };

                _chatControl = new ChatPanel();
                _paletteSet.AddVisual("Chat AI", _chatControl);
                _paletteSet.Visible = true;
                _paletteSet.Dock = DockSides.Right;
            }
            else
            {
                _paletteSet.Visible = true;
            }

            return _chatControl;
        }

        [CommandMethod("MEPAI")]
        public static void OpenMepAiPanel()
        {
            EnsurePanelOpen();
        }

        [CommandMethod("MEPAI_BOQ")]
        public static void RunBoqFromRibbon()
        {
            var panel = EnsurePanelOpen();
            panel.TriggerPrompt(
                "Hãy bóc khối lượng BOQ thiết bị MEP/ELV theo bảng Mapping chuẩn công ty (tự lọc bỏ Layer kiến trúc/khung tên, đếm cả Nested Block) và chiều dài tuyến dây/ống theo Layer, đồng thời xuất ra file Excel (.xlsx).");
        }

        [CommandMethod("MEPAI_MAPPING")]
        public static void OpenMappingFileFromRibbon()
        {
            BlockMappingService.Load(); // Đảm bảo file tồn tại với dữ liệu mẫu
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = BlockMappingService.MappingFilePath,
                    UseShellExecute = true
                });
            }
            catch
            {
                var panel = EnsurePanelOpen();
                panel.TriggerPrompt("Hãy liệt kê danh sách quy tắc Mapping Block chuẩn công ty hiện tại.");
            }
        }

        [CommandMethod("MEPAI_AUTOTAG")]
        public static void RunAutoTagFromRibbon()
        {
            var panel = EnsurePanelOpen();
            panel.TriggerPrompt(
                "Hãy kiểm tra xem mình có đang chọn thiết bị nào không: nếu có thì tự động đánh số (Auto-Tagging) các thiết bị đang chọn từ trên xuống dưới, trái sang phải theo tiền tố trong Mapping công ty; nếu chưa chọn gì thì báo mình danh sách các Block thiết bị trên bản vẽ để mình chọn loại cần đánh số.");
        }

        [CommandMethod("MEPAI_ARRAY", CommandFlags.Modal | CommandFlags.Redraw)]
        public static void RunDeviceArray()
        {
            DeviceArrayService.RunInteractive(Application.DocumentManager.MdiActiveDocument);
        }

        [CommandMethod("MEPAI_WIRE", CommandFlags.Modal | CommandFlags.Redraw)]
        public static void RunAutoWiring()
        {
            AutoWiringService.RunInteractive(Application.DocumentManager.MdiActiveDocument);
        }

        [CommandMethod("MEPAI_COVERAGE", CommandFlags.Modal | CommandFlags.Redraw)]
        public static void RunCoverageCheck()
        {
            CoverageService.RunInteractive(Application.DocumentManager.MdiActiveDocument);
        }

        [CommandMethod("MEPAI_CLEARCOV")]
        public static void ClearCoverageCommand()
        {
            var doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            int removed = CoverageService.ClearCoverage(doc);
            doc.Editor.WriteMessage($"\n[PolaMEP] Đã xóa {removed} vùng phủ trên Layer '{CoverageService.CoverageLayerName}'.\n");
        }

        [CommandMethod("MEPAI_DIFF", CommandFlags.Modal)]
        public static void RunCadDiffCommand()
        {
            var panel = EnsurePanelOpen();
            panel.TriggerPrompt("Hãy so sánh bản vẽ hiện tại (Rev 2) với file bản vẽ cũ (Rev 1), tô màu Xanh/Đỏ/Vàng các thay đổi và xuất Excel chênh lệch khối lượng.");
        }

        [CommandMethod("MEPAI_CLEARDIFF")]
        public static void ClearCadDiffCommand()
        {
            var doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            int removed = CadDiffService.ClearDiffHighlights(doc);
            doc.Editor.WriteMessage($"\n[PolaMEP] Đã xóa {removed} đánh dấu so sánh bản vẽ.\n");
        }

        [CommandMethod("MEPAI_BATCHPDF", CommandFlags.Modal)]
        public static void RunBatchPdfCommand()
        {
            BatchPlotService.RunInteractive(Application.DocumentManager.MdiActiveDocument);
        }

        [CommandMethod("MEPAI_CLEAN")]
        public static void RunLayerCleanupCommand()
        {
            var panel = EnsurePanelOpen();
            panel.TriggerPrompt("Hãy dọn và chuẩn hóa bản vẽ 1-click: gom các Block nằm nhầm Layer 0/Defpoints về đúng Layer hệ thống theo bảng Mapping công ty và xóa các nét vẽ đè trùng (Overkill), nét rác dài 0.");
        }

        [CommandMethod("MEPAI_LOAD")]
        public static void RunLoadScheduleCommand()
        {
            var panel = EnsurePanelOpen();
            panel.TriggerPrompt("Hãy tự lập Bảng phụ tải Tủ điện (Load Schedule) từ các thiết bị trên bản vẽ này và xuất file Excel (.xlsx) có công thức tính công suất, dòng điện, chọn CB và tiết diện cáp.");
        }

        [CommandMethod("MEPAI_ELVCALC")]
        public static void RunElvSizingCommand()
        {
            var panel = EnsurePanelOpen();
            panel.TriggerPrompt("Hãy tính toán cấu hình hệ thống ELV (CCTV, ổ cứng NVR lưu 30 ngày, số port & nguồn Switch PoE, Amply PA và UPS dự phòng) từ các thiết bị trên bản vẽ và xuất file Excel (.xlsx).");
        }

        [CommandMethod("MEPAI_SPEC")]
        public static void RunExportDesignSpecCommand()
        {
            var panel = EnsurePanelOpen();
            panel.TriggerPrompt("Hãy tự động xuất Thuyết minh Thiết kế kỹ thuật Word (.docx) đồng bộ toàn bộ số liệu BOQ, Bảng phụ tải Tủ điện và Cấu hình hệ ELV từ bản vẽ hiện tại.");
        }

        [CommandMethod("MEPAI_LUX", CommandFlags.Modal)]
        public static void RunLuxCalculatorCommand()
        {
            var win = new LuxCalculatorWindow();
            if (win.ShowDialog() == true && win.LaunchArrayRequested)
            {
                DeviceArrayService.SetPresetGrid(win.RecommendedCols, win.RecommendedRows);
                var doc = Application.DocumentManager.MdiActiveDocument;
                doc?.SendStringToExecute("MEPAI_ARRAY ", true, false, false);
            }
        }

        [CommandMethod("MEPAI_BLOCKS", CommandFlags.Modal)]
        public static void RunBlockLibraryCommand()
        {
            var win = new BlockLibraryWindow();
            if (win.ShowDialog() == true && win.SelectedBlock != null)
            {
                StandardBlockLibraryService.InsertStandardBlockInteractive(
                    Application.DocumentManager.MdiActiveDocument, win.SelectedBlock);
            }
        }

        [CommandMethod("MEPAI_FEEDBACK", CommandFlags.Modal)]
        public static void RunFeedbackCommand()
        {
            var win = new FeedbackWindow();
            win.ShowDialog();
        }

        [CommandMethod("MEPAI_LANG")]
        public static void ToggleLanguageCommand()
        {
            var next = LocalizationService.ToggleLanguage();
            var doc = Application.DocumentManager.MdiActiveDocument;
            doc?.Editor.WriteMessage(next == "en"
                ? "\n[PolaMEP] Switched UI language to English.\n"
                : "\n[PolaMEP] Đã chuyển ngôn ngữ giao diện sang Tiếng Việt.\n");
        }

        [CommandMethod("MEPAI_LEGEND")]
        public static void RunLegendFromRibbon()
        {
            var panel = EnsurePanelOpen();
            panel.TriggerPrompt(
                "Hãy tự động vẽ Bảng chú giải ký hiệu thiết bị MEP/ELV (Auto-Legend) từ bản vẽ hiện tại, có chèn Block ký hiệu thật và tên thiết bị chuẩn công ty.");
        }

        [CommandMethod("MEPAI_QAQC")]
        public static void RunQaQcFromRibbon()
        {
            var panel = EnsurePanelOpen();
            panel.TriggerPrompt(
                "Hãy kiểm tra lỗi bản vẽ (Block trùng, sai Layer 0/Defpoints, thiếu Attribute, nét vẽ rác dài 0) và khoanh tròn màu đỏ các vị trí lỗi trên bản vẽ.");
        }

        [CommandMethod("MEPAI_CLEARQA")]
        public static void ClearQaFromRibbon()
        {
            var panel = EnsurePanelOpen();
            panel.TriggerPrompt("Hãy xóa toàn bộ vòng tròn đánh dấu lỗi QA/QC trên bản vẽ.");
        }

        [CommandMethod("MEPAI_SCHEMATIC")]
        public static void RunSchematicFromRibbon()
        {
            var panel = EnsurePanelOpen();
            panel.TriggerPrompt(
                "Hãy đọc tổng quan bản vẽ hiện tại và vẽ sơ đồ nguyên lý hệ thống MEP/ELV phù hợp (hoặc nếu bản vẽ đang trống thì vẽ sơ đồ nguyên lý mẫu hệ CCTV gồm 1 NVR 16 kênh, 2 Switch PoE 8 port, 12 Camera IP dùng cáp Cat6).");
        }

        [CommandMethod("MEPAI_SPRINKLER", CommandFlags.Modal | CommandFlags.Redraw)]
        public static void RunSprinklerArrayCommand()
        {
            SprinklerArrayService.RunInteractive(Application.DocumentManager.MdiActiveDocument);
        }

        [CommandMethod("MEPAI_DUCT", CommandFlags.Modal | CommandFlags.Redraw)]
        public static void RunDuctSizerCommand()
        {
            var win = new DuctSizerWindow();
            if (win.ShowDialog() == true && win.DrawRequested && win.LastResult != null)
            {
                HvacDuctService.DrawDoubleLineDuctInteractive(Application.DocumentManager.MdiActiveDocument, win.LastResult);
            }
        }

        [CommandMethod("MEPAI_PIPE", CommandFlags.Modal)]
        public static void RunPipeSizerCommand()
        {
            var win = new PipeSizerWindow();
            win.ShowDialog();
        }

        [CommandMethod("MEPAI_DWGLIST", CommandFlags.Modal | CommandFlags.Redraw)]
        public static void RunDrawingListCommand()
        {
            DrawingListService.RunInteractive(Application.DocumentManager.MdiActiveDocument);
        }

        [CommandMethod("MEPAI_FIXFONT", CommandFlags.Modal | CommandFlags.Redraw)]
        public static void RunFixFontCommand()
        {
            FontConverterService.ConvertDrawingToUnicode(Application.DocumentManager.MdiActiveDocument);
        }

        [CommandMethod("MEPAI_MLEADER", CommandFlags.Modal | CommandFlags.Redraw)]
        public static void RunAutoMLeaderCommand()
        {
            AutoMLeaderService.RunInteractive(Application.DocumentManager.MdiActiveDocument);
        }
    }
}
