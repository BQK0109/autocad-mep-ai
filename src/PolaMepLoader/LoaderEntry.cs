using System;
using System.IO;
using System.Reflection;
#if NET8_0_OR_GREATER
using System.Runtime.Loader;
#endif
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.Runtime;

[assembly: ExtensionApplication(typeof(PolaMepLoader.LoaderEntry))]
[assembly: CommandClass(typeof(PolaMepLoader.LoaderEntry))]

namespace PolaMepLoader
{
    /// <summary>
    /// Vỏ nạp mỏng (Thin Hot-Reload Loader) giữ cố định các lệnh AutoCAD.
    /// Toàn bộ UI Chat, Ribbon và nghiệp vụ nằm trong PolaMep.Core.dll và có thể nạp nóng (Hot-Reload)
    /// ngay lập tức khi có bản cập nhật mới mà KHÔNG cần tắt AutoCAD!
    /// </summary>
    public class LoaderEntry : IExtensionApplication
    {
        private static Assembly _coreAssembly;
        private static Type _coreHostType;
        private static string _currentCoreDllPath;
        private static bool _resolverHooked;

#if NET8_0_OR_GREATER
        private sealed class CollectibleCoreContext : AssemblyLoadContext
        {
            private readonly string _coreDir;
            public CollectibleCoreContext(string coreDir) : base(isCollectible: true)
            {
                _coreDir = coreDir;
            }

            protected override Assembly Load(AssemblyName assemblyName)
            {
                string candidate = Path.Combine(_coreDir, assemblyName.Name + ".dll");
                if (File.Exists(candidate))
                {
                    return LoadFromAssemblyPath(candidate);
                }
                return null;
            }
        }

        private static CollectibleCoreContext _coreAlc;
#endif

        public void Initialize()
        {
            if (!_resolverHooked)
            {
                AppDomain.CurrentDomain.AssemblyResolve += OnAssemblyResolve;
                _resolverHooked = true;
            }

            string loaderDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? "";
            string coreDll = Path.Combine(loaderDir, "PolaMep.Core.dll");
            LoadAndStartCore(coreDll, reopenChat: false, isHotReload: false);
        }

        public void Terminate()
        {
            try
            {
                InvokeCore("Shutdown");
            }
            catch { }
        }

        private static Assembly OnAssemblyResolve(object sender, ResolveEventArgs args)
        {
            try
            {
                var req = new AssemblyName(args.Name);
                if (string.Equals(req.Name, "PolaMep.Core", StringComparison.OrdinalIgnoreCase) && _coreAssembly != null)
                {
                    return _coreAssembly;
                }
            }
            catch { }
            return null;
        }

        /// <summary>
        /// Nạp nóng PolaMep.Core.dll mới ngay trong phiên AutoCAD hiện tại (< 1 giây, không cần tắt CAD).
        /// </summary>
        public static void HotReload(string newCoreDllPath)
        {
            if (string.IsNullOrWhiteSpace(newCoreDllPath) || !File.Exists(newCoreDllPath))
            {
                WriteCadMessage($"\n[PolaMEP Hot-Reload] Không tìm thấy file Core mới tại: {newCoreDllPath}\n");
                return;
            }

            var wpfDisp = System.Windows.Application.Current?.Dispatcher
                          ?? System.Windows.Threading.Dispatcher.CurrentDispatcher;

            void DoReload()
            {
                try
                {
                    bool wasChatOpen = InvokeCoreBool("IsPanelVisible");

                    // 1. Gỡ Ribbon Tab cũ + đóng PaletteSet cũ sạch sẽ
                    try { InvokeCore("Shutdown"); } catch { }

#if NET8_0_OR_GREATER
                    if (_coreAlc != null)
                    {
                        try { _coreAlc.Unload(); } catch { }
                        _coreAlc = null;
                    }
#endif
                    // 2. Nạp bản Core mới và dựng lại Ribbon + Chat Panel tức thì
                    LoadAndStartCore(newCoreDllPath, reopenChat: wasChatOpen, isHotReload: true);
                }
                catch (System.Exception ex)
                {
                    WriteCadMessage($"\n[PolaMEP Hot-Reload] Lỗi khi nạp nóng: {ex.Message}\n");
                }
            }

            if (wpfDisp != null && !wpfDisp.CheckAccess())
            {
                wpfDisp.BeginInvoke(new Action(DoReload));
            }
            else
            {
                DoReload();
            }
        }

