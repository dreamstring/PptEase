using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Xml.Linq;
using PptEase.Host;

public class FakeRibbonControl { public string Id = "testContext"; public string Tag; }
public static class RibbonTests
{
    private static void TestObjectMenus(Connect host, FakeApp app, XNamespace ns)
    {
        var slide = app.ActiveWindow.View.Slide;
        var first = slide.Shapes.Items[0];
        var second = new FakeShape { Id = 5, Name = first.Name, Locked = -1 };
        slide.Shapes.Items.Add(second);
        var selection = app.ActiveWindow.Selection.ShapeRange.Items;
        selection.Add(first);
        selection.Add(second);
        var control = new FakeRibbonControl();
        host.HideSelection(control);
        if (first.Visible != 0 || second.Visible != 0 || app.UndoEntries != 1) throw new Exception("Hide selection failed");
        var xml = XDocument.Parse(host.GetHiddenMenu(control));
        var choices = xml.Descendants(ns + "button").Where(e => (string)e.Attribute("onAction") == "ShowHiddenTagged").ToArray();
        if (choices.Length != 2 || (string)choices[0].Attribute("label") == (string)choices[1].Attribute("label"))
            throw new Exception("Hidden duplicate names not distinguished");
        var all = xml.Descendants(ns + "button").Single(e => (string)e.Attribute("onAction") == "RestoreObjectList");
        var third = new FakeShape { Id = 6, Name = "New", Visible = 0 };
        slide.Shapes.Items.Add(third);
        control.Tag = (string)all.Attribute("tag");
        host.RestoreObjectList(control);
        if (first.Visible != -1 || second.Visible != -1 || third.Visible != 0 || app.UndoEntries != 2)
            throw new Exception("Show all changed a shape hidden after the menu opened");
        control.Tag = (string)XDocument.Parse(host.GetHiddenMenu(control)).Descendants(ns+"button").Single().Attribute("tag");
        host.ShowHiddenTagged(control);
        if (third.Visible != -1 || app.UndoEntries != 3) throw new Exception("Show one failed");
        var lockMenu = XDocument.Parse(host.GetLockedMenu(control));
        control.Tag = (string)lockMenu.Descendants(ns + "button").Single(e => (string)e.Attribute("onAction") == "RestoreObjectList").Attribute("tag");
        host.RestoreObjectList(control);
        if (first.Locked != 0 || second.Locked != 0 || app.UndoEntries != 4) throw new Exception("Unlock all failed");
        List<string> keys = choices.Select(e => (string)e.Attribute("tag")).ToList();
        var change = typeof(Connect).GetMethod("SetVisibleKeys", BindingFlags.NonPublic | BindingFlags.Instance);
        second.RejectWrites = true;
        bool refused = false;
        try { change.Invoke(host, new object[] { keys, false }); }
        catch (TargetInvocationException ex) { refused = ex.InnerException is InvalidOperationException; }
        if (!refused || first.Visible != -1 || second.Visible != -1 || app.UndoEntries != 5)
            throw new Exception("Partial visibility change was not rolled back");
        second.RejectWrites = false;
        slide.SlideID++;
        refused = false;
        try { change.Invoke(host, new object[] { keys, false }); }
        catch (TargetInvocationException ex) { refused = ex.InnerException is InvalidOperationException; }
        if (!refused || app.UndoEntries != 5 || first.Visible != -1) throw new Exception("Stale menu changed another slide");
        var group = new FakeShape {Id=8, Name="Grouped", ShapeType=6, Visible=0};
        var child = new FakeShape {Id=9, Name="Child", Visible=0};
        group.GroupItems.Items.Add(child);
        slide.Shapes.Items.Add(group);
        control.Tag = (string)XDocument.Parse(host.GetHiddenMenu(control)).Descendants(ns+"button").Single().Attribute("tag");
        host.ShowHiddenTagged(control);
        if (group.Visible != -1 || child.Visible != 0) throw new Exception("Independent child visibility lost");
        child.Visible = -1;
        PptEase.Localization.L.SetLanguage("en");
        if (!host.GetHiddenMenu(control).Contains("No hidden objects")) throw new Exception("Empty menu not translated");
        for (int i=0; i<105; i++)
            slide.Shapes.Items.Add(new FakeShape { Id=100+i, Name="a\u0001\" \r\n🌙" + new string('x', 33) + "🌙" + i, Visible=0, Locked=-1 });
        foreach (string content in new[] { host.GetHiddenMenu(control), host.GetLockedMenu(control) })
        {
            var menu = XDocument.Parse(content);
            var entries = menu.Descendants(ns+"button").ToList();
            if (entries.Count != 106 || menu.Root.Elements(ns+"menu").Count()!=5 ||
                entries.Select(e => (string)e.Attribute("id")).Distinct().Count()!=106 ||
                entries.Select(e => (string)e.Attribute("label")).Distinct().Count()!=106 ||
                entries.Any(e => ((string)e.Attribute("label")).Contains("显示") || ((string)e.Attribute("label")).Contains("解锁")))
                throw new Exception("Invalid menu, buttons=" + entries.Count + ", pages=" + menu.Root.Elements(ns+"menu").Count() + ", names=" + entries.Select(e => (string)e.Attribute("label")).Distinct().Count() + " first=" + content.Substring(0,Math.Min(500,content.Length)));
        }
        PptEase.Localization.L.SetLanguage("zh-CN");
        Console.WriteLine("PASS 105-item menus, duplicate names, group visibility, stale targets, batch undo and rollback.");
    }

