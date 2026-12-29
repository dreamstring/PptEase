using System;
using System.Collections.Generic;
using System.Reflection;
using System.Web.Script.Serialization;
using PptEase.Host;

public class FakeShape
{
    public int Id { get; set; }
    public string Name { get; set; }
    public FakeTags Tags = new FakeTags();
    public float Left,Top,Width,Height,Rotation;
    public int ShapeType = 1, AutoShapeType = 1, LockAspectRatio;
    public FakeShape ParentGroup;
    public FakeShadow Shadow = new FakeShadow();
    public FakeCollection Container;
    public int ZOrderPosition { get { return Container.Items.IndexOf(this)+1; } }
    public void Delete() { Container.Items.Remove(this); }
    public int Type { get { return ShapeType; } }
    private int visible = -1;
    public FakeCollection GroupItems = new FakeCollection();
    public int Visible { get { return visible; } set { if (RejectWrites) throw new InvalidOperationException("simulated refusal"); visible = value; Writes++; } }
    public bool RejectWrites;
    public int Writes;
    private int locked;
    public int Locked { get { return locked; } set { if (RejectWrites) throw new InvalidOperationException("simulated host refusal"); locked = value; Writes++; } }
    public void Select(int replace = -1) { Selected = true; }
    public bool Selected;
    public FakeFill Fill = new FakeFill();
    public FakeLine Line = new FakeLine();
    public FakeTextFrame TextFrame;
    public FakeShape() { TextFrame = new FakeTextFrame(this); }
}
public class FakeTags
{
    private readonly Dictionary<string,string> values = new Dictionary<string,string>();
    public string Manifest { get { return Item("PPTEASE_SHADER"); } set { Add("PPTEASE_SHADER",value); } }
    public string Item(string name) { string result; return values.TryGetValue(name,out result) ? result : ""; }
    public void Add(string name,string value) { values[name]=value.ToUpperInvariant(); }
    public void Delete(string name) { values.Remove(name); }
}
public class FakeColor { public int RGB = 0x334455; }
public class FakeShadow { public int Visible; public float Blur, OffsetX, OffsetY, Transparency; }
public class FakeFill { public float Transparency; public void UserPicture(string path) { if (!System.IO.File.Exists(path)) throw new Exception("Missing control artwork"); } public void Solid() { Type=1; } public int Type = 1; public int Visible = -1; public FakeColor ForeColor = new FakeColor(); }
public class FakeLine { public float Weight; public int Visible = -1; public FakeColor ForeColor = new FakeColor(); }
public class FakeFont { public float Size; public FakeColor Color = new FakeColor(); }
public class FakeTextFrame { public float MarginLeft, MarginRight, MarginTop, MarginBottom; public FakeShape Parent; public FakeTextRange TextRange; public FakeTextFrame(FakeShape shape) { Parent = shape; TextRange = new FakeTextRange(this); } }
public class FakeTextRange
{
    public object Parent;
    public int Start = 1;
    public int Length = 5;
    public string Text = "abcde";
    public FakeFont Font = new FakeFont();
    public FakeTextRange Fragment;
    public FakeTextRange(object parent) { Parent = parent; }
    public FakeTextRange Characters(int start, int length) { if (Fragment != null && Fragment.Start == start && Fragment.Length == length) return Fragment; throw new InvalidOperationException("wrong character range"); }
}
public class FakeCollection
{
    private int nextId=100;
    public List<FakeShape> Items = new List<FakeShape>();
    public FakeShapeRange Range(object[] indices)
    {
        return new FakeShapeRange(this,Item((int)indices[0]),Item((int)indices[1]));
    }
    public class FakeShapeRange
    {
        private FakeCollection owner;
        private FakeShape track,thumb;
        public FakeShapeRange(FakeCollection parent,FakeShape a,FakeShape b) { owner=parent;track=a;thumb=b; }
        public FakeShape Group()
        {
            var group=owner.AddShape(1,track.Left,track.Top,track.Width,track.Height);
            group.ShapeType=6;
            foreach (var member in new[] {track,thumb})
            {
                owner.Items.Remove(member);
                member.ParentGroup=group;
                member.Container=group.GroupItems;
                group.GroupItems.Items.Add(member);
            }
            return group;
        }
    }
    public int Count { get { return Items.Count; } }
    public FakeShape Item(int index) { return Items[index - 1]; }
    public FakeShape AddShape(int type,float left,float top,float width,float height)
    {
        var shape=new FakeShape { Id=nextId++, Container=this, AutoShapeType=type, Left=left, Top=top, Width=width, Height=height };
        Items.Add(shape);
        return shape;
    }
}
public class FakeSlide { public int SlideID = 256; public int SlideIndex = 1; public FakeCollection Shapes = new FakeCollection(); }
public class FakeView { public FakeSlide Slide = new FakeSlide(); }
public class FakeSelection { public FakeCollection ShapeRange = new FakeCollection(); public int Type = 2; public FakeTextRange TextRange; }
public class FakeWindow { public int ViewType=9; public FakeView View = new FakeView(); public FakeSelection Selection = new FakeSelection(); }
public class FakePageSetup { public float SlideWidth = 960, SlideHeight = 540; }
public class FakePresentation { public string Name = "Fixture.pptx"; public FakePageSetup PageSetup = new FakePageSetup(); }
public class FakePresentations { public int Count { get { return 1; } } }
public class FakeApp
{
    public FakeCommandBars CommandBars = new FakeCommandBars();
    public string Version = "16.0";
    public FakePresentations Presentations = new FakePresentations();
    public FakePresentation ActivePresentation = new FakePresentation();
    public FakeWindow ActiveWindow = new FakeWindow();
    public int UndoEntries;
    public void StartNewUndoEntry() { UndoEntries++; }
}
public class FakeCommandBars
{
    public string LastCommand;
    public bool Enabled = true;
    public bool GetEnabledMso(string command) { return Enabled; }
    public void ExecuteMso(string command) { LastCommand = command; }
}
public static class ProtocolTests
{
    private static readonly JavaScriptSerializer Json = new JavaScriptSerializer();
    private static object Call(Connect host, string op, Dictionary<string, object> payload)
    {
        try { return typeof(Connect).GetMethod("HandleRequest", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(host, new object[] { new Dictionary<string, object> { { "op", op }, { "payload", payload } } }); }
        catch (TargetInvocationException e) { throw e.InnerException; }
    }
    private static Dictionary<string, object> Obj(object x) { return Json.Deserialize<Dictionary<string, object>>(Json.Serialize(x)); }
    private static void Assert(bool value, string label) { if (!value) throw new Exception("FAIL " + label); Console.WriteLine("PASS " + label); }
    private static string[] Keys(Connect host)
    {
        Dictionary<string, object> snapshot = Obj(Call(host, "status", new Dictionary<string, object>()));
        System.Collections.IList shapes = (System.Collections.IList)snapshot["Shapes"];
        string[] keys = new string[shapes.Count];
        for (int i = 0; i < shapes.Count; i++) keys[i] = (string)((Dictionary<string, object>)shapes[i])["Key"];
        return keys;
    }
    private static bool Overlap(FakeShape a, FakeShape b)
    {
        return a.Left < b.Left+b.Width && a.Left+a.Width > b.Left && a.Top < b.Top+b.Height && a.Top+a.Height > b.Top;
    }
    private static void TestControls()
    {
        var host=new Connect();
        var app=new FakeApp();
        typeof(Connect).GetField("app", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(host, app);
        var shapes=app.ActiveWindow.View.Slide.Shapes.Items;
        var model=new PptEase.Shader.ShaderComponent {Source="float4 main():SV_TARGET{return 1;}"};
        model.Parameters.Add("u",1f); model.Parameters.Add("v",1f);
        model.Parameters.Add("light",.25f); model.Parameters.Add("enabled",1f);
        var created=Obj(Call(host,"shaderCreate",new Dictionary<string,object>{{"component",model}}));
        var data=new Dictionary<string,object>{{"key",created["Key"]},{"parameter","u"},{"parameterY","v"},
            {"minimum",0f},{"maximum",1f},{"minimumY",0f},{"maximumY",1f},{"stylePreset",3}};
        var insert=typeof(Connect).GetMethod("InsertUnboundShaderControl",BindingFlags.Instance|BindingFlags.NonPublic);
        insert.Invoke(host,new object[]{"disk"});
        insert.Invoke(host,new object[]{"disk"});
        Assert(shapes.Count==3 && shapes[1].GroupItems.Count==2 && shapes[2].GroupItems.Count==2 &&
            !Overlap(shapes[0],shapes[1]) && !Overlap(shapes[1],shapes[2]) && !Overlap(shapes[0],shapes[2]),"repeat insertions group the right members without stacking");
        var group=shapes[1];
        var untouched=shapes[2].GroupItems.Item(2);
        float oldLeft=untouched.Left, oldTop=untouched.Top;
        app.ActiveWindow.Selection.ShapeRange.Items.Add(group);
        data["selected"]=true;
        Call(host,"shaderShapeSlider",data);
        var track=group.GroupItems.Item(1);
        var thumb=group.GroupItems.Item(2);
        Assert(track.Tags.Item("PPTEASE_CONTROL_KIND")=="DISK" && shapes.Count==3 &&
            untouched.Left==oldLeft && untouched.Top==oldTop, "uppercase Office tags can be rebound without changing the neighboring group");
        double x=(thumb.Left-track.Left)/(track.Width-thumb.Width)-.5;
        double y=.5-(thumb.Top-track.Top)/(track.Height-thumb.Height);
        Assert(x>0 && y>0 && Math.Abs(x*x+y*y-.25)<.0001 && Math.Abs(x-y)<.0001, "static disk handle uses the circular limit and a positive upward Y axis");
        data["selected"]=false;
        data["parameter"]="light"; data.Remove("parameterY");
        Call(host,"shaderShapeSlider",data);
        var slider=shapes[3];
        thumb=slider.GroupItems.Item(2);
        Assert(!Overlap(slider,shapes[0]) && !Overlap(slider,group) && !Overlap(slider,shapes[2]) &&
            Math.Abs((thumb.Left-slider.Left)/(slider.Width-thumb.Width)-.25)<.0001,"new slider follows the saved parameter and stays clear of the component");
        data["parameter"]="enabled"; data["checkbox"]=true;
        Call(host,"shaderShapeSlider",data);
        Assert(shapes[4].GroupItems.Item(2).TextFrame.TextRange.Text=="✓","checkbox reflects stored value");
        app.ActivePresentation.PageSetup.SlideWidth=160;
        app.ActivePresentation.PageSetup.SlideHeight=450;
        shapes.Clear();
        insert.Invoke(host,new object[]{"pad"});
        var pad=shapes[0];
        Assert(pad.Left>=0 && pad.Top>=0 && pad.Top+pad.Height<=450 && pad.Left+pad.Width<=160 &&
            Math.Abs(pad.Width-pad.Height)<.001, "a narrow portrait slide scales both axes together");
    }
    public static int Main()
    {
        try
        {
            Connect host = new Connect(); FakeApp app = new FakeApp();
            var info = Obj(Call(host, "uiLanguage", null));
            Assert(info.ContainsKey("language") && info.ContainsKey("HostBuild") && !info.ContainsKey("Shapes") && !info.ContainsKey("PresentationName"), "connection probe works without a presentation");
            FakeShape first = new FakeShape { Id = 3, Name = "A" }, second = new FakeShape { Id = 4, Name = "B" };
            app.ActiveWindow.View.Slide.Shapes.Items.Add(first); app.ActiveWindow.View.Slide.Shapes.Items.Add(second);
            typeof(Connect).GetField("app", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(host, app);
            string[] keys = Keys(host);
            Call(host, "lock", new Dictionary<string, object> { { "keys", keys } });
            Assert(first.Locked == -1 && second.Locked == -1 && app.UndoEntries == 1, "batch lock starts one native undo boundary");
            Call(host, "unlock", new Dictionary<string, object> { { "keys", keys } });
            Assert(first.Locked == 0 && second.Locked == 0, "batch unlock restores state");
            int before = first.Writes + second.Writes;
            app.ActiveWindow.View.Slide.SlideID++;
            bool rejected = false; try { Call(host, "lock", new Dictionary<string, object> { { "keys", keys } }); } catch (InvalidOperationException) { rejected = true; }
            Assert(rejected && first.Writes + second.Writes == before && app.UndoEntries == 2, "stale slide key rejected before mutation or undo");
            keys = Keys(host); app.ActivePresentation = new FakePresentation();
            rejected = false; try { Call(host, "lock", new Dictionary<string, object> { { "keys", keys } }); } catch (InvalidOperationException) { rejected = true; }
            Assert(rejected && first.Writes + second.Writes == before, "stale presentation identity rejected");
            keys = Keys(host); second.RejectWrites = true;
            rejected = false; try { Call(host, "lock", new Dictionary<string, object> { { "keys", keys } }); } catch (InvalidOperationException) { rejected = true; }
            Assert(rejected && first.Locked == 0, "partial batch failure rolls back changed shape");
            second.RejectWrites = false; first.Locked = -1;
            rejected = false; try { Call(host, "select", new Dictionary<string, object> { { "key", keys[0] } }); } catch (InvalidOperationException) { rejected = true; }
            Assert(rejected && !first.Selected, "locked shape not explicitly selected by manager");
            rejected = false; try { Call(host, "eval", new Dictionary<string, object>()); } catch (InvalidOperationException) { rejected = true; }
            Assert(rejected, "arbitrary command rejected");
            var component = new PptEase.Shader.ShaderComponent { Source="float4 main():SV_TARGET{return 1;}",Width=960,Height=540,CoverTimeSeconds=2.125 };
            var request = new Dictionary<string,object> { {"component",component} };
            var created = Obj(Call(host,"shaderCreate",request));
            FakeShape shader = app.ActiveWindow.View.Slide.Shapes.Items[2];
            Assert(shader.Width==320 && shader.Height==180 && shader.Selected,"wide Shader keeps its aspect ratio on insertion");
            request["key"]=created["Key"];
            shader.Left=150; shader.Top=90; shader.Width=250; shader.Height=145;
            component.Width=540; component.Height=960;
            Call(host,"shaderUpdate",request);
            var saved=Obj(Call(host,"shaderGet",request));
            Assert(shader.Left==150 && shader.Top==90 && shader.Width==250 && shader.Height==145,"editing a Shader retains slide layout");
            Assert(Convert.ToDouble(((Dictionary<string,object>)saved["Component"])["CoverTimeSeconds"])==2.125,"poster time survives shape tags");
            Call(host,"shaderCreate",new Dictionary<string,object>{{"component",component}});
            var portrait=app.ActiveWindow.View.Slide.Shapes.Items[3];
            Assert(portrait.Width==135 && portrait.Height==240,"portrait Shader keeps its aspect ratio on insertion");
            Assert(!Overlap(shader,portrait),"another shader finds a free slot");
            TestControls();
            Console.WriteLine("All protocol safety tests passed. These fakes do not validate PowerPoint mouse behavior."); return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }
}
