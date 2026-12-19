using System;
using System.Collections.Generic;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;

namespace AutoCADMepAi.Services.Cad
{
    public static class LightingLayoutService
    {
        public static void RunInteractive(Document doc)
        {
            if (doc == null) return;

            var ed = doc.Editor;
            var db = doc.Database;

            try
            {
                // Bước 1: Chọn Block đèn cần rải
                if (!TrySelectLightBlock(doc, out var blockDefId, out var blockName, out var layerName, out var scale, out var rotation))
                {
                    ed.WriteMessage("\n[PolaMEP] Đã hủy lệnh rải đèn tự động.\n");
                    return;
                }

                // Bước 2: Khoanh vùng rải đèn (2 góc chữ nhật hoặc chọn Polyline)
                if (!TrySelectRegion(ed, db, out var minPt, out var maxPt, out var polygon))
                {
                    ed.WriteMessage("\n[PolaMEP] Đã hủy lệnh rải đèn tự động.\n");
                    return;
                }

                double width = maxPt.X - minPt.X;
                double height = maxPt.Y - minPt.Y;
                if (width <= 1e-3 || height <= 1e-3)
                {
                    ed.WriteMessage("\n[PolaMEP] Vùng khoanh quá nhỏ hoặc không hợp lệ.\n");
                    return;
                }

                // Bước 3: Nhập số lượng đèn theo hàng (Y) và cột (X)
                var rowOpts = new PromptIntegerOptions("\n[PolaMEP] Nhập số lượng đèn theo HÀNG (phương Y): ")
                {
                    AllowZero = false,
                    AllowNegative = false,
                    AllowNone = true,
                    LowerLimit = 1,
                    UpperLimit = 100,
                    DefaultValue = 2,
                    UseDefaultValue = true
                };
                var rowRes = ed.GetInteger(rowOpts);
                if (rowRes.Status != PromptStatus.OK)
                {
                    ed.WriteMessage("\n[PolaMEP] Đã hủy lệnh rải đèn tự động.\n");
                    return;
                }
                int rows = rowRes.Value;

                var colOpts = new PromptIntegerOptions("\n[PolaMEP] Nhập số lượng đèn theo CỘT (phương X): ")
                {
                    AllowZero = false,
                    AllowNegative = false,
                    AllowNone = true,
                    LowerLimit = 1,
                    UpperLimit = 100,
                    DefaultValue = 2,
                    UseDefaultValue = true
                };
                var colRes = ed.GetInteger(colOpts);
                if (colRes.Status != PromptStatus.OK)
                {
                    ed.WriteMessage("\n[PolaMEP] Đã hủy lệnh rải đèn tự động.\n");
                    return;
                }
                int cols = colRes.Value;

                // Tính khoảng cách theo quy tắc chiếu sáng chuẩn (mép tường = 1/2 bước đèn)
                double stepX = width / cols;
                double stepY = height / rows;
                double startX = minPt.X + stepX / 2.0;
                double startY = minPt.Y + stepY / 2.0;
                double baseZ = minPt.Z;

                int placedCount = 0;
                int skippedOutside = 0;

                using (doc.LockDocument())
                using (var tr = db.TransactionManager.StartTransaction())
                {
                    var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                    var btrDef = (BlockTableRecord)tr.GetObject(blockDefId, OpenMode.ForRead);
                    var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);

                    // Thu thập sẵn danh sách AttributeDefinition (nếu Block có thuộc tính)
                    var attrDefs = new List<AttributeDefinition>();
                    if (btrDef.HasAttributeDefinitions)
                    {
                        foreach (ObjectId objId in btrDef)
                        {
                            var attrDef = tr.GetObject(objId, OpenMode.ForRead) as AttributeDefinition;
                            if (attrDef != null && !attrDef.Constant)
                            {
                                attrDefs.Add(attrDef);
                            }
                        }
                    }

                    for (int r = 0; r < rows; r++)
                    {
                        double y = startY + r * stepY;
                        for (int c = 0; c < cols; c++)
                        {
                            double x = startX + c * stepX;

                            if (polygon != null && polygon.Count >= 3 && !IsPointInPolygon(new Point2d(x, y), polygon))
                            {
                                skippedOutside++;
                                continue;
                            }

                            var insertPt = new Point3d(x, y, baseZ);
                            var blkRef = new BlockReference(insertPt, blockDefId)
                            {
                                ScaleFactors = scale,
                                Rotation = rotation,
                                Layer = string.IsNullOrWhiteSpace(layerName) ? db.Clayer.IsNull ? "0" : GetCurrentLayerName(db, tr) : layerName
                            };

                            ms.AppendEntity(blkRef);
                            tr.AddNewlyCreatedDBObject(blkRef, true);

                            // Tự động khởi tạo AttributeReference nếu Block có Attribute
                            foreach (var attrDef in attrDefs)
                            {
                                var attrRef = new AttributeReference();
                                attrRef.SetAttributeFromBlock(attrDef, blkRef.BlockTransform);
                                attrRef.TextString = attrDef.TextString;
                                blkRef.AttributeCollection.AppendAttribute(attrRef);
                                tr.AddNewlyCreatedDBObject(attrRef, true);
                            }

                            placedCount++;
                        }
                    }

                    tr.Commit();
                }

                ed.Regen();
                ed.WriteMessage(
                    $"\n[PolaMEP] Đã rải thành công {placedCount} đèn '{blockName}' " +
                    $"({rows} hàng × {cols} cột) trong vùng {width:F0} × {height:F0}." +
                    $"\n          Bước đèn: X = {stepX:F0}, Y = {stepY:F0} (cách mép: X = {stepX / 2.0:F0}, Y = {stepY / 2.0:F0})" +
                    (skippedOutside > 0 ? $"\n          Đã bỏ qua {skippedOutside} vị trí nằm ngoài đường bao Polyline." : "") +
                    "\n          (Nhấn Ctrl+Z để hoàn tác toàn bộ trong 1 bước.)\n");
            }
            catch (Exception ex)
            {
                ed.WriteMessage($"\n[PolaMEP] Lỗi khi rải đèn tự động: {ex.Message}\n");
            }
        }

