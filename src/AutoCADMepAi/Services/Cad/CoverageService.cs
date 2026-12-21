using System;
using System.Collections.Generic;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;

namespace AutoCADMepAi.Services.Cad
{
    /// <summary>
    /// Vẽ vùng phủ / bán kính bảo vệ cho thiết bị MEP/ELV để kiểm tra điểm mù:
    /// - Báo cháy (vòng tròn bán kính 5.5m theo TCVN 5738)
    /// - Wi-Fi AP (vòng tròn bán kính 12m)
    /// - Camera (hình quạt góc nhìn 90° / 15m xoay đúng theo hướng Block Camera)
    /// - Tùy chỉnh bán kính.
    /// </summary>
    public static class CoverageService
    {
        public const string CoverageLayerName = "MEP_AI_COVERAGE";

        public static void RunInteractive(Document doc)
        {
            if (doc == null) return;
            var ed = doc.Editor;
            var db = doc.Database;

            ed.WriteMessage("\n========== PolaMEP - KIỂM TRA VÙNG PHỦ / ĐIỂM MÙ ==========");

            // BƯỚC 1: Lấy các Block đang chọn sẵn hoặc yêu cầu quét chọn
            var blockIds = new List<ObjectId>();
            var implied = ed.SelectImplied();
            if (implied.Status == PromptStatus.OK && implied.Value != null && implied.Value.Count > 0)
            {
                using (var tr = db.TransactionManager.StartTransaction())
                {
                    foreach (var id in implied.Value.GetObjectIds())
                    {
                        if (tr.GetObject(id, OpenMode.ForRead) is BlockReference)
                        {
                            blockIds.Add(id);
                        }
                    }
                    tr.Commit();
                }

                if (blockIds.Count > 0)
                {
                    ed.WriteMessage($"\nBước 1/3 - Đã nhận {blockIds.Count} Block thiết bị đang chọn sẵn.");
                }
            }

            if (blockIds.Count == 0)
            {
                var filter = new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "INSERT") });
                var pso = new PromptSelectionOptions
                {
                    MessageForAdding = "\nBước 1/3 - Quét chọn các Block thiết bị cần kiểm tra vùng phủ: "
                };
                var psr = ed.GetSelection(pso, filter);
                if (psr.Status != PromptStatus.OK || psr.Value == null || psr.Value.Count == 0) return;
                blockIds.AddRange(psr.Value.GetObjectIds());
            }

            // BƯỚC 2: Chọn loại thiết bị
            var pko = new PromptKeywordOptions("\nBước 2/3 - Loại thiết bị [BaoChay/WiFi/Camera/TuyChinh] <BaoChay>: ");
            pko.Keywords.Add("BaoChay");
            pko.Keywords.Add("WiFi");
            pko.Keywords.Add("Camera");
            pko.Keywords.Add("TuyChinh");
            pko.Keywords.Default = "BaoChay";
            pko.AllowNone = true;
            var pkr = ed.GetKeywords(pko);
            if (pkr.Status == PromptStatus.Cancel || pkr.Status == PromptStatus.Error) return;
            string mode = pkr.Status == PromptStatus.OK ? pkr.StringResult : "BaoChay";

            double defaultRadius = mode == "BaoChay" ? 5500.0
                                 : mode == "WiFi" ? 12000.0
                                 : mode == "Camera" ? 15000.0
                                 : 5000.0;

            short colorIndex = mode == "BaoChay" ? (short)30   // Cam
                             : mode == "WiFi" ? (short)5       // Xanh dương
                             : mode == "Camera" ? (short)4     // Cyan
                             : (short)6;                       // Tím

            // BƯỚC 3: Nhập bán kính (và góc mở nếu là Camera)
            var pdo = new PromptDoubleOptions($"\nBước 3/3 - Bán kính vùng phủ (đơn vị bản vẽ) <{defaultRadius:0}>: ")
            {
                AllowZero = false,
                AllowNegative = false,
                AllowNone = true,
                DefaultValue = defaultRadius
            };
            var pdr = ed.GetDouble(pdo);
            if (pdr.Status == PromptStatus.Cancel || pdr.Status == PromptStatus.Error) return;
            double radius = pdr.Status == PromptStatus.OK ? pdr.Value : defaultRadius;

            double fovDeg = 90.0;
            if (mode == "Camera")
            {
                var pfo = new PromptDoubleOptions("\n          Góc mở Camera (độ, VD: 90 hoặc 110) <90>: ")
                {
                    AllowZero = false,
                    AllowNegative = false,
                    AllowNone = true,
                    DefaultValue = 90.0
                };
                var pfr = ed.GetDouble(pfo);
                if (pfr.Status == PromptStatus.Cancel || pfr.Status == PromptStatus.Error) return;
                fovDeg = pfr.Status == PromptStatus.OK ? Math.Min(359.0, Math.Max(10.0, pfr.Value)) : 90.0;
            }

            int created = 0;
            using (var tr = doc.TransactionManager.StartTransaction())
            {
                CadDispatcher.EnsureLayer(db, tr, CoverageLayerName, colorIndex);
                var space = (BlockTableRecord)tr.GetObject(db.CurrentSpaceId, OpenMode.ForWrite);

                foreach (var id in blockIds)
                {
                    if (!(tr.GetObject(id, OpenMode.ForRead) is BlockReference br)) continue;

                    var pos = br.Position;
                    if (mode == "Camera")
                    {
                        var cone = BuildCameraCone(pos, br.Rotation, radius, fovDeg, CoverageLayerName, colorIndex);
                        space.AppendEntity(cone);
                        tr.AddNewlyCreatedDBObject(cone, true);
                        created++;
                    }
                    else
                    {
                        var circle = new Circle(pos, Vector3d.ZAxis, radius)
                        {
                            Layer = CoverageLayerName,
                            ColorIndex = colorIndex
                        };
                        space.AppendEntity(circle);
                        tr.AddNewlyCreatedDBObject(circle, true);
                        created++;
                    }
                }

                tr.Commit();
            }

            ed.UpdateScreen();
            ed.WriteMessage($"\n[PolaMEP] Đã vẽ {created} vùng phủ ({mode}, R={radius:0}) trên Layer '{CoverageLayerName}'.");
            ed.WriteMessage("\nGõ MEPAI_CLEARCOV để xóa sạch vùng phủ trước khi in, hoặc bấm Ctrl+Z để hoàn tác.\n");
        }

        public static int ClearCoverage(Document doc)
        {
            int removed = 0;
            var db = doc.Database;
            using (var tr = db.TransactionManager.StartTransaction())
            {
                var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForRead);
                foreach (ObjectId objId in ms)
                {
                    var ent = tr.GetObject(objId, OpenMode.ForRead) as Entity;
                    if (ent != null && string.Equals(ent.Layer, CoverageLayerName, StringComparison.OrdinalIgnoreCase))
                    {
                        ent.UpgradeOpen();
                        ent.Erase();
                        removed++;
                    }
                }
                tr.Commit();
            }

            doc.Editor.UpdateScreen();
            return removed;
        }

        private static Polyline BuildCameraCone(
            Point3d origin, double rotationRad, double radius, double fovDegrees, string layer, short colorIndex)
        {
            double halfRad = (fovDegrees * Math.PI / 180.0) / 2.0;
            double a1 = rotationRad - halfRad;
            double a2 = rotationRad + halfRad;

            var p0 = new Point2d(origin.X, origin.Y);
            var p1 = new Point2d(origin.X + radius * Math.Cos(a1), origin.Y + radius * Math.Sin(a1));
            var p2 = new Point2d(origin.X + radius * Math.Cos(a2), origin.Y + radius * Math.Sin(a2));

            // Bulge cho cung tròn có góc ở tâm = fovDegrees
            double bulge = Math.Tan(halfRad / 2.0);

            var pl = new Polyline
            {
                Layer = layer,
                ColorIndex = colorIndex,
                Closed = true
            };
            pl.AddVertexAt(0, p0, 0, 0, 0);
            pl.AddVertexAt(1, p1, bulge, 0, 0);
            pl.AddVertexAt(2, p2, 0, 0, 0);
            return pl;
        }
    }
}
