using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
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
    /// Vỏ nạp mỏng (Thin Hot-Reload Loader) siêu an toàn — tuyệt đối không bao giờ làm crash AutoCAD
    /// khi bấm Always Load trên bất kỳ phiên bản AutoCAD 2020-2026 nào.
    /// </summary>
    public class LoaderEntry : IExtensionApplication
    {
        private static Assembly _coreAssembly;
        private static Type _coreHostType;
        private static string _currentCoreDllPath;
        private static bool _resolverHooked;
        private static bool _deferredStarted;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool DeleteFile(string lpFileName);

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
            try
            {
                if (!_resolverHooked)
                {
                    AppDomain.CurrentDomain.AssemblyResolve += OnAssemblyResolve;
                    _resolverHooked = true;
                }

                // Trì hoãn nạp Core sang nhịp Idle đầu tiên để thoát ngay khỏi hộp thoại "Always Load" an toàn 100%
                Application.Idle -= OnFirstIdle;
                Application.Idle += OnFirstIdle;
            }
            catch (System.Exception ex)
            {
                LogError("Initialize", ex);
            }
        }

        private static void OnFirstIdle(object sender, EventArgs e)
        {
            Application.Idle -= OnFirstIdle;
            if (_deferredStarted) return;
            _deferredStarted = true;

            try
            {
                string loaderDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? "";
                string coreDll = Path.Combine(loaderDir, "PolaMep.Core.dll");
                LoadAndStartCore(coreDll, reopenChat: false, isHotReload: false);
            }
            catch (System.Exception ex)
            {
                LogError("OnFirstIdle", ex);
                WriteCadMessage($"\n[PolaMEP] Không thể nạp PolaMep.Core: {ex.Message}\n");
            }
        }

        public void Terminate()
        {
            try
            {
                Application.Idle -= OnFirstIdle;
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

                // Tự động khớp Newtonsoft.Json / AdWindows / AcMgd với bản đang có sẵn trong AutoCAD (tránh lỗi khác phiên bản giữa 2020-2026)
                if (string.Equals(req.Name, "Newtonsoft.Json", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(req.Name, "AdWindows", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(req.Name, "accoremgd", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(req.Name, "acdbmgd", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(req.Name, "acmgd", StringComparison.OrdinalIgnoreCase))
                {
                    var loaded = AppDomain.CurrentDomain.GetAssemblies()
                        .FirstOrDefault(a => string.Equals(a.GetName().Name, req.Name, StringComparison.OrdinalIgnoreCase));
                    if (loaded != null) return loaded;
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

                    try { InvokeCore("Shutdown"); } catch { }

#if NET8_0_OR_GREATER
                    if (_coreAlc != null)
                    {
                        try { _coreAlc.Unload(); } catch { }
                        _coreAlc = null;
                    }
#endif
                    LoadAndStartCore(newCoreDllPath, reopenChat: wasChatOpen, isHotReload: true);
                }
                catch (System.Exception ex)
                {
                    LogError("HotReload", ex);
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

            // Gỡ khóa Mark-of-the-Web (Zone.Identifier) nếu file tải từ Internet bị Windows chặn
            try { DeleteFile(coreDllPath + ":Zone.Identifier"); } catch { }

            _currentCoreDllPath = coreDllPath;
            string coreDir = Path.GetDirectoryName(coreDllPath) ?? "";

#if NET8_0_OR_GREATER
            _coreAlc = new CollectibleCoreContext(coreDir);
            _coreAssembly = _coreAlc.LoadFromAssemblyPath(coreDllPath);
#else
            // .NET Framework 4.8: Assembly.LoadFrom() bị cache theo simple name và trả lại bản cũ!
            // Assembly.Load(byte[]) nạp trực tiếp byte DLL mới vào RAM -> vượt qua cache 100% và lên bản mới tức thì!
            byte[] dllBytes = File.ReadAllBytes(coreDllPath);
            _coreAssembly = Assembly.Load(dllBytes);
#endif
            _coreHostType = _coreAssembly.GetType("AutoCADMepAi.PluginEntry", throwOnError: true);

            var initMethod = _coreHostType.GetMethod("InitializeHost", BindingFlags.Public | BindingFlags.Static);
            if (initMethod != null)
            {
                Action<string> reloadCallback = HotReload;
                var parms = initMethod.GetParameters();
                if (parms.Length >= 3)
                {
                    initMethod.Invoke(null, new object[] { reloadCallback, reopenChat, coreDllPath });
                }
                else
                {
                    initMethod.Invoke(null, new object[] { reloadCallback, reopenChat });
                }
            }

            if (isHotReload)
            {
                var ver = _coreAssembly.GetName().Version?.ToString(3) ?? "new";
                WriteCadMessage($"\n[PolaMEP Hot-Reload] ✓ Đã nâng cấp nóng lên PolaMep.Core v{ver} ngay lập tức (không cần tắt AutoCAD)!\n");
            }
        }

        private static void EnsureCoreLoaded()
        {
            if (_coreHostType != null) return;
            try
            {
                string loaderDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? "";
                string coreDll = Path.Combine(loaderDir, "PolaMep.Core.dll");
                LoadAndStartCore(coreDll, reopenChat: false, isHotReload: false);
            }
            catch (System.Exception ex)
            {
                LogError("EnsureCoreLoaded", ex);
            }
        }

        private static void InvokeCore(string methodName)
        {
            EnsureCoreLoaded();
            if (_coreHostType == null)
            {
                WriteCadMessage("\n[PolaMEP] PolaMep.Core chưa được nạp. Xem log tại %LOCALAPPDATA%\\AutoCADMepAi\\startup-error.log\n");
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
                LogError(methodName, tie.InnerException);
                WriteCadMessage($"\n[PolaMEP] Lỗi thực thi {methodName}: {tie.InnerException.Message}\n");
            }
            catch (System.Exception ex)
            {
                LogError(methodName, ex);
                WriteCadMessage($"\n[PolaMEP] Lỗi thực thi {methodName}: {ex.Message}\n");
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

        private static void LogError(string context, System.Exception ex)
        {
            try
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AutoCADMepAi");
                Directory.CreateDirectory(dir);
                File.AppendAllText(
                    Path.Combine(dir, "startup-error.log"),
                    $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] [{context}] {ex}\r\n\r\n");
            }
            catch { }
        }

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

        [CommandMethod("MEPAI_TRAY", CommandFlags.Modal | CommandFlags.Redraw)]
        public static void CmdTray() => InvokeCore("RunCableTrayCommand");

        [CommandMethod("MEPAI_VDROP", CommandFlags.Modal)]
        public static void CmdVDrop() => InvokeCore("RunVoltageDropCommand");

        [CommandMethod("MEPAI_RISER", CommandFlags.Modal | CommandFlags.Redraw)]
        public static void CmdRiser() => InvokeCore("RunRiserDiagramCommand");

        [CommandMethod("MEPAI_SLEEVE", CommandFlags.Modal | CommandFlags.Redraw)]
        public static void CmdSleeve() => InvokeCore("RunAutoSleeveCommand");

        [CommandMethod("MEPAI_CLASH", CommandFlags.Modal | CommandFlags.Redraw)]
        public static void CmdClash() => InvokeCore("RunMepClashCommand");

        [CommandMethod("MEPAI_COST", CommandFlags.Modal)]
        public static void CmdCost() => InvokeCore("RunCostEstimateCommand");

        [CommandMethod("MEPAI_FIRECHECK", CommandFlags.Modal | CommandFlags.Redraw)]
        public static void CmdFireCheck() => InvokeCore("RunFireAuditCommand");
    }
}
