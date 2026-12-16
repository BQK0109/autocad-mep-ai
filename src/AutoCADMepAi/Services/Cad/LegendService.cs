using System;
using System.Collections.Generic;
using System.Linq;
using AutoCADMepAi.Models;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;

namespace AutoCADMepAi.Services.Cad
{
    public static class LegendService
    {
        private const string LayerFrame = "MEP_AI_LEGEND_FRAME";
        private const string LayerText = "MEP_AI_LEGEND_TEXT";
        private const string LayerSymbol = "MEP_AI_LEGEND_SYMBOL";

        public static SchematicDrawResult DrawAutoLegend(
            Document doc,
            string title,
            string scope,
            string layerFilter,
            double originX,
            double originY,
            bool excludeNonMep = true)
        {
            // Tận dụng BoqService để lấy danh sách Block đã map tên chuẩn công ty
            var boq = BoqService.ExtractBoq(
                doc,
                scope ?? "all",
                layerFilter ?? "",
                "",
                exportCsv: false,
                unitToMeters: 0.001,
                excludeNonMep: excludeNonMep,
                includeNestedBlocks: false);

            if (boq.Blocks == null || boq.Blocks.Count == 0)
            {
                throw new InvalidOperationException("Không tìm thấy Block thiết bị MEP/ELV nào trên bản vẽ để tạo bảng chú giải (Legend).");
            }

            // Gom theo BlockName (trường hợp cùng Block xuất hiện ở nhiều Layer)
            var uniqueBlocks = boq.Blocks
                .GroupBy(b => b.BlockName, StringComparer.OrdinalIgnoreCase)
                .Select(g =>
                {
                    var first = g.First();
                    return new BlockCountItem
                    {
                        BlockName = first.BlockName,
                        DisplayName = first.DisplayName,
                        SystemGroup = first.SystemGroup,
                        Unit = first.Unit,
                        Layer = first.Layer,
                        Count = g.Sum(x => x.Count)
                    };
                })
                .OrderBy(b => b.SystemGroup)
                .ThenByDescending(b => b.Count)
                .ToList();

            var db = doc.Database;

            // Tự đặt bảng chú giải sang bên phải bản vẽ nếu Origin = (0,0)
            if (Math.Abs(originX) < 0.001 && Math.Abs(originY) < 0.001)
            {
                try
                {
                    if (db.Extmax.X > db.Extmin.X && db.Extmax.X < 1e9)
                    {
                        originX = db.Extmax.X + 4000.0;
                        originY = db.Extmax.Y;
                    }
                }
                catch
                {
                    originX = 0;
                    originY = 0;
                }
            }

            // Kích thước cột chuẩn (mm): STT | KÝ HIỆU | TÊN THIẾT BỊ | HỆ THỐNG | ĐVT | SL
            double[] colWidths = { 900.0, 1800.0, 5600.0, 2200.0, 1000.0, 1100.0 };
            string[] headers = { "STT", "KÝ HIỆU", "TÊN THIẾT BỊ / MÔ TẢ", "HỆ THỐNG", "ĐVT", "SL" };
            double totalWidth = colWidths.Sum();
            double titleHeight = 1100.0;
            double headerHeight = 850.0;
            double rowHeight = 1100.0;
            double totalHeight = titleHeight + headerHeight + uniqueBlocks.Count * rowHeight;

            double topY = originY;
            double bottomY = topY - totalHeight;
            int entitiesCreated = 0;

            using (var tr = db.TransactionManager.StartTransaction())
            {
                CadDispatcher.EnsureLayer(db, tr, LayerFrame, 4);  // Cyan
                CadDispatcher.EnsureLayer(db, tr, LayerText, 7);   // White
                CadDispatcher.EnsureLayer(db, tr, LayerSymbol, 2); // Yellow

                var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);

                // 1. Khung ngoài & tiêu đề
                AddRect(ms, tr, originX, bottomY, totalWidth, totalHeight, LayerFrame, 30.0);
                AddLine(ms, tr,
                    new Point3d(originX, topY - titleHeight, 0),
                    new Point3d(originX + totalWidth, topY - titleHeight, 0),
                    LayerFrame);
                AddLine(ms, tr,
                    new Point3d(originX, topY - titleHeight - headerHeight, 0),
                    new Point3d(originX + totalWidth, topY - titleHeight - headerHeight, 0),
                    LayerFrame);
                entitiesCreated += 3;

                string titleText = string.IsNullOrWhiteSpace(title)
                    ? "BẢNG CHÚ GIẢI KÝ HIỆU THIẾT BỊ MEP / ELV (LEGEND)"
                    : title.ToUpperInvariant();

                AddMText(ms, tr, titleText,
                    new Point3d(originX + totalWidth / 2.0, topY - titleHeight / 2.0, 0),
                    totalWidth - 400.0, 320.0, AttachmentPoint.MiddleCenter, LayerText);
                entitiesCreated++;

                // 2. Đường kẻ dọc cột + tiêu đề cột
                double curX = originX;
                for (int c = 0; c < colWidths.Length; c++)
                {
                    if (c > 0)
                    {
                        AddLine(ms, tr,
                            new Point3d(curX, topY - titleHeight, 0),
                            new Point3d(curX, bottomY, 0),
                            LayerFrame);
                        entitiesCreated++;
                    }

                    AddMText(ms, tr, headers[c],
                        new Point3d(curX + colWidths[c] / 2.0, topY - titleHeight - headerHeight / 2.0, 0),
                        colWidths[c] - 120.0, 210.0, AttachmentPoint.MiddleCenter, LayerText);
                    entitiesCreated++;
                    curX += colWidths[c];
                }

                // 3. Từng dòng thiết bị + Chèn Block ký hiệu thật tự căn tỷ lệ vừa ô!
                for (int r = 0; r < uniqueBlocks.Count; r++)
                {
                    var item = uniqueBlocks[r];
                    double rowTop = topY - titleHeight - headerHeight - r * rowHeight;
                    double rowMidY = rowTop - rowHeight / 2.0;
                    double rowBot = rowTop - rowHeight;

                    if (r < uniqueBlocks.Count - 1)
                    {
                        AddLine(ms, tr,
                            new Point3d(originX, rowBot, 0),
                            new Point3d(originX + totalWidth, rowBot, 0),
                            LayerFrame);
                        entitiesCreated++;
                    }

                    double x0 = originX;
                    double x1 = x0 + colWidths[0];
                    double x2 = x1 + colWidths[1];
                    double x3 = x2 + colWidths[2];
                    double x4 = x3 + colWidths[3];
                    double x5 = x4 + colWidths[4];

                    // STT
                    AddMText(ms, tr, (r + 1).ToString(),
                        new Point3d(x0 + colWidths[0] / 2.0, rowMidY, 0),
                        colWidths[0] - 100.0, 190.0, AttachmentPoint.MiddleCenter, LayerText);

                    // KÝ HIỆU (Chèn Block thật từ BlockTable và tự scale vừa ô!)
                    if (bt.Has(item.BlockName))
                    {
                        var blkDefId = bt[item.BlockName];
                        var symCenter = new Point3d(x1 + colWidths[1] / 2.0, rowMidY, 0);
                        var symRef = new BlockReference(symCenter, blkDefId)
                        {
                            Layer = LayerSymbol
                        };

                        // Tính tỷ lệ tự động để Block luôn nằm gọn trong ô KÝ HIỆU
                        try
                        {
                            var ext = symRef.GeometricExtents;
                            double w = Math.Max(ext.MaxPoint.X - ext.MinPoint.X, 1.0);
                            double h = Math.Max(ext.MaxPoint.Y - ext.MinPoint.Y, 1.0);
                            double maxW = colWidths[1] * 0.62;
                            double maxH = rowHeight * 0.62;
                            double scale = Math.Min(maxW / w, maxH / h);
                            if (scale > 0.001 && scale < 1000.0)
                            {
                                symRef.ScaleFactors = new Scale3d(scale, scale, scale);
                            }

                            // Căn lại đúng tâm ô sau khi scale
                            var scaledExt = symRef.GeometricExtents;
                            var currentCenter = new Point3d(
                                (scaledExt.MinPoint.X + scaledExt.MaxPoint.X) / 2.0,
                                (scaledExt.MinPoint.Y + scaledExt.MaxPoint.Y) / 2.0,
                                0);
                            symRef.TransformBy(Matrix3d.Displacement(symCenter - currentCenter));
                        }
                        catch
                        {
                            // Nếu Block không tính được GeometricExtents thì giữ mặc định tại tâm ô
                        }

                        ms.AppendEntity(symRef);
                        tr.AddNewlyCreatedDBObject(symRef, true);
                        entitiesCreated++;
                    }

                    // TÊN THIẾT BỊ (canh trái gọn gàng)
                    AddMText(ms, tr, item.DisplayName,
                        new Point3d(x2 + 180.0, rowMidY, 0),
                        colWidths[2] - 320.0, 190.0, AttachmentPoint.MiddleLeft, LayerText);

                    // HỆ THỐNG
                    AddMText(ms, tr, item.SystemGroup,
                        new Point3d(x3 + colWidths[3] / 2.0, rowMidY, 0),
                        colWidths[3] - 120.0, 180.0, AttachmentPoint.MiddleCenter, LayerText);

                    // ĐVT
                    AddMText(ms, tr, item.Unit,
                        new Point3d(x4 + colWidths[4] / 2.0, rowMidY, 0),
                        colWidths[4] - 100.0, 180.0, AttachmentPoint.MiddleCenter, LayerText);

                    // SL
                    AddMText(ms, tr, item.Count.ToString(),
                        new Point3d(x5 + colWidths[5] / 2.0, rowMidY, 0),
                        colWidths[5] - 100.0, 190.0, AttachmentPoint.MiddleCenter, LayerText);

                    entitiesCreated += 5;
                }

                tr.Commit();
            }