        private static bool TrySelectLightBlock(
            Document doc,
            out ObjectId blockDefId,
            out string blockName,
            out string layerName,
            out Scale3d scale,
            out double rotation)
        {
            blockDefId = ObjectId.Null;
            blockName = "";
            layerName = "";
            scale = new Scale3d(1, 1, 1);
            rotation = 0.0;

            var ed = doc.Editor;
            var db = doc.Database;

            var peo = new PromptEntityOptions("\n[PolaMEP] Chọn 1 Block đèn mẫu trên bản vẽ (hoặc nhấn Enter để nhập tên Block): ")
            {
                AllowNone = true
            };
            peo.SetRejectMessage("\nĐối tượng vừa chọn không phải là Block. Vui lòng chọn 1 BlockReference.");
            peo.AddAllowedClass(typeof(BlockReference), false);

            var per = ed.GetEntity(peo);

            if (per.Status == PromptStatus.OK)
            {
                using (var tr = db.TransactionManager.StartTransaction())
                {
                    var blkRef = tr.GetObject(per.ObjectId, OpenMode.ForRead) as BlockReference;
                    if (blkRef == null)
                    {
                        tr.Commit();
                        return false;
                    }

                    blockDefId = blkRef.IsDynamicBlock && !blkRef.DynamicBlockTableRecord.IsNull
                        ? blkRef.DynamicBlockTableRecord
                        : blkRef.BlockTableRecord;

                    blockName = CadDispatcher.GetEffectiveBlockName(blkRef, tr);
                    layerName = blkRef.Layer ?? "";
                    scale = blkRef.ScaleFactors;
                    rotation = blkRef.Rotation;
                    tr.Commit();
                }

                ed.WriteMessage($"\n[PolaMEP] Đã chọn Block: '{blockName}' (Layer: {layerName}, Scale: {scale.X:F2}).");
                return !blockDefId.IsNull;
            }

            if (per.Status == PromptStatus.None)
            {
                var pso = new PromptStringOptions("\n[PolaMEP] Nhập tên Block đèn đã có trong bản vẽ: ")
                {
                    AllowSpaces = true
                };
                var psr = ed.GetString(pso);
                if (psr.Status != PromptStatus.OK || string.IsNullOrWhiteSpace(psr.StringResult))
                {
                    return false;
                }

                string inputName = psr.StringResult.Trim();
                using (var tr = db.TransactionManager.StartTransaction())
                {
                    var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                    if (!bt.Has(inputName))
                    {
                        // Thử tìm không phân biệt hoa thường
                        string matchedName = null;
                        foreach (ObjectId id in bt)
                        {
                            var btr = tr.GetObject(id, OpenMode.ForRead) as BlockTableRecord;
                            if (btr != null && string.Equals(btr.Name, inputName, StringComparison.OrdinalIgnoreCase))
                            {
                                matchedName = btr.Name;
                                blockDefId = id;
                                break;
                            }
                        }

                        if (matchedName == null)
                        {
                            ed.WriteMessage($"\n[PolaMEP] Không tìm thấy Block '{inputName}' trong bản vẽ.\n");
                            tr.Commit();
                            return false;
                        }
                        blockName = matchedName;
                    }
                    else
                    {
                        blockDefId = bt[inputName];
                        blockName = inputName;
                    }

                    layerName = GetCurrentLayerName(db, tr);
                    tr.Commit();
                }

                ed.WriteMessage($"\n[PolaMEP] Đã chọn Block: '{blockName}' (Layer hiện hành: {layerName}).");
                return true;
            }

            return false;
        }

