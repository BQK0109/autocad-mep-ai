using System;
using System.Collections.Generic;
using System.Linq;
using AutoCADMepAi.Models;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;

namespace AutoCADMepAi.Services.Cad
{
    public class SchematicDrawResult
    {
        public bool Success { get; set; }
        public string Title { get; set; }
        public string SystemName { get; set; }
        public int NodesDrawn { get; set; }
        public int ConnectionsDrawn { get; set; }
        public int TotalEntitiesCreated { get; set; }
        public double MinX { get; set; }
        public double MinY { get; set; }
        public double MaxX { get; set; }
        public double MaxY { get; set; }
        public string Note { get; set; }
    }

    public static class SchematicService
    {
        private const string LayerBoxL0 = "MEP_AI_SCH_CENTER";
        private const string LayerBoxL1 = "MEP_AI_SCH_DIST";
        private const string LayerBoxL2 = "MEP_AI_SCH_DEVICE";
        private const string LayerWire = "MEP_AI_SCH_WIRE";
        private const string LayerText = "MEP_AI_SCH_TEXT";
        private const string LayerFrame = "MEP_AI_SCH_FRAME";

        public static SchematicDrawResult DrawSchematic(Document doc, SchematicRequest request)
        {
            if (request == null || request.Nodes == null || request.Nodes.Count == 0)
            {
                throw new ArgumentException("Danh sách thiết bị (nodes) trong sơ đồ nguyên lý không được rỗng.");
            }

            var db = doc.Database;

            // Tỷ lệ chuẩn kỹ thuật dễ đọc (mm)
            const double boxWidth = 3000.0;
            const double boxHeight = 1250.0;
            const double gapX = 1100.0;
            const double gapY = 2600.0;
            const double padding = 1800.0;
            const double titleHeaderHeight = 1500.0;
            const double innerFrameOffset = 200.0;

            var levelGroups = request.Nodes
                .GroupBy(n => n.Level)
                .OrderBy(g => g.Key)
                .ToList();

            int maxNodesInRow = levelGroups.Max(g => g.Count());
            double totalDiagramWidth = maxNodesInRow * boxWidth + Math.Max(0, maxNodesInRow - 1) * gapX;
            double totalDiagramHeight = levelGroups.Count * boxHeight + Math.Max(0, levelGroups.Count - 1) * gapY;

            double originX = request.OriginX;
            double originY = request.OriginY;
            if (Math.Abs(originX) < 0.001 && Math.Abs(originY) < 0.001)
            {
                try
                {
                    if (db.Extmax.X > db.Extmin.X && db.Extmax.X < 1e9)
                    {
                        originX = db.Extmax.X + 5000.0;
                        originY = db.Extmin.Y;
                    }
                }
                catch
                {
                    originX = 0;
                    originY = 0;
                }
            }

            var nodeBounds = new Dictionary<string, (double Left, double Bottom, double CenterX, double Top, double BottomY)>(
                StringComparer.OrdinalIgnoreCase);

            int drawnEntities = 0;
            double frameLeft = originX;
            double frameBottom = originY;
            double frameWidth = totalDiagramWidth + padding * 2;
            double frameHeight = totalDiagramHeight + padding * 2 + titleHeaderHeight;

            using (var tr = db.TransactionManager.StartTransaction())
            {
                CadDispatcher.EnsureLayer(db, tr, LayerBoxL0, 1);    // Đỏ - Thiết bị trung tâm
                CadDispatcher.EnsureLayer(db, tr, LayerBoxL1, 4);    // Cyan - Tủ tầng / Switch
                CadDispatcher.EnsureLayer(db, tr, LayerBoxL2, 3);    // Xanh lá - Thiết bị cuối
                CadDispatcher.EnsureLayer(db, tr, LayerWire, 2);     // Vàng - Đường cáp/dây
                CadDispatcher.EnsureLayer(db, tr, LayerText, 7);     // Trắng - Chữ
                CadDispatcher.EnsureLayer(db, tr, LayerFrame, 6);    // Tím hồng - Khung tên

                var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);

                // 1. Khung viền đôi chuyên nghiệp + thanh tiêu đề
                AddRectangle(ms, tr, frameLeft, frameBottom, frameWidth, frameHeight, LayerFrame, 40.0);
                AddRectangle(ms, tr,
                    frameLeft + innerFrameOffset,
                    frameBottom + innerFrameOffset,
                    frameWidth - innerFrameOffset * 2,
                    frameHeight - innerFrameOffset * 2,
                    LayerFrame, 0);

                double headerBottomY = frameBottom + frameHeight - titleHeaderHeight;
                AddLine(ms, tr,
                    new Point3d(frameLeft + innerFrameOffset, headerBottomY, 0),
                    new Point3d(frameLeft + frameWidth - innerFrameOffset, headerBottomY, 0),
                    LayerFrame);
                drawnEntities += 3;

                string titleText = string.IsNullOrWhiteSpace(request.Title)
                    ? $"SO DO NGUYEN LY HE THONG {(request.SystemName ?? "MEP/ELV").ToUpperInvariant()}"
                    : request.Title.ToUpperInvariant();

                AddMText(
                    ms, tr,
                    titleText,
                    new Point3d(frameLeft + frameWidth / 2.0, headerBottomY + (titleHeaderHeight - innerFrameOffset) / 2.0, 0),
                    frameWidth - 1000.0,
                    400.0,
                    LayerText);
                drawnEntities++;

                // 2. Vẽ từng khối thiết bị theo tầng phân cấp (Level 0 ở trên cùng)
                double topRowY = headerBottomY - padding - boxHeight;

                for (int rowIndex = 0; rowIndex < levelGroups.Count; rowIndex++)
                {
                    var group = levelGroups[rowIndex];
                    var nodesInRow = group.ToList();
                    double rowWidth = nodesInRow.Count * boxWidth + Math.Max(0, nodesInRow.Count - 1) * gapX;
                    double rowStartX = frameLeft + padding + (totalDiagramWidth - rowWidth) / 2.0;
                    double rowY = topRowY - rowIndex * (boxHeight + gapY);

                    string boxLayer = group.Key <= 0 ? LayerBoxL0 : (group.Key == 1 ? LayerBoxL1 : LayerBoxL2);

                    for (int colIndex = 0; colIndex < nodesInRow.Count; colIndex++)
                    {
                        var node = nodesInRow[colIndex];
                        double x = rowStartX + colIndex * (boxWidth + gapX);
                        double y = rowY;

                        // Hộp thiết bị có viền dày nhẹ + đường phân cách header nhỏ bên trong
                        AddRectangle(ms, tr, x, y, boxWidth, boxHeight, boxLayer, 25.0);
                        drawnEntities++;

                        var qtySuffix = node.Quantity > 1 ? $"  [x{node.Quantity}]" : "";
                        var bodyText = string.IsNullOrWhiteSpace(node.Subtitle)
                            ? $"{node.Label}{qtySuffix}"
                            : $"{node.Label}{qtySuffix}\\P{node.Subtitle}";

                        AddMText(
                            ms, tr,
                            bodyText,
                            new Point3d(x + boxWidth / 2.0, y + boxHeight / 2.0, 0),
                            boxWidth - 280.0,
                            210.0,
                            LayerText);
                        drawnEntities++;

                        if (!string.IsNullOrWhiteSpace(node.Id))
                        {
                            nodeBounds[node.Id] = (x, y, x + boxWidth / 2.0, y + boxHeight, y);
                        }
                    }
                }

                // 3. Vẽ đường kết nối trực giao có chấm tròn đầu nối + nhãn cáp không đè lên nhau
                if (request.Connections != null)
                {
                    int connIndex = 0;
                    foreach (var conn in request.Connections)
                    {
                        if (string.IsNullOrWhiteSpace(conn.FromId) || string.IsNullOrWhiteSpace(conn.ToId)) continue;
                        if (!nodeBounds.TryGetValue(conn.FromId, out var fromBox) ||
                            !nodeBounds.TryGetValue(conn.ToId, out var toBox))
                        {
                            continue;
                        }

                        var startPt = new Point3d(fromBox.CenterX, fromBox.BottomY, 0);
                        var endPt = new Point3d(toBox.CenterX, toBox.Top, 0);

                        if (toBox.BottomY > fromBox.Top)
                        {
                            startPt = new Point3d(fromBox.CenterX, fromBox.Top, 0);
                            endPt = new Point3d(toBox.CenterX, toBox.BottomY, 0);
                        }

                        // Chấm tròn đầu nối tại 2 đầu thiết bị
                        AddTerminalDot(ms, tr, startPt, 65.0, LayerWire);
                        AddTerminalDot(ms, tr, endPt, 65.0, LayerWire);
                        drawnEntities += 2;

                        double midY = (startPt.Y + endPt.Y) / 2.0 + ((connIndex % 3) - 1) * 180.0;
                        var wire = new Polyline();
                        wire.AddVertexAt(0, new Point2d(startPt.X, startPt.Y), 0, 15.0, 15.0);
                        wire.AddVertexAt(1, new Point2d(startPt.X, midY), 0, 15.0, 15.0);
                        wire.AddVertexAt(2, new Point2d(endPt.X, midY), 0, 15.0, 15.0);
                        wire.AddVertexAt(3, new Point2d(endPt.X, endPt.Y), 0, 15.0, 15.0);
                        wire.Layer = LayerWire;
                        ms.AppendEntity(wire);
                        tr.AddNewlyCreatedDBObject(wire, true);
                        drawnEntities++;

                        if (!string.IsNullOrWhiteSpace(conn.CableLabel))
                        {
                            // Đặt nhãn cáp dọc theo nhánh đứng đi vào thiết bị đích cho gọn, không bị chồng
                            double labelX = endPt.X;
                            double labelY = (midY + endPt.Y) / 2.0;
                            AddMText(
                                ms, tr,
                                conn.CableLabel,
                                new Point3d(labelX, labelY, 0),
                                2400.0,
                                155.0,
                                LayerWire);
                            drawnEntities++;
                        }

                        connIndex++;
                    }
                }

                tr.Commit();
            }