            // Tự động Zoom vừa khít bảng Legend vừa vẽ
            CadDispatcher.ZoomToWindow(
                doc,
                new Point3d(originX, bottomY, 0),
                new Point3d(originX + totalWidth, topY, 0),
                1.12);

            return new SchematicDrawResult
            {
                Success = true,
                Title = title ?? "BẢNG CHÚ GIẢI KÝ HIỆU MEP/ELV",
                SystemName = "LEGEND",
                NodesDrawn = uniqueBlocks.Count,
                ConnectionsDrawn = 0,
                TotalEntitiesCreated = entitiesCreated,
                MinX = Math.Round(originX, 2),
                MinY = Math.Round(bottomY, 2),
                MaxX = Math.Round(originX + totalWidth, 2),
                MaxY = Math.Round(topY, 2),
                Note = $"Đã tạo bảng Legend gồm {uniqueBlocks.Count} loại thiết bị (có chèn Block ký hiệu thật) và tự động Zoom tới bảng. Bấm Ctrl+Z để hoàn tác."
            };
        }

        private static void AddRect(BlockTableRecord ms, Transaction tr, double x, double y, double w, double h, string layer, double lineWidth)
        {
            var pl = new Polyline();
            pl.AddVertexAt(0, new Point2d(x, y), 0, lineWidth, lineWidth);
            pl.AddVertexAt(1, new Point2d(x + w, y), 0, lineWidth, lineWidth);
            pl.AddVertexAt(2, new Point2d(x + w, y + h), 0, lineWidth, lineWidth);
            pl.AddVertexAt(3, new Point2d(x, y + h), 0, lineWidth, lineWidth);
            pl.Closed = true;
            pl.Layer = layer;
            ms.AppendEntity(pl);
            tr.AddNewlyCreatedDBObject(pl, true);
        }

        private static void AddLine(BlockTableRecord ms, Transaction tr, Point3d p1, Point3d p2, string layer)
        {
            var line = new Line(p1, p2) { Layer = layer };
            ms.AppendEntity(line);
            tr.AddNewlyCreatedDBObject(line, true);
        }

        private static void AddMText(
            BlockTableRecord ms, Transaction tr,
            string content, Point3d pos, double width, double textHeight,
            AttachmentPoint attachment, string layer)
        {
            var mt = new MText
            {
                Location = pos,
                Attachment = attachment,
                Width = width,
                TextHeight = textHeight,
                Contents = content ?? "",
                Layer = layer
            };
            ms.AppendEntity(mt);
            tr.AddNewlyCreatedDBObject(mt, true);
        }
    }
}
