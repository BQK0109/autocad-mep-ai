using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;

namespace AutoCADMepAi.Services.Cad
{
    /// <summary>
    /// Rải đầu phun Sprinkler chữa cháy tự động theo TCVN 7336:2021
    /// và tự động nối ống nhánh chữa cháy vào ống trục phân phối.
    /// </summary>
    public static class SprinklerArrayService
    {
        public const string SprinklerLayer = "MEP-PCCC-SPRINKLER";
        public const string BranchPipeLayer = "MEP-PCCC-ONG-NHANH";
        public const string MainPipeLayer = "MEP-PCCC-ONG-TRUC";
        public const string DefaultBlockName = "POLA_SPRINKLER";

        public static void RunInteractive(Document doc)
        {
            if (doc == null) return;
            var ed = doc.Editor;
            var db = doc.Database;

            ed.WriteMessage("\n=======================================================");
            ed.WriteMessage("\n[PolaMEP] RẢI ĐẦU PHUN SPRINKLER CHỮA CHÁY (TCVN 7336)");
            ed.WriteMessage("\n=======================================================\n");

            // 1. Chọn Block đầu phun (hoặc Enter để tự tạo Block chuẩn POLA_SPRINKLER)
            ObjectId blockDefId = ObjectId.Null;
            string blockName = DefaultBlockName;
            double blockScale = 1.0;

            var peo = new PromptEntityOptions("\n[Bước 1/4] Chọn Block đầu phun Sprinkler mẫu (hoặc nhấn Enter để dùng Block chuẩn POLA_SPRINKLER): ");
            peo.SetRejectMessage("\nVui lòng chọn một Block đầu phun (BlockReference).");
            peo.AddAllowedClass(typeof(BlockReference), true);
            peo.AllowNone = true;

            var per = ed.GetEntity(peo);
            if (per.Status == PromptStatus.Cancel) return;

            if (per.Status == PromptStatus.OK)
            {
                using (var tr = db.TransactionManager.StartTransaction())
                {
                    var br = tr.GetObject(per.ObjectId, OpenMode.ForRead) as BlockReference;
                    if (br != null)
                    {
                        blockDefId = br.DynamicBlockTableRecord.IsValid ? br.DynamicBlockTableRecord : br.BlockTableRecord;
                        var btr = tr.GetObject(blockDefId, OpenMode.ForRead) as BlockTableRecord;
                        blockName = btr?.Name ?? DefaultBlockName;
                        blockScale = Math.Abs(br.ScaleFactors.X) > 1e-6 ? Math.Abs(br.ScaleFactors.X) : 1.0;
                    }
                    tr.Commit();
                }
            }

            // 2. Chọn khu vực phòng (Chữ nhật hoặc Polyline kín)
            var zoneOpt = new PromptKeywordOptions("\n[Bước 2/4] Chọn cách khoanh khu vực bảo vệ [HinhChuNhat/Polyline] <HinhChuNhat>: ");
            zoneOpt.Keywords.Add("HinhChuNhat");
            zoneOpt.Keywords.Add("Polyline");
            zoneOpt.Keywords.Default = "HinhChuNhat";
            zoneOpt.AllowNone = true;

            var zoneRes = ed.GetKeywords(zoneOpt);
            if (zoneRes.Status == PromptStatus.Cancel) return;
            string zoneMode = string.IsNullOrEmpty(zoneRes.StringResult) ? "HinhChuNhat" : zoneRes.StringResult;

            double minX, maxX, minY, maxY;
            List<Point2d> polygon = null;

            if (zoneMode == "Polyline")
            {
                var polyOpt = new PromptEntityOptions("\nChọn đường Polyline kín bao quanh khu vực cần rải Sprinkler: ");
                polyOpt.SetRejectMessage("\nVui lòng chọn đối tượng Polyline.");
                polyOpt.AddAllowedClass(typeof(Polyline), true);
                var polyRes = ed.GetEntity(polyOpt);
                if (polyRes.Status != PromptStatus.OK) return;

                using (var tr = db.TransactionManager.StartTransaction())
                {
                    var pl = tr.GetObject(polyRes.ObjectId, OpenMode.ForRead) as Polyline;
                    if (pl == null || pl.NumberOfVertices < 3)
                    {
                        ed.WriteMessage("\nPolyline không hợp lệ.");
                        return;
                    }
                    polygon = new List<Point2d>();
                    for (int i = 0; i < pl.NumberOfVertices; i++)
                    {
                        polygon.Add(pl.GetPoint2dAt(i));
                    }
                    var ext = pl.GeometricExtents;
                    minX = ext.MinPoint.X;
                    maxX = ext.MaxPoint.X;
                    minY = ext.MinPoint.Y;
                    maxY = ext.MaxPoint.Y;
                    tr.Commit();
                }
            }
            else
            {
                var p1Res = ed.GetPoint("\nChọn góc thứ nhất của phòng: ");
                if (p1Res.Status != PromptStatus.OK) return;
                var p2Res = ed.GetCorner(new PromptCornerOptions("\nChọn góc đối diện của phòng: ", p1Res.Value));
                if (p2Res.Status != PromptStatus.OK) return;

                minX = Math.Min(p1Res.Value.X, p2Res.Value.X);
                maxX = Math.Max(p1Res.Value.X, p2Res.Value.X);
                minY = Math.Min(p1Res.Value.Y, p2Res.Value.Y);
                maxY = Math.Max(p1Res.Value.Y, p2Res.Value.Y);
            }

            double width = maxX - minX;
            double height = maxY - minY;
            if (width < 500 || height < 500)
            {
                ed.WriteMessage("\nKhu vực quá nhỏ (< 500mm). Hủy lệnh.\n");
                return;
            }

            // 3. Chọn nhóm nguy cơ cháy theo TCVN 7336:2021
            var hazOpt = new PromptKeywordOptions(
                "\n[Bước 3/4] Nhóm nguy cơ cháy TCVN 7336 [NguyCoThap_12m2/NguyCoTB_9m2/NguyCoCao_9m2/TuyChinh] <NguyCoTB_9m2>: ");
            hazOpt.Keywords.Add("NguyCoThap_12m2");
            hazOpt.Keywords.Add("NguyCoTB_9m2");
            hazOpt.Keywords.Add("NguyCoCao_9m2");
            hazOpt.Keywords.Add("TuyChinh");
            hazOpt.Keywords.Default = "NguyCoTB_9m2";
            hazOpt.AllowNone = true;

            var hazRes = ed.GetKeywords(hazOpt);
            if (hazRes.Status == PromptStatus.Cancel) return;
            string hazard = string.IsNullOrEmpty(hazRes.StringResult) ? "NguyCoTB_9m2" : hazRes.StringResult;

            double maxSpacingMm = 3600;
            double maxWallMm = 1800;
            double maxAreaM2 = 12.0;

            switch (hazard)
            {
                case "NguyCoThap_12m2":
                    maxSpacingMm = 4000;
                    maxWallMm = 2000;
                    maxAreaM2 = 12.0;
                    break;
                case "NguyCoTB_9m2":
                    maxSpacingMm = 3600;
                    maxWallMm = 1800;
                    maxAreaM2 = 9.0;
                    break;
                case "NguyCoCao_9m2":
                    maxSpacingMm = 3000;
                    maxWallMm = 1500;
                    maxAreaM2 = 9.0;
                    break;
                case "TuyChinh":
                    var spOpt = new PromptDoubleOptions("\nNhập khoảng cách tối đa giữa 2 đầu phun (mm) <3600>: ")
                    {
                        DefaultValue = 3600,
                        AllowNegative = false,
                        AllowZero = false
                    };
                    var spRes = ed.GetDouble(spOpt);
                    if (spRes.Status == PromptStatus.Cancel) return;
                    maxSpacingMm = spRes.Value;

                    var wallOpt = new PromptDoubleOptions($"\nNhập khoảng cách tối đa từ đầu phun đến tường (mm) <{maxSpacingMm / 2.0:0}>: ")
                    {
                        DefaultValue = maxSpacingMm / 2.0,
                        AllowNegative = false,
                        AllowZero = false
                    };
                    var wallRes = ed.GetDouble(wallOpt);
                    if (wallRes.Status == PromptStatus.Cancel) return;
                    maxWallMm = wallRes.Value;
                    maxAreaM2 = (maxSpacingMm / 1000.0) * (maxSpacingMm / 1000.0);
                    break;
            }

            // 4. Chọn hướng nối ống nhánh chữa cháy
            var pipeOpt = new PromptKeywordOptions("\n[Bước 4/4] Tự nối ống nhánh chữa cháy? [Ngang/Doc/KhongNoi] <Ngang>: ");
            pipeOpt.Keywords.Add("Ngang");
            pipeOpt.Keywords.Add("Doc");
            pipeOpt.Keywords.Add("KhongNoi");
            pipeOpt.Keywords.Default = "Ngang";
            pipeOpt.AllowNone = true;

            var pipeRes = ed.GetKeywords(pipeOpt);
            if (pipeRes.Status == PromptStatus.Cancel) return;
            string pipeMode = string.IsNullOrEmpty(pipeRes.StringResult) ? "Ngang" : pipeRes.StringResult;

            // Tính lưới tối ưu thỏa mãn đồng thời:
            //   1) dx <= maxSpacingMm, dy <= maxSpacingMm
            //   2) marginX = dx/2 <= maxWallMm, marginY = dy/2 <= maxWallMm
            //   3) (dx/1000)*(dy/1000) <= maxAreaM2
            int cols = Math.Max(1, (int)Math.Ceiling(width / maxSpacingMm));
            int rows = Math.Max(1, (int)Math.Ceiling(height / maxSpacingMm));

            while ((width / cols) / 2.0 > maxWallMm) cols++;
            while ((height / rows) / 2.0 > maxWallMm) rows++;

            while (((width / cols) / 1000.0) * ((height / rows) / 1000.0) > maxAreaM2 + 0.05)
            {
                if (width / cols >= height / rows) cols++;
                else rows++;
            }

            double dx = width / cols;
            double dy = height / rows;
            double marginX = dx / 2.0;
            double marginY = dy / 2.0;
            double actualAreaM2 = (dx / 1000.0) * (dy / 1000.0);

            int placedHeads = 0;
            double totalBranchLenM = 0;
            double totalMainLenM = 0;

            using (doc.LockDocument())
            using (var tr = db.TransactionManager.StartTransaction())
            {
                EnsureLayer(db, tr, SprinklerLayer, 1);  // Đỏ
                EnsureLayer(db, tr, BranchPipeLayer, 1); // Đỏ
                EnsureLayer(db, tr, MainPipeLayer, 6);   // Magenta

                if (blockDefId == ObjectId.Null)
                {
                    blockDefId = EnsureStandardSprinklerBlock(db, tr);
                }

                var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);

                var gridPoints = new List<Point3d>[rows];
                for (int r = 0; r < rows; r++) gridPoints[r] = new List<Point3d>();

                var colPoints = new List<Point3d>[cols];
                for (int c = 0; c < cols; c++) colPoints[c] = new List<Point3d>();

                for (int r = 0; r < rows; r++)
                {
                    double y = minY + marginY + r * dy;
                    for (int c = 0; c < cols; c++)
                    {
                        double x = minX + marginX + c * dx;
                        if (polygon != null && !IsPointInPolygon(new Point2d(x, y), polygon))
                            continue;

                        var pt = new Point3d(x, y, 0);
                        var br = new BlockReference(pt, blockDefId)
                        {
                            Layer = SprinklerLayer,
                            ScaleFactors = new Scale3d(blockScale, blockScale, blockScale)
                        };
                        ms.AppendEntity(br);
                        tr.AddNewlyCreatedDBObject(br, true);

                        gridPoints[r].Add(pt);
                        colPoints[c].Add(pt);
                        placedHeads++;
                    }
                }

                // Vẽ ống nhánh & ống trục phân phối
                if (placedHeads > 0 && pipeMode != "KhongNoi")
                {
                    if (pipeMode == "Ngang")
                    {
                        var mainTiePoints = new List<Point3d>();
                        double mainX = minX + Math.Max(300, marginX * 0.5);

                        for (int r = 0; r < rows; r++)
                        {
                            var pts = gridPoints[r].OrderBy(p => p.X).ToList();
                            if (pts.Count == 0) continue;

                            var tiePt = new Point3d(mainX, pts[0].Y, 0);
                            mainTiePoints.Add(tiePt);

                            var branchEnd = pts[pts.Count - 1];
                            var line = new Line(tiePt, branchEnd) { Layer = BranchPipeLayer };
                            ms.AppendEntity(line);
                            tr.AddNewlyCreatedDBObject(line, true);
                            totalBranchLenM += tiePt.DistanceTo(branchEnd) / 1000.0;
                        }

                        if (mainTiePoints.Count >= 2)
                        {
                            var orderedMain = mainTiePoints.OrderBy(p => p.Y).ToList();
                            var mainLine = new Line(orderedMain.First(), orderedMain.Last()) { Layer = MainPipeLayer };
                            ms.AppendEntity(mainLine);
                            tr.AddNewlyCreatedDBObject(mainLine, true);
                            totalMainLenM = orderedMain.First().DistanceTo(orderedMain.Last()) / 1000.0;
                        }
                    }
                    else if (pipeMode == "Doc")
                    {
                        var mainTiePoints = new List<Point3d>();
                        double mainY = minY + Math.Max(300, marginY * 0.5);

                        for (int c = 0; c < cols; c++)
                        {
                            var pts = colPoints[c].OrderBy(p => p.Y).ToList();
                            if (pts.Count == 0) continue;

                            var tiePt = new Point3d(pts[0].X, mainY, 0);
                            mainTiePoints.Add(tiePt);

                            var branchEnd = pts[pts.Count - 1];
                            var line = new Line(tiePt, branchEnd) { Layer = BranchPipeLayer };
                            ms.AppendEntity(line);
                            tr.AddNewlyCreatedDBObject(line, true);
                            totalBranchLenM += tiePt.DistanceTo(branchEnd) / 1000.0;
                        }

                        if (mainTiePoints.Count >= 2)
                        {
                            var orderedMain = mainTiePoints.OrderBy(p => p.X).ToList();
                            var mainLine = new Line(orderedMain.First(), orderedMain.Last()) { Layer = MainPipeLayer };
                            ms.AppendEntity(mainLine);
                            tr.AddNewlyCreatedDBObject(mainLine, true);
                            totalMainLenM = orderedMain.First().DistanceTo(orderedMain.Last()) / 1000.0;
                        }
                    }
                }

                tr.Commit();
            }

