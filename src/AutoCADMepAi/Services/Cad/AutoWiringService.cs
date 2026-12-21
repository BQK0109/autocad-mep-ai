using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;

namespace AutoCADMepAi.Services.Cad
{
    /// <summary>
    /// Tự động nối dây cho nhóm thiết bị MEP/ELV (đèn, đầu báo cháy, loa PA, ổ cắm...)
    /// theo đường ngắn nhất (Nearest Neighbor + 2-opt) với 3 kiểu dây: Cong, Vuông góc, Thẳng.
    /// </summary>
    public static class AutoWiringService
    {
        public const string WiringLayerName = "MEP_AI_WIRING";
        private static string _lastStyle = "Cong";

        public static void RunInteractive(Document doc)
        {
            if (doc == null) return;
            var ed = doc.Editor;
            var db = doc.Database;

            ed.WriteMessage("\n========== PolaMEP - TỰ ĐỘNG NỐI DÂY THIẾT BỊ ==========");

            // BƯỚC 1: Lấy các Block đang chọn sẵn hoặc yêu cầu quét chọn
            var deviceIds = new List<ObjectId>();
            var implied = ed.SelectImplied();
            if (implied.Status == PromptStatus.OK && implied.Value != null && implied.Value.Count >= 2)
            {
                using (var tr = db.TransactionManager.StartTransaction())
                {
                    foreach (var id in implied.Value.GetObjectIds())
                    {
                        if (tr.GetObject(id, OpenMode.ForRead) is BlockReference)
                        {
                            deviceIds.Add(id);
                        }
                    }
                    tr.Commit();
                }

                if (deviceIds.Count >= 2)
                {
                    ed.WriteMessage($"\nBước 1/3 - Đã tự động nhận {deviceIds.Count} Block thiết bị đang chọn sẵn.");
                }
                else
                {
                    deviceIds.Clear();
                }
            }

            if (deviceIds.Count < 2)
            {
                var filter = new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "INSERT") });
                var pso = new PromptSelectionOptions
                {
                    MessageForAdding = "\nBước 1/3 - Quét chọn các Block thiết bị cần nối dây (ít nhất 2 thiết bị): "
                };
                var psr = ed.GetSelection(pso, filter);
                if (psr.Status != PromptStatus.OK || psr.Value == null) return;

