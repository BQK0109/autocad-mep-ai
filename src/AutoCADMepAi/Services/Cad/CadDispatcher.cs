using System;
using System.Threading.Tasks;
using System.Windows.Threading;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;

namespace AutoCADMepAi.Services.Cad
{
    public class CadDispatcher
    {
        private readonly Dispatcher _uiDispatcher;

        public CadDispatcher(Dispatcher uiDispatcher)
        {
            _uiDispatcher = uiDispatcher ?? throw new ArgumentNullException(nameof(uiDispatcher));
        }

        public Task<T> RunOnMainThreadAsync<T>(Func<Document, T> action)
        {
            var tcs = new TaskCompletionSource<T>();

            _uiDispatcher.BeginInvoke(new Action(() =>
            {
                try
                {
                    var doc = Application.DocumentManager.MdiActiveDocument;
                    if (doc == null)
                    {
                        throw new InvalidOperationException("Không có bản vẽ AutoCAD nào đang mở. Hãy mở một file .dwg trước.");
                    }

                    using (doc.LockDocument())
                    {
                        var result = action(doc);
                        tcs.SetResult(result);
                    }
                }
                catch (Exception ex)
                {
                    tcs.SetException(ex);
                }
            }));

            return tcs.Task;
        }

        public static string GetEffectiveBlockName(BlockReference blockRef, Transaction tr)
        {
            if (blockRef == null) return "";
            try
            {
                if (blockRef.IsDynamicBlock && !blockRef.DynamicBlockTableRecord.IsNull)
                {
                    var btr = tr.GetObject(blockRef.DynamicBlockTableRecord, OpenMode.ForRead) as BlockTableRecord;
                    if (btr != null && !string.IsNullOrEmpty(btr.Name))
                    {
                        return btr.Name;
                    }
                }
            }
            catch
            {
                // Fallback to regular block name
            }

            return blockRef.Name ?? "";
        }

        public static void EnsureLayer(Database db, Transaction tr, string layerName, short colorIndex)
        {
            var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
            if (!lt.Has(layerName))
            {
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

        public static void ZoomToWindow(Document doc, Point3d minPt, Point3d maxPt, double marginFactor = 1.15)
        {
            try
            {
                var ed = doc.Editor;
                using (var view = ed.GetCurrentView())
                {
                    double width = Math.Max(Math.Abs(maxPt.X - minPt.X), 100.0) * marginFactor;
                    double height = Math.Max(Math.Abs(maxPt.Y - minPt.Y), 100.0) * marginFactor;

                    view.CenterPoint = new Point2d(
                        (minPt.X + maxPt.X) / 2.0,
                        (minPt.Y + maxPt.Y) / 2.0);
                    view.Width = width;
                    view.Height = height;

                    ed.SetCurrentView(view);
                    ed.UpdateScreen();
                }
            }
            catch
            {
                // Ignore if viewport is in an unsupported state (e.g., PaperSpace)
            }
        }

        public static void ZoomToPoint(Document doc, double x, double y, double viewSize = 3000.0)
        {
            double half = Math.Max(viewSize / 2.0, 200.0);
            ZoomToWindow(doc, new Point3d(x - half, y - half, 0), new Point3d(x + half, y + half, 0), 1.0);
        }
    }
}
