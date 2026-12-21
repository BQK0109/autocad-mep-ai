using System;
using System.Collections.Generic;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;

namespace AutoCADMepAi.Services.Cad
{
    public class DuctCalculationResult
    {
        public double AirflowCmh { get; set; }
        public double TargetVelocityMs { get; set; }
        public bool IsRound { get; set; }
        public int WidthMm { get; set; }
        public int HeightMm { get; set; }
        public int DiameterMm { get; set; }
        public double ActualVelocityMs { get; set; }
        public double EquivalentDiameterMm { get; set; }
        public double FrictionLossPaPerM { get; set; }
        public double AspectRatio { get; set; }
        public string SizeLabel => IsRound ? $"Ø{DiameterMm}" : $"{WidthMm}x{HeightMm}";
    }

    /// <summary>
    /// Tính toán kích thước ống gió HVAC (ASHRAE / TCVN 5687) & vẽ ống gió 2 nét + nhãn kích thước trên AutoCAD.
    /// </summary>
    public static class HvacDuctService
    {
        public const string DuctLayer = "MEP-HVAC-DUCT";
        public const string CenterlineLayer = "MEP-HVAC-CL";
        public const string TextLayer = "MEP-HVAC-TEXT";

        private static readonly int[] StandardRoundDiameters =
            { 100, 125, 150, 160, 200, 250, 300, 315, 350, 400, 450, 500, 550, 600, 630, 700, 800, 900, 1000, 1200 };

        public static DuctCalculationResult Calculate(double airflowCmh, double targetVelocityMs, bool isRound, int fixedHeightMm)
        {
            double qM3s = Math.Max(1.0, airflowCmh) / 3600.0;
            double vTarget = Math.Max(0.5, targetVelocityMs);
            double reqAreaM2 = qM3s / vTarget;

            var res = new DuctCalculationResult
            {
                AirflowCmh = airflowCmh,
                TargetVelocityMs = vTarget,
                IsRound = isRound
            };

            if (isRound)
            {
                double reqDmm = Math.Sqrt(4.0 * reqAreaM2 / Math.PI) * 1000.0;
                int chosenD = StandardRoundDiameters[StandardRoundDiameters.Length - 1];
                foreach (var d in StandardRoundDiameters)
                {
                    if (d >= reqDmm - 2)
                    {
                        chosenD = d;
                        break;
                    }
                }
                res.DiameterMm = chosenD;
                res.WidthMm = chosenD;
                res.HeightMm = chosenD;
                double areaM2 = Math.PI * Math.Pow(chosenD / 1000.0, 2) / 4.0;
                res.ActualVelocityMs = qM3s / areaM2;
                res.EquivalentDiameterMm = chosenD;
                res.AspectRatio = 1.0;
            }
            else
            {
                int hMm = fixedHeightMm > 0 ? fixedHeightMm : ChooseAutoHeight(reqAreaM2);
                double reqWmm = (reqAreaM2 / (hMm / 1000.0)) * 1000.0;
                int wMm = Math.Max(150, (int)(Math.Ceiling(reqWmm / 50.0) * 50));

                res.WidthMm = wMm;
                res.HeightMm = hMm;
                double areaM2 = (wMm / 1000.0) * (hMm / 1000.0);
                res.ActualVelocityMs = qM3s / areaM2;
                // Huebscher formula for rectangular equivalent diameter
                res.EquivalentDiameterMm = 1.30 * Math.Pow(wMm * hMm, 0.625) / Math.Pow(wMm + hMm, 0.25);
                res.AspectRatio = Math.Max((double)wMm / hMm, (double)hMm / wMm);
            }

            // Tính tổn thất áp suất ma sát (Pa/m) theo Darcy-Weisbach (không khí 20°C, ρ=1.2 kg/m³, ν=1.5e-5, ε=0.09mm)
            double dM = Math.Max(0.05, res.EquivalentDiameterMm / 1000.0);
            double v = res.ActualVelocityMs;
            double re = Math.Max(2500, v * dM / 1.5e-5);
            double eps = 0.00009; // Tôn tráng kẽm
            // Công thức Altshul-Tsal / Swamee-Jain
            double f = 0.25 / Math.Pow(Math.Log10(eps / (3.7 * dM) + 5.74 / Math.Pow(re, 0.9)), 2);
            res.FrictionLossPaPerM = f * (1.0 / dM) * (1.2 * v * v / 2.0);

            return res;
        }

        private static int ChooseAutoHeight(double areaM2)
        {
            double sideMm = Math.Sqrt(areaM2 / 1.5) * 1000.0;
            int[] stdH = { 150, 200, 250, 300, 350, 400, 500, 600, 700, 800 };
            foreach (var h in stdH)
            {
                if (h >= sideMm) return h;
            }
            return 800;
        }

