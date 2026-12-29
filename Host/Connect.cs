using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using System.Reflection;

[assembly: ComVisible(false)]
[assembly: System.Reflection.AssemblyVersion("0.2.*")]
[assembly: System.Reflection.AssemblyFileVersion("0.2.0.0")]

namespace PptEase.Host
{
    [ComVisible(true), Guid("B65AD801-ABAF-11D0-BB8B-00A0C90F2744"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
    public interface IDTExtensibility2
    {
        [DispId(1)] void OnConnection([In, MarshalAs(UnmanagedType.IDispatch)] object application, int connectMode, [In, MarshalAs(UnmanagedType.IDispatch)] object addInInst, [In, MarshalAs(UnmanagedType.SafeArray, SafeArraySubType = VarEnum.VT_VARIANT)] ref Array custom);
        [DispId(2)] void OnDisconnection(int removeMode, [In, MarshalAs(UnmanagedType.SafeArray, SafeArraySubType = VarEnum.VT_VARIANT)] ref Array custom);
        [DispId(3)] void OnAddInsUpdate([In, MarshalAs(UnmanagedType.SafeArray, SafeArraySubType = VarEnum.VT_VARIANT)] ref Array custom);
        [DispId(4)] void OnStartupComplete([In, MarshalAs(UnmanagedType.SafeArray, SafeArraySubType = VarEnum.VT_VARIANT)] ref Array custom);
        [DispId(5)] void OnBeginShutdown([In, MarshalAs(UnmanagedType.SafeArray, SafeArraySubType = VarEnum.VT_VARIANT)] ref Array custom);
    }

    [ComVisible(true), Guid("000C0396-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
    public interface IRibbonExtensibility
    {
        [DispId(1)]
        [return: MarshalAs(UnmanagedType.BStr)] string GetCustomUI([MarshalAs(UnmanagedType.BStr)] string ribbonId);
    }

    [ComVisible(true), Guid("84A31892-2FDB-4B79-A832-B0DA779BD41D"), ProgId("PptEase.Connect"), ClassInterface(ClassInterfaceType.AutoDispatch)]
    public sealed partial class Connect : IDTExtensibility2, IRibbonExtensibility
    {
        private dynamic app;
        private dynamic ribbon;
        private Control dispatcher;
        private Thread pipeThread;
        private volatile bool stopping;
        private NamedPipeServerStream activePipe;
        private readonly object pipeGate = new object();
        private string nonce = Guid.NewGuid().ToString("N");
        private readonly JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = 12 * 1024 * 1024 };
        private RightClickHandler rightClickHandler;
        private static readonly Guid EApplication = new Guid("914934C2-5A91-11CF-8700-00AA0060263B");
        private List<string> contextKeys = new List<string>();
        private object lastRightClick;
        private DateTime lastRightClickAt;
        private long rightClickCount;
        private ContextMenuStrip unlockChooser;
        private string connectionError = "";
        private string pipeName;

        public delegate void RightClickHandler([In, MarshalAs(UnmanagedType.IDispatch)] object selection, [In, Out] ref bool cancel);

        public void OnConnection(object application, int connectMode, object addInInst, ref Array custom)
        {
            try
            {
                app = application;
                try { global::PptEase.Localization.L.SetLanguage((int)app.LanguageSettings.LanguageID[2]); }
                catch { global::PptEase.Localization.L.SetLanguage(System.Globalization.CultureInfo.CurrentUICulture.Name); }
                stopping = false;
                nonce = Guid.NewGuid().ToString("N");
                dispatcher = new Control();
                IntPtr handle = dispatcher.Handle; // Created on Office's STA.
                pipeName = "PptEase-" + Process.GetCurrentProcess().Id;
                rightClickHandler = OnBeforeRightClick;
                ComEventsHelper.Combine((object)app, EApplication, 2002, rightClickHandler);
                SetupColorTools();
                SetupCanvasFeature();
                SetupTemplateStyles(); SetupPageObjects(); SetupShaderRuntime();
                pipeThread = new Thread(PipeLoop) { IsBackground = true, Name = "PptEase host pipe" };
                pipeThread.Start();
                Log("connected version=" + Assembly.GetExecutingAssembly().GetName().Version + " pid=" + Process.GetCurrentProcess().Id);
            }
            catch (Exception ex) { connectionError = ex.Message; Log("connect-error " + ex); }
        }

        public void OnDisconnection(int removeMode, ref Array custom) { Stop(); }
        public void OnBeginShutdown(ref Array custom) { Stop(); }
        public void OnAddInsUpdate(ref Array custom) { }
        public void OnStartupComplete(ref Array custom) { }

        private void Stop()
        {
            if (stopping) return;
            stopping = true;
            StopShaderRuntime(); StopPageObjects(); StopTemplateStyles();
            StopCanvasFeature();
            TeardownColorTools();
            try { if (unlockChooser != null) { unlockChooser.Close(); unlockChooser.Dispose(); } } catch { }
            unlockChooser = null;
            try { if (app != null && rightClickHandler != null) ComEventsHelper.Remove((object)app, EApplication, 2002, rightClickHandler); } catch { }
            lock (pipeGate) { try { if (activePipe != null) activePipe.Dispose(); } catch { } activePipe = null; }
            try { if (dispatcher != null) dispatcher.Dispose(); } catch { }
            dispatcher = null; ribbon = null; app = null; contextKeys.Clear(); objectBatches.Clear();
            Log("disconnected");
        }

        public string GetCustomUI(string ribbonId)
        {
            string[] menus = { "ContextMenuFrame", "ContextMenuShape", "ContextMenuPicture", "ContextMenuObjectsGroup", "ContextMenuShapeConnector", "ContextMenuShapeFreeform" };
            string layout;
            using (var stream = typeof(Connect).Assembly.GetManifestResourceStream("PptEase.Ribbon.xml"))
            using (var reader = new StreamReader(stream, Encoding.UTF8))
                layout = reader.ReadToEnd();
            var x = new StringBuilder();
            for (int i = 0; i < menus.Length; i++)
            {
                x.Append("<contextMenu idMso=\"").Append(menus[i]).Append("\">");
                if (menus[i] == "ContextMenuShape" || menus[i] == "ContextMenuFrame" || menus[i] == "ContextMenuPicture")
                    x.Append("<button id=\"peEditShaderContext").Append(i).Append("\" label=\"编辑 Shader\" imageMso=\"ApplicationOptionsDialog\" getVisible=\"IsShaderContext\" onAction=\"EditShaderComponent\"/>");
                x.Append("<dynamicMenu id=\"PptEaseContext").Append(i).Append("\" label=\"PPT 增强：管理锁定对象\" invalidateContentOnDrop=\"true\" getContent=\"GetLockedMenu\"/></contextMenu>");
            }
            return CompleteRibbonIcons(layout.Replace("<contextMenus/>", "<contextMenus>" + x + "</contextMenus>"));
        }

        public void RibbonLoaded(object ribbonUI) { ribbon = ribbonUI; Log("ribbon-loaded"); }
        public void LockSelection(object control) { RibbonAction(delegate { SetLocked(SelectedKeys(), true); }); }
        public void UnlockSelection(object control)
        {
            RibbonAction(delegate
            {
                List<ShapeHandle> all = GetShapes();
                HashSet<string> selected = new HashSet<string>(SelectedKeys((object)app.ActiveWindow.Selection, all));
                List<string> selectedLocked = all.Where(h => selected.Contains(h.Key) && ReadLocked(h.Shape)).Select(h => h.Key).ToList();
                if (selectedLocked.Count > 0) { SetLocked(selectedLocked, false); return; }
                // A native-locked object may not be selectable. QAT still has a useful,
                // explicit per-object unlock path instead of guessing or unlocking a page.
                ContextMenuStrip menu = BuildUnlockChooser(all);
                ContextMenuStrip previous = unlockChooser;
                unlockChooser = menu;
                if (previous != null) { previous.Close(); previous.Dispose(); }
                menu.Closed += delegate { if (unlockChooser == menu) unlockChooser = null; menu.Dispose(); };
                menu.Show(Cursor.Position);
            });
        }

        private ContextMenuStrip BuildUnlockChooser(List<ShapeHandle> all)
        {
            ContextMenuStrip menu = new ContextMenuStrip { ShowImageMargin = false };
            menu.Items.Add(new ToolStripMenuItem(global::PptEase.Localization.L.T("选择要解锁的对象（当前页）")) { Enabled = false });
            var locked = ListObjects(all, false);
            var labels = ObjectLabels(locked);
            if (locked.Count == 0) { menu.Items.Add(new ToolStripMenuItem(global::PptEase.Localization.L.T("本页没有锁定对象")) { Enabled = false }); return menu; }
            List<ShapeHandle> recent = DateTime.UtcNow - lastRightClickAt < TimeSpan.FromSeconds(5)
                ? locked.Where(h => contextKeys.Contains(h.Key)).ToList() : new List<ShapeHandle>();
            if (recent.Count > 0)
            {
                menu.Items.Add(new ToolStripSeparator());
                menu.Items.Add(new ToolStripMenuItem(global::PptEase.Localization.L.T("最近右键事件的锁定目标")) { Enabled = false });
                AddUnlockChoices(menu, recent, labels);
            }
            List<ShapeHandle> remaining = locked.Where(h => !recent.Contains(h)).ToList();
            if (remaining.Count > 0)
            {
                menu.Items.Add(new ToolStripSeparator());
                if (recent.Count > 0) menu.Items.Add(new ToolStripMenuItem(global::PptEase.Localization.L.T("本页其他锁定对象")) { Enabled = false });
                AddUnlockChoices(menu, remaining, labels);
            }
            return menu;
        }

        public void UnlockTagged(object control) { RibbonAction(delegate { dynamic c = control; SetLocked(new List<string> { (string)c.Tag }, false); }); }

        public void OpenManager(object control)
        {
            RibbonAction(delegate
            {
                string exe = Convert.ToString(Microsoft.Win32.Registry.GetValue("HKEY_CURRENT_USER\\Software\\PptEase", "ManagerPath", ""));
                if (String.IsNullOrWhiteSpace(exe)) exe = Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location), "PptEase.exe");
                if (!File.Exists(exe)) throw new FileNotFoundException(global::PptEase.Localization.L.T("找不到管理器，请从已安装的软件目录启动。"), exe);
                Process.Start(LocalizedStartInfo(exe, ""));
            });
        }

        private void RibbonAction(Action action)
        {
            try { action(); }
            catch (Exception ex) { Log("ribbon-error " + ex); MessageBox.Show(ex.Message, global::PptEase.Localization.L.T("PPT 增强"), MessageBoxButtons.OK, MessageBoxIcon.Information); }
        }

        private static ProcessStartInfo LocalizedStartInfo(string executable, string arguments)
        {
            var start = new ProcessStartInfo(executable, arguments) { UseShellExecute = false, CreateNoWindow = true };
            // Avoid a startup pipe round trip (especially while Office is entering a slide show).
            start.EnvironmentVariables["PPTEASE_HOST_UI_LANGUAGE"] = global::PptEase.Localization.L.Language;
            return start;
        }

        private void OnBeforeRightClick(object selection, ref bool cancel)
        {
            try
            {
                contextKeys = SelectedKeys(selection);
                lastRightClickAt = DateTime.UtcNow;
                rightClickCount++;
                lastRightClick = new { Count = rightClickCount, Utc = DateTime.UtcNow.ToString("o"), SelectionKeys = contextKeys.ToArray(), CancelWas = cancel, UsesGeometricFallback = false };
                if (ribbon != null) ribbon.Invalidate();
                Log("right-click count=" + rightClickCount + " selection-count=" + contextKeys.Count);
                // Keep Cancel unchanged. Native PowerPoint context menu remains intact.
            }
            catch (Exception ex) { Log("right-click-error " + ex); }
        }

        private void PipeLoop()
        {
            while (!stopping)
            {
                try
                {
                    PipeSecurity security = new PipeSecurity();
                    SecurityIdentifier user = WindowsIdentity.GetCurrent().User;
                    security.SetOwner(user);
                    security.SetAccessRuleProtection(true, false);
                    security.AddAccessRule(new PipeAccessRule(user, PipeAccessRights.FullControl, AccessControlType.Allow));
                    using (NamedPipeServerStream pipe = new NamedPipeServerStream(pipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 65536, 65536, security))
                    {
                        lock (pipeGate) { if (stopping) return; activePipe = pipe; }
                        pipe.WaitForConnection();
                        using (StreamReader reader = new StreamReader(pipe, new UTF8Encoding(false), false, 8192, true))
                        using (StreamWriter writer = new StreamWriter(pipe, new UTF8Encoding(false), 8192, true) { AutoFlush = true })
                        {
                            string line;
                            while (!stopping && pipe.IsConnected && (line = ReadBoundedLine(reader, 12 * 1024 * 1024)) != null)
                            {
                                object id = null;
                                try
                                {
                                    Dictionary<string, object> request = json.Deserialize<Dictionary<string, object>>(line);
                                    if (request == null) throw new InvalidOperationException(global::PptEase.Localization.L.T("请求不能为空。"));
                                    request.TryGetValue("id", out id);
                                    // A language/build check uses only process-local data. Never queue
                                    // it behind a modal Office dialog or enumerate the active slide.
                                    object operation;
                                    request.TryGetValue("op", out operation);
                                    object result = (operation as string) == "uiLanguage"
                                        ? ConnectionInfo()
                                        : OnSta(delegate { return HandleRequest(request); });
                                    writer.WriteLine(json.Serialize(new { id = id, ok = true, result = result, error = (string)null }));
                                }
                                catch (Exception ex) { writer.WriteLine(json.Serialize(new { id = id, ok = false, result = (object)null, error = Friendly(ex) })); }
                            }
                        }
                    }
                }
                catch (Exception ex) { if (!stopping) { Log("pipe-error " + ex); Thread.Sleep(200); } }
                finally { lock (pipeGate) { activePipe = null; } }
            }
        }

        private object OnSta(Func<object> action)
        {
            Control control = dispatcher;
            if (stopping || control == null || control.IsDisposed) throw new InvalidOperationException(global::PptEase.Localization.L.T("增强已断开。"));
            if (!control.InvokeRequired) return action();
            object value = null; Exception failure = null;
            bool canceled = false; object gate = new object();
            using (ManualResetEvent done = new ManualResetEvent(false))
            {
                control.BeginInvoke((Action)delegate
                {
                    lock (gate) { if (canceled) return; }
                    try { value = action(); } catch (Exception ex) { failure = ex; }
                    finally { lock (gate) { if (!canceled) done.Set(); } }
                });
                if (!done.WaitOne(15000)) { lock (gate) { canceled = true; } throw new TimeoutException(global::PptEase.Localization.L.T("PowerPoint 正忙，操作结果可能尚未返回。请刷新状态后再操作。")); }
            }
            if (failure != null) throw failure;
            return value;
        }

        private object ConnectionInfo()
        {
            return new
            {
                language = global::PptEase.Localization.L.Language,
                HostBuild = Assembly.GetExecutingAssembly().GetName().Version.ToString(),
                IntegrationLoaded = !stopping
            };
        }

        private object HandleRequest(Dictionary<string, object> request)
        {
            object opValue; request.TryGetValue("op", out opValue);
            string op = Convert.ToString(opValue);
            Dictionary<string, object> payload = null; object p;
            if (request.TryGetValue("payload", out p)) payload = p as Dictionary<string, object>;
            if (payload == null) payload = new Dictionary<string, object>();
            switch (op)
            {
                case "uiLanguage": return ConnectionInfo();
                case "status": case "snapshot": return Snapshot();
                case "lock": SetLocked(ReadKeys(payload), true); return Snapshot();
                case "unlock": SetLocked(ReadKeys(payload), false); return Snapshot();
                case "select": SelectShape(Convert.ToString(payload["key"])); return Snapshot();
                case "capture": return CaptureSelected();
                case "pickColor": StartNativePick(ReadKeys(payload)); return Snapshot();
                case "panCanvas": return NativeCanvasBridge.PanCanvas(app, Convert.ToInt32(payload["dx"]), Convert.ToInt32(payload["dy"]));
                case "canvasStatus": return CanvasFeatureStatus();
                case "shaderGet": return ShaderGet(payload);
                case "shaderScene": return ShaderSceneSnapshot(payload);
                case "shaderSetParameters": return ShaderSetParameters(payload);
                case "shaderBindSlider": return ShaderBindSlider(payload);
                case "shaderShapeSlider": return ShaderShapeSlider(payload);
                case "shaderSliderValue": return ShaderSliderValue(payload);
                case "shaderEnsureRuntime": return EnsureShaderRuntime();
                case "shaderCreate": return ShaderStore(payload, true);
                case "shaderUpdate": return ShaderStore(payload, false);
                case "shaderFrame": return ShaderFrame(payload);
                case "applyColor": throw new InvalidOperationException(global::PptEase.Localization.L.T("选区赋色功能已移除，请使用智能取色。"));
                case "cancelColor": CancelColorMode(global::PptEase.Localization.L.T("用户取消")); return Snapshot();
                default: throw new InvalidOperationException(global::PptEase.Localization.L.T("不支持的命令：") + op);
            }
        }

        private object Snapshot()
        {
            if (app == null) return new { Connected = false, IntegrationLoaded = false, Status = global::PptEase.Localization.L.T("PowerPoint 连接已结束。") };
            string name = global::PptEase.Localization.L.T("未打开文稿"); int slideIndex = 0; List<object> shapes = new List<object>(); string status = global::PptEase.Localization.L.T("增强已加载");
            try
            {
                if ((int)app.Presentations.Count > 0)
                {
                    dynamic pres = app.ActivePresentation;
                    name = (string)pres.Name;
                    dynamic slide = app.ActiveWindow.View.Slide;
                    slideIndex = (int)slide.SlideIndex;
                    var all = GetShapes();
                    HashSet<string> selected = new HashSet<string>(SelectedKeys((object)app.ActiveWindow.Selection, all));
                    foreach (ShapeHandle h in all) shapes.Add(new { Id = h.Id, SlideId = h.SlideId, Name = SafeString(delegate { return (string)h.Shape.Name; }, global::PptEase.Localization.L.T("对象")), Type = TypeName((int)h.Shape.Type), Locked = ReadLocked(h.Shape), Visible = (int)h.Shape.Visible != 0, Key = h.Key, Selected = selected.Contains(h.Key), Depth = h.Depth });
                }
            }
            catch (Exception ex) { status = global::PptEase.Localization.L.T("请切换到普通编辑视图：") + Friendly(ex); }
            return new { Connected = true, HostVersion = SafeString(delegate { return (string)app.Version; }, ""), PresentationName = name, SlideIndex = slideIndex, IntegrationLoaded = !stopping, Status = status, Shapes = shapes, Pid = Process.GetCurrentProcess().Id, ProtocolVersion = 1, HostBuild = Assembly.GetExecutingAssembly().GetName().Version.ToString(), HostAssembly = Assembly.GetExecutingAssembly().FullName, HostPath = Assembly.GetExecutingAssembly().Location, LastRightClick = lastRightClick, ConnectionError = connectionError, ColorMode = colorMode, CurrentColor = currentColor, LastColorOperation = lastColorOperation };
        }

        private List<ShapeHandle> GetShapes()
        {
            if (app == null || (int)app.Presentations.Count == 0) return new List<ShapeHandle>();
            dynamic pres = app.ActivePresentation;
            dynamic slide = app.ActiveWindow.View.Slide;
            int slideId = (int)slide.SlideID;
            string prefix = nonce + ":" + Identity((object)pres) + ":" + slideId;
            List<ShapeHandle> result = new List<ShapeHandle>();
            Walk(slide.Shapes, prefix, slideId, 0, result);
            return result;
        }

        private void Walk(dynamic collection, string prefix, int slideId, int depth, List<ShapeHandle> result)
        {
            if (depth > 8) return;
            int count = Math.Min((int)collection.Count, 1000);
            for (int i = 1; i <= count && result.Count < 1000; i++)
            {
                dynamic shape = collection.Item(i); int id = (int)shape.Id;
                string key = prefix + ":" + id;
                result.Add(new ShapeHandle { Shape = shape, Id = id, SlideId = slideId, Key = key, Depth = depth });
                if ((int)shape.Type == 6) Walk(shape.GroupItems, key, slideId, depth + 1, result);
            }
        }

        private List<string> SelectedKeys() { return SelectedKeys((object)app.ActiveWindow.Selection); }
        private List<string> SelectedKeys(object selection, List<ShapeHandle> available = null)
        {
            List<string> result = new List<string>();
            try
            {
                dynamic selected = selection;
                var all = available ?? GetShapes();
                // A child ID is not necessarily unique across groups. Only accept
                // unambiguous matches and reject an incomplete selection as a whole.
                var byId = all.ToLookup(h => h.Id);
                dynamic range = selected.ShapeRange;
                int count = (int)range.Count;
                if (count > 1000) return result;
                for (int i = 1; i <= count; i++)
                {
                    dynamic shape = range.Item(i); int id = (int)shape.Id;
                    var matches = byId[id];
                    if (matches.Count() != 1) return new List<string>();
                    result.Add(matches.Single().Key);
                }
            }
            catch { result.Clear(); }
            return result.Distinct().ToList();
        }

        private void SelectShape(string key)
        {
            ShapeHandle found = GetShapes().FirstOrDefault(h => h.Key == key);
            if (found == null) throw new InvalidOperationException(global::PptEase.Localization.L.T("目标已过期，请刷新后重试。"));
            if (ReadLocked(found.Shape)) throw new InvalidOperationException(global::PptEase.Localization.L.T("该对象已锁定，请先解锁再定位选择。"));
            found.Shape.Select(-1);
        }

        private object CaptureSelected()
        {
            List<string> keys = SelectedKeys();
            if (keys.Count != 1) throw new InvalidOperationException(global::PptEase.Localization.L.T("请在 PowerPoint 中选择一个对象后再载入预览。"));
            ShapeHandle shape = GetShapes().First(h => h.Key == keys[0]);
            string dir = Path.Combine(Path.GetTempPath(), "PptEase", Process.GetCurrentProcess().Id.ToString());
            Directory.CreateDirectory(dir);
            string file = Path.Combine(dir, "preview-" + Guid.NewGuid().ToString("N") + ".png");
            shape.Shape.Export(file, 2); // ppShapeFormatPNG
            return new { Path = file, ShapeKey = shape.Key, Format = "png", Scope = "Explicit selected-object preview export" };
        }

        private static List<string> ReadKeys(Dictionary<string, object> payload)
        {
            object value;
            if (!payload.TryGetValue("keys", out value) || !(value is IEnumerable)) return new List<string>();
            List<string> keys = new List<string>();
            foreach (object item in (IEnumerable)value) { if (keys.Count >= 1000) throw new InvalidOperationException(global::PptEase.Localization.L.T("单次最多处理1000个对象。")); keys.Add(Convert.ToString(item)); }
            return keys;
        }

        private static bool ReadLocked(dynamic shape) { return (int)shape.Locked != 0; }
        private static string Identity(object value) { IntPtr p = Marshal.GetIUnknownForObject(value); try { return p.ToInt64().ToString("x"); } finally { Marshal.Release(p); } }
        private static string TypeName(int type) { switch (type) { case 1: return global::PptEase.Localization.L.T("形状"); case 6: return global::PptEase.Localization.L.T("组合"); case 9: return global::PptEase.Localization.L.T("线条"); case 13: return global::PptEase.Localization.L.T("图片"); case 17: return global::PptEase.Localization.L.T("文本框"); case 19: return global::PptEase.Localization.L.T("表格"); case 28: return global::PptEase.Localization.L.T("SVG 图形"); case 5: return global::PptEase.Localization.L.T("自由形状"); case 16: return global::PptEase.Localization.L.T("媒体"); default: return global::PptEase.Localization.L.T("对象 (") + type + ")"; } }
        private static string SafeString(Func<string> get, string fallback) { try { return get(); } catch { return fallback; } }
        private static string Friendly(Exception ex) { return ex is COMException ? global::PptEase.Localization.L.T("PowerPoint 暂时无法执行：") + ex.Message : ex.Message; }
        private static string ReadBoundedLine(StreamReader reader, int maximum)
        {
            StringBuilder b = new StringBuilder(); int c;
            while ((c = reader.Read()) != -1) { if (c == '\n') return b.ToString().TrimEnd('\r'); if (b.Length >= maximum) throw new InvalidOperationException(global::PptEase.Localization.L.T("请求超过允许大小。")); b.Append((char)c); }
            return b.Length == 0 ? null : b.ToString();
        }
        private static void Log(string message)
        {
            try { string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PptEase"); Directory.CreateDirectory(dir); string file = Path.Combine(dir, "host.log"); if (File.Exists(file) && new FileInfo(file).Length > 1024 * 1024) File.WriteAllText(file, ""); File.AppendAllText(file, DateTime.UtcNow.ToString("o") + " " + message + Environment.NewLine); } catch { }
        }

        private sealed class ShapeHandle { public dynamic Shape; public int Id; public int SlideId; public string Key; public int Depth; }
    }
}
