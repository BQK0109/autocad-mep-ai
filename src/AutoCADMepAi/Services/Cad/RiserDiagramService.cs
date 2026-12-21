using System;
using System.Collections.Generic;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;

namespace AutoCADMepAi.Services.Cad
{
    public class RiserSpec
    {
        public string Title { get; set; } = "SƠ ĐỒ NGUYÊN LÝ TRỤC ĐỨNG MEP";
        public string SystemCode { get; set; } = "ELEC"; // ELEC, ELV, PLUMB, FIRE
        public int Basements { get; set; } = 2;
        public int Floors { get; set; } = 15;
        public double FloorHeightM { get; set; } = 3.3;
    }

    /// <summary>
    /// Tự động vẽ Mặt cắt đứng trục kỹ thuật (Auto Riser Diagram) theo số tầng Hầm + Tầng nổi và hệ thống MEP/ELV.
    /// </summary>
    public static class RiserDiagramService
    {
        public const string RiserLayer = "MEP_AI_RISER";

        public static void DrawRiserInteractive(Document doc, RiserSpec spec)
        {
            if (doc == null || spec == null) return;
            var ed = doc.Editor;
            var db = doc.Database;

            var ptRes = ed.GetPoint("\nChọn điểm góc dưới-trái để đặt Sơ đồ Nguyên lý Trục đứng (Riser Diagram): ");
            if (ptRes.Status != PromptStatus.OK) return;

            var origin = ptRes.Value;
            double rowH = 1400.0;
            double totalW = 14000.0;
            double shaftX = origin.X + 4200.0;
            double boxW = 1800.0;
            double boxH = 650.0;

            string boxPrefix = spec.SystemCode switch
            {
                "ELV" => "SW/IDF-",
                "PLUMB" => "GV/WM-",
                "FIRE" => "ZCV/FHC-",
                _ => "DB-"
            };
            string trunkLabel = spec.SystemCode switch
            {
                "ELV" => "TRỤC CÁP QUANG 12FO + CÁP CHỐNG CHÁY",
                "PLUMB" => "TRỤC CẤP PPR D90 / THOÁT uPVC D160",
                "FIRE" => "TRỤC CHỮA CHÁY DN150 (SCH40)",
                _ => "TRỤC BUSWAY / CÁP CXV 4x185 + E95"
            };
            short trunkColor = spec.SystemCode switch
            {
                "ELV" => 4,   // Cyan
                "PLUMB" => 5, // Blue
                "FIRE" => 1,  // Red
                _ => 30       // Orange
            };

            var levelLabels = new List<(string Name, double ElevM)>();
            for (int b = spec.Basements; b >= 1; b--)
            {
                levelLabels.Add(($"HẦM B{b}", -b * spec.FloorHeightM));
            }
            for (int f = 1; f <= spec.Floors; f++)
            {
                levelLabels.Add(($"TẦNG {f}", (f - 1) * spec.FloorHeightM));
            }
            levelLabels.Add(("TẦNG MÁI", spec.Floors * spec.FloorHeightM));

            using (doc.LockDocument())
            using (var tr = db.TransactionManager.StartTransaction())
            {
                EnsureLayer(db, tr, RiserLayer, 7);
                string trunkLayer = $"{RiserLayer}_{spec.SystemCode}";
                EnsureLayer(db, tr, trunkLayer, trunkColor);

                var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);

                double topY = origin.Y + levelLabels.Count * rowH;

                // Tiêu đề sơ đồ
                var titleTxt = new DBText
                {
                    Position = new Point3d(origin.X, topY + 700, 0),
                    Height = 450,
                    TextString = $"{spec.Title} ({spec.Basements} HẦM + {spec.Floors} TẦNG)",
                    Layer = RiserLayer
                };
                ms.AppendEntity(titleTxt);
                tr.AddNewlyCreatedDBObject(titleTxt, true);

                // Đường trục đứng chính (Riser Trunk)
                var trunkLine = new Line(
                    new Point3d(shaftX, origin.Y + rowH * 0.4, 0),
                    new Point3d(shaftX, topY - rowH * 0.4, 0))
                { Layer = trunkLayer };
                ms.AppendEntity(trunkLine);
                tr.AddNewlyCreatedDBObject(trunkLine, true);

                // Ghi chú trục đứng
                var trunkNote = new DBText
                {
                    Position = new Point3d(shaftX - 250, origin.Y + rowH * 1.5, 0),
                    Height = 220,
                    Rotation = Math.PI / 2.0,
                    TextString = trunkLabel,
                    Layer = trunkLayer
                };
                ms.AppendEntity(trunkNote);
                tr.AddNewlyCreatedDBObject(trunkNote, true);

                // Vẽ từng tầng: sàn, cao độ, hộp kỹ thuật & nhánh ra tầng
                for (int i = 0; i < levelLabels.Count; i++)
                {
                    double y = origin.Y + i * rowH;
                    var lv = levelLabels[i];

                    // Đường sàn ngang
                    var slab = new Line(new Point3d(origin.X, y, 0), new Point3d(origin.X + totalW, y, 0))
                    { Layer = RiserLayer };
                    ms.AppendEntity(slab);
                    tr.AddNewlyCreatedDBObject(slab, true);

                    // Tên tầng + Cao độ
                    string elevStr = lv.ElevM >= 0 ? $"+{lv.ElevM:0.000}" : $"{lv.ElevM:0.000}";
                    var lvTxt = new DBText
                    {
                        Position = new Point3d(origin.X + 150, y + 250, 0),
                        Height = 240,
                        TextString = $"{lv.Name}  (EL {elevStr}m)",
                        Layer = RiserLayer
                    };
                    ms.AppendEntity(lvTxt);
                    tr.AddNewlyCreatedDBObject(lvTxt, true);

                    // Hộp kỹ thuật / Tủ tầng nối từ trục đứng
                    double midY = y + rowH * 0.5;
                    double boxX = shaftX + 1200;

                    var tap = new Line(new Point3d(shaftX, midY, 0), new Point3d(boxX, midY, 0)) { Layer = trunkLayer };
                    var dot = new Circle(new Point3d(shaftX, midY, 0), Vector3d.ZAxis, 90) { Layer = trunkLayer };
                    ms.AppendEntity(tap);
                    tr.AddNewlyCreatedDBObject(tap, true);
                    ms.AppendEntity(dot);
                    tr.AddNewlyCreatedDBObject(dot, true);

                    var box = new Polyline(4);
                    box.AddVertexAt(0, new Point2d(boxX, midY - boxH / 2), 0, 0, 0);
                    box.AddVertexAt(1, new Point2d(boxX + boxW, midY - boxH / 2), 0, 0, 0);
                    box.AddVertexAt(2, new Point2d(boxX + boxW, midY + boxH / 2), 0, 0, 0);
                    box.AddVertexAt(3, new Point2d(boxX, midY + boxH / 2), 0, 0, 0);
                    box.Closed = true;
                    box.Layer = trunkLayer;
                    ms.AppendEntity(box);
                    tr.AddNewlyCreatedDBObject(box, true);

                    string shortCode = lv.Name.Replace("HẦM ", "").Replace("TẦNG ", "F").Replace("MÁI", "ROOF");
                    var boxTxt = new DBText
                    {
                        Position = new Point3d(boxX + boxW / 2, midY, 0),
                        HorizontalMode = TextHorizontalMode.TextCenter,
                        VerticalMode = TextVerticalMode.TextVerticalMid,
                        AlignmentPoint = new Point3d(boxX + boxW / 2, midY, 0),
                        Height = 210,
                        TextString = $"{boxPrefix}{shortCode}",
                        Layer = RiserLayer
                    };
                    boxTxt.AdjustAlignment(db);
                    ms.AppendEntity(boxTxt);
                    tr.AddNewlyCreatedDBObject(boxTxt, true);

                    // Nhánh cấp ra mặt bằng tầng
                    var branch = new Line(new Point3d(boxX + boxW, midY, 0), new Point3d(origin.X + totalW - 800, midY, 0))
                    { Layer = trunkLayer };
                    ms.AppendEntity(branch);
                    tr.AddNewlyCreatedDBObject(branch, true);
                }

                tr.Commit();
            }

            ed.WriteMessage($"\n[PolaMEP] Đã vẽ xong Sơ đồ Trục đứng '{spec.Title}' ({levelLabels.Count} mức tầng). Nhấn Ctrl+Z để hoàn tác.\n");
        }

        private static void EnsureLayer(Database db, Transaction tr, string layerName, short colorIndex)
        {
            var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
            if (lt.Has(layerName)) return;
            lt.UpgradeOpen();
            var ltr = new LayerTableRecord
            {
                Name = layerName,
                Color = Color.FromColorIndex(ColorMethod.ByAci, colorIndex)
            };
            lt.Add(ltr);
            tr.AddNewlyCreatedDBObject(ltr, true);
        }
    }
}
