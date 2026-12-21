using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;

namespace AutoCADMepAi.Services.Cad
{
    /// <summary>
    /// Rải thiết bị (đèn, đầu báo, loa...) theo lưới hàng x cột trong một phòng
    /// (khung chữ nhật hoặc Polyline kín, kể cả phòng xoay góc / hình chữ L).
    /// </summary>
    public static class DeviceArrayService
    {
        private class AxisSolution
        {
            public double Start;
            public double Step;
            public string Mode = "";
            public string Warning = "";
        }

        private class LayoutResult
        {
            public List<Point3d> Points = new List<Point3d>();
            public int SkippedOutside;
            public string Report = "";
        }

        // Ghi nhớ thông số lần trước để lần sau chỉ cần Enter
        private static int _lastCols = 3;
        private static int _lastRows = 2;

        public static void SetPresetGrid(int cols, int rows)
        {
            if (cols >= 1 && cols <= 500) _lastCols = cols;
            if (rows >= 1 && rows <= 500) _lastRows = rows;
        }

        public static void RunInteractive(Document doc)
        {
            if (doc == null) return;
            var ed = doc.Editor;
            var db = doc.Database;

            ed.WriteMessage("\n========== PolaMEP - RẢI THIẾT BỊ / ĐÈN THEO PHÒNG ==========");

            // ---------- BƯỚC 1: Chọn Block mẫu ----------
            var peo = new PromptEntityOptions("\nBước 1/5 - Chọn Block đèn (thiết bị) mẫu: ");
            peo.SetRejectMessage("\nĐối tượng phải là Block.");
            peo.AddAllowedClass(typeof(BlockReference), true);
            var per = ed.GetEntity(peo);
            if (per.Status != PromptStatus.OK) return;
            var sourceId = per.ObjectId;

            // ---------- BƯỚC 2: Khu vực rải ----------
            var pko = new PromptKeywordOptions("\nBước 2/5 - Kiểu khu vực rải [ChuNhat/Polyline] <ChuNhat>: ");
            pko.Keywords.Add("ChuNhat");
            pko.Keywords.Add("Polyline");
            pko.Keywords.Default = "ChuNhat";
            pko.AllowNone = true;
            var pkr = ed.GetKeywords(pko);
            if (pkr.Status == PromptStatus.Cancel || pkr.Status == PromptStatus.Error) return;
            string areaMode = pkr.Status == PromptStatus.OK ? pkr.StringResult : "ChuNhat";

            List<Point2d> polygon;
            double frameAngle;
            bool clipToPolygon;

            if (areaMode == "Polyline")
            {
                var ppo = new PromptEntityOptions("\n   Chọn Polyline kín bao phòng: ");
                ppo.SetRejectMessage("\nĐối tượng phải là Polyline.");
                ppo.AddAllowedClass(typeof(Polyline), true);
                var ppr = ed.GetEntity(ppo);
                if (ppr.Status != PromptStatus.OK) return;

                using (var tr = db.TransactionManager.StartTransaction())
                {
                    var pl = (Polyline)tr.GetObject(ppr.ObjectId, OpenMode.ForRead);
                    if (pl.NumberOfVertices < 3)
                    {
                        ed.WriteMessage("\n[PolaMEP] Polyline cần ít nhất 3 đỉnh.");
                        return;
                    }
                    if (!pl.Closed)
                    {
                        ed.WriteMessage("\n[PolaMEP] Lưu ý: Polyline chưa đóng kín, hệ thống tự nối điểm đầu - cuối.");
                    }
                    polygon = SamplePolyline(pl);
                    frameAngle = GetDominantAngle(pl);
                    tr.Commit();
                }
                clipToPolygon = true;
            }
            else
            {
                var pr1 = ed.GetPoint("\n   Chọn góc thứ nhất của phòng: ");
                if (pr1.Status != PromptStatus.OK) return;
                var pco = new PromptCornerOptions("\n   Chọn góc đối diện: ", pr1.Value);
                var pr2 = ed.GetCorner(pco);
                if (pr2.Status != PromptStatus.OK) return;

                var ucs = ed.CurrentUserCoordinateSystem;
                var w1 = pr1.Value.TransformBy(ucs);
                var w2 = pr2.Value.TransformBy(ucs);
                double minX = Math.Min(w1.X, w2.X), maxX = Math.Max(w1.X, w2.X);
                double minY = Math.Min(w1.Y, w2.Y), maxY = Math.Max(w1.Y, w2.Y);
                if (maxX - minX < 1e-6 || maxY - minY < 1e-6)
                {
                    ed.WriteMessage("\n[PolaMEP] Khung chữ nhật không hợp lệ.");
                    return;
                }
                polygon = new List<Point2d>
                {
                    new Point2d(minX, minY), new Point2d(maxX, minY),
                    new Point2d(maxX, maxY), new Point2d(minX, maxY)
                };
                frameAngle = 0;
                clipToPolygon = false;
            }

            if (Math.Abs(frameAngle) > 1e-6)
            {
                ed.WriteMessage($"\n[PolaMEP] Phòng xoay {frameAngle * 180.0 / Math.PI:0.#}° - lưới đèn sẽ xoay theo phòng.");
            }

            // ---------- BƯỚC 3-5 + Xem trước (lặp lại nếu chọn "LamLai") ----------
            while (true)
            {
                var pioC = new PromptIntegerOptions($"\nBước 3/5 - Số CỘT đèn (theo chiều ngang X) <{_lastCols}>: ")
                {
                    LowerLimit = 1, UpperLimit = 500, AllowNone = true
                };
                var pirC = ed.GetInteger(pioC);
                if (pirC.Status == PromptStatus.Cancel || pirC.Status == PromptStatus.Error) return;
                int cols = pirC.Status == PromptStatus.OK ? pirC.Value : _lastCols;

                var pioR = new PromptIntegerOptions($"\n          Số HÀNG đèn (theo chiều dọc Y) <{_lastRows}>: ")
                {
                    LowerLimit = 1, UpperLimit = 500, AllowNone = true
                };
                var pirR = ed.GetInteger(pioR);
                if (pirR.Status == PromptStatus.Cancel || pirR.Status == PromptStatus.Error) return;
                int rows = pirR.Status == PromptStatus.OK ? pirR.Value : _lastRows;

                _lastCols = cols;
                _lastRows = rows;

                if (!PromptPair(ed,
                    "\nBước 4/5 - Khoảng cách TÂM ĐÈN đến TƯỜNG (VD: 1200 hoặc 1200,1000 cho X,Y) <Enter = bỏ qua>: ",
                    out var offX, out var offY)) return;

                if (!PromptPair(ed,
                    "\nBước 5/5 - Khoảng cách GIỮA 2 ĐÈN (VD: 3000 hoặc 3000,2500 cho X,Y) <Enter = bỏ qua>: ",
                    out var spX, out var spY)) return;

                double z = 0;
                using (var trZ = db.TransactionManager.StartTransaction())
                {
                    var srcZ = (BlockReference)trZ.GetObject(sourceId, OpenMode.ForRead);
                    z = srcZ.Position.Z;
                    trZ.Commit();
                }

                var layout = ComputeLayout(polygon, frameAngle, cols, rows, offX, offY, spX, spY, clipToPolygon, z);
                if (layout.Points.Count == 0)
                {
                    ed.WriteMessage("\n[PolaMEP] Không có vị trí đèn nào nằm trong phòng. Hãy nhập lại thông số.");
                    continue;
                }

                // Chèn thử (xem trước) trong transaction, chờ xác nhận
                var newIds = new List<ObjectId>();
                string choice;
                using (var tr = doc.TransactionManager.StartTransaction())
                {
                    var src = (BlockReference)tr.GetObject(sourceId, OpenMode.ForRead);
                    var space = (BlockTableRecord)tr.GetObject(db.CurrentSpaceId, OpenMode.ForWrite);

                    foreach (var pt in layout.Points)
                    {
                        newIds.Add(CreateCopy(src, pt, tr, space));
                    }

                    doc.TransactionManager.QueueForGraphicsFlush();
                    doc.TransactionManager.FlushGraphics();
                    ed.UpdateScreen();

                    ed.WriteMessage(layout.Report);

                    var kco = new PromptKeywordOptions("\nXác nhận rải đèn? [DongY/LamLai/Huy] <DongY>: ");
                    kco.Keywords.Add("DongY");
                    kco.Keywords.Add("LamLai");
                    kco.Keywords.Add("Huy");
                    kco.Keywords.Default = "DongY";
                    kco.AllowNone = true;
                    var kcr = ed.GetKeywords(kco);
                    choice = kcr.Status == PromptStatus.OK ? kcr.StringResult
                           : kcr.Status == PromptStatus.None ? "DongY"
                           : "Huy";

                    if (choice == "DongY")
                    {
                        tr.Commit();
                    }
                    else
                    {
                        tr.Abort();
                    }
                }

                if (choice == "DongY")
                {
                    try { ed.SetImpliedSelection(newIds.ToArray()); } catch { }
                    ed.WriteMessage($"\n[PolaMEP] Đã rải {newIds.Count} thiết bị. Các thiết bị vừa rải đang được chọn - bấm 'Đánh số Auto-Tag' để đánh số ngay. (Ctrl+Z để hoàn tác)\n");
                    return;
                }

                ed.UpdateScreen();
                if (choice == "Huy")
                {
                    ed.WriteMessage("\n[PolaMEP] Đã hủy rải đèn.\n");
                    return;
                }
                // LamLai -> quay lại bước 3
                ed.WriteMessage("\n[PolaMEP] Nhập lại thông số...");
            }
        }

