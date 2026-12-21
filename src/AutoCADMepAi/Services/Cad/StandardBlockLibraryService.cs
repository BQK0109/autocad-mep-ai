using System;
using System.Collections.Generic;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;

namespace AutoCADMepAi.Services.Cad
{
    public class StandardBlockSpec
    {
        public string BlockName { get; set; }
        public string DisplayName { get; set; }
        public string SystemGroup { get; set; }
        public string DefaultLayer { get; set; }
        public short ColorIndex { get; set; }
        public string DefaultTagPrefix { get; set; }
        public string SymbolShape { get; set; } // "CIRCLE", "RECT", "TRIANGLE", "CAMERA"
        public string ShortCode { get; set; }
    }

    /// <summary>
    /// Thư viện Block MEP/ELV chuẩn PolaMEP tích hợp sẵn (12 loại thiết bị phổ biến),
    /// có sẵn hình học rõ nét + Attribute 'ID' và khớp 100% với bảng Mapping Block công ty.
    /// </summary>
    public static class StandardBlockLibraryService
    {
        public static readonly List<StandardBlockSpec> Catalog = new List<StandardBlockSpec>
        {
            new StandardBlockSpec { BlockName = "POLA_CAM_DOME", DisplayName = "Camera IP Dome trong nhà", SystemGroup = "CCTV", DefaultLayer = "ELV-CCTV", ColorIndex = 4, DefaultTagPrefix = "CAM", SymbolShape = "CAMERA", ShortCode = "CD" },
            new StandardBlockSpec { BlockName = "POLA_CAM_BULLET", DisplayName = "Camera IP Thân ngoài trời", SystemGroup = "CCTV", DefaultLayer = "ELV-CCTV", ColorIndex = 4, DefaultTagPrefix = "CAM", SymbolShape = "CAMERA", ShortCode = "CB" },
            new StandardBlockSpec { BlockName = "POLA_WIFI_AP", DisplayName = "Bộ phát Wi-Fi Access Point", SystemGroup = "LAN/Wi-Fi", DefaultLayer = "ELV-LAN-WIFI", ColorIndex = 5, DefaultTagPrefix = "AP", SymbolShape = "CIRCLE", ShortCode = "AP" },
            new StandardBlockSpec { BlockName = "POLA_LAN_RJ45", DisplayName = "Ổ cắm mạng RJ45 Cat6", SystemGroup = "LAN/Wi-Fi", DefaultLayer = "ELV-LAN-WIFI", ColorIndex = 5, DefaultTagPrefix = "LAN", SymbolShape = "TRIANGLE", ShortCode = "LAN" },
            new StandardBlockSpec { BlockName = "POLA_SMOKE_DET", DisplayName = "Đầu báo khói quang địa chỉ", SystemGroup = "Báo cháy", DefaultLayer = "ELV-BAOCHAY", ColorIndex = 1, DefaultTagPrefix = "SD", SymbolShape = "CIRCLE", ShortCode = "S" },
            new StandardBlockSpec { BlockName = "POLA_HEAT_DET", DisplayName = "Đầu báo nhiệt gia tăng", SystemGroup = "Báo cháy", DefaultLayer = "ELV-BAOCHAY", ColorIndex = 1, DefaultTagPrefix = "HD", SymbolShape = "CIRCLE", ShortCode = "H" },
            new StandardBlockSpec { BlockName = "POLA_MCP_FIRE", DisplayName = "Nút nhấn báo cháy khẩn cấp", SystemGroup = "Báo cháy", DefaultLayer = "ELV-BAOCHAY", ColorIndex = 1, DefaultTagPrefix = "MCP", SymbolShape = "RECT", ShortCode = "MCP" },
            new StandardBlockSpec { BlockName = "POLA_PA_SPK", DisplayName = "Loa âm trần thông báo PA", SystemGroup = "Âm thanh PA", DefaultLayer = "ELV-AMTHANH-PA", ColorIndex = 6, DefaultTagPrefix = "SPK", SymbolShape = "CIRCLE", ShortCode = "PA" },
            new StandardBlockSpec { BlockName = "POLA_LED_PANEL", DisplayName = "Đèn LED Panel 600x600", SystemGroup = "Chiếu sáng", DefaultLayer = "MEP-CHIEUSANG", ColorIndex = 2, DefaultTagPrefix = "L", SymbolShape = "RECT", ShortCode = "LED" },
            new StandardBlockSpec { BlockName = "POLA_EXIT_SIGN", DisplayName = "Đèn chỉ dẫn thoát nạn EXIT", SystemGroup = "Chiếu sáng", DefaultLayer = "MEP-CHIEUSANG", ColorIndex = 3, DefaultTagPrefix = "EX", SymbolShape = "RECT", ShortCode = "EXIT" },
            new StandardBlockSpec { BlockName = "POLA_SOCKET_2C", DisplayName = "Ổ cắm điện đôi 3 chấu", SystemGroup = "Ổ cắm", DefaultLayer = "MEP-OCAM", ColorIndex = 3, DefaultTagPrefix = "S", SymbolShape = "CIRCLE", ShortCode = "OC" },
            new StandardBlockSpec { BlockName = "POLA_DB_PANEL", DisplayName = "Tủ điện phân phối DB", SystemGroup = "Điện", DefaultLayer = "MEP-DIEN", ColorIndex = 1, DefaultTagPrefix = "DB", SymbolShape = "RECT", ShortCode = "DB" }
        };

