using System;
using System.Collections.Generic;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;

namespace AutoCADMepAi.Services.Cad
{
    public class CleanupResult
    {
        public int BlocksMovedToProperLayer { get; set; }
        public int DuplicateLinesRemoved { get; set; }
        public int ZeroLengthEntitiesRemoved { get; set; }
        public Dictionary<string, int> MovedByTargetLayer { get; set; } = new Dictionary<string, int>();
        public string Note { get; set; }
    }

    /// <summary>
    /// Dọn & Chuẩn hóa Layer 1-click:
    /// 1. Tự gom các Block nằm nhầm Layer 0 / Defpoints về đúng Layer hệ thống theo bảng Mapping Block.
    /// 2. Xóa các đoạn Line đè trùng (Overkill) và đối tượng nét vẽ rác có chiều dài bằng 0.
    /// </summary>
    public static class LayerCleanupService
    {
        public static CleanupResult RunCleanup(Document doc, double duplicateLineTolerance = 1.0)
        {
            var db = doc.Database;
            var mapping = BlockMappingService.Load();
            var result = new CleanupResult();
            double tol = duplicateLineTolerance > 0 ? duplicateLineTolerance : 1.0;

            var seenLines = new Dictionary<string, List<(Point3d A, Point3d B)>>(StringComparer.OrdinalIgnoreCase);

            using (var tr = db.TransactionManager.StartTransaction())
            {
                var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForRead);

                foreach (ObjectId objId in ms)
                {
                    var ent = tr.GetObject(objId, OpenMode.ForRead) as Entity;
                    if (ent == null) continue;
                    var layer = ent.Layer ?? "0";
                    if (layer.StartsWith("MEP_AI_", StringComparison.OrdinalIgnoreCase)) continue;

                    // 1. Chuẩn hóa Layer cho Block đang nằm ở Layer 0 hoặc Defpoints
                    if (ent is BlockReference br)
                    {
                        if (string.Equals(layer, "0", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(layer, "Defpoints", StringComparison.OrdinalIgnoreCase))
                        {
                            var blkName = CadDispatcher.GetEffectiveBlockName(br, tr);
                            var rule = BlockMappingService.MatchBlock(mapping, blkName);
                            if (rule != null && !string.IsNullOrWhiteSpace(rule.SystemGroup))
                            {
                                var targetLayer = BuildStandardLayerName(rule.SystemGroup, out short colorIdx);
                                CadDispatcher.EnsureLayer(db, tr, targetLayer, colorIdx);
                                br.UpgradeOpen();
                                br.Layer = targetLayer;

                                result.BlocksMovedToProperLayer++;
                                if (!result.MovedByTargetLayer.ContainsKey(targetLayer))
                                    result.MovedByTargetLayer[targetLayer] = 0;
                                result.MovedByTargetLayer[targetLayer]++;
                            }
                        }
                    }
                    // 2. Xóa đoạn Line dài 0 hoặc Line đè trùng nhau (Overkill)
                    else if (ent is Line line)
                    {
                        if (line.Length < 0.001)
                        {
                            line.UpgradeOpen();
                            line.Erase();
                            result.ZeroLengthEntitiesRemoved++;
                            continue;
                        }

                        var p1 = line.StartPoint;
                        var p2 = line.EndPoint;
                        if (p1.X > p2.X || (Math.Abs(p1.X - p2.X) < 1e-6 && p1.Y > p2.Y))
                        {
                            var tmp = p1; p1 = p2; p2 = tmp;
                        }

                        var key = $"{layer}|{Math.Round(p1.X / (tol * 2))}|{Math.Round(p1.Y / (tol * 2))}";
                        if (!seenLines.TryGetValue(key, out var bucket))
                        {
                            bucket = new List<(Point3d, Point3d)>();
                            seenLines[key] = bucket;
                        }

                        bool isDup = false;
                        foreach (var seg in bucket)
                        {
                            if (seg.A.DistanceTo(p1) <= tol && seg.B.DistanceTo(p2) <= tol)
                            {
                                isDup = true;
                                break;
                            }
                        }

                        if (isDup)
                        {
                            line.UpgradeOpen();
                            line.Erase();
                            result.DuplicateLinesRemoved++;
                        }
                        else
                        {
                            bucket.Add((p1, p2));
                        }
                    }
                    else if (ent is Polyline pl)
                    {
                        double len = 0;
                        try { len = pl.Length; } catch { continue; }
                        if (len < 0.001)
                        {
                            pl.UpgradeOpen();
                            pl.Erase();
                            result.ZeroLengthEntitiesRemoved++;
                        }
                    }
                }

                tr.Commit();
            }

            doc.Editor.UpdateScreen();
            result.Note = $"Đã chuẩn hóa {result.BlocksMovedToProperLayer} Block sai Layer, xóa {result.DuplicateLinesRemoved} nét vẽ đè trùng và {result.ZeroLengthEntitiesRemoved} đối tượng rác dài 0. (Bấm Ctrl+Z để hoàn tác)";
            return result;
        }

        private static string BuildStandardLayerName(string systemGroup, out short colorIndex)
        {
            var u = (systemGroup ?? "").ToUpperInvariant();
            if (u.Contains("CCTV")) { colorIndex = 4; return "ELV-CCTV"; }
            if (u.Contains("LAN") || u.Contains("WI-FI") || u.Contains("WIFI")) { colorIndex = 5; return "ELV-LAN-WIFI"; }
            if (u.Contains("CHÁY") || u.Contains("CHAY") || u.Contains("FIRE")) { colorIndex = 1; return "ELV-BAOCHAY"; }
            if (u.Contains("PA") || u.Contains("ÂM THANH")) { colorIndex = 6; return "ELV-AMTHANH-PA"; }
            if (u.Contains("CHIẾU SÁNG") || u.Contains("CHIEU SANG") || u.Contains("LIGHT")) { colorIndex = 2; return "MEP-CHIEUSANG"; }
            if (u.Contains("Ổ CẮM") || u.Contains("O CAM") || u.Contains("SOCKET")) { colorIndex = 3; return "MEP-OCAM"; }
            colorIndex = 7;
            return "MEP-DIEN";
        }
    }
}