            // Tự động Zoom vừa khít sơ đồ vừa vẽ để kỹ sư thấy ngay!
            CadDispatcher.ZoomToWindow(
                doc,
                new Point3d(frameLeft, frameBottom, 0),
                new Point3d(frameLeft + frameWidth, frameBottom + frameHeight, 0),
                1.12);

            return new SchematicDrawResult
            {
                Success = true,
                Title = request.Title,
                SystemName = request.SystemName,
                NodesDrawn = request.Nodes.Count,
                ConnectionsDrawn = request.Connections?.Count ?? 0,
                TotalEntitiesCreated = drawnEntities,
                MinX = Math.Round(frameLeft, 2),
                MinY = Math.Round(frameBottom, 2),
                MaxX = Math.Round(frameLeft + frameWidth, 2),
                MaxY = Math.Round(frameBottom + frameHeight, 2),
                Note = "Đã vẽ xong sơ đồ nguyên lý và tự động Zoom vào sơ đồ. Bấm Ctrl+Z để hoàn tác nếu cần."
            };
        }

        private static void AddRectangle(
            BlockTableRecord ms, Transaction tr,
            double x, double y, double width, double height, string layer, double lineWidth)
        {
            var pl = new Polyline();
            pl.AddVertexAt(0, new Point2d(x, y), 0, lineWidth, lineWidth);
            pl.AddVertexAt(1, new Point2d(x + width, y), 0, lineWidth, lineWidth);
            pl.AddVertexAt(2, new Point2d(x + width, y + height), 0, lineWidth, lineWidth);
            pl.AddVertexAt(3, new Point2d(x, y + height), 0, lineWidth, lineWidth);
            pl.Closed = true;
            pl.Layer = layer;
            ms.AppendEntity(pl);
            tr.AddNewlyCreatedDBObject(pl, true);
        }

        private static void AddTerminalDot(
            BlockTableRecord ms, Transaction tr,
            Point3d center, double radius, string layer)
        {
            var circle = new Circle(center, Vector3d.ZAxis, radius) { Layer = layer };
            ms.AppendEntity(circle);
            tr.AddNewlyCreatedDBObject(circle, true);
        }

        private static void AddLine(
            BlockTableRecord ms, Transaction tr,
            Point3d p1, Point3d p2, string layer)
        {
            var line = new Line(p1, p2) { Layer = layer };
            ms.AppendEntity(line);
            tr.AddNewlyCreatedDBObject(line, true);
        }

        private static void AddMText(
            BlockTableRecord ms, Transaction tr,
            string content, Point3d center, double width, double textHeight, string layer)
        {
            var mt = new MText
            {
                Location = center,
                Attachment = AttachmentPoint.MiddleCenter,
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
