using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AutoCADMepAi.Models;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;

namespace AutoCADMepAi.Services.Cad
{
    public static class QaQcService
    {
        public const string HighlightLayerName = "MEP_AI_QA_ISSUES";

        public static QaReportResult RunQaQcCheck(
            Document doc,
            double duplicateTolerance,
            bool checkWrongLayers,
            bool checkEmptyAttributes,
            bool checkZeroLength,
            bool highlightOnDrawing)
        {
            var db = doc.Database;
            double tol = duplicateTolerance > 0 ? duplicateTolerance : 5.0;
            double cellSize = Math.Max(tol * 2.0, 10.0);

            var report = new QaReportResult
            {
                DrawingName = Path.GetFileName(doc.Name),
                HighlightLayer = HighlightLayerName
            };

            // Spatial Grid Hashing O(N) để quét nhanh kể cả bản vẽ hàng chục nghìn Block
            var spatialGrid = new Dictionary<string, List<(Point3d Pos, string Handle)>>(StringComparer.OrdinalIgnoreCase);
            var issues = new List<QaIssueItem>();

            using (var tr = db.TransactionManager.StartTransaction())
            {
                var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForRead);

                foreach (ObjectId objId in ms)
                {
                    var ent = tr.GetObject(objId, OpenMode.ForRead) as Entity;
                    if (ent == null) continue;
                    if (string.Equals(ent.Layer, HighlightLayerName, StringComparison.OrdinalIgnoreCase)) continue;

                    report.TotalCheckedEntities++;
                    var layer = ent.Layer ?? "0";
                    var handle = ent.Handle.ToString();

                    if (ent is BlockReference blkRef)
                    {
                        var blkName = CadDispatcher.GetEffectiveBlockName(blkRef, tr);
                        if (string.IsNullOrWhiteSpace(blkName) || blkName.StartsWith("*")) continue;

                        var pos = blkRef.Position;
                        int cx = (int)Math.Floor(pos.X / cellSize);
                        int cy = (int)Math.Floor(pos.Y / cellSize);

                        // 1. Kiểm tra trùng Block trong 9 ô lưới lân cận O(1)
                        string dupHandle = null;
                        for (int dx = -1; dx <= 1 && dupHandle == null; dx++)
                        {
                            for (int dy = -1; dy <= 1 && dupHandle == null; dy++)
                            {
                                var cellKey = $"{blkName}|{cx + dx}|{cy + dy}";
                                if (spatialGrid.TryGetValue(cellKey, out var bucket))
                                {
                                    foreach (var item in bucket)
                                    {
                                        if (item.Pos.DistanceTo(pos) <= tol)
                                        {
                                            dupHandle = item.Handle;
                                            break;
                                        }
                                    }
                                }
                            }
                        }

                        if (dupHandle != null)
                        {
                            issues.Add(new QaIssueItem
                            {
                                Severity = "ERROR",
                                Category = "DUPLICATE_BLOCK",
                                Handle = handle,
                                Layer = layer,
                                EntityName = blkName,
                                X = Math.Round(pos.X, 2),
                                Y = Math.Round(pos.Y, 2),
                                Message = $"Block '{blkName}' bị vẽ đè trùng với {dupHandle} (lệch <= {tol})."
                            });
                        }
                        else
                        {
                            var ownKey = $"{blkName}|{cx}|{cy}";
                            if (!spatialGrid.TryGetValue(ownKey, out var ownBucket))
                            {
                                ownBucket = new List<(Point3d, string)>();
                                spatialGrid[ownKey] = ownBucket;
                            }
                            ownBucket.Add((pos, handle));
                        }

                        // 2. Kiểm tra đặt nhầm Layer 0 / Defpoints
                        if (checkWrongLayers &&
                            (string.Equals(layer, "0", StringComparison.OrdinalIgnoreCase) ||
                             string.Equals(layer, "Defpoints", StringComparison.OrdinalIgnoreCase)))
                        {
                            issues.Add(new QaIssueItem
                            {
                                Severity = "WARNING",
                                Category = "WRONG_LAYER",
                                Handle = handle,
                                Layer = layer,
                                EntityName = blkName,
                                X = Math.Round(pos.X, 2),
                                Y = Math.Round(pos.Y, 2),
                                Message = $"Thiết bị '{blkName}' đang nằm trên Layer '{layer}'."
                            });
                        }

                        // 3. Kiểm tra Block trống Attribute
                        if (checkEmptyAttributes && blkRef.AttributeCollection != null && blkRef.AttributeCollection.Count > 0)
                        {
                            var emptyTags = new List<string>();
                            foreach (ObjectId attId in blkRef.AttributeCollection)
                            {
                                var att = tr.GetObject(attId, OpenMode.ForRead) as AttributeReference;
                                if (att != null && !att.Invisible && string.IsNullOrWhiteSpace(att.TextString))
                                {
                                    emptyTags.Add(att.Tag);
                                }
                            }

                            if (emptyTags.Count > 0)
                            {
                                issues.Add(new QaIssueItem
                                {
                                    Severity = "WARNING",
                                    Category = "EMPTY_ATTRIBUTE",
                                    Handle = handle,
                                    Layer = layer,
                                    EntityName = blkName,
                                    X = Math.Round(pos.X, 2),
                                    Y = Math.Round(pos.Y, 2),
                                    Message = $"Block '{blkName}' bị trống thuộc tính: {string.Join(", ", emptyTags)}."
                                });
                            }
                        }
                    }
                    else if (checkZeroLength && ent is Curve curve && !(ent is Circle) && !(ent is Ellipse))
                    {
                        double len = 0;
                        try
                        {
                            len = curve.GetDistanceAtParameter(curve.EndParam) - curve.GetDistanceAtParameter(curve.StartParam);
                        }
                        catch
                        {
                            continue;
                        }

                        if (len < 0.001)
                        {
                            var pt = curve.StartPoint;
                            issues.Add(new QaIssueItem
                            {
                                Severity = "WARNING",
                                Category = "ZERO_LENGTH",
                                Handle = handle,
                                Layer = layer,
                                EntityName = ent.GetType().Name,
                                X = Math.Round(pt.X, 2),
                                Y = Math.Round(pt.Y, 2),
                                Message = $"{ent.GetType().Name} trên Layer '{layer}' có chiều dài bằng 0."
                            });
                        }
                    }
                }

                if (highlightOnDrawing && issues.Count > 0)
                {
                    ClearHighlightsInTransaction(ms, tr);
                    CadDispatcher.EnsureLayer(db, tr, HighlightLayerName, 1);
                    ms.UpgradeOpen();

                    double radius = EstimateHighlightRadius(db);
                    int maxHighlights = Math.Min(issues.Count, 100);
                    for (int i = 0; i < maxHighlights; i++)
                    {
                        var issue = issues[i];
                        var center = new Point3d(issue.X, issue.Y, 0);

                        var circle = new Circle(center, Vector3d.ZAxis, radius)
                        {
                            Layer = HighlightLayerName
                        };
                        ms.AppendEntity(circle);
                        tr.AddNewlyCreatedDBObject(circle, true);

                        var label = new DBText
                        {
                            Position = new Point3d(issue.X + radius * 1.1, issue.Y, 0),
                            Height = radius * 0.45,
                            TextString = $"[{i + 1}] {issue.Category}",
                            Layer = HighlightLayerName
                        };
                        ms.AppendEntity(label);
                        tr.AddNewlyCreatedDBObject(label, true);
                    }

                    report.HighlightedOnDrawing = true;
                }

                tr.Commit();
            }

