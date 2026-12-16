using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;

namespace AutoCADMepAi.Services.Cad
{
    public static class AutoTagService
    {
        public const string TagLayerName = "MEP_AI_TAGS";

        public static object AutoTagDevices(
            Document doc,
            string scope,
            string blockFilter,
            string layerFilter,
            string prefix,
            int startNumber,
            int zeroPadDigits,
            string targetAttributeTag,
            double textHeight,
            double rowTolerance)
        {
            var db = doc.Database;
            bool useSelection = string.Equals(scope, "selection", StringComparison.OrdinalIgnoreCase);
            int start = startNumber > 0 ? startNumber : 1;
            int pad = zeroPadDigits >= 1 && zeroPadDigits <= 5 ? zeroPadDigits : 2;
            double rowTol = rowTolerance > 0 ? rowTolerance : 500.0;
            double txtH = textHeight > 0 ? textHeight : 200.0;

            var mappingCfg = BlockMappingService.Load();

            var selectedIds = new List<ObjectId>();
            if (useSelection)
            {
                var selRes = doc.Editor.SelectImplied();
                if (selRes.Status == PromptStatus.OK && selRes.Value != null)
                {
                    selectedIds.AddRange(selRes.Value.GetObjectIds());
                }
            }

            var matchedBlocks = new List<(ObjectId Id, string BlockName, Point3d Pos)>();

            using (var tr = db.TransactionManager.StartTransaction())
            {
                IEnumerable<ObjectId> sourceIds;
                if (useSelection)
                {
                    sourceIds = selectedIds;
                }
                else
                {
                    var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                    var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForRead);
                    var list = new List<ObjectId>();
                    foreach (ObjectId id in ms) list.Add(id);
                    sourceIds = list;
                }

                foreach (var objId in sourceIds)
                {
                    var blkRef = tr.GetObject(objId, OpenMode.ForRead) as BlockReference;
                    if (blkRef == null) continue;

                    var layer = blkRef.Layer ?? "0";
                    if (!string.IsNullOrWhiteSpace(layerFilter) &&
                        layer.IndexOf(layerFilter, StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        continue;
                    }

                    var blkName = CadDispatcher.GetEffectiveBlockName(blkRef, tr);
                    if (string.IsNullOrWhiteSpace(blkName) || blkName.StartsWith("*")) continue;

                    if (!string.IsNullOrWhiteSpace(blockFilter) &&
                        blkName.IndexOf(blockFilter, StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        continue;
                    }

                    matchedBlocks.Add((objId, blkName, blkRef.Position));
                }

                if (matchedBlocks.Count == 0)
                {
                    tr.Commit();
                    return new
                    {
                        success = false,
                        taggedCount = 0,
                        message = "Không tìm thấy Block thiết bị nào khớp bộ lọc để đánh số."
                    };
                }

                // Sắp xếp chuẩn bản vẽ kỹ thuật: Từ TRÊN xuống DƯỚI (gom theo hàng sai số rowTol), rồi từ TRÁI sang PHẢI
                var ordered = matchedBlocks
                    .OrderByDescending(b => Math.Round(b.Pos.Y / rowTol))
                    .ThenBy(b => b.Pos.X)
                    .ToList();

                // Nếu người dùng không truyền prefix, tự lấy từ Mapping Block của thiết bị đầu tiên
                string resolvedPrefix = prefix?.Trim();
                if (string.IsNullOrWhiteSpace(resolvedPrefix))
                {
                    var rule = BlockMappingService.MatchBlock(mappingCfg, ordered[0].BlockName);
                    resolvedPrefix = !string.IsNullOrWhiteSpace(rule?.TagPrefix) ? rule.TagPrefix : "DEV";
                }

                CadDispatcher.EnsureLayer(db, tr, TagLayerName, 2); // Màu vàng nổi bật
                var blockTable = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                var modelSpace = (BlockTableRecord)tr.GetObject(blockTable[BlockTableRecord.ModelSpace], OpenMode.ForWrite);

                int updatedAttrCount = 0;
                int createdTextCount = 0;
                var assignedSamples = new List<string>();

                for (int i = 0; i < ordered.Count; i++)
                {
                    var item = ordered[i];
                    string tagValue = $"{resolvedPrefix}-{(start + i).ToString().PadLeft(pad, '0')}";
                    var blkRef = (BlockReference)tr.GetObject(item.Id, OpenMode.ForRead);

                    bool wroteAttribute = false;
                    if (blkRef.AttributeCollection != null && blkRef.AttributeCollection.Count > 0)
                    {
                        AttributeReference targetAtt = null;
                        AttributeReference firstVisible = null;

                        foreach (ObjectId attId in blkRef.AttributeCollection)
                        {
                            var att = tr.GetObject(attId, OpenMode.ForRead) as AttributeReference;
                            if (att == null || att.Invisible) continue;
                            if (firstVisible == null) firstVisible = att;

                            if (!string.IsNullOrWhiteSpace(targetAttributeTag) &&
                                string.Equals(att.Tag, targetAttributeTag, StringComparison.OrdinalIgnoreCase))
                            {
                                targetAtt = att;
                                break;
                            }

                            if (string.IsNullOrWhiteSpace(targetAttributeTag) &&
                                (string.Equals(att.Tag, "ID", StringComparison.OrdinalIgnoreCase) ||
                                 string.Equals(att.Tag, "TAG", StringComparison.OrdinalIgnoreCase) ||
                                 string.Equals(att.Tag, "CODE", StringComparison.OrdinalIgnoreCase) ||
                                 string.Equals(att.Tag, "NO", StringComparison.OrdinalIgnoreCase) ||
                                 string.Equals(att.Tag, "NAME", StringComparison.OrdinalIgnoreCase)))
                            {
                                targetAtt = att;
                                break;
                            }
                        }

                        var chosenAtt = targetAtt ?? firstVisible;
                        if (chosenAtt != null)
                        {
                            chosenAtt.UpgradeOpen();
                            chosenAtt.TextString = tagValue;
                            wroteAttribute = true;
                            updatedAttrCount++;
                        }
                    }

                    // Nếu Block không có Attribute thì đặt DBText cạnh thiết bị trên Layer MEP_AI_TAGS
                    if (!wroteAttribute)
                    {
                        var offset = txtH * 1.1;
                        var label = new DBText
                        {
                            Position = new Point3d(item.Pos.X + offset, item.Pos.Y + offset * 0.5, 0),
                            Height = txtH,
                            TextString = tagValue,
                            Layer = TagLayerName
                        };
                        modelSpace.AppendEntity(label);
                        tr.AddNewlyCreatedDBObject(label, true);
                        createdTextCount++;
                    }

                    if (assignedSamples.Count < 10)
                    {
                        assignedSamples.Add($"{tagValue} ({item.BlockName})");
                    }
                }

                tr.Commit();
                doc.Editor.UpdateScreen();

                return new
                {
                    success = true,
                    prefix = resolvedPrefix,
                    taggedCount = ordered.Count,
                    updatedAttributes = updatedAttrCount,
                    createdTextLabels = createdTextCount,
                    firstTag = $"{resolvedPrefix}-{start.ToString().PadLeft(pad, '0')}",
                    lastTag = $"{resolvedPrefix}-{(start + ordered.Count - 1).ToString().PadLeft(pad, '0')}",
                    samples = assignedSamples,
                    note = "Toàn bộ đánh số nằm trong 1 Transaction (có thể bấm Ctrl+Z để hoàn tác)."
                };
            }
        }

        public static int ClearAutoTags(Document doc)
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
                    if (ent != null && string.Equals(ent.Layer, TagLayerName, StringComparison.OrdinalIgnoreCase))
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
    }
}
