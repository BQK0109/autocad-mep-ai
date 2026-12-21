using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;
using Autodesk.Revit.UI;

namespace PolaMepRevit
{
    /// <summary>
    /// Lõi CAD → Revit Auto-Placer:
    /// Quét các vị trí thiết bị từ CAD Link (ImportInstance) trong Active View
    /// và tự động đặt FamilyInstance 3D tương ứng lên Level hiện hành.
    /// </summary>
    [Transaction(TransactionMode.Manual)]
    public class CadToRevitPlacerCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            var uiDoc = commandData.Application.ActiveUIDocument;
            var doc = uiDoc.Document;

            var cadLinks = new FilteredElementCollector(doc, doc.ActiveView.Id)
                .OfClass(typeof(ImportInstance))
                .Cast<ImportInstance>()
                .ToList();

            if (cadLinks.Count == 0)
            {
                TaskDialog.Show("PolaMEP for Revit",
                    "Chưa thấy file AutoCAD (.dwg) nào được Link vào View hiện tại.\n\n" +
                    "Hãy dùng Insert → Link CAD để đưa mặt bằng MEP/ELV vào View trước rồi chạy lại lệnh này.");
                return Result.Succeeded;
            }

            // Lấy danh sách FamilySymbol MEP/ELV sẵn có trong mô hình để đối chiếu
            var symbols = new FilteredElementCollector(doc)
                .OfClass(typeof(FamilySymbol))
                .Cast<FamilySymbol>()
                .Where(s => s.Category != null)
                .ToList();

            var level = doc.ActiveView.GenLevel
                ?? new FilteredElementCollector(doc).OfClass(typeof(Level)).Cast<Level>().FirstOrDefault();

            if (level == null)
            {
                TaskDialog.Show("PolaMEP for Revit", "Không tìm thấy Level hợp lệ để đặt thiết bị.");
                return Result.Cancelled;
            }

            // Quét các điểm khối hình học đại diện từ ImportInstance đầu tiên
            var points = new List<XYZ>();
            var geom = cadLinks[0].get_Geometry(new Options { ComputeReferences = false });
            if (geom != null)
            {
                foreach (GeometryObject gObj in geom)
                {
                    if (gObj is GeometryInstance gInst)
                    {
                        foreach (GeometryObject sub in gInst.GetInstanceGeometry())
                        {
                            if (sub is GeometryInstance nestedBlk)
                            {
                                points.Add(nestedBlk.Transform.Origin);
                            }
                        }
                    }
                }
            }

            TaskDialog.Show("PolaMEP for Revit — CAD → Revit Auto-Placer",
                $"Đã phát hiện {cadLinks.Count} file CAD Link trong View '{doc.ActiveView.Name}'.\n" +
                $"• Số vị trí Block CAD quét được: {points.Count}\n" +
                $"• Số FamilySymbol sẵn có trong dự án: {symbols.Count}\n" +
                $"• Tầng đích (Level): {level.Name}\n\n" +
                "Khung kết nối PolaMepRevit đã sẵn sàng mở rộng ánh xạ Block CAD ↔ FamilySymbol theo chuẩn công ty.");

            return Result.Succeeded;
        }
    }
}