                deviceIds.AddRange(psr.Value.GetObjectIds());
                if (deviceIds.Count < 2)
                {
                    ed.WriteMessage("\n[PolaMEP] Cần ít nhất 2 Block thiết bị để nối dây.");
                    return;
                }
            }

            // BƯỚC 2: Chọn công tắc / tủ nguồn (tùy chọn)
            ObjectId? sourceId = null;
            var peo = new PromptEntityOptions("\nBước 2/3 - Chọn Block công tắc / tủ nguồn để kéo dây về <Enter = bỏ qua>: ");
            peo.SetRejectMessage("\nĐối tượng phải là Block.");
            peo.AddAllowedClass(typeof(BlockReference), true);
            peo.AllowNone = true;
            var per = ed.GetEntity(peo);
            if (per.Status == PromptStatus.Cancel || per.Status == PromptStatus.Error) return;
            if (per.Status == PromptStatus.OK)
            {
                sourceId = per.ObjectId;
                deviceIds.Remove(per.ObjectId);
            }

            // Lấy tọa độ các thiết bị
            var devicePoints = new List<Point3d>();
            Point3d? sourcePoint = null;
            string sampleLayer = WiringLayerName;

            using (var tr = db.TransactionManager.StartTransaction())
            {
                foreach (var id in deviceIds)
                {
                    if (tr.GetObject(id, OpenMode.ForRead) is BlockReference br)
                    {
                        devicePoints.Add(br.Position);
                    }
                }

                if (sourceId.HasValue && tr.GetObject(sourceId.Value, OpenMode.ForRead) is BlockReference srcBr)
                {
                    sourcePoint = srcBr.Position;
                }

                tr.Commit();
            }

            if (devicePoints.Count < 1 || (!sourcePoint.HasValue && devicePoints.Count < 2))
            {
                ed.WriteMessage("\n[PolaMEP] Không đủ điểm hợp lệ để nối dây.");
                return;
            }

            // Sắp xếp đường đi ngắn nhất (Nearest Neighbor + 2-opt)
            var orderedPoints = BuildOptimalPath(devicePoints, sourcePoint);

            // BƯỚC 3: Chọn kiểu dây + Xem trước
            string style = _lastStyle;
            while (true)
            {
                var pko = new PromptKeywordOptions($"\nBước 3/3 - Kiểu đường dây [Cong/VuongGoc/Thang] <{style}>: ");
                pko.Keywords.Add("Cong");
                pko.Keywords.Add("VuongGoc");
                pko.Keywords.Add("Thang");
                pko.Keywords.Default = style;
                pko.AllowNone = true;
                var pkr = ed.GetKeywords(pko);
                if (pkr.Status == PromptStatus.Cancel || pkr.Status == PromptStatus.Error) return;
                style = pkr.Status == PromptStatus.OK ? pkr.StringResult : style;
                _lastStyle = style;

                string confirmChoice;
                double totalLengthUnits = 0;

                using (var tr = doc.TransactionManager.StartTransaction())
                {
                    CadDispatcher.EnsureLayer(db, tr, WiringLayerName, 3); // Xanh lá nổi bật
                    var space = (BlockTableRecord)tr.GetObject(db.CurrentSpaceId, OpenMode.ForWrite);

                    var wire = BuildWirePolyline(orderedPoints, style, WiringLayerName);
                    space.AppendEntity(wire);
                    tr.AddNewlyCreatedDBObject(wire, true);

                    try
                    {
                        totalLengthUnits = wire.Length;
                    }
                    catch
                    {
                        totalLengthUnits = ComputeApproxLength(orderedPoints);
                    }

                    doc.TransactionManager.QueueForGraphicsFlush();
                    doc.TransactionManager.FlushGraphics();
                    ed.UpdateScreen();

                    var settings = SettingsService.Load();
                    double meters = totalLengthUnits * (settings.DrawingUnitToMeters > 0 ? settings.DrawingUnitToMeters : 0.001);
                    ed.WriteMessage($"\n---------- XEM TRƯỚC NỐI DÂY ({style}) ----------");
                    ed.WriteMessage($"\n Số điểm nối  : {orderedPoints.Count} điểm{(sourcePoint.HasValue ? " (đã nối về nguồn/công tắc)" : "")}");
                    ed.WriteMessage($"\n Tổng dài dây : {totalLengthUnits:0} đơn vị (~{meters:0.##} m)");

                    var kco = new PromptKeywordOptions("\nXác nhận tuyến dây? [DongY/DoiKieu/Huy] <DongY>: ");
                    kco.Keywords.Add("DongY");
                    kco.Keywords.Add("DoiKieu");
                    kco.Keywords.Add("Huy");
                    kco.Keywords.Default = "DongY";
                    kco.AllowNone = true;
                    var kcr = ed.GetKeywords(kco);
                    confirmChoice = kcr.Status == PromptStatus.OK ? kcr.StringResult
                                  : kcr.Status == PromptStatus.None ? "DongY"
                                  : "Huy";

                    if (confirmChoice == "DongY")
                    {
                        tr.Commit();
                    }
                    else
                    {
                        tr.Abort();
                    }
                }

                if (confirmChoice == "DongY")
                {
                    ed.WriteMessage($"\n[PolaMEP] Đã vẽ xong tuyến dây trên Layer '{WiringLayerName}'. (Bấm Ctrl+Z để hoàn tác)\n");
                    return;
                }

                ed.UpdateScreen();
                if (confirmChoice == "Huy")
                {
                    ed.WriteMessage("\n[PolaMEP] Đã hủy nối dây.\n");
                    return;
                }
            }
        }

        private static List<Point3d> BuildOptimalPath(List<Point3d> devices, Point3d? startSource)
        {
            var remaining = new List<Point3d>(devices);
            var path = new List<Point3d>();

            if (startSource.HasValue)
            {
                path.Add(startSource.Value);
            }
            else
            {
                // Bắt đầu từ thiết bị ở góc trên cùng bên trái để tuyến dây đi gọn tự nhiên
                var first = remaining
                    .OrderByDescending(p => Math.Round(p.Y / 500.0))
                    .ThenBy(p => p.X)
                    .First();
                path.Add(first);
                remaining.Remove(first);
            }

            while (remaining.Count > 0)
            {
                var current = path[path.Count - 1];
                int bestIdx = 0;
                double bestDist = double.MaxValue;
                for (int i = 0; i < remaining.Count; i++)
                {
                    double d = current.DistanceTo(remaining[i]);
                    if (d < bestDist)
                    {
                        bestDist = d;
                        bestIdx = i;
                    }
                }
                path.Add(remaining[bestIdx]);
                remaining.RemoveAt(bestIdx);
            }

            // Tối ưu 2-opt để gỡ bỏ các đoạn dây cắt chéo nhau (giữ cố định điểm nguồn đầu tiên)
            int fixedStart = startSource.HasValue ? 1 : 0;
            bool improved = true;
            int guard = 0;
            while (improved && guard++ < 50 && path.Count >= 4)
            {
                improved = false;
                for (int i = fixedStart; i < path.Count - 2; i++)
                {
                    for (int j = i + 2; j < path.Count - 1; j++)
                    {
                        double d1 = path[i].DistanceTo(path[i + 1]) + path[j].DistanceTo(path[j + 1]);
                        double d2 = path[i].DistanceTo(path[j]) + path[i + 1].DistanceTo(path[j + 1]);
                        if (d2 + 1e-6 < d1)
                        {
                            path.Reverse(i + 1, j - i);
                            improved = true;
                        }
                    }
                }
            }

            return path;
        }

        private static Polyline BuildWirePolyline(List<Point3d> pts, string style, string layer)
        {
            var pl = new Polyline { Layer = layer };
            int vIdx = 0;

            if (style == "VuongGoc")
            {
                pl.AddVertexAt(vIdx++, new Point2d(pts[0].X, pts[0].Y), 0, 0, 0);
                for (int i = 1; i < pts.Count; i++)
                {
                    var prev = pts[i - 1];
                    var curr = pts[i];
                    if (Math.Abs(curr.X - prev.X) > 1e-3 && Math.Abs(curr.Y - prev.Y) > 1e-3)
                    {
                        // Gấp khúc vuông góc 90 độ
                        pl.AddVertexAt(vIdx++, new Point2d(curr.X, prev.Y), 0, 0, 0);
                    }
                    pl.AddVertexAt(vIdx++, new Point2d(curr.X, curr.Y), 0, 0, 0);
                }
            }
            else
            {
                double bulge = style == "Cong" ? 0.22 : 0.0;
                for (int i = 0; i < pts.Count; i++)
                {
                    double segBulge = (i < pts.Count - 1) ? bulge : 0.0;
                    pl.AddVertexAt(vIdx++, new Point2d(pts[i].X, pts[i].Y), segBulge, 0, 0);
                }
            }

            return pl;
        }

        private static double ComputeApproxLength(List<Point3d> pts)
        {
            double total = 0;
            for (int i = 1; i < pts.Count; i++) total += pts[i - 1].DistanceTo(pts[i]);
            return total;
        }
    }
}