        private static bool TrySelectRegion(
            Editor ed,
            Database db,
            out Point3d minPt,
            out Point3d maxPt,
            out List<Point2d> polygon)
        {
            minPt = Point3d.Origin;
            maxPt = Point3d.Origin;
            polygon = null;

            var ppo = new PromptPointOptions("\n[PolaMEP] Khoanh vùng rải đèn - Chọn góc thứ 1 [Polyline kín]: ");
            ppo.Keywords.Add("Polyline", "P", "Polyline");
            ppo.AllowNone = false;

            var ppr1 = ed.GetPoint(ppo);
            if (ppr1.Status == PromptStatus.Keyword && string.Equals(ppr1.StringResult, "Polyline", StringComparison.OrdinalIgnoreCase))
            {
                var peo = new PromptEntityOptions("\n[PolaMEP] Chọn đường bao Polyline kín của phòng/khu vực: ");
                peo.SetRejectMessage("\nVui lòng chọn một đối tượng Polyline.");
                peo.AddAllowedClass(typeof(Polyline), false);

                var per = ed.GetEntity(peo);
                if (per.Status != PromptStatus.OK) return false;

                using (var tr = db.TransactionManager.StartTransaction())
                {
                    var pl = tr.GetObject(per.ObjectId, OpenMode.ForRead) as Polyline;
                    if (pl == null || pl.NumberOfVertices < 3)
                    {
                        ed.WriteMessage("\n[PolaMEP] Polyline không đủ đỉnh để tạo vùng kín.\n");
                        tr.Commit();
                        return false;
                    }

                    var ext = pl.GeometricExtents;
                    minPt = ext.MinPoint;
                    maxPt = ext.MaxPoint;

                    polygon = new List<Point2d>();
                    for (int i = 0; i < pl.NumberOfVertices; i++)
                    {
                        polygon.Add(pl.GetPoint2dAt(i));
                    }

                    tr.Commit();
                }

                return true;
            }

            if (ppr1.Status != PromptStatus.OK) return false;

            var pco = new PromptCornerOptions("\n[PolaMEP] Chọn góc đối diện để hoàn tất vùng rải đèn: ", ppr1.Value)
            {
                UseDashedLine = true
            };
            var ppr2 = ed.GetCorner(pco);
            if (ppr2.Status != PromptStatus.OK) return false;

            double x1 = ppr1.Value.X;
            double y1 = ppr1.Value.Y;
            double x2 = ppr2.Value.X;
            double y2 = ppr2.Value.Y;

            minPt = new Point3d(Math.Min(x1, x2), Math.Min(y1, y2), ppr1.Value.Z);
            maxPt = new Point3d(Math.Max(x1, x2), Math.Max(y1, y2), ppr1.Value.Z);
            return true;
        }

        private static string GetCurrentLayerName(Database db, Transaction tr)
        {
            try
            {
                var ltr = tr.GetObject(db.Clayer, OpenMode.ForRead) as LayerTableRecord;
                return ltr?.Name ?? "0";
            }
            catch
            {
                return "0";
            }
        }

        /// <summary>
        /// Thuật toán Ray-Casting kiểm tra điểm có nằm bên trong đa giác (Polyline kín) hay không.
        /// </summary>
        private static bool IsPointInPolygon(Point2d pt, List<Point2d> poly)
        {
            bool inside = false;
            int n = poly.Count;
            for (int i = 0, j = n - 1; i < n; j = i++)
            {
                double xi = poly[i].X, yi = poly[i].Y;
                double xj = poly[j].X, yj = poly[j].Y;

                bool intersect = ((yi > pt.Y) != (yj > pt.Y)) &&
                                 (pt.X < (xj - xi) * (pt.Y - yi) / ((yj - yi) == 0 ? 1e-12 : (yj - yi)) + xi);
                if (intersect) inside = !inside;
            }
            return inside;
        }
    }
}
