using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.PlottingServices;

namespace AutoCADMepAi.Services.Cad
{
    /// <summary>
    /// In PDF hàng loạt tự động (Batch Plot):
    /// Quét tất cả khung tên (Block khung tên hoặc Polyline khung) trong ModelSpace
    /// và tự động xuất từng file PDF qua 'DWG To PDF.pc3' đặt đúng theo tên bản vẽ.
    /// </summary>
    public static class BatchPlotService
    {
        private class FrameSheet
        {
            public Point2d MinPt;
            public Point2d MaxPt;
            public string SheetName;
        }

        public static void RunInteractive(Document doc)
        {
            if (doc == null) return;
            var ed = doc.Editor;
            var db = doc.Database;

            ed.WriteMessage("\n========== PolaMEP - IN PDF HÀNG LOẠT TỰ ĐỘNG (BATCH PLOT) ==========");

            var peo = new PromptEntityOptions("\nBước 1/2 - Chọn 1 KHUNG TÊN mẫu (Block khung tên hoặc Polyline hình chữ nhật bao bản vẽ): ");
            peo.SetRejectMessage("\nĐối tượng phải là Block khung tên hoặc Polyline.");
            peo.AddAllowedClass(typeof(BlockReference), true);
            peo.AddAllowedClass(typeof(Polyline), true);
            var per = ed.GetEntity(peo);
            if (per.Status != PromptStatus.OK) return;

            var frames = new List<FrameSheet>();
            string matchedDesc = "";

            using (var tr = db.TransactionManager.StartTransaction())
            {
                var sampleEnt = tr.GetObject(per.ObjectId, OpenMode.ForRead) as Entity;
                var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForRead);

                if (sampleEnt is BlockReference sampleBlk)
                {
                    string targetName = CadDispatcher.GetEffectiveBlockName(sampleBlk, tr);
                    matchedDesc = $"Block khung tên '{targetName}'";

                    foreach (ObjectId id in ms)
                    {
                        if (!(tr.GetObject(id, OpenMode.ForRead) is BlockReference br)) continue;
                        if (!string.Equals(CadDispatcher.GetEffectiveBlockName(br, tr), targetName, StringComparison.OrdinalIgnoreCase))
                            continue;

                        try
                        {
                            var ext = br.GeometricExtents;
                            string name = ExtractSheetNameFromAttributes(br, tr);
                            frames.Add(new FrameSheet
                            {
                                MinPt = new Point2d(ext.MinPoint.X, ext.MinPoint.Y),
                                MaxPt = new Point2d(ext.MaxPoint.X, ext.MaxPoint.Y),
                                SheetName = name
                            });
                        }
                        catch { }
                    }
                }
                else if (sampleEnt is Polyline samplePl)
                {
                    string targetLayer = samplePl.Layer ?? "0";
                    matchedDesc = $"Polyline khung tên trên Layer '{targetLayer}'";
                    double minArea = 0;
                    try { minArea = Math.Abs(samplePl.Area) * 0.25; } catch { minArea = 1000.0; }

                    foreach (ObjectId id in ms)
                    {
                        if (!(tr.GetObject(id, OpenMode.ForRead) is Polyline pl)) continue;
                        if (!string.Equals(pl.Layer, targetLayer, StringComparison.OrdinalIgnoreCase)) continue;
                        if (pl.NumberOfVertices < 4) continue;

                        try
                        {
                            if (Math.Abs(pl.Area) < minArea) continue;
                            var ext = pl.GeometricExtents;
                            frames.Add(new FrameSheet
                            {
                                MinPt = new Point2d(ext.MinPoint.X, ext.MinPoint.Y),
                                MaxPt = new Point2d(ext.MaxPoint.X, ext.MaxPoint.Y),
                                SheetName = ""
                            });
                        }
                        catch { }
                    }
                }

                tr.Commit();
            }

            if (frames.Count == 0)
            {
                ed.WriteMessage("\n[PolaMEP] Không tìm thấy khung tên hợp lệ nào để in.");
                return;
            }

            // Sắp xếp khung tên: Trên -> Dưới, Trái -> Phải
            frames = frames
                .OrderByDescending(f => Math.Round(f.MaxPt.Y / 2000.0))
                .ThenBy(f => f.MinPt.X)
                .ToList();

            ed.WriteMessage($"\n[PolaMEP] Tìm thấy {frames.Count} khung tên ({matchedDesc}).");

            var pko = new PromptKeywordOptions("\nBước 2/2 - Khổ giấy in PDF [A3/A4/A1] <A3>: ");
            pko.Keywords.Add("A3");
            pko.Keywords.Add("A4");
            pko.Keywords.Add("A1");
            pko.Keywords.Default = "A3";
            pko.AllowNone = true;
            var pkr = ed.GetKeywords(pko);
            if (pkr.Status == PromptStatus.Cancel || pkr.Status == PromptStatus.Error) return;
            string paper = pkr.Status == PromptStatus.OK ? pkr.StringResult : "A3";

            string mediaName = paper == "A4" ? "ISO_full_bleed_A4_(297.00_x_210.00_MM)"
                             : paper == "A1" ? "ISO_full_bleed_A1_(841.00_x_594.00_MM)"
                             : "ISO_full_bleed_A3_(420.00_x_297.00_MM)";

            string baseName = Path.GetFileNameWithoutExtension(doc.Name);
            foreach (var c in Path.GetInvalidFileNameChars()) baseName = baseName.Replace(c, '_');
            string outputDir = Path.Combine(SettingsService.GetExportDirectory(), $"PDF_{baseName}_{DateTime.Now:yyyyMMdd_HHmmss}");
            Directory.CreateDirectory(outputDir);