        /// <summary>
        /// Vẽ tuyến ống gió 2 nét + đường tim + ghi chú kích thước trực tiếp trên AutoCAD.
        /// </summary>
        public static void DrawDoubleLineDuctInteractive(Document doc, DuctCalculationResult calc)
        {
            if (doc == null || calc == null) return;
            var ed = doc.Editor;
            var db = doc.Database;

            ed.WriteMessage($"\n[PolaMEP HVAC] Vẽ ống gió {calc.SizeLabel} ({calc.AirflowCmh:0} CMH, v={calc.ActualVelocityMs:0.00} m/s).");

            var pts = new List<Point3d>();
            var pFirst = ed.GetPoint("\nChọn điểm bắt đầu tuyến ống gió: ");
            if (pFirst.Status != PromptStatus.OK) return;
            pts.Add(pFirst.Value);

            while (true)
            {
                var pNextOpt = new PromptPointOptions("\nChọn điểm tiếp theo của tuyến ống (hoặc Enter để kết thúc): ")
                {
                    UseBasePoint = true,
                    BasePoint = pts[pts.Count - 1],
                    AllowNone = true
                };
                var pNext = ed.GetPoint(pNextOpt);
                if (pNext.Status == PromptStatus.OK)
                {
                    if (pNext.Value.DistanceTo(pts[pts.Count - 1]) > 1.0)
                    {
                        pts.Add(pNext.Value);
                    }
                }
                else
                {
                    break;
                }
            }

            if (pts.Count < 2)
            {
                ed.WriteMessage("\nCần ít nhất 2 điểm để vẽ tuyến ống gió.\n");
                return;
            }

            double halfW = calc.WidthMm / 2.0;
            string labelText = $"{calc.SizeLabel} ({calc.AirflowCmh:0} CMH)";

            using (doc.LockDocument())
            using (var tr = db.TransactionManager.StartTransaction())
            {
                EnsureLayer(db, tr, DuctLayer, 4);        // Cyan
                EnsureLayer(db, tr, CenterlineLayer, 8);  // Gray
                EnsureLayer(db, tr, TextLayer, 2);        // Yellow

                var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);

                double totalLenM = 0;

                for (int i = 0; i < pts.Count - 1; i++)
                {
                    var p1 = pts[i];
                    var p2 = pts[i + 1];
                    var dir = (p2 - p1);
                    double len = dir.Length;
                    if (len < 1.0) continue;
                    totalLenM += len / 1000.0;

                    var unit = dir / len;
                    var normal = new Vector3d(-unit.Y, unit.X, 0);

                    var l1 = new Line(p1 + normal * halfW, p2 + normal * halfW) { Layer = DuctLayer };
                    var l2 = new Line(p1 - normal * halfW, p2 - normal * halfW) { Layer = DuctLayer };
                    var cl = new Line(p1, p2) { Layer = CenterlineLayer };

                    // Nắp đầu / nối khớp đoạn
                    var cap1 = new Line(p1 + normal * halfW, p1 - normal * halfW) { Layer = DuctLayer };
                    var cap2 = new Line(p2 + normal * halfW, p2 - normal * halfW) { Layer = DuctLayer };

                    foreach (Entity e in new Entity[] { l1, l2, cl, cap1, cap2 })
                    {
                        ms.AppendEntity(e);
                        tr.AddNewlyCreatedDBObject(e, true);
                    }

                    // Ghi chú kích thước ống ở giữa đoạn
                    var mid = new Point3d((p1.X + p2.X) / 2.0, (p1.Y + p2.Y) / 2.0, 0);
                    double angle = Math.Atan2(dir.Y, dir.X);
                    if (angle > Math.PI / 2.0 || angle < -Math.PI / 2.0)
                    {
                        angle += Math.PI;
                    }

                    double textHeight = Math.Max(120, Math.Min(250, calc.WidthMm * 0.45));
                    var textPos = mid + normal * (halfW + textHeight * 0.8);

                    var txt = new DBText
                    {
                        Position = textPos,
                        Height = textHeight,
                        Rotation = angle,
                        TextString = labelText,
                        Layer = TextLayer,
                        HorizontalMode = TextHorizontalMode.TextCenter,
                        VerticalMode = TextVerticalMode.TextVerticalMid,
                        AlignmentPoint = textPos
                    };
                    ms.AppendEntity(txt);
                    tr.AddNewlyCreatedDBObject(txt, true);
                }

                tr.Commit();
                ed.WriteMessage($"\n[PolaMEP HVAC] Đã vẽ ống gió {calc.SizeLabel}, tổng chiều dài {totalLenM:0.00} m (tổn thất ma sát ≈ {calc.FrictionLossPaPerM * totalLenM:0.0} Pa). Nhấn Ctrl+Z để hoàn tác.\n");
            }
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