    public static int Main()
    {
        try
        {
            PptEase.Localization.L.SetLanguage("zh-CN");
            Connect host = new Connect();
            MethodInfo paletteBuilder = typeof(Connect).GetMethod("BuildDocumentThemePalette", BindingFlags.NonPublic | BindingFlags.Static);
            var documentColors = new Dictionary<int, int> { { 0, 8 }, { 0xffffff, 4 }, { 0x8eeb0e, 3 }, { 0x5c6153, 2 } };
            int[] palette = (int[])paletteBuilder.Invoke(null, new object[] { documentColors });
            if (palette.Length != 12 || palette.Any(rgb => !documentColors.ContainsKey(rgb)) || palette.Distinct().Count() != documentColors.Count)
                throw new Exception("Theme must replace all slots using only document colors");
            if (palette[0] != 0 || palette[1] != 0xffffff) throw new Exception("Theme dark/light slots reversed");
            XDocument xml = XDocument.Parse(host.GetCustomUI("Microsoft.PowerPoint.Presentation"));
            XNamespace ns = "http://schemas.microsoft.com/office/2009/07/customui";
            string[] expected = { "peLock", "peUnlock", "pePickColor", "peCanvasMode", "peCanvasFit" };
            string[] ids = xml.Descendants().Attributes("id").Select(a => a.Value).ToArray();
            if (ids.Distinct().Count() != ids.Length) throw new Exception("Duplicate static Ribbon IDs");
            foreach (XElement command in xml.Descendants().Where(e => e.Name.LocalName == "button" || e.Name.LocalName == "toggleButton" || e.Name.LocalName == "dynamicMenu" || (e.Name.LocalName == "menu" && e.Attribute("id") != null)))
            {
                if (command.Attribute("imageMso") == null && command.Attribute("getImage") == null) throw new Exception("Missing Ribbon command icon");
                if (command.Attribute("imageMso") == null && (string)command.Parent.Attribute("id") != "peControlPalette")
                    throw new Exception("Use Office icons outside the control gallery");
                if (command.Attribute("getImage") != null)
                {
                    string galleryId = (string)command.Attribute("id");
                    var method = typeof(Connect).GetMethod((string)command.Attribute("getImage"));
                    if (method == null || method.Invoke(host, new object[] { new FakeRibbonControl { Id = galleryId } }) == null)
                        throw new Exception("Invalid gallery picture " + galleryId);
                }
                if (command.Attribute("getImage") != null && typeof(Connect).GetMethod((string)command.Attribute("getImage")) == null) throw new Exception("Missing icon callback");
            }
            if (ids.Contains("peApplyColor") || ids.Contains("peCancelColor")) throw new Exception("Removed brush controls returned");
            foreach (string id in new[] { "peSaveDocumentTheme", "peThemeColors", "peDocumentFonts" })
            {
                XElement entry = xml.Descendants().Single(e => (string)e.Attribute("id") == id);
                if (entry.Attribute("getVisible") != null) throw new Exception("Document styles must not depend on template designation");
                if ((string)entry.Parent.Attribute("id") != "peDocumentStyles") throw new Exception("Document styles group missing");
                string callback = (string)(entry.Attribute("onAction") ?? entry.Attribute("getContent"));
                if (typeof(Connect).GetMethod(callback) == null) throw new Exception("Missing document styles callback");
                if (entry.Name.LocalName == "dynamicMenu" && (string)entry.Attribute("invalidateContentOnDrop") != "true") throw new Exception("Document style menu must refresh on open");
            }
            foreach (string id in expected)
            {
                XElement button = xml.Descendants().Single(e => (string)e.Attribute("id") == id);
                if (button.Attribute("imageMso") == null) throw new Exception("Missing command image: " + id);
                string callback = (string)button.Attribute("onAction");
                if (typeof(Connect).GetMethod(callback, BindingFlags.Public | BindingFlags.Instance) == null) throw new Exception("Missing callback " + callback);
            }
            XElement toggle = xml.Descendants(ns + "toggleButton").Single(e => (string)e.Attribute("id") == "peCanvasMode");
            MethodInfo action = typeof(Connect).GetMethod((string)toggle.Attribute("onAction"));
            if (action.GetParameters().Length != 2 || action.GetParameters()[1].ParameterType != typeof(bool)) throw new Exception("Canvas toggle action ABI mismatch");
            MethodInfo pressed = typeof(Connect).GetMethod((string)toggle.Attribute("getPressed"));
            if (pressed == null || pressed.ReturnType != typeof(bool)) throw new Exception("Missing persisted toggle state callback");
            FakeApp app = new FakeApp(); FakeShape shape = new FakeShape { Id = 3, Name = "A&B\"x" }; shape.Locked = -1;
            app.ActiveWindow.View.Slide.Shapes.Items.Add(shape);
            typeof(Connect).GetField("app", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(host, app);
            var shaderCommands = xml.Descendants(ns + "contextMenu").Elements(ns + "button")
                .Where(button => (string)button.Attribute("onAction") == "EditShaderComponent").ToList();
            if (shaderCommands.Count != 3 || shaderCommands.Any(button => (string)button.Attribute("getVisible") != "IsShaderContext"))
                throw new Exception("Missing contextual Shader Studio callback");
            var selection = app.ActiveWindow.Selection;
            if (host.IsShaderContext(null)) throw new Exception("Empty selection offered a shader command");
            selection.ShapeRange.Items.Add(shape);
            if (host.IsShaderContext(null)) throw new Exception("Ordinary shape offered a shader command");
            shape.Tags.Manifest = "fixture";
            if (!host.IsShaderContext(null)) throw new Exception("Shader shortcut missing");
            selection.Type=3;
            if (host.IsShaderContext(null)) throw new Exception("Text editing offered a shader command");
            selection.Type=2;
            selection.ShapeRange.Items.Add(new FakeShape {Id=4});
            if (host.IsShaderContext(null)) throw new Exception("Multiple shapes offered a shader command");
            selection.ShapeRange.Items.Clear();
            Console.WriteLine("PASS contextual Shader editor action for a single tagged shape.");
            XDocument menu = XDocument.Parse(host.GetLockedMenu(new FakeRibbonControl()));
            XElement item = menu.Descendants(ns + "button").Single();
            if ((string)item.Attribute("label") != "解锁：A&B\"x" || item.Attribute("tag") == null) throw new Exception("Menu label/key escaping failed");
            if ((string)item.Attribute("imageMso") != "UnlockObject") throw new Exception("Missing dynamic unlock icon");
            TestObjectMenus(host, app, ns);
            var tips = xml.Descendants(ns+"group").Elements().Attributes("keytip").Select(a => a.Value).ToArray();
            if (tips.Distinct().Count() != tips.Length || tips.Length != xml.Descendants(ns+"group").Elements().Count())
                throw new Exception("Missing or duplicate keytip");
            if (xml.Descendants().Attributes("onAction").Any(a => a.Value == "ShowSelection"))
                throw new Exception("Standalone show action must not return");
            Console.WriteLine("PASS five stable QAT commands, canvas toggle callback ABI, native context menus and escaped labels.");
            Console.WriteLine("Manual Office UI verification is still required for QAT and context menus."); return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }
}