        // ================= TÍNH TOÁN BỐ TRÍ =================

        private static LayoutResult ComputeLayout(
            List<Point2d> polygon, double angle, int cols, int rows,
            double? offX, double? offY, double? spX, double? spY,
            bool clip, double z)
        {
            var result = new LayoutResult();
            double cosN = Math.Cos(-angle), sinN = Math.Sin(-angle);
            double cosP = Math.Cos(angle), sinP = Math.Sin(angle);

            // Đưa phòng về hệ trục cục bộ (thẳng hàng với cạnh phòng)
            var local = polygon.Select(p => new Point2d(p.X * cosN - p.Y * sinN, p.X * sinN + p.Y * cosN)).ToList();
            double minX = local.Min(p => p.X), maxX = local.Max(p => p.X);
            double minY = local.Min(p => p.Y), maxY = local.Max(p => p.Y);
            double lx = maxX - minX, ly = maxY - minY;

            var ax = SolveAxis(lx, cols, offX, spX);
            var ay = SolveAxis(ly, rows, offY, spY);

            for (int j = 0; j < rows; j++)
            {
                for (int i = 0; i < cols; i++)
                {
                    double px = minX + ax.Start + i * ax.Step;
                    double py = minY + ay.Start + j * ay.Step;

                    if (clip && !PointInPolygon(local, px, py))
                    {
                        result.SkippedOutside++;
                        continue;
                    }

                    double wx = px * cosP - py * sinP;
                    double wy = px * sinP + py * cosP;
                    result.Points.Add(new Point3d(wx, wy, z));
                }
            }

            var sb = new StringBuilder();
            sb.Append("\n---------- KẾT QUẢ BỐ TRÍ (xem trước) ----------");
            sb.Append($"\n Kích thước phòng : {lx:0} x {ly:0}");
            sb.Append($"\n Lưới đèn         : {cols} cột x {rows} hàng = {cols * rows} vị trí");
            sb.Append($"\n Phương X         : cách tường {ax.Start:0} | khoảng cách đèn {ax.Step:0} | {ax.Mode}");
            sb.Append($"\n Phương Y         : cách tường {ay.Start:0} | khoảng cách đèn {ay.Step:0} | {ay.Mode}");
            if (!string.IsNullOrEmpty(ax.Warning)) sb.Append($"\n ! Cảnh báo X: {ax.Warning}");
            if (!string.IsNullOrEmpty(ay.Warning)) sb.Append($"\n ! Cảnh báo Y: {ay.Warning}");
            if (result.SkippedOutside > 0)
                sb.Append($"\n Bỏ qua {result.SkippedOutside} vị trí nằm ngoài Polyline (phòng không vuông vức).");
            sb.Append($"\n => Sẽ rải {result.Points.Count} thiết bị.");
            result.Report = sb.ToString();
            return result;
        }

