PptEase.Host

构建与注册

从仓库根目录运行 .\Host\build-host.ps1。宿主面向 64 位 PowerPoint 和 .NET Framework 4.x。
请通过 PptEase 的安装窗口注册、修复或卸载。注册表只写入当前用户。
安装程序从 DLL 读取 AssemblyName.FullName。AssemblyVersion("0.2.*") 的后两段随构建变化。

ProgID   PptEase.Connect
CLSID    {84A31892-2FDB-4B79-A832-B0DA779BD41D}
Class    PptEase.Host.Connect
COM      HKCU\Software\Classes
Office   HKCU\Software\Microsoft\Office\PowerPoint\Addins\PptEase.Connect
Manager  HKCU\Software\PptEase\ManagerPath

接口与测试

IDTExtensibility2 和 IRibbonExtensibility 的双接口声明必须和 Office 类型库一致。
修改接口后运行 .\test.ps1。test-com-abi.ps1 直接检查 COM 可调用包装器的虚表。
功能区由嵌入的 Ribbon.xml 和动态菜单组成。peLock、peUnlock、peHide、pePickColor 等
命令 ID 供快速访问工具栏引用，改显示名称时保留 ID。

每个 PowerPoint 进程使用独立的命名管道 PptEase-<PID>，访问限当前用户。
请求和应答均为单行 UTF-8 JSON。uiLanguage 可用于探测语言和已加载的宿主版本。
对象的 key 包含会话、文稿、页面和层级信息。切换文稿后应刷新列表。
收到请求后连接中断时，先检查当前页面，避免重复写入。

{"id":"1","op":"status","payload":{}}
{"id":"1","ok":true,"result":{},"error":null}

English

Run .\Host\build-host.ps1 from the repository root. The in-process host targets 64-bit
PowerPoint and .NET Framework 4.x. Use the PptEase maintenance window to register, repair
or remove it for the current user. Read AssemblyName.FullName from the actual DLL.
AssemblyVersion("0.2.*") assigns the last two fields at build time.

The dual interfaces for IDTExtensibility2 and IRibbonExtensibility must match the Office
type libraries. Run .\test.ps1 after changing a declaration. test-com-abi.ps1 exercises
the COM callable wrapper through its vtable. Keep Ribbon.xml command IDs such as peLock,
peUnlock, peHide and pePickColor stable for Quick Access Toolbar shortcuts.

Each PowerPoint process serves a current-user pipe named PptEase-<PID>. Each request and
reply occupies one UTF-8 JSON line. Use uiLanguage to check the language and loaded build.
Object keys identify the session, presentation, slide and shape path. Refresh them after
switching documents. If the connection drops after a request, check the slide before retrying.

Tests use simulated objects. Verify gesture handling, undo and Quick Access Toolbar
persistence in PowerPoint when changing the UI. See ../docs/Architecture.md for details.

Office control IDs
https://github.com/OfficeDev/office-fluent-ui-command-identifiers