        private static void LoadAndStartCore(string coreDllPath, bool reopenChat, bool isHotReload)
        {
            if (!File.Exists(coreDllPath))
            {
                WriteCadMessage($"\n[PolaMEP Loader] Thiếu file PolaMep.Core.dll tại: {coreDllPath}\n");
                return;
            }

            _currentCoreDllPath = coreDllPath;
            string coreDir = Path.GetDirectoryName(coreDllPath) ?? "";

#if NET8_0_OR_GREATER
            _coreAlc = new CollectibleCoreContext(coreDir);
            _coreAssembly = _coreAlc.LoadFromAssemblyPath(coreDllPath);
#else
            // .NET Framework 4.8: LoadFrom từ thư mục Contents_vX.Y.Z riêng biệt
            // kết hợp AssemblyVersion khác nhau cho phép nạp song song bản mới và WPF BAML nhận đúng bản mới!
            _coreAssembly = Assembly.LoadFrom(coreDllPath);
#endif
            _coreHostType = _coreAssembly.GetType("AutoCADMepAi.PluginEntry", throwOnError: true);

            var initMethod = _coreHostType.GetMethod("InitializeHost", BindingFlags.Public | BindingFlags.Static);
            if (initMethod != null)
            {
                Action<string> reloadCallback = HotReload;
                initMethod.Invoke(null, new object[] { reloadCallback, reopenChat });
            }

            if (isHotReload)
            {
                var ver = _coreAssembly.GetName().Version?.ToString(3) ?? "new";
                WriteCadMessage($"\n[PolaMEP Hot-Reload] ✓ Đã nâng cấp nóng lên PolaMep.Core v{ver} ngay lập tức (không cần tắt AutoCAD)!\n");
            }
        }

        private static void InvokeCore(string methodName)
        {
            if (_coreHostType == null)
            {
                WriteCadMessage("\n[PolaMEP] PolaMep.Core chưa được nạp. Hãy thử gõ lệnh MEPAI_HOTRELOAD.\n");
                return;
            }

            var mi = _coreHostType.GetMethod(methodName, BindingFlags.Public | BindingFlags.Static);
            if (mi == null)
            {
                WriteCadMessage($"\n[PolaMEP] Không tìm thấy hàm '{methodName}' trong PolaMep.Core.\n");
                return;
            }

            try
            {
                mi.Invoke(null, null);
            }
            catch (TargetInvocationException tie) when (tie.InnerException != null)
            {
                WriteCadMessage($"\n[PolaMEP] Lỗi thực thi {methodName}: {tie.InnerException.Message}\n");
            }
        }

        private static bool InvokeCoreBool(string methodName)
        {
            try
            {
                var mi = _coreHostType?.GetMethod(methodName, BindingFlags.Public | BindingFlags.Static);
                if (mi != null && mi.Invoke(null, null) is bool b) return b;
            }
            catch { }
            return false;
        }

        private static void WriteCadMessage(string msg)
        {
            try
            {
                var doc = Application.DocumentManager.MdiActiveDocument;
                doc?.Editor.WriteMessage(msg);
            }
            catch { }
        }

        // =========================================================================
        // Toàn bộ CommandMethod cố định ủy quyền sang PolaMep.Core.dll hiện hành
        // =========================================================================

        [CommandMethod("MEPAI")]
        public static void CmdOpenMepAiPanel() => InvokeCore("OpenMepAiPanel");

        [CommandMethod("MEPAI_HOTRELOAD")]
        public static void CmdManualHotReload()
        {
            if (!string.IsNullOrEmpty(_currentCoreDllPath) && File.Exists(_currentCoreDllPath))
            {
                HotReload(_currentCoreDllPath);
            }
        }

        [CommandMethod("MEPAI_BOQ")]
        public static void CmdBoq() => InvokeCore("RunBoqFromRibbon");

        [CommandMethod("MEPAI_MAPPING")]
        public static void CmdMapping() => InvokeCore("OpenMappingFileFromRibbon");