        /// <summary>
        /// Giải bài toán bố trí trên 1 phương.
        /// L: chiều dài phòng, n: số đèn, a: cách tường (tâm đèn), s: khoảng cách 2 đèn.
        /// </summary>
        private static AxisSolution SolveAxis(double L, int n, double? a, double? s)
        {
            var r = new AxisSolution();

            if (n <= 1)
            {
                r.Start = L / 2.0;
                r.Step = 0;
                r.Mode = "1 đèn - đặt chính giữa";
                return r;
            }

            if (a == null && s == null)
            {
                SetAuto(r, L, n);
                return r;
            }

            if (a != null && s == null)
            {
                double avail = L - 2 * a.Value;
                if (avail <= 0)
                {
                    r.Warning = $"Cách tường {a.Value:0} quá lớn so với phòng {L:0}, đã chuyển sang tự động.";
                    SetAuto(r, L, n);
                }
                else
                {
                    r.Start = a.Value;
                    r.Step = avail / (n - 1);
                    r.Mode = "Giữ cách tường, tự chia đều các đèn ở giữa";
                }
                return r;
            }

            if (a == null)
            {
                double group = (n - 1) * s.Value;
                if (group >= L)
                {
                    r.Warning = $"Tổng khoảng cách {group:0} vượt chiều dài phòng {L:0}, đã chuyển sang tự động.";
                    SetAuto(r, L, n);
                }
                else
                {
                    r.Step = s.Value;
                    r.Start = (L - group) / 2.0;
                    r.Mode = "Giữ khoảng cách đèn, tự canh giữa phòng";
                }
                return r;
            }

            // Nhập cả 2 thông số
            double grp = (n - 1) * s.Value;
            double room = L - 2 * a.Value;
            if (room > 0 && grp <= room + 1e-6)
            {
                r.Step = s.Value;
                r.Start = (L - grp) / 2.0;
                r.Mode = Math.Abs(r.Start - a.Value) < 1
                    ? "Đúng cả cách tường và khoảng cách đèn"
                    : "Giữ khoảng cách đèn, canh giữa (cách tường thực tế lớn hơn yêu cầu)";
            }
            else if (room > 0)
            {
                r.Start = a.Value;
                r.Step = room / (n - 1);
                r.Warning = $"Không đủ chỗ cho khoảng cách {s.Value:0}, đã ưu tiên cách tường và thu khoảng cách còn {r.Step:0}.";
                r.Mode = "Ưu tiên cách tường";
            }
            else
            {
                r.Warning = "Thông số không phù hợp kích thước phòng, đã chuyển sang tự động.";
                SetAuto(r, L, n);
            }
            return r;
        }