        public static void InsertStandardBlockInteractive(Document doc, StandardBlockSpec spec)
        {
            if (doc == null || spec == null) return;
            var ed = doc.Editor;
            var db = doc.Database;

            var ppo = new PromptPointOptions($"\n[PolaMEP] Chọn điểm chèn Block chuẩn '{spec.DisplayName}' ({spec.BlockName}): ");
            var ppr = ed.GetPoint(ppo);
            if (ppr.Status != PromptStatus.OK) return;

            var ucs = ed.CurrentUserCoordinateSystem;
            var insertPt = ppr.Value.TransformBy(ucs);

            using (doc.LockDocument())
            using (var tr = db.TransactionManager.StartTransaction())
            {
                CadDispatcher.EnsureLayer(db, tr, spec.DefaultLayer, spec.ColorIndex);
                ObjectId btrId = EnsureStandardBlockDefinition(db, tr, spec);

                var space = (BlockTableRecord)tr.GetObject(db.CurrentSpaceId, OpenMode.ForWrite);
                var br = new BlockReference(insertPt, btrId)
                {
                    Layer = spec.DefaultLayer
                };
                space.AppendEntity(br);
                tr.AddNewlyCreatedDBObject(br, true);

                // Tạo AttributeReference ID mặc định từ BlockTableRecord
                var btr = (BlockTableRecord)tr.GetObject(btrId, OpenMode.ForRead);
                foreach (ObjectId eid in btr)
                {
                    if (tr.GetObject(eid, OpenMode.ForRead) is AttributeDefinition ad && !ad.Constant)
                    {
                        var ar = new AttributeReference();
                        ar.SetAttributeFromBlock(ad, br.BlockTransform);
                        ar.TextString = $"{spec.DefaultTagPrefix}-01";
                        br.AttributeCollection.AppendAttribute(ar);
                        tr.AddNewlyCreatedDBObject(ar, true);
                    }
                }

                tr.Commit();
            }

            ed.UpdateScreen();
            ed.WriteMessage($"\n[PolaMEP] Đã chèn Block '{spec.BlockName}' lên Layer '{spec.DefaultLayer}'.\n");
        }

        private static ObjectId EnsureStandardBlockDefinition(Database db, Transaction tr, StandardBlockSpec spec)
        {
            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            if (bt.Has(spec.BlockName)) return bt[spec.BlockName];

            bt.UpgradeOpen();
            var btr = new BlockTableRecord { Name = spec.BlockName };
            var btrId = bt.Add(btr);
            tr.AddNewlyCreatedDBObject(btr, true);

            const double r = 200.0;
            if (spec.SymbolShape == "RECT")
            {
                var pl = new Polyline { Closed = true, Layer = "0" };
                pl.AddVertexAt(0, new Point2d(-r * 1.4, -r), 0, 0, 0);
                pl.AddVertexAt(1, new Point2d(r * 1.4, -r), 0, 0, 0);
                pl.AddVertexAt(2, new Point2d(r * 1.4, r), 0, 0, 0);
                pl.AddVertexAt(3, new Point2d(-r * 1.4, r), 0, 0, 0);
                btr.AppendEntity(pl); tr.AddNewlyCreatedDBObject(pl, true);
            }
            else if (spec.SymbolShape == "TRIANGLE")
            {
                var pl = new Polyline { Closed = true, Layer = "0" };
                pl.AddVertexAt(0, new Point2d(0, r * 1.2), 0, 0, 0);
                pl.AddVertexAt(1, new Point2d(-r * 1.1, -r * 0.9), 0, 0, 0);
                pl.AddVertexAt(2, new Point2d(r * 1.1, -r * 0.9), 0, 0, 0);
                btr.AppendEntity(pl); tr.AddNewlyCreatedDBObject(pl, true);
            }
            else if (spec.SymbolShape == "CAMERA")
            {
                var body = new Polyline { Closed = true, Layer = "0" };
                body.AddVertexAt(0, new Point2d(-r, -r * 0.65), 0, 0, 0);
                body.AddVertexAt(1, new Point2d(r * 0.6, -r * 0.65), 0, 0, 0);
                body.AddVertexAt(2, new Point2d(r * 0.6, r * 0.65), 0, 0, 0);
                body.AddVertexAt(3, new Point2d(-r, r * 0.65), 0, 0, 0);
                btr.AppendEntity(body); tr.AddNewlyCreatedDBObject(body, true);

                var lens = new Polyline { Closed = true, Layer = "0" };
                lens.AddVertexAt(0, new Point2d(r * 0.6, -r * 0.35), 0, 0, 0);
                lens.AddVertexAt(1, new Point2d(r * 1.35, -r * 0.7), 0, 0, 0);
                lens.AddVertexAt(2, new Point2d(r * 1.35, r * 0.7), 0, 0, 0);
                lens.AddVertexAt(3, new Point2d(r * 0.6, r * 0.35), 0, 0, 0);
                btr.AppendEntity(lens); tr.AddNewlyCreatedDBObject(lens, true);
            }
            else
            {
                var c = new Circle(Point3d.Origin, Vector3d.ZAxis, r) { Layer = "0" };
                btr.AppendEntity(c); tr.AddNewlyCreatedDBObject(c, true);
            }

            var txt = new DBText
            {
                Position = new Point3d(-r * 0.6, -r * 0.35, 0),
                Height = r * 0.65,
                TextString = spec.ShortCode,
                Layer = "0"
            };
            btr.AppendEntity(txt); tr.AddNewlyCreatedDBObject(txt, true);

            // Gắn AttributeDefinition 'ID' để tương thích 100% với Auto-Tagging & BOQ
            var attDef = new AttributeDefinition
            {
                Position = new Point3d(r * 1.2, r * 0.9, 0),
                Height = 140.0,
                Tag = "ID",
                Prompt = "Mã thiết bị (ID):",
                TextString = $"{spec.DefaultTagPrefix}-01",
                Layer = "0"
            };
            btr.AppendEntity(attDef); tr.AddNewlyCreatedDBObject(attDef, true);

            return btrId;
        }
    }
}