            // Tạm tắt BACKGROUNDPLOT để in tuần tự an toàn, không báo bận
            object oldBgPlot = Application.GetSystemVariable("BACKGROUNDPLOT");
            int successCount = 0;

            try
            {
                Application.SetSystemVariable("BACKGROUNDPLOT", 0);

                for (int i = 0; i < frames.Count; i++)
                {
                    var f = frames[i];
                    string rawName = string.IsNullOrWhiteSpace(f.SheetName)
                        ? $"{baseName}_BanVe_{(i + 1).ToString().PadLeft(2, '0')}"
                        : $"{(i + 1).ToString().PadLeft(2, '0')}_{f.SheetName}";
                    foreach (var c in Path.GetInvalidFileNameChars()) rawName = rawName.Replace(c, '_');

                    string pdfPath = Path.Combine(outputDir, rawName + ".pdf");
                    ed.WriteMessage($"\n  Đang in ({i + 1}/{frames.Count}): {rawName}.pdf ...");

                    if (PlotWindowToPdf(doc, f.MinPt, f.MaxPt, mediaName, pdfPath))
                    {
                        successCount++;
                    }
                }
            }
            finally
            {
                try { Application.SetSystemVariable("BACKGROUNDPLOT", oldBgPlot); } catch { }
            }

            ed.WriteMessage($"\n[PolaMEP] Hoàn tất In PDF hàng loạt: {successCount}/{frames.Count} bản vẽ.");
            ed.WriteMessage($"\nThư mục chứa PDF: {outputDir}\n");

            if (successCount > 0)
            {
                try { Process.Start(new ProcessStartInfo { FileName = outputDir, UseShellExecute = true }); } catch { }
            }
        }

        private static bool PlotWindowToPdf(Document doc, Point2d minPt, Point2d maxPt, string mediaName, string outputPdfPath)
        {
            if (PlotFactory.ProcessPlotState != ProcessPlotState.NotPlotting) return false;

            var db = doc.Database;
            using (var tr = db.TransactionManager.StartTransaction())
            {
                var layoutMgr = LayoutManager.Current;
                var layout = (Layout)tr.GetObject(layoutMgr.GetLayoutId(layoutMgr.CurrentLayout), OpenMode.ForRead);

                using (var pi = new PlotInfo { Layout = layout.ObjectId })
                using (var ps = new PlotSettings(layout.ModelType))
                {
                    ps.CopyFrom(layout);
                    var psv = PlotSettingsValidator.Current;

                    psv.SetPlotConfigurationName(ps, "DWG To PDF.pc3", mediaName);
                    psv.SetPlotWindowArea(ps, new Extents2d(minPt, maxPt));
                    psv.SetPlotType(ps, Autodesk.AutoCAD.DatabaseServices.PlotType.Window);
                    psv.SetUseStandardScale(ps, true);
                    psv.SetStdScaleType(ps, StdScaleType.ScaleToFit);
                    psv.SetPlotCentered(ps, true);

                    bool isLandscape = (maxPt.X - minPt.X) >= (maxPt.Y - minPt.Y);
                    psv.SetPlotRotation(ps, isLandscape ? PlotRotation.Degrees000 : PlotRotation.Degrees090);

                    pi.OverrideSettings = ps;
                    using (var piv = new PlotInfoValidator { MediaMatchingPolicy = MatchingPolicy.MatchEnabled })
                    {
                        piv.Validate(pi);
                    }

                    using (var pe = PlotFactory.CreatePublishEngine())
                    using (var ppd = new PlotProgressDialog(false, 1, true))
                    {
                        ppd.set_PlotMsgString(PlotMessageIndex.DialogTitle, "PolaMEP Batch Plot PDF");
                        ppd.set_PlotMsgString(PlotMessageIndex.Status, $"Đang xuất {Path.GetFileName(outputPdfPath)}...");
                        ppd.LowerPlotProgressRange = 0;
                        ppd.UpperPlotProgressRange = 100;
                        ppd.PlotProgressPos = 0;

                        pe.BeginPlot(ppd, null);
                        pe.BeginDocument(pi, doc.Name, null, 1, true, outputPdfPath);
                        using (var ppi = new PlotPageInfo())
                        {
                            pe.BeginPage(ppi, pi, true, null);
                            pe.BeginGenerateGraphics(null);
                            pe.EndGenerateGraphics(null);
                            pe.EndPage(null);
                        }
                        pe.EndDocument(null);
                        pe.EndPlot(null);
                    }
                }

                tr.Commit();
            }

            return File.Exists(outputPdfPath);
        }

        private static string ExtractSheetNameFromAttributes(BlockReference br, Transaction tr)
        {
            if (br.AttributeCollection == null || br.AttributeCollection.Count == 0) return "";
            string[] preferredTags = { "DWG_NO", "SH_NO", "SO_HIEU", "SHEET", "NO", "CODE", "TEN_BAN_VE", "TITLE", "NAME" };

            var attrs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (ObjectId aid in br.AttributeCollection)
            {
                if (tr.GetObject(aid, OpenMode.ForRead) is AttributeReference ar &&
                    !string.IsNullOrWhiteSpace(ar.Tag) &&
                    !string.IsNullOrWhiteSpace(ar.TextString))
                {
                    attrs[ar.Tag.Trim()] = ar.TextString.Trim();
                }
            }

            foreach (var tag in preferredTags)
            {
                foreach (var kv in attrs)
                {
                    if (kv.Key.IndexOf(tag, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        return kv.Value;
                    }
                }
            }

            return "";
        }
    }
}