        private static void SetAuto(AxisSolution r, double L, int n)
        {
            r.Step = L / n;
            r.Start = r.Step / 2.0;
            r.Mode = "Tự động chia đều (cách tường = 1/2 khoảng cách đèn)";
        }

        // ================= HÌNH HỌC =================

        private static List<Point2d> SamplePolyline(Polyline pl)
        {
            var pts = new List<Point2d>();
            int n = pl.NumberOfVertices;
            for (int i = 0; i < n; i++)
            {
                pts.Add(pl.GetPoint2dAt(i));
                bool hasNextSeg = i < n - 1 || pl.Closed;
                if (hasNextSeg && Math.Abs(pl.GetBulgeAt(i)) > 1e-9)
                {
                    for (int k = 1; k < 8; k++)
                    {
                        try
                        {
                            var p = pl.GetPointAtParameter(i + k / 8.0);
                            pts.Add(new Point2d(p.X, p.Y));
                        }
                        catch { }
                    }
                }
            }
            return pts;
        }

        /// <summary>
        /// Lấy góc của cạnh thẳng dài nhất, quy về khoảng (-45°, 45°] để phòng thẳng trục giữ nguyên X/Y.
        /// </summary>
        private static double GetDominantAngle(Polyline pl)
        {
            int n = pl.NumberOfVertices;
            double bestLen = 0, bestAng = 0;
            int segCount = pl.Closed ? n : n - 1;
            for (int i = 0; i < segCount; i++)
            {
                if (Math.Abs(pl.GetBulgeAt(i)) > 1e-9) continue;
                var p1 = pl.GetPoint2dAt(i);
                var p2 = pl.GetPoint2dAt((i + 1) % n);
                double len = p1.GetDistanceTo(p2);
                if (len > bestLen)
                {
                    bestLen = len;
                    bestAng = Math.Atan2(p2.Y - p1.Y, p2.X - p1.X);
                }
            }
            while (bestAng > Math.PI / 4) bestAng -= Math.PI / 2;
            while (bestAng <= -Math.PI / 4) bestAng += Math.PI / 2;
            if (Math.Abs(bestAng) < 1e-4) bestAng = 0;
            return bestAng;
        }

