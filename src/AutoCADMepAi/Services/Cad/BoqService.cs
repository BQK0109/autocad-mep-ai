using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using AutoCADMepAi.Models;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;

namespace AutoCADMepAi.Services.Cad
{
    public static class BoqService
    {
        private static readonly string[] IgnoredArchLayerTokens =
        {
            "WALL", "ARCH", "A-WALL", "A-DOOR", "A-GLAZ", "A-COLS", "A-FURN",
            "GRID", "AXIS", "TRUC", "DIM", "TEXT", "HATCH", "DEFPOINTS",
            "TITLE", "BORDER", "KHUNG", "VIEWPORT", "VP", "XREF", "MEP_AI_"
        };

        private static readonly string[] IgnoredNonDeviceBlockTokens =
        {
            "TITLE", "KHUNG", "BORDER", "A0", "A1", "A2", "A3", "A4",
            "NORTH", "ARROW", "MUI TEN", "GRID", "AXIS", "LEVEL", "ELEV", "TAG"
        };

        public static object GetDrawingOverview(Document doc)
        {
            var db = doc.Database;
            var layerCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            int totalEntities = 0;
            int totalBlocks = 0;
            int selectedCount = 0;

            var selRes = doc.Editor.SelectImplied();
            if (selRes.Status == PromptStatus.OK && selRes.Value != null)
            {
                selectedCount = selRes.Value.Count;
            }

            using (var tr = db.TransactionManager.StartTransaction())
            {
                var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForRead);

                foreach (ObjectId objId in ms)
                {
                    var ent = tr.GetObject(objId, OpenMode.ForRead) as Entity;
                    if (ent == null) continue;

                    totalEntities++;
                    if (ent is BlockReference) totalBlocks++;

                    var layer = ent.Layer ?? "0";
                    if (!layerCounts.ContainsKey(layer)) layerCounts[layer] = 0;
                    layerCounts[layer]++;
                }

                tr.Commit();
            }

            return new
            {
                drawingName = Path.GetFileName(doc.Name),
                fullPath = doc.Name,
                totalEntitiesInModelSpace = totalEntities,
                totalBlocksInModelSpace = totalBlocks,
                currentlySelectedCount = selectedCount,
                layers = layerCounts
                    .OrderByDescending(kv => kv.Value)
                    .Take(50)
                    .Select(kv => new { layer = kv.Key, entityCount = kv.Value })
                    .ToList()
            };
        }

