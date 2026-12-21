using System;
using System.Reflection;
using Autodesk.Revit.UI;

namespace PolaMepRevit
{
    public class RevitApp : IExternalApplication
    {
        public Result OnStartup(UIControlledApplication application)
        {
            const string tabName = "PolaMEP AI";
            try { application.CreateRibbonTab(tabName); } catch { }

            var panel = application.CreateRibbonPanel(tabName, "MEP/ELV Tự động");
            string asmPath = Assembly.GetExecutingAssembly().Location;

            panel.AddItem(new PushButtonData(
                "PolaCadToRevit",
                "CAD → Revit\nĐặt Family",
                asmPath,
                "PolaMepRevit.CadToRevitPlacerCommand")
            {
                ToolTip = "Đọc tọa độ thiết bị từ mặt bằng AutoCAD (link DWG / CSV) và tự động đặt Family 3D tương ứng vào đúng tầng trong Revit."
            });

            return Result.Succeeded;
        }

        public Result OnShutdown(UIControlledApplication application) => Result.Succeeded;
    }
}