        [CommandMethod("MEPAI_AUTOTAG")]
        public static void CmdAutoTag() => InvokeCore("RunAutoTagFromRibbon");

        [CommandMethod("MEPAI_ARRAY", CommandFlags.Modal | CommandFlags.Redraw)]
        public static void CmdArray() => InvokeCore("RunDeviceArray");

        [CommandMethod("MEPAI_WIRE", CommandFlags.Modal | CommandFlags.Redraw)]
        public static void CmdWire() => InvokeCore("RunAutoWiring");

        [CommandMethod("MEPAI_COVERAGE", CommandFlags.Modal | CommandFlags.Redraw)]
        public static void CmdCoverage() => InvokeCore("RunCoverageCheck");

        [CommandMethod("MEPAI_CLEARCOV")]
        public static void CmdClearCov() => InvokeCore("ClearCoverageCommand");

        [CommandMethod("MEPAI_DIFF", CommandFlags.Modal)]
        public static void CmdDiff() => InvokeCore("RunCadDiffCommand");

        [CommandMethod("MEPAI_CLEARDIFF")]
        public static void CmdClearDiff() => InvokeCore("ClearCadDiffCommand");

        [CommandMethod("MEPAI_BATCHPDF", CommandFlags.Modal)]
        public static void CmdBatchPdf() => InvokeCore("RunBatchPdfCommand");

        [CommandMethod("MEPAI_CLEAN")]
        public static void CmdClean() => InvokeCore("RunLayerCleanupCommand");

        [CommandMethod("MEPAI_LOAD")]
        public static void CmdLoad() => InvokeCore("RunLoadScheduleCommand");

        [CommandMethod("MEPAI_ELVCALC")]
        public static void CmdElvCalc() => InvokeCore("RunElvSizingCommand");

        [CommandMethod("MEPAI_SPEC")]
        public static void CmdSpec() => InvokeCore("RunExportDesignSpecCommand");

        [CommandMethod("MEPAI_LUX", CommandFlags.Modal)]
        public static void CmdLux() => InvokeCore("RunLuxCalculatorCommand");

        [CommandMethod("MEPAI_BLOCKS", CommandFlags.Modal)]
        public static void CmdBlocks() => InvokeCore("RunBlockLibraryCommand");

        [CommandMethod("MEPAI_FEEDBACK", CommandFlags.Modal)]
        public static void CmdFeedback() => InvokeCore("RunFeedbackCommand");

        [CommandMethod("MEPAI_LANG")]
        public static void CmdLang() => InvokeCore("ToggleLanguageCommand");

        [CommandMethod("MEPAI_LEGEND")]
        public static void CmdLegend() => InvokeCore("RunLegendFromRibbon");

        [CommandMethod("MEPAI_QAQC")]
        public static void CmdQaQc() => InvokeCore("RunQaQcFromRibbon");

        [CommandMethod("MEPAI_CLEARQA")]
        public static void CmdClearQa() => InvokeCore("ClearQaFromRibbon");

        [CommandMethod("MEPAI_SCHEMATIC")]
        public static void CmdSchematic() => InvokeCore("RunSchematicFromRibbon");

        [CommandMethod("MEPAI_SPRINKLER", CommandFlags.Modal | CommandFlags.Redraw)]
        public static void CmdSprinkler() => InvokeCore("RunSprinklerArrayCommand");

        [CommandMethod("MEPAI_DUCT", CommandFlags.Modal | CommandFlags.Redraw)]
        public static void CmdDuct() => InvokeCore("RunDuctSizerCommand");

        [CommandMethod("MEPAI_PIPE", CommandFlags.Modal)]
        public static void CmdPipe() => InvokeCore("RunPipeSizerCommand");

        [CommandMethod("MEPAI_DWGLIST", CommandFlags.Modal | CommandFlags.Redraw)]
        public static void CmdDwgList() => InvokeCore("RunDrawingListCommand");

        [CommandMethod("MEPAI_FIXFONT", CommandFlags.Modal | CommandFlags.Redraw)]
        public static void CmdFixFont() => InvokeCore("RunFixFontCommand");

        [CommandMethod("MEPAI_MLEADER", CommandFlags.Modal | CommandFlags.Redraw)]
        public static void CmdMLeader() => InvokeCore("RunAutoMLeaderCommand");
    }
}
