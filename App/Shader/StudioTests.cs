using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ICSharpCode.AvalonEdit.Highlighting;
using PptEase.Localization;

namespace PptEase.Shader;

// These tests use the real editor, isolated draft files and offscreen rendering. No Office connection.
public sealed partial class ShaderComponentWindow
{
    internal static ShaderComponentWindow TestWindow(string output, bool local) => new(local?0:int.MaxValue,null)
    {
        WindowStartupLocation=WindowStartupLocation.Manual, Width=1220, Height=808,
        Left=-20000,Top=-20000,ShowActivated=false,ShowInTaskbar=false,
        DraftTestDirectory=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(output))!,"StudioTestDrafts",Guid.NewGuid().ToString("N"))
    };

    internal async Task<(FrameworkElement Surface, BitmapSource Image)> SnapshotPreview()
    {
        await Seek(1.25);
        await CompileDraft();
        if (hasCompileError) throw new InvalidOperationException(status.Text);
        using var stream=new MemoryStream(await RenderFrame(ReadDraft(),draftPreview.Position));
        var bitmap=BitmapDecoder.Create(stream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad).Frames[0];
        return (previewSurface,bitmap);
    }

    internal async Task SnapshotProperties(string path,(FrameworkElement Surface,BitmapSource Image) frame)
    {
        propertiesTabs.SelectedIndex=1;
        var options=Descendants<ComboBox>(bindingPanel).ToList();
        options[0].SelectedIndex=1;
        options[1].SelectedItem="frequency";
        options[2].SelectedItem="amplitude";
        options[3].SelectedIndex=1;
        await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
        App.RenderWindow(this,Path.ChangeExtension(path,"control.png"),frame);
        propertiesTabs.SelectedIndex=3;
        await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
        App.RenderWindow(this,Path.ChangeExtension(path,"output.png"),frame);
        propertiesTabs.SelectedIndex=0;
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject parent) where T : FrameworkElement
    {
        foreach (var child in LogicalTreeHelper.GetChildren(parent).OfType<DependencyObject>())
        {
            if (child is T elem) yield return elem;
            foreach (var item in Descendants<T>(child)) yield return item;
        }
    }

    private static async Task TestHostBoundary(string output,Dictionary<string,bool> checks)
    {
        var calls=new List<string>();
        var model=new ShaderComponent
        {
            Source=StudioExample.Hlsl, Width=192,Height=128,Parameters = new()
            { ["speed"]=1.2f, ["amplitude"]=.18f, ["glow"]=1, ["frequency"]=3, ["roughness"]=.3f }
        };
        var pending=new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
        bool cover=false;
        byte[] receivedPng=[];
        Task<JsonElement> FakeHost(string operation,object? payload)
        {
            calls.Add(operation);
            if (!pending.Task.IsCompleted && operation=="shaderGet") return pending.Task;
            var data=JsonSerializer.SerializeToElement(payload);
            if (operation is "shaderUpdate" or "shaderCreate")
            {
                model=data.GetProperty("component").Deserialize<ShaderComponent>()!;
                model.Validate();
            }
            if (operation=="shaderShapeSlider")
            {
                model.Bindings=[
                    new ShaderBinding {ShapeId=31,Kind="ShapePadX",Parameter=data.GetProperty("parameter").GetString()!,
                        Minimum=data.GetProperty("minimum").GetSingle(),Maximum=data.GetProperty("maximum").GetSingle(),
                        StylePreset=data.GetProperty("stylePreset").GetInt32()},
                    new ShaderBinding {ShapeId=31,Kind="ShapePadY",Parameter=data.GetProperty("parameterY").GetString()!,
                        Minimum=data.GetProperty("minimumY").GetSingle(),Maximum=data.GetProperty("maximumY").GetSingle()}
                ];
                model.Validate();
            }
            if (operation=="shaderBindSlider" && data.GetProperty("remove").GetBoolean()) model.Bindings.Clear();
            if (operation=="shaderFrame")
            {
                var bytes=receivedPng=Convert.FromBase64String(data.GetProperty("png").GetString()!);
                using var stream=new MemoryStream(bytes);
                var coverImage=BitmapDecoder.Create(stream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad).Frames[0];
                cover=coverImage.PixelWidth==model.Width && coverImage.PixelHeight==model.Height;
            }
            return Task.FromResult(JsonSerializer.SerializeToElement(new { Key="test", Component=model }));
        }
        var w=new ShaderComponentWindow(int.MaxValue,"test",FakeHost)
        {
            WindowStartupLocation=WindowStartupLocation.Manual,
            Left=-20000, Top=-20000, ShowActivated=false,ShowInTaskbar=false,
            DraftTestDirectory=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(output))!,"StudioTestDrafts",Guid.NewGuid().ToString("N"))
        };
        try
        {
            w.Show();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            await w.CompileAndApply();
            checks["waitForHostBeforeEditing"]=!w.targetReady && !w.workspace.IsEnabled && !w.ribbon.IsEnabled && calls.SequenceEqual(["shaderGet"]);
            pending.SetException(new IOException("Test failure"));
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            checks["failedLoadCannotOverwrite"]=!w.targetReady && w.retryLoad.IsVisible && !w.ribbon.IsEnabled;
            await w.Run(w.OpenTarget);
            w.autoPreview.IsChecked=false;
            checks["retryRestoresSavedParameters"]=w.targetReady && w.workspace.IsEnabled && w.ribbon.IsEnabled
                && w.ReadParameters()["speed"]==1.2f && w.dimensions.Text=="192x128";
            await w.CompileDraft();
            await w.SaveDraftCommand();
            checks["saveAndPreviewOnlyReadHost"]=!w.hasCompileError && calls.SequenceEqual(["shaderGet","shaderGet"]);
            calls.Clear();
            w.code.Text="float4 main() : SV_Target { return invalidName; }";
            await w.CompileAndApply();
            checks["badCompileNeverWrites"]=calls.Count==0 && w.hasCompileError && w.issueCommand.IsEnabled;
            w.LoadSource("HLSL",StudioExample.Hlsl);
            await w.CompileDraft();
            await w.Seek(1.75);
            await w.ChooseCover();
            var expected=await w.RenderFrame(w.ReadDraft(),1.75);
            var firstFrame=await w.RenderFrame(w.ReadDraft(),0);
            checks["choosePosterHasNoHostEffects"]=calls.Count==0 && w.draftPaused && w.coverTime==1.75 && !firstFrame.SequenceEqual(expected);
            await w.Seek(3.5);
            await w.CompileAndApply();
            checks["posterIsCapturedAtExactTime"]=receivedPng.SequenceEqual(expected) && model.CoverTimeSeconds==1.75;
            checks["singleHlslWriteWithCover"]=calls.SequenceEqual(["shaderUpdate","shaderFrame"]) && cover && model.Backend=="HLSL";
            calls.Clear();cover=false;
            w.LoadSource("GLSL",StudioExample.Glsl);
            checks["newSourceResetsPoster"]=w.coverTime==0 && !w.resetCover.IsEnabled;
            await w.CompileAndApply();
            checks["singleGlslWriteWithCover"]=calls.SequenceEqual(["shaderUpdate","shaderFrame"]) && cover && model.Backend=="GLSL" &&
                w.coverHost.Children.Count==0;
            calls.Clear();
            w.code.Text=w.code.Text.Replace("uniform float frequency;","").Replace("// @param frequency 1 12 5","");
            w.RefreshParameterPanel();
            await w.Run(w.SaveParameters);
            checks["noParameterOnlySchemaChange"]=calls.SequenceEqual(["shaderGet"]);
            calls.Clear();
            w.code.Text=StudioExample.Glsl+"\n// @param extraValue 0 1 0.1";
            w.RefreshParameterPanel();
            void OpenBindings(string name)
            {
                var row=w.parameterRows.Children.OfType<StackPanel>().Single(panel=>
                    panel.Children.OfType<DockPanel>().Last().Children.OfType<TextBox>().Any(t=>
                        System.Windows.Automation.AutomationProperties.GetName(t)==name));
                var link=row.Children.OfType<DockPanel>().First().Children.OfType<Button>().ElementAt(1);
                link.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }
            var actions=Descendants<Button>(w.bindingPanel).ToArray();
            var inputs=Descendants<ComboBox>(w.bindingPanel).ToArray();
            OpenBindings("extraValue");
            checks["newParameterMustBeApplied"]=w.propertiesTabs.SelectedIndex==1 && w.selectedParameter=="extraValue"
                && !actions.Any(b=>b.IsEnabled) && calls.Count==0;
            OpenBindings("amplitude");
            checks["bindingShortcutWithoutWrites"]=w.selectedParameter=="amplitude" && actions[0].IsEnabled &&
                actions[1].IsEnabled && !actions[2].IsEnabled && calls.Count==0;
            inputs[0].SelectedIndex=3;
            inputs[3].SelectedIndex=3;
            var preview=w.bindingPanel.Children.OfType<ControlPreview>().Single();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            var xRange=Descendants<TextBox>(w.bindingPanel).First();
            checks["readableRange"]=Descendants<TextBox>(w.bindingPanel).ElementAt(1).Text=="0.4";
            xRange.Text="-2";
            inputs[2].SelectedItem="amplitude";
            checks["duplicateAxisDisabled"]=!actions[1].IsEnabled && !preview.IsEnabled;
            inputs[2].SelectedItem="frequency";
            checks["keepXRangeWhenChoosingY"]=actions[1].IsEnabled && xRange.Text=="-2";
            xRange.Text="invalid";
            checks["controlInvalidRange"]=!preview.IsEnabled && !actions[0].IsEnabled && !actions[1].IsEnabled;
            xRange.Text="-2";
            preview.PointAt(new Point(0,0));
            var tried=w.ReadParameters();
            checks["controlXYDraft"]=tried["amplitude"]==-2 && tried["frequency"]==12 &&
                preview.Position==new Point(0,1) && calls.Count==0;
            preview.Step(System.Windows.Input.Key.Right,true);
            checks["controlKeys"]=Math.Abs(w.ReadParameters()["amplitude"]+1.76f)<.0001 && calls.Count==0;
            preview.PointAt(new Point(preview.ActualWidth/2+36,45));
            w.UpdateLayout();
            var frame = await w.SnapshotPreview();
            App.RenderWindow(w,Path.ChangeExtension(output,"binding.png"),frame);
            actions[1].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            checks["bindExplicitlyOnce"]=calls.SequenceEqual(["shaderGet","shaderShapeSlider"]) && actions[2].IsEnabled &&
                model.Bindings.Count==2 && model.Bindings[0].Minimum==-2 && model.Bindings[1].Parameter=="frequency";
            OpenBindings("frequency");
            checks["reopenPairFromYAxis"]=w.selectedParameter=="amplitude" && w.selectedParameterY=="frequency"
                && inputs[0].SelectedIndex==3 && inputs[3].SelectedIndex==3;
            actions[2].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            checks["unbindReturnsToReadyState"]=calls.SequenceEqual(["shaderGet","shaderShapeSlider","shaderBindSlider"])
                && !actions[2].IsEnabled && model.Bindings.Count==0;
        }
        finally { w.Close(); }
    }

    internal static async Task<Dictionary<string,bool>> TestEditorAsync(string output)
    {
        var result = new Dictionary<string,bool>();
        var w = TestWindow(output,true);
        try
        {
            w.Show();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            var editor=w.code;
            w.autoPreview.IsChecked=false;
            var frame=await w.SnapshotPreview();
            App.RenderWindow(w,Path.ChangeExtension(output,"local.png"),frame);
            result["localOnly"]=w.hostCommands.Count==0 && w.key==null && w.localOnly;
            result["starterCompiles"]=w.activeParameters.Length==4 && !w.hasCompileError && frame.Image.PixelWidth==800;
            result["hlslHighlighting"]=editor.SyntaxHighlighting.Name=="HLSL" &&
                editor.TextArea.GetService(typeof(IHighlighter)) is IHighlighter syntax && syntax.HighlightLine(7).Sections.Count>=3;
            result["backendSpecificHints"]=editor.Candidates(editor.Text.Length,"le").Any(m=>m.Name=="lerp")
                && !editor.Candidates(editor.Text.Length,"mi").Any(m=>m.Name=="mix");
            result["commentIgnored"]=editor.Candidates(7,"").Count==0;
            editor.SetBindings(["madeUpParam"],["madeUpTexture"]);
            result["documentHints"]=editor.Candidates(editor.Text.Length,"made").Count(m=>m.Name.StartsWith("madeUp"))==2;
            result["braceFolding"]=ShaderLanguage.Foldings("a {\n// }\nb {\n/* } */ }\n}").Count()==2;
            w.Width=w.MinWidth; w.Height=w.MinHeight;
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            result["compactCodeAndPreview"]=w.compact && !w.propertyPane.IsVisible && w.source.IsVisible &&
                w.previewSurface.ActualWidth>400 && w.previewSurface.ActualHeight>64;
            w.ToggleProperties(); w.UpdateLayout();
            result["compactPropertySwitch"]=w.propertyPane.IsVisible && !w.source.IsVisible && w.previewSurface.IsVisible && !w.railDivider.IsVisible;
            App.RenderWindow(w,Path.ChangeExtension(output,"compact.png"),frame);
            w.TogglePreviewSize(); w.UpdateLayout();
            result["compactExpanded"]=w.previewExpanded && !w.source.IsVisible && !w.propertyPane.IsVisible;
            w.TogglePreviewSize(); w.UpdateLayout();
            result["compactRestored"]=w.propertyPane.IsVisible && !w.source.IsVisible;
            w.LocateParameter("speed"); w.UpdateLayout();
            result["compactLocateParameter"]=w.source.IsVisible && editor.SelectedText=="speed";
            w.ToggleProperties(); w.OpenSearch(SearchMode.Replace); w.UpdateLayout();
            result["compactSearch"]=w.source.IsVisible && w.searchBar.IsVisible && editor.ActualHeight>34;
            w.CloseSearch();
            editor.Select(editor.Text.IndexOf("0.44",StringComparison.Ordinal),4);
            w.BeginSlider(); w.sliderName.Text="compactCenter"; w.ApplySlider();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            var viewport=(ScrollViewer)((TabItem)w.propertiesTabs.Items[0]).Content;
            var newRow=w.parameterRows.Children.OfType<StackPanel>().Single(row=>Equals(row.Tag,"compactCenter"));
            var rowPosition=newRow.TranslatePoint(new Point(),viewport);
            result["revealNewSlider"]=w.propertyPane.IsVisible && viewport.VerticalOffset>0 &&
                rowPosition.Y>=-1 && rowPosition.Y+newRow.ActualHeight<=viewport.ActualHeight+1;
            App.RenderWindow(w,Path.ChangeExtension(output,"new-slider.png"),frame);
            await w.ApplyHistory(false); w.RefreshParameterPanel();
            result["compactUndoReturnsToCode"]=w.source.IsVisible && !w.ReadParameters().ContainsKey("compactCenter");
            result["undoClearsCreationNotice"]=!w.status.Text.Contains("compactCenter");
            editor.Select(0,0);
            w.Width=1220; w.Height=808;
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            result["restoreWideLayout"]=!w.compact && w.propertyPane.IsVisible && w.source.IsVisible && w.railDivider.IsVisible
                && Math.Abs(w.railColumn.ActualWidth-302)<2 && w.draftPreview.Position==1.25;
            w.propertiesTabs.SelectedIndex=1;
            var bindingTarget=Descendants<ComboBox>(w.bindingPanel).Skip(1).First();
            bindingTarget.SelectedIndex=2;
            editor.Document.Insert(editor.Text.Length,"\n// no parameter changes");
            w.RefreshParameterPanel();
            result["bindingSelectionRetained"]=w.propertiesTabs.SelectedIndex==1 && bindingTarget.SelectedIndex==2 && Descendants<ComboBox>(w.bindingPanel).Contains(bindingTarget);
            var sample=w.bindingPanel.Children.OfType<ControlPreview>().Single();
            var selectors=Descendants<ComboBox>(w.bindingPanel).ToList();
            selectors[0].SelectedIndex=1;
            selectors[2].SelectedItem="amplitude";
            w.UpdateLayout();
            sample.PointAt(new Point(0,0));
            result["diskPreviewBounds"]=Math.Abs((sample.Position-new Point(.5,.5)).Length-.5)<.0001 &&
                w.ReadParameters()["frequency"]>1 && w.ReadParameters()["amplitude"]<.4;
            selectors[0].SelectedIndex=2;
            sample.Step(System.Windows.Input.Key.Space,false);
            float toggled=w.ReadParameters()["frequency"];
            sample.Step(System.Windows.Input.Key.Space,false);
            result["checkboxPreviewToggle"]=toggled==12 && w.ReadParameters()["frequency"]==1;
            selectors[0].SelectedIndex=0;
            sample.PointAt(new Point(500,0));
            result["sliderPreviewBounds"]=w.ReadParameters()["frequency"]==12 &&
                Descendants<Button>(w.bindingPanel).All(b=>!b.IsVisible);
            selectors[0].SelectedIndex=1;
            selectors[3].SelectedIndex=3;
            w.UpdateLayout();
            sample.PointAt(new Point(sample.ActualWidth/2+8,50));
            w.ToggleProperties();
            result["hideProperties"]=w.railColumn.Width.Value==0;
            w.ToggleProperties();
            result["restoreProperties"]=w.railColumn.Width.Value>0;
            var height=w.split.RowDefinitions[0].Height;
            double previewHeight=w.previewSurface.ActualHeight;
            w.TogglePreviewSize();
            w.UpdateLayout();
            result["expandPreview"]=w.previewExpanded && w.previewSurface.ActualHeight>previewHeight && w.draftPreview.Position==1.25;
            w.TogglePreviewSize();
            w.UpdateLayout();
            result["restorePreview"]=!w.previewExpanded && w.split.RowDefinitions[0].Height==height && Math.Abs(w.previewSurface.ActualHeight-previewHeight)<2;
            foreach (int tab in new[]{1,2,3})
            {
                w.propertiesTabs.SelectedIndex=tab;
                w.UpdateLayout();
                App.RenderWindow(w,Path.ChangeExtension(output,"tab"+tab+".png"),frame);
            }
            w.propertiesTabs.SelectedIndex=0;

            editor.Select(editor.Text.IndexOf("0.16",StringComparison.Ordinal),4);
            result["skipNumberInComment"]=!w.TryLiteral(out _);
            w.SetSource("HLSL",StudioExample.Hlsl);
            editor.Select(editor.Text.IndexOf("0.44",StringComparison.Ordinal),1);
            result["skipPartialNumber"]=!w.TryLiteral(out _);
            editor.Select(editor.Text.IndexOf("0.44",StringComparison.Ordinal),4);
            w.BeginSlider();
            w.sliderName.Text="waveCenter";
            w.UpdateLayout();
            result["sliderShowsSelectedValue"]=w.status.Text.Contains("0.44");
            App.RenderWindow(w,Path.ChangeExtension(output,"slider.png"),frame);
            w.sliderName.Text="speed";
            w.ApplySlider();
            result["rejectNameCollision"]=w.sliderForm.Visibility==Visibility.Visible && editor.Text==StudioExample.Hlsl;
            w.sliderName.Text="waveCenter";w.sliderHigh.Text="0.2";w.ApplySlider();
            result["rejectInvalidRange"]=w.sliderForm.Visibility==Visibility.Visible && editor.Text==StudioExample.Hlsl;
            w.sliderHigh.Text="1";
            w.ApplySlider();
            await w.CompileDraft();
            result["hlslExtract"]=!w.hasCompileError && w.ReadParameters().TryGetValue("waveCenter",out var center) && center==0.44f
                && editor.Text.Contains("float y = waveCenter +") && editor.SelectedText=="waveCenter";
            editor.Undo();
            string undonePath=w.DraftPath;
            await w.SaveDraftCommand();
            result["immediateSaveAfterUndo"]=!ReadSession(undonePath).Parameters.Contains("waveCenter") && w.redoCommand.IsEnabled;
            result["hlslExtractUndo"]=editor.Text==StudioExample.Hlsl && !w.ReadParameters().ContainsKey("waveCenter");
            editor.Redo();w.RefreshParameterPanel();
            result["hlslExtractRedo"]=w.ReadParameters().ContainsKey("waveCenter");
            editor.Undo();w.RefreshParameterPanel();
            editor.Text="float4 main() : SV_Target { float speed=1;return speed; }\n// // @param inactive 0 1 1\n/* // @param disabled 0 1 1 */";
            await w.CompileDraft();
            result["replaceSourceDropsOldFloats"]=!w.hasCompileError && w.activeParameters.Length==0;
            w.parameters.Text="{\"handWritten\":1.5}";
            editor.Text="// @param fill 0 2 1\nfloat4 main() : SV_Target { return handWritten*fill; }";
            await w.CompileDraft();
            result["preserveJsonOnlyParameter"]=!w.hasCompileError && w.activeParameters.SequenceEqual(["handWritten","fill"]);
            w.parameters.Text="{\"handWritten\":1.1,\"fill\":0.3}";
            w.RefreshParameterPanel();
            var panel=w.parameterRows.Children.OfType<StackPanel>().Last();
            var heading=panel.Children.OfType<DockPanel>().First();
            var row=panel.Children.OfType<DockPanel>().Last();
            var activeSlider=row.Children.OfType<Slider>().Single();
            var activeBox=row.Children.OfType<TextBox>().Single();
            result["manualValuesReachSlider"]=Math.Abs(activeSlider.Value-0.3)<1e-5;
            activeSlider.Value=.6;
            result["sliderUpdatesJsonOnce"]=activeBox.Text=="0.6" && w.ReadParameters()["fill"]==.6f;
            bool midway=false;
            for (int i=1;i<=30;i++)
            {
                activeSlider.Value = i/20.0;
                await Task.Delay(6);
                if (i<30 && w.draftPreview.LiveParameter("fill") is float fv && fv!=1.0f) midway=true;
            }
            await Task.Delay(100);
            result["liveDragCoalescesToLast"]=midway && w.draftPreview.LiveParameter("fill")==1.5f && !w.parameterTimer.IsEnabled;
            var reset=heading.Children.OfType<Button>().First();
            bool active=reset.IsEnabled;
            reset.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            result["restoreDefault"]=active && !reset.IsEnabled && w.ReadParameters()["fill"]==1f;
            editor.Document.Insert(0,"// moved\n");
            heading.Children.OfType<Button>().Last().RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            result["jumpAfterLineShift"]=editor.SelectedText=="fill" && editor.TextArea.Caret.Line==2;
            editor.Text="// @param fill 0 invalid 1\nfloat4 main() : SV_Target { return fill; }";
            await w.CompileDraft();
            result["badDeclarationStillSaved"]=w.hasCompileError && ReadSession(w.DraftPath).Source==editor.Text;
            editor.Text="// @param   \n"+StudioExample.Hlsl;
            string incomplete=w.DraftPath;
            await w.SaveDraftCommand();
            result["incompleteCommentInHistory"]=RecentDrafts(w.DraftDirectory).Any(d=>d.Path==incomplete && d.Details.Contains("speed"));
            await w.RestoreSession(incomplete);
            result["unfinishedSourceIsEditable"]=editor.Text=="// @param   \n"+StudioExample.Hlsl &&
                !w.activeParameters.Any() && w.parameterRows.Children.Count==0;
            editor.Text=StudioExample.Hlsl;
            w.RefreshParameterPanel();
            result["parametersRestoredAfterRepair"]=w.activeParameters.Length==5 && !w.activeParameters.Contains("fill")
                && w.ReadParameters().GetValueOrDefault("handWritten")==1.1f && w.activeParameters.Contains("amplitude");
            w.baselineDraft=w.CaptureDraft();
            editor.Document.Insert(0,"// fleeting change\n");
            w.SaveLocalDraft();
            editor.Undo();
            w.SaveLocalDraft();
            result["undoReplacesAutosave"]=ReadSession(w.DraftPath).Source==StudioExample.Hlsl;
            w.LoadSource("HLSL",StudioExample.Hlsl);
            editor.Text="float3 added = leSuffix(a, b, t);";
            int first=editor.Text.IndexOf("leSuffix",StringComparison.Ordinal);
            var candidate=new ShaderCodeEditor.Suggestion("lerp",L.T("内置函数"));
            var completionRange=new ICSharpCode.AvalonEdit.Document.TextSegment { StartOffset=first,Length=2 };
            candidate.Complete(editor.TextArea,completionRange,EventArgs.Empty);
            result["insertSuggestion"]=editor.Text=="float3 added = lerp(a, b, t);";
            editor.Undo();
            result["undoSuggestion"]=editor.Text.Contains("leSuffix");
            editor.Text="a\r\nb\r\nc";
            editor.Select(0,6);
            EditingCommands.TabForward.Execute(null,editor.TextArea);
            result["indentSelectionPreservesCrLf"]=editor.Text=="    a\r\n    b\r\nc";
            editor.Text="    a\n\tb";
            editor.Select(0,editor.Text.Length);
            EditingCommands.TabBackward.Execute(null,editor.TextArea);
            result["unindentSpacesAndTab"]=editor.Text=="a\nb";
            const string lines="  float x;\r\n\tfloat y;\r\n// tail";
            editor.Text=lines;editor.Select(0,lines.IndexOf("//",StringComparison.Ordinal));
            editor.ToggleComment();
            result["commentPreservesIndentAndEnd"]=editor.Text=="  // float x;\r\n\t// float y;\r\n// tail";
            editor.ToggleComment();
            result["uncomment"]=editor.Text==lines;
            const string input="a Gain GAIN\r\ngain value";
            editor.Text=input;
            w.OpenSearch(SearchMode.Replace); w.query.Text="gain"; w.replacement.Text="amount";
            w.UpdateLayout();
            App.RenderWindow(w,Path.ChangeExtension(output,"replace.png"),frame);
            w.caseSensitive.IsChecked=true;
            result["caseSensitive"]=w.CountMatches()==1;
            w.caseSensitive.IsChecked=false;
            w.FindNext(false);
            result["findNext"]=editor.SelectedText=="Gain";
            w.FindNext(true);
            result["previousWrap"]=editor.SelectedText=="gain";
            w.ReplaceAll();
            result["replaceAll"]=editor.Text=="a amount amount\r\namount value";
            editor.Undo();
            result["singleUndo"]=editor.Text==input;
            editor.Select(0,0);
            w.FindNext(false);w.ReplaceOne();
            result["replaceOne"]=editor.Text=="a amount GAIN\r\ngain value" && editor.SelectedText=="GAIN";
            w.OpenSearch(SearchMode.GoTo);w.query.Text="2";w.FindNext(false);
            result["goToLine"]=editor.TextArea.Caret.Line==2 && w.searchBar.Visibility==Visibility.Collapsed;
            editor.Zoom(5);editor.Zoom(0);
            result["zoomReset"]=editor.FontSize==14;

            w.LoadSource("HLSL","\uFEFF// @param speed 0 2 1\nfloat4 main() : SV_Target {\n    return missingValue;\n}");
            await w.CompileDraft();
            result["invalidHlslMapsToActualLine"]=w.hasCompileError && editor.Issues.Count>0 && editor.Issues[0].Line==3;
            w.NextIssue();
            w.UpdateLayout();
            App.RenderWindow(w,Path.ChangeExtension(output,"error.png"),frame);
            result["errorNavigation"]=editor.TextArea.Caret.Line==3;
            result["noBom"]=!editor.Text.StartsWith('\uFEFF');
            w.SetCompileError("src(2,3-5): error X4455: invalid\r\nERROR: 0:3: problem\nsrc(98765432100,3): error X: ignored");
            w.NextIssue();w.NextIssue();
            result["cycleMultipleErrors"]=editor.Issues.Count==2 && editor.TextArea.Caret.Line==3;
            w.NextIssue(true);
            result["cycleBackward"]=editor.TextArea.Caret.Line==2 && editor.TextArea.Caret.Column==3;
            w.LoadSource("HLSL",StudioExample.Hlsl);
            result["editingClearsStaleErrors"]=editor.Issues.Count==0 && !w.hasCompileError;
            await w.ChooseCover();
            result["posterCannotUseStalePreview"]=!w.coverCommand.IsEnabled && w.coverTime==0;
            await w.CompileDraft();
            await w.Seek(2);
            w.frameRate.Text="25";
            await w.StepFrame(1);
            result["fpsForward"]=Math.Abs(w.draftPreview.Position-2.04)<1e-6 && w.draftPaused;
            await w.ChooseCover();
            result["coverFreezesAtFrame"]=Math.Abs(w.ReadDraft().CoverTimeSeconds-2.04)<1e-6 && w.resetCover.IsEnabled;
            await w.StepFrame(-1);
            await w.CompileDraft();
            result["recompilePreservesPausedTime"]=w.draftPreview.Position==2 && !w.hasCompileError && w.draftPaused;
            await w.Seek(0);await w.StepFrame(-1);
            result["noNegativeTime"]=w.draftPreview.Position==0;
            string checkpoint=w.DraftPath;
            await w.SaveDraftCommand();
            var saved=ReadSession(checkpoint);
            result["localDraftNoHost"]=saved?.Source==StudioExample.Hlsl && saved.Fps=="25" && w.key==null;
            editor.Document.Insert(editor.Text.Length,"\n// temporary change");
            w.SaveLocalDraft();
            result["manualSnapshotPreserved"]=w.DraftPath!=checkpoint && ReadSession(checkpoint).Source==StudioExample.Hlsl;
            result["recentDraftMetadata"]=RecentDrafts(w.DraftDirectory).Any(d=>d.Path==checkpoint && d.Title.Contains("HLSL") && d.Details.Contains("amplitude"));
            w.SetCoverTime(0);
            await w.RestoreSession(checkpoint);
            result["restorePoster"]=Math.Abs(w.coverTime-2.04)<1e-6;
            result["restoreDraft"]=editor.Text==StudioExample.Hlsl && w.frameRate.Text=="25" && w.key==null;
            w.LoadSource("GLSL",StudioExample.Glsl);
            editor.Text="\uFEFF"+StudioExample.Glsl;
            await w.CompileDraft();
            result["pastedGlslBom"]=!w.hasCompileError && w.ReadDraft().Source==StudioExample.Glsl && ReadSession(w.DraftPath).Source==StudioExample.Glsl;
            editor.Text=StudioExample.Glsl;
            await w.CompileDraft();
            await w.Seek(1.25);
            var exported=await w.RenderFrame(w.ReadDraft(),1.25);
            result["glslExportPng"]=exported.Length>128 && exported[0]==137 && exported[1]==80;
            result["glslStarter"]=!w.hasCompileError && editor.SyntaxHighlighting.Name=="GLSL"
                && editor.Candidates(editor.Text.Length,"mi").Any(m=>m.Name=="mix");
            editor.Select(editor.Text.IndexOf("0.44",StringComparison.Ordinal),4);
            w.BeginSlider();
            w.sliderName.Text="layerCenter";
            w.ApplySlider();
            await w.CompileDraft();
            result["glslExtract"]=!w.hasCompileError && editor.Text.StartsWith("#version 300 es") &&
                editor.Text.Contains("uniform highp float layerCenter;") && w.activeParameters.Contains("layerCenter");
            editor.Undo();w.RefreshParameterPanel();
            result["glslExtractUndo"]=editor.Text==StudioExample.Glsl && !w.ReadParameters().ContainsKey("layerCenter");
            await Task.WhenAll(Enumerable.Range(1,50).Select(n=>w.Seek(n/10.0)));
            result["lastScrubWins"]=w.draftPreview.Position==5 && !w.seeking && !w.positionTimer.IsEnabled;
            editor.Text="#version 300 es\nprecision highp float;\nvoid main() { badToken; }";
            await Task.Delay(800);
            result["manualModeDoesNotAutoCompile"]=!w.hasCompileError;
            await w.CompileDraft();
            result["glslDiagnostics"]=w.hasCompileError && editor.Issues.Any(i=>i.Line==3);
            result["glslUniformCleanup"]=w.activeParameters.Length==0;
            editor.Text=StudioExample.Glsl;
            w.autoPreview.IsChecked=true;
            var timeout=System.Diagnostics.Stopwatch.StartNew();
            while ((w.draftDebounce.IsEnabled||w.draftCompiling) && timeout.Elapsed.TotalSeconds<12) await Task.Delay(50);
            result["automaticCompileRecovered"]=!w.hasCompileError && w.draftState.Text==L.T("预览已更新") && w.draftPreview.Position==5;
            w.frameRate.Text="30";
            await Task.Delay(1050);
            result["settingsAutosaved"]=ReadSession(w.DraftPath).Fps=="30";
            result["secondsInput"]=TrySeconds("1.250 s",out var seconds) && seconds==1.25 &&
                TrySeconds(" 0 ",out seconds) && seconds==0 && !TrySeconds("-1",out _) && !TrySeconds("NaN",out _) &&
                !TrySeconds("1e90",out _) && !TrySeconds("",out _);
            w.dimensions.Text="960 × 540";
            w.SwapDimensions();
            result["portraitOutput"]=w.ReadDraft().Width==540 && w.ReadDraft().Height==960;
            w.dimensions.Text="320x240";
            foreach (var backend in new[]{"HLSL","GLSL"})
            {
                int i=0;
                foreach (var t in StudioExample.All())
                {
                    w.LoadSource(backend,t.Source(backend));
                    await w.CompileDraft();
                    result[backend+"Starter"+i]=!w.hasCompileError && w.ReadDraft().Parameters.Count>0 &&
                        Thumbnail(i).Width>60 && (i!=1 || (w.activeParameters.Contains("centerX") && w.activeParameters.Contains("centerY")));
                    i++;
                }
            }
            var shortcuts=w.BuildShortcutWindow();
            shortcuts.WindowStartupLocation=WindowStartupLocation.Manual;
            shortcuts.Left=-20000; shortcuts.Top=-20000; shortcuts.ShowActivated=false;
            shortcuts.Show();
            await w.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
            result["shortcuts"]=Descendants<TextBlock>(shortcuts).Any(o=>o.Text=="Ctrl+Shift+P");
            App.RenderWindow(shortcuts,Path.ChangeExtension(output,"shortcuts.png"));
            shortcuts.Close();
            result["noPptWrites"]=w.key==null && w.component.Source==StudioExample.Hlsl;
        }
        finally { w.Close(); }
        result["closedStopsTimers"]=w.closed && !w.draftDebounce.IsEnabled && !w.saveTimer.IsEnabled && !w.positionTimer.IsEnabled && !w.parameterTimer.IsEnabled;
        await TestHostBoundary(output,result);
        return result;
    }
}
