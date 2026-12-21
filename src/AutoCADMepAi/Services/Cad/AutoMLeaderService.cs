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
    /// Tự động bắn ghi chú mũi tên (Auto MLeader) cho thiết bị MEP/ELV:
    /// tự lấy Tên thiết bị chuẩn tiếng Việt từ Mapping Block + Mã Tag + Cao độ lắp đặt (VD: H=+2.8m).
    /// </summary>
    public static class AutoMLeaderService
    {
        public const string CalloutLayer = "MEP_AI_CALLOUT";

        public static void RunInteractive(Document doc)
        {
            if (doc == null) return;
            var ed = doc.Editor;
            var db = doc.Database;

            ed.WriteMessage("\n=======================================================");
            ed.WriteMessage("\n[PolaMEP] TỰ BẮN GHI CHÚ MŨI TÊN (AUTO MLEADER)");
            ed.WriteMessage("\n=======================================================\n");

            // 1. Lấy đối tượng đang chọn hoặc yêu cầu chọn Block thiết bị
            var selectedIds = new List<ObjectId>();
            var implied = ed.SelectImplied();
            if (implied.Status == PromptStatus.OK && implied.Value != null && implied.Value.Count > 0)
            {
                selectedIds.AddRange(implied.Value.GetObjectIds());
            }
            else
            {
                var selOpt = new PromptSelectionOptions
                {
                    MessageForAdding = "\nChọn các Block thiết bị MEP/ELV cần bắn ghi chú mũi tên MLeader: "
                };
                var filter = new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "INSERT") });
                var selRes = ed.GetSelection(selOpt, filter);
                if (selRes.Status != PromptStatus.OK || selRes.Value == null) return;
                selectedIds.AddRange(selRes.Value.GetObjectIds());
            }

            // 2. Nhập cao độ lắp đặt (tùy chọn)
            var elevOpt = new PromptStringOptions("\nNhập cao độ lắp đặt (VD: H=+2.8m, H=+0.4m — hoặc Enter để bỏ qua) <H=+2.8m>: ")
            {
                AllowSpaces = true
            };
            var elevRes = ed.GetString(elevOpt);
            if (elevRes.Status == PromptStatus.Cancel) return;
            string mountingHeight = elevRes.StringResult?.Trim() ?? "";

            // 3. Nhập chiều cao chữ ghi chú
            var hOpt = new PromptDoubleOptions("\nNhập chiều cao chữ ghi chú (mm) <180>: ")
            {
                DefaultValue = 180,
                AllowNegative = false,
                AllowZero = false
            };
            var hRes = ed.GetDouble(hOpt);
            if (hRes.Status == PromptStatus.Cancel) return;
            double textHeight = hRes.Value;

            int created = CreateMLeadersForBlocks(doc, selectedIds, mountingHeight, textHeight);
            ed.WriteMessage($"\n[PolaMEP] Đã tạo {created} ghi chú mũi tên MLeader trên Layer '{CalloutLayer}'. Nhấn Ctrl+Z để hoàn tác.\n");
        }

        public static int CreateMLeadersForBlocks(Document doc, IEnumerable<ObjectId> objectIds, string mountingHeight, double textHeight = 180)
        {
            if (doc == null) return 0;
            var db = doc.Database;
            var mapping = BlockMappingService.Load();
            int count = 0;

            using (doc.LockDocument())
            using (var tr = db.TransactionManager.StartTransaction())
            {
                EnsureLayer(db, tr, CalloutLayer, 2); // Yellow

                var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);

                var blocks = new List<(BlockReference Br, string DisplayName, string TagId)>();
                foreach (var id in objectIds)
                {
                    var br = tr.GetObject(id, OpenMode.ForRead) as BlockReference;
                    if (br == null) continue;

                    var defId = br.DynamicBlockTableRecord.IsValid ? br.DynamicBlockTableRecord : br.BlockTableRecord;
                    var def = tr.GetObject(defId, OpenMode.ForRead) as BlockTableRecord;
                    string rawName = def?.Name ?? "THIET BI";

                    var rule = BlockMappingService.MatchBlock(mapping, rawName);
                    string displayName = rule != null && !string.IsNullOrWhiteSpace(rule.DisplayName)
                        ? rule.DisplayName
                        : rawName;

                    string tagId = ExtractTagId(br, tr);
                    blocks.Add((br, displayName, tagId));
                }

                // Sắp xếp từ trên xuống, trái sang phải để so le nhẹ tránh đè chữ
                var ordered = blocks
                    .OrderByDescending(b => Math.Round(b.Br.Position.Y / 500.0))
                    .ThenBy(b => b.Br.Position.X)
                    .ToList();

                double offsetX = textHeight * 4.5;
                double offsetY = textHeight * 3.5;

                for (int i = 0; i < ordered.Count; i++)
                {
                    var item = ordered[i];
                    var arrowPt = item.Br.Position;

                    // So le nhẹ nếu 2 thiết bị đứng sát nhau
                    double staggerY = (i % 2 == 1) ? textHeight * 1.4 : 0;
                    var landPt = new Point3d(arrowPt.X + offsetX, arrowPt.Y + offsetY + staggerY, 0);

                    string line2 = "";
                    if (!string.IsNullOrWhiteSpace(item.TagId) && !string.IsNullOrWhiteSpace(mountingHeight))
                        line2 = $"{item.TagId} | {mountingHeight}";
                    else if (!string.IsNullOrWhiteSpace(item.TagId))
                        line2 = item.TagId;
                    else if (!string.IsNullOrWhiteSpace(mountingHeight))
                        line2 = mountingHeight;

                    string mtextStr = string.IsNullOrEmpty(line2)
                        ? item.DisplayName
                        : $"{item.DisplayName}\\P{line2}";

                    var mtext = new MText
                    {
                        Contents = mtextStr,
                        TextHeight = textHeight,
                        Location = new Point3d(landPt.X + textHeight * 1.2, landPt.Y, 0),
                        Attachment = AttachmentPoint.MiddleLeft
                    };

                    var ml = new MLeader
                    {
                        Layer = CalloutLayer,
                        ContentType = ContentType.MTextContent,
                        MText = mtext,
                        ArrowSize = textHeight * 0.7,
                        DoglegLength = textHeight * 1.0,
                        LandingGap = textHeight * 0.4,
                        EnableLanding = true,
                        EnableDogleg = true
                    };

                    int ldIdx = ml.AddLeader();
                    int lnIdx = ml.AddLeaderLine(ldIdx);
                    ml.AddFirstVertex(lnIdx, arrowPt);
                    ml.AddLastVertex(lnIdx, landPt);

                    ms.AppendEntity(ml);
                    tr.AddNewlyCreatedDBObject(ml, true);
                    count++;
                }

                tr.Commit();
            }

            return count;
        }

        private static string ExtractTagId(BlockReference br, Transaction tr)
        {
            foreach (ObjectId attId in br.AttributeCollection)
            {
                var att = tr.GetObject(attId, OpenMode.ForRead) as AttributeReference;
                if (att == null || string.IsNullOrWhiteSpace(att.TextString)) continue;
                var tag = (att.Tag ?? "").ToUpperInvariant();
                if (tag == "ID" || tag == "TAG" || tag == "CODE" || tag == "NAME" || tag == "NO" || tag.Contains("MA"))
                {
                    return att.TextString.Trim();
                }
            }
            return "";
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
    }
}