            ed.WriteMessage($"\n[PolaMEP] HOÀN TẤT RẢI SPRINKLER (TCVN 7336):");
            ed.WriteMessage($"\n  • Block: {blockName} | Lưới: {cols} cột × {rows} hàng → Đã đặt: {placedHeads} đầu phun");
            ed.WriteMessage($"\n  • Bước đầu phun: dX = {dx:0} mm, dY = {dy:0} mm | Cách tường: {marginX:0} / {marginY:0} mm");
            ed.WriteMessage($"\n  • Diện tích bảo vệ thực tế: {actualAreaM2:0.00} m²/đầu (Chuẩn ≤ {maxAreaM2:0.0} m²/đầu)");
            if (pipeMode != "KhongNoi")
            {
                ed.WriteMessage($"\n  • Chiều dài ống nhánh ({BranchPipeLayer}): {totalBranchLenM:0.0} m | Ống trục ({MainPipeLayer}): {totalMainLenM:0.0} m");
            }
            ed.WriteMessage("\n  • Nhấn Ctrl+Z nếu muốn hoàn tác.\n");
        }

        private static ObjectId EnsureStandardSprinklerBlock(Database db, Transaction tr)
        {
            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            if (bt.Has(DefaultBlockName)) return bt[DefaultBlockName];

            bt.UpgradeOpen();
            var btr = new BlockTableRecord { Name = DefaultBlockName };
            var id = bt.Add(btr);
            tr.AddNewlyCreatedDBObject(btr, true);

            // Ký hiệu đầu phun Sprinkler chuẩn: vòng tròn D=180mm + dấu chữ thập
            var circle = new Circle(Point3d.Origin, Vector3d.ZAxis, 90);
            var hLine = new Line(new Point3d(-120, 0, 0), new Point3d(120, 0, 0));
            var vLine = new Line(new Point3d(0, -120, 0), new Point3d(0, 120, 0));
            var inner = new Circle(Point3d.Origin, Vector3d.ZAxis, 30);

            foreach (Entity ent in new Entity[] { circle, inner, hLine, vLine })
            {
                ent.Layer = "0";
                btr.AppendEntity(ent);
                tr.AddNewlyCreatedDBObject(ent, true);
            }
            return id;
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

        private static bool IsPointInPolygon(Point2d pt, List<Point2d> poly)
        {
            bool inside = false;
            int j = poly.Count - 1;
            for (int i = 0; i < poly.Count; i++)
            {
                if (((poly[i].Y > pt.Y) != (poly[j].Y > pt.Y)) &&
                    (pt.X < (poly[j].X - poly[i].X) * (pt.Y - poly[i].Y) / (poly[j].Y - poly[i].Y + 1e-9) + poly[i].X))
                {
                    inside = !inside;
                }
                j = i;
            }
            return inside;
        }
    }
}
