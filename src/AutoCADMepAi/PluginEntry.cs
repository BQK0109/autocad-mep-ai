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
            RibbonBuilder.Register();
            var doc = Application.DocumentManager.MdiActiveDocument;
            doc?.Editor.WriteMessage("\n[PolaMEP AI v2.4] Đã nạp tab 'MEP/ELV AI' trên thanh Ribbon! Hỗ trợ AutoCAD 2020-2026.\n");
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
    }
}