        public static BoqSummaryResult ExtractBoq(
            Document doc,
            string scope,
            string layerFilter,
            string blockFilter,
            bool exportCsv,
            double unitToMeters,
            bool excludeNonMep = true,
            bool includeNestedBlocks = true)
        {
            var db = doc.Database;
            var result = new BoqSummaryResult
            {
                DrawingName = Path.GetFileName(doc.Name),
                Scope = string.Equals(scope, "selection", StringComparison.OrdinalIgnoreCase) ? "selection" : "all",
                UnitToMeters = unitToMeters > 0 ? unitToMeters : 0.001
            };

            var objectIds = new List<ObjectId>();
            if (result.Scope == "selection")
            {
                var selRes = doc.Editor.SelectImplied();
                if (selRes.Status == PromptStatus.OK && selRes.Value != null)
                {
                    objectIds.AddRange(selRes.Value.GetObjectIds());
                }
            }

            var blockGroups = new Dictionary<string, BlockCountItem>(StringComparer.OrdinalIgnoreCase);
            var linearGroups = new Dictionary<string, LinearLengthItem>(StringComparer.OrdinalIgnoreCase);

            using (var tr = db.TransactionManager.StartTransaction())
            {
                IEnumerable<ObjectId> targetIds;
                if (result.Scope == "selection")
                {
                    targetIds = objectIds;
                }
                else
                {
                    var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                    var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForRead);
                    var allIds = new List<ObjectId>();
                    foreach (ObjectId id in ms) allIds.Add(id);
                    targetIds = allIds;
                }

                foreach (var objId in targetIds)
                {
                    var ent = tr.GetObject(objId, OpenMode.ForRead) as Entity;
                    if (ent == null) continue;

                    var layer = ent.Layer ?? "0";
                    if (string.IsNullOrWhiteSpace(layerFilter) && excludeNonMep && IsIgnoredArchLayer(layer))
                    {
                        continue;
                    }

                    if (!string.IsNullOrWhiteSpace(layerFilter) &&
                        layer.IndexOf(layerFilter, StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        continue;
                    }

                    if (ent is BlockReference blkRef)
                    {
                        ProcessBlockReference(
                            blkRef, tr, layer, blockFilter, excludeNonMep, includeNestedBlocks,
                            0, blockGroups, result);
                    }
                    else if (ent is Curve curve && !(ent is Circle) && !(ent is Ellipse))
                    {
                        double length = TryGetCurveLength(curve);
                        if (length <= 0) continue;

                        if (!linearGroups.TryGetValue(layer, out var linItem))
                        {
                            linItem = new LinearLengthItem { Layer = layer };
                            linearGroups[layer] = linItem;
                        }

                        linItem.SegmentCount++;
                        linItem.TotalDrawingUnits += length;
                    }
                }

                tr.Commit();
            }

            var mappingCfg = BlockMappingService.Load();
            result.MappingFilePath = BlockMappingService.MappingFilePath;

            foreach (var item in blockGroups.Values)
            {
                var rule = BlockMappingService.MatchBlock(mappingCfg, item.BlockName);
                if (rule != null)
                {
                    item.DisplayName = string.IsNullOrWhiteSpace(rule.DisplayName) ? item.BlockName : rule.DisplayName;
                    item.SystemGroup = string.IsNullOrWhiteSpace(rule.SystemGroup) ? "MEP/ELV" : rule.SystemGroup;
                    item.Unit = string.IsNullOrWhiteSpace(rule.Unit) ? "Cái" : rule.Unit;
                    item.DefaultCable = rule.DefaultCable ?? "";
                }
                else
                {
                    item.DisplayName = item.BlockName;
                    item.SystemGroup = "Chưa phân loại";
                    item.Unit = "Cái";
                }
            }

            result.Blocks = blockGroups.Values
                .OrderBy(b => b.SystemGroup)
                .ThenByDescending(b => b.Count)
                .ThenBy(b => b.DisplayName)
                .ToList();

            foreach (var lin in linearGroups.Values)
            {
                lin.TotalDrawingUnits = Math.Round(lin.TotalDrawingUnits, 2);
                lin.TotalMeters = Math.Round(lin.TotalDrawingUnits * result.UnitToMeters, 2);
            }

            result.LinearLengths = linearGroups.Values
                .OrderByDescending(l => l.TotalMeters)
                .ToList();

            if (exportCsv)
            {
                var exportDir = SettingsService.GetExportDirectory();
                var safeName = Path.GetFileNameWithoutExtension(result.DrawingName);
                foreach (var c in Path.GetInvalidFileNameChars()) safeName = safeName.Replace(c, '_');

                var xlsxPath = Path.Combine(exportDir, $"BOQ_{safeName}_{DateTime.Now:yyyyMMdd_HHmmss}.xlsx");
                result.ExportedExcelPath = ExcelXlsxWriter.ExportBoqWorkbook(result, mappingCfg, xlsxPath);
                result.ExportedCsvPath = result.ExportedExcelPath;
            }

            return result;
        }

        private static void ProcessBlockReference(
            BlockReference blkRef,
            Transaction tr,
            string parentLayer,
            string blockFilter,
            bool excludeNonMep,
            bool includeNestedBlocks,
            int depth,
            Dictionary<string, BlockCountItem> blockGroups,
            BoqSummaryResult result)
        {
            if (depth > 3) return;

            var blkName = CadDispatcher.GetEffectiveBlockName(blkRef, tr);
            if (string.IsNullOrWhiteSpace(blkName) || blkName.StartsWith("*")) return;

            var layer = string.Equals(blkRef.Layer, "0", StringComparison.OrdinalIgnoreCase) ? parentLayer : blkRef.Layer;
            bool isXref = false;

            BlockTableRecord btr = null;
            try
            {
                btr = tr.GetObject(blkRef.BlockTableRecord, OpenMode.ForRead) as BlockTableRecord;
                isXref = btr != null && (btr.IsFromExternalReference || btr.IsFromOverlayReference);
            }
            catch
            {
                // Ignore
            }

            // Nếu không phải Xref và qua bộ lọc thì cộng vào danh sách thiết bị
            if (!isXref)
            {
                bool skipByNoise = string.IsNullOrWhiteSpace(blockFilter) && excludeNonMep && IsIgnoredNonDeviceBlock(blkName);
                bool matchFilter = string.IsNullOrWhiteSpace(blockFilter) ||
                                   blkName.IndexOf(blockFilter, StringComparison.OrdinalIgnoreCase) >= 0;

                if (!skipByNoise && matchFilter)
                {
                    var key = $"{blkName}||{layer}";
                    if (!blockGroups.TryGetValue(key, out var item))
                    {
                        item = new BlockCountItem
                        {
                            BlockName = blkName,
                            Layer = layer,
                            Count = 0
                        };
                        blockGroups[key] = item;
                    }

                    item.Count++;
                    result.TotalBlocks++;

                    if (item.SampleAttributes.Count == 0 && blkRef.AttributeCollection != null)
                    {
                        foreach (ObjectId attId in blkRef.AttributeCollection)
                        {
                            var attRef = tr.GetObject(attId, OpenMode.ForRead) as AttributeReference;
                            if (attRef != null && !string.IsNullOrWhiteSpace(attRef.Tag))
                            {
                                item.SampleAttributes[attRef.Tag] = attRef.TextString ?? "";
                            }
                        }
                    }
                }
            }

            // Quét thêm Nested Block (hoặc Block nằm trong Xref)
            if (includeNestedBlocks && btr != null)
            {
                foreach (ObjectId subId in btr)
                {
                    var subEnt = tr.GetObject(subId, OpenMode.ForRead) as BlockReference;
                    if (subEnt != null)
                    {
                        ProcessBlockReference(
                            subEnt, tr, layer, blockFilter, excludeNonMep, includeNestedBlocks,
                            depth + 1, blockGroups, result);
                    }
                }
            }
        }