        private static bool PointInPolygon(List<Point2d> poly, double x, double y)
        {
            bool inside = false;
            int count = poly.Count;
            for (int i = 0, j = count - 1; i < count; j = i++)
            {
                double xi = poly[i].X, yi = poly[i].Y;
                double xj = poly[j].X, yj = poly[j].Y;
                bool intersect = ((yi > y) != (yj > y)) &&
                                 (x < (xj - xi) * (y - yi) / ((yj - yi) == 0 ? 1e-12 : (yj - yi)) + xi);
                if (intersect) inside = !inside;
            }
            return inside;
        }

        // ================= CHÈN BLOCK =================

        private static ObjectId CreateCopy(BlockReference src, Point3d pos, Transaction tr, BlockTableRecord space)
        {
            var btrId = src.IsDynamicBlock && !src.DynamicBlockTableRecord.IsNull
                ? src.DynamicBlockTableRecord
                : src.BlockTableRecord;

            var br = new BlockReference(pos, btrId);
            br.SetPropertiesFrom(src);
            br.Normal = src.Normal;
            br.ScaleFactors = src.ScaleFactors;
            br.Rotation = src.Rotation;

            var id = space.AppendEntity(br);
            tr.AddNewlyCreatedDBObject(br, true);

            // Thuộc tính (Attribute): lấy theo định nghĩa, copy giá trị từ Block mẫu
            var srcValues = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (src.AttributeCollection != null)
            {
                foreach (ObjectId aid in src.AttributeCollection)
                {
                    if (tr.GetObject(aid, OpenMode.ForRead) is AttributeReference sar && !string.IsNullOrEmpty(sar.Tag))
                    {
                        srcValues[sar.Tag] = sar.TextString ?? "";
                    }
                }
            }

            var btr = (BlockTableRecord)tr.GetObject(btrId, OpenMode.ForRead);
            if (btr.HasAttributeDefinitions)
            {
                foreach (ObjectId eid in btr)
                {
                    if (tr.GetObject(eid, OpenMode.ForRead) is AttributeDefinition ad && !ad.Constant)
                    {
                        var ar = new AttributeReference();
                        ar.SetAttributeFromBlock(ad, br.BlockTransform);
                        if (srcValues.TryGetValue(ad.Tag, out var val))
                        {
                            ar.TextString = val;
                        }
                        br.AttributeCollection.AppendAttribute(ar);
                        tr.AddNewlyCreatedDBObject(ar, true);
                    }
                }
            }

            // Dynamic Block: copy trạng thái (visibility, kích thước...) từ Block mẫu
            if (src.IsDynamicBlock)
            {
                try
                {
                    var srcProps = src.DynamicBlockReferencePropertyCollection;
                    foreach (DynamicBlockReferenceProperty p in br.DynamicBlockReferencePropertyCollection)
                    {
                        if (p.ReadOnly || p.PropertyName == "Origin") continue;
                        foreach (DynamicBlockReferenceProperty sp in srcProps)
                        {
                            if (sp.PropertyName == p.PropertyName)
                            {
                                try { p.Value = sp.Value; } catch { }
                                break;
                            }
                        }
                    }
                }
                catch { }
            }

            return id;
        }

        // ================= NHẬP LIỆU =================

        /// <summary>
        /// Nhập 1 giá trị (dùng chung X,Y) hoặc 2 giá trị "X,Y". Enter = bỏ qua (null).
        /// Trả về false nếu người dùng bấm Esc.
        /// </summary>
        private static bool PromptPair(Editor ed, string message, out double? x, out double? y)
        {
            x = null;
            y = null;
            while (true)
            {
                var pso = new PromptStringOptions(message) { AllowSpaces = false };
                var psr = ed.GetString(pso);
                if (psr.Status != PromptStatus.OK) return false;

                var text = (psr.StringResult ?? "").Trim();
                if (text.Length == 0) return true;

                var parts = text.Split(new[] { ',', ';', '/' }, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length >= 1 && parts.Length <= 2 &&
                    double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var v1) && v1 > 0)
                {
                    double v2 = v1;
                    if (parts.Length == 2 &&
                        (!double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out v2) || v2 <= 0))
                    {
                        ed.WriteMessage("\n[PolaMEP] Giá trị thứ 2 không hợp lệ, hãy nhập lại.");
                        continue;
                    }
                    x = v1;
                    y = v2;
                    return true;
                }

                ed.WriteMessage("\n[PolaMEP] Giá trị không hợp lệ. Nhập số dương (VD: 1200 hoặc 1200,1000) hoặc Enter để bỏ qua.");
            }
        }
    }
}
