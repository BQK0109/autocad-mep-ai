using System;
using System.IO;
using AutoCADMepAi.Services.Cad;
using Autodesk.AutoCAD.ApplicationServices;

namespace AutoCADMepAi.Services
{
    public class DesignSpecResult
    {
        public string DrawingName { get; set; }
        public int TotalDevices { get; set; }
        public double TotalDemandKw { get; set; }
        public int CameraCount { get; set; }
        public string ExportedDocxPath { get; set; }
        public string Note { get; set; }
    }

    public static class DesignSpecService
    {
        public static DesignSpecResult GenerateDesignSpecDocx(Document doc)
        {
            var mapping = BlockMappingService.Load();
            var settings = SettingsService.Load();

            var boq = BoqService.ExtractBoq(doc, "all", "", "", exportCsv: false,
                unitToMeters: settings.DrawingUnitToMeters, excludeNonMep: true, includeNestedBlocks: true);
            var load = EngineeringCalcService.CalculateLoadSchedule(doc, "all");
            var elv = EngineeringCalcService.CalculateElvSizing(doc, 30, 4.0);

            var exportDir = SettingsService.GetExportDirectory();
            var safeName = Path.GetFileNameWithoutExtension(boq.DrawingName);
            foreach (var c in Path.GetInvalidFileNameChars()) safeName = safeName.Replace(c, '_');
            var docxPath = Path.Combine(exportDir, $"THUYET_MINH_MEP_ELV_{safeName}_{DateTime.Now:yyyyMMdd_HHmmss}.docx");

            WordDocxWriter.ExportDesignSpecDocx(boq, load, elv, mapping, docxPath);

            return new DesignSpecResult
            {
                DrawingName = boq.DrawingName,
                TotalDevices = boq.TotalBlocks,
                TotalDemandKw = load.TotalDemandKw,
                CameraCount = elv.CameraCount,
                ExportedDocxPath = docxPath,
                Note = "Đã xuất xong Thuyết minh Thiết kế kỹ thuật Word (.docx) đồng bộ 100% số liệu từ bản vẽ AutoCAD!"
            };
        }
    }
}