            if (report.HighlightedOnDrawing)
            {
                doc.Editor.UpdateScreen();
            }

            report.TotalIssues = issues.Count;
            report.SummaryByCategory = issues
                .GroupBy(i => i.Category)
                .ToDictionary(g => g.Key, g => g.Count());
            report.Issues = issues.Take(50).ToList();

            return report;
        }

        public static int ClearQaHighlights(Document doc)
        {
            int removed = 0;
            var db = doc.Database;
            using (var tr = db.TransactionManager.StartTransaction())
            {
                var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForRead);
                removed = ClearHighlightsInTransaction(ms, tr);
                tr.Commit();
            }

            doc.Editor.UpdateScreen();
            return removed;
        }

        private static int ClearHighlightsInTransaction(BlockTableRecord ms, Transaction tr)
        {
            int count = 0;
            foreach (ObjectId objId in ms)
            {
                var ent = tr.GetObject(objId, OpenMode.ForRead) as Entity;
                if (ent != null && string.Equals(ent.Layer, HighlightLayerName, StringComparison.OrdinalIgnoreCase))
                {
                    ent.UpgradeOpen();
                    ent.Erase();
                    count++;
                }
            }
            return count;
        }

        private static double EstimateHighlightRadius(Database db)
        {
            try
            {
                var extSize = db.Extmax.DistanceTo(db.Extmin);
                if (extSize > 100 && extSize < 1e9)
                {
                    return Math.Max(150.0, Math.Min(extSize * 0.008, 1200.0));
                }
            }
            catch
            {
                // Ignore
            }

            return 300.0;
        }
    }
}