        private static bool IsIgnoredArchLayer(string layer)
        {
            if (string.IsNullOrWhiteSpace(layer)) return false;
            var upper = layer.ToUpperInvariant();
            foreach (var token in IgnoredArchLayerTokens)
            {
                if (upper.Contains(token)) return true;
            }
            return false;
        }

        private static bool IsIgnoredNonDeviceBlock(string blockName)
        {
            if (string.IsNullOrWhiteSpace(blockName)) return true;
            var upper = blockName.ToUpperInvariant();
            foreach (var token in IgnoredNonDeviceBlockTokens)
            {
                if (upper.Contains(token)) return true;
            }
            return false;
        }

        private static double TryGetCurveLength(Curve curve)
        {
            try
            {
                return curve.GetDistanceAtParameter(curve.EndParam) - curve.GetDistanceAtParameter(curve.StartParam);
            }
            catch
            {
                return 0;
            }
        }

        private static string ExportBoqToCsv(BoqSummaryResult boq)
        {
            var exportDir = SettingsService.GetExportDirectory();
            var safeName = Path.GetFileNameWithoutExtension(boq.DrawingName);
            foreach (var c in Path.GetInvalidFileNameChars())
            {
                safeName = safeName.Replace(c, '_');
            }

            var filePath = Path.Combine(exportDir, $"BOQ_{safeName}_{DateTime.Now:yyyyMMdd_HHmmss}.csv");
            var sb = new StringBuilder();

            sb.AppendLine("BẢNG BÓC KHỐI LƯỢNG THIẾT BỊ (BOQ - BLOCKS)");
            sb.AppendLine("STT,Tên thiết bị (Block),Layer,Số lượng,Thuộc tính mẫu");

            int idx = 1;
            foreach (var b in boq.Blocks)
            {
                var attrs = string.Join("; ", b.SampleAttributes.Select(kv => $"{kv.Key}={kv.Value}"));
                sb.AppendLine($"{idx++},{EscapeCsv(b.BlockName)},{EscapeCsv(b.Layer)},{b.Count},{EscapeCsv(attrs)}");
            }

            sb.AppendLine();
            sb.AppendLine("BẢNG THỐNG KÊ CHIỀU DÀI TUYẾN DÂY / ỐNG (LINE / POLYLINE)");
            sb.AppendLine("STT,Layer,Số đoạn,Tổng đơn vị bản vẽ,Tổng chiều dài (m)");

            idx = 1;
            foreach (var l in boq.LinearLengths)
            {
                sb.AppendLine(string.Format(
                    CultureInfo.InvariantCulture,
                    "{0},{1},{2},{3:0.##},{4:0.##}",
                    idx++,
                    EscapeCsv(l.Layer),
                    l.SegmentCount,
                    l.TotalDrawingUnits,
                    l.TotalMeters));
            }

            File.WriteAllText(filePath, sb.ToString(), new UTF8Encoding(true));
            return filePath;
        }

        private static string EscapeCsv(string value)
        {
            if (string.IsNullOrEmpty(value)) return "";
            if (value.Contains(",") || value.Contains("\"") || value.Contains("\n"))
            {
                return "\"" + value.Replace("\"", "\"\"") + "\"";
            }
            return value;
        }
    }
}
