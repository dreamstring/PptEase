using System;
using System.Collections.Generic;
using System.Linq;
using System.Security;
using System.Text;
using System.Windows.Forms;
using System.Xml;
using PptEase.Localization;

namespace PptEase.Host
{
    public sealed partial class Connect
    {
        private const int ObjectPageSize = 24;
        private readonly Dictionary<string, MenuBatch> objectBatches = new Dictionary<string, MenuBatch>();
        private sealed class MenuBatch
        {
            internal string Tag;
            internal bool Hidden;
            internal List<string> Keys;
        }

        private static bool IsHidden(dynamic shape) { return (int)shape.Visible == 0; }

        private void SetVisibleKeys(List<string> keys, bool visible) { SetObjectState(keys, true, !visible); }
        private void SetLocked(List<string> keys, bool locked) { SetObjectState(keys, false, locked); }

        private static bool ReadObjectState(ShapeHandle h, bool hidden)
        {
            return hidden ? IsHidden(h.Shape) : ReadLocked(h.Shape);
        }
        private static void WriteObjectState(ShapeHandle h, bool hidden, bool value)
        {
            if (hidden) h.Shape.Visible = value ? 0 : -1;
            else h.Shape.Locked = value ? -1 : 0;
        }

        private void SetObjectState(List<string> keys, bool hidden, bool value)
        {
            if (keys.Count == 0) throw new InvalidOperationException(hidden ? L.T("请先选择对象。") :
                L.T("请先选择对象，或从本页锁定对象列表选择解锁目标。"));
            // Check the complete snapshot first. Never infer a new target from
            // the current selection or apply a partial batch after a slide change.
            var all = GetShapes().ToDictionary(h => h.Key);
            var changes = new List<ShapeHandle>();
            foreach (string key in keys.Distinct())
            {
                ShapeHandle h;
                if (String.IsNullOrEmpty(key) || !all.TryGetValue(key, out h))
                    throw new InvalidOperationException(L.T("目标已过期或文稿/页面已切换，请刷新对象列表。"));
                if (ReadObjectState(h, hidden) != value) changes.Add(h);
            }
            if (changes.Count == 0) return;
            app.StartNewUndoEntry();
            int attempted = 0;
            try
            {
                foreach (var h in changes)
                {
                    attempted++;
                    WriteObjectState(h, hidden, value);
                    if (ReadObjectState(h, hidden) != value)
                        throw new InvalidOperationException(hidden ? L.T("PowerPoint 未能更改对象的显示状态。") :
                            L.T("宿主未应用该对象的锁定状态。"));
                }
            }
            catch
            {
                while (attempted > 0)
                {
                    var h = changes[--attempted];
                    try { if (ReadObjectState(h, hidden) == value) WriteObjectState(h, hidden, !value); }
                    catch (Exception rollback) { Log("restore-object-state " + rollback.Message); }
                }
                throw;
            }
            // Menus refresh on drop. A stale Ribbon reference must never undo
            // a completed PowerPoint operation or re-enter a selection callback.
            Log((hidden ? (value ? "hide" : "show") : (value ? "lock" : "unlock")) + " changed=" + changes.Count);
        }

        public void HideSelection(object control) { RibbonAction(delegate { SetVisibleKeys(SelectedKeys(), false); }); }
        public void ShowHiddenTagged(object control)
        {
            RibbonAction(delegate { dynamic c = control; SetVisibleKeys(new List<string> { (string)c.Tag }, true); });
        }
        public void RestoreObjectList(object control)
        {
            RibbonAction(delegate
            {
                dynamic c = control;
                string tag = (string)c.Tag;
                var batch = objectBatches.Values.SingleOrDefault(b => b.Tag == tag);
                if (batch == null) throw new InvalidOperationException(L.T("目标已过期或文稿/页面已切换，请刷新对象列表。"));
                SetObjectState(batch.Keys, batch.Hidden, false);
            });
        }

        private static string MenuText(string value, int limit)
        {
            // Object names can contain line breaks, XML control characters,
            // emoji and arbitrarily long pasted text.
            var s = new StringBuilder();
            value = value ?? "";
            for (int i = 0; i < value.Length; i++)
            {
                if (s.Length >= limit - 1) { s.Append('…'); break; }
                char ch = value[i];
                if (Char.IsSurrogatePair(value, i)) { s.Append(ch).Append(value[++i]); continue; }
                if (!XmlConvert.IsXmlChar(ch) || Char.IsWhiteSpace(ch))
                {
                    if (s.Length != 0 && s[s.Length - 1] != ' ') s.Append(' ');
                }
                else s.Append(ch);
            }
            return s.ToString().Trim();
        }

        private static Dictionary<string,string> ObjectLabels(List<ShapeHandle> items)
        {
            var names = new Dictionary<string,string>();
            foreach (var h in items)
            {
                string name = MenuText(SafeString(delegate { return (string)h.Shape.Name; }, ""), 42);
                names[h.Key] = name.Length == 0 ? L.T("对象 ") + h.Id : name;
            }
            var repeated = new HashSet<string>(names.Values.GroupBy(n => n, StringComparer.OrdinalIgnoreCase)
                .Where(g => g.Count() > 1).Select(g => g.Key), StringComparer.OrdinalIgnoreCase);
            foreach (var h in items)
            {
                string label = names[h.Key];
                if (repeated.Contains(label)) label += "  #" + h.Id;
                if (h.Depth > 0) label = new String('›', Math.Min(3, h.Depth)) + "  " + label;
                names[h.Key] = label;
            }
            return names;
        }

        private static List<ShapeHandle> ListObjects(List<ShapeHandle> all, bool hidden)
        {
            var result = new List<ShapeHandle>();
            string hiddenParent = null;
            foreach (var h in all)
            {
                // A hidden group is one entry. Revealing it must not also
                // force the visibility of its independently hidden children.
                if (hiddenParent != null && h.Key.StartsWith(hiddenParent, StringComparison.Ordinal)) continue;
                hiddenParent = null;
                try
                {
                    if (!ReadObjectState(h, hidden)) continue;
                    result.Add(h);
                    if (hidden) hiddenParent = h.Key + ":";
                }
                catch { /* Some legacy objects do not expose a lock property. */ }
            }
            return result;
        }

        public string GetLockedMenu(object control) { return ObjectMenu(control, false); }
        public string GetHiddenMenu(object control) { return ObjectMenu(control, true); }

        private string ObjectMenu(object control, bool hidden)
        {
            string prefix = hidden ? "peHidden" : "peLocked";
            try { dynamic c = control; prefix += Convert.ToString(c.Id); } catch { }
            prefix = new string(prefix.Where(ch => Char.IsLetterOrDigit(ch) || ch == '_').Take(80).ToArray());
            objectBatches.Remove(prefix);
            var x = StyleMenu();
            try
            {
                var items = ListObjects(GetShapes(), hidden);
                var names = ObjectLabels(items);
                if (items.Count == 0)
                {
                    string empty = hidden ? L.T("本页没有隐藏对象") : L.T("本页没有锁定对象");
                    x.Append("<button id=\"").Append(prefix).Append("None\" enabled=\"false\" label=\"")
                        .Append(SecurityElement.Escape(empty)).Append("\"/>");
                }
                if (items.Count > 1)
                {
                    // Capture keys, never COM references. A new menu invalidates
                    // its previous token even if the next slide has the same IDs.
                    var batch = new MenuBatch { Tag = Guid.NewGuid().ToString("N"), Hidden = hidden,
                        Keys = items.Select(h => h.Key).ToList() };
                    objectBatches[prefix] = batch;
                    string label = hidden ? L.F("全部显示（{0}）", items.Count) : L.F("全部解锁（{0}）", items.Count);
                    x.Append("<button id=\"").Append(prefix).Append("All\" label=\"").Append(SecurityElement.Escape(label))
                        .Append("\" tag=\"").Append(batch.Tag).Append("\" imageMso=\"").Append(hidden ? "SelectionPane" : "UnlockObject")
                        .Append("\" onAction=\"RestoreObjectList\"/>");
                    x.Append("<menuSeparator id=\"").Append(prefix).Append("Rule\"/>");
                }
                int index = 0;
                var recent = !hidden && DateTime.UtcNow - lastRightClickAt < TimeSpan.FromSeconds(5)
                    ? items.Where(h => contextKeys.Contains(h.Key)).ToList() : new List<ShapeHandle>();
                if (recent.Count > 0 && recent.Count < items.Count)
                {
                    AppendObjectItems(x, prefix, recent, names, hidden, ref index);
                    items = items.Except(recent).ToList();
                    x.Append("<menuSeparator id=\"").Append(prefix).Append("Others\" title=\"本页其他锁定对象\"/>");
                }
                AppendObjectItems(x, prefix, items, names, hidden, ref index);
            }
            catch (Exception ex)
            {
                Log("object-menu " + ex.Message);
                x = StyleMenu();
                x.Append("<button id=\"").Append(prefix).Append("Unavailable\" label=\"当前视图不可用，请打开普通编辑视图\" enabled=\"false\"/>");
            }
            return CompleteRibbonIcons(x.Append("</menu>").ToString());
        }

        private static void AppendObjectItems(StringBuilder x, string prefix, List<ShapeHandle> items,
            Dictionary<string,string> labels, bool hidden, ref int index)
        {
            for (int i = 0; i < items.Count; i += ObjectPageSize)
            {
                int count = Math.Min(items.Count - i, ObjectPageSize);
                if (items.Count > ObjectPageSize)
                    x.Append("<menu id=\"").Append(prefix).Append("Page").Append(index)
                        .Append("\" imageMso=\"SelectionPane\" label=\"").Append(L.F("对象 {0}–{1}", index + 1, index + count)).Append("\">");
                foreach (var h in items.GetRange(i, count))
                {
                    string label = (hidden ? L.T("显示：") : L.T("解锁：")) + labels[h.Key];
                    x.Append("<button id=\"").Append(prefix).Append("Item").Append(index++).Append("\" label=\"")
                        .Append(SecurityElement.Escape(label)).Append("\" tag=\"").Append(SecurityElement.Escape(h.Key))
                        .Append("\" onAction=\"").Append(hidden ? "ShowHiddenTagged" : "UnlockTagged").Append("\"/>");
                }
                if (items.Count > ObjectPageSize) x.Append("</menu>");
            }
        }

        private void AddUnlockChoices(ContextMenuStrip menu, List<ShapeHandle> items, Dictionary<string,string> labels)
        {
            for (int i = 0; i < items.Count; i += ObjectPageSize)
            {
                int count = Math.Min(ObjectPageSize, items.Count - i);
                var entries = menu.Items;
                if (items.Count > ObjectPageSize)
                {
                    var page = new ToolStripMenuItem(L.F("对象 {0}–{1}", i + 1, i + count));
                    menu.Items.Add(page);
                    entries = page.DropDownItems;
                }
                foreach (var h in items.GetRange(i, count))
                {
                    string key = h.Key;
                    var item = new ToolStripMenuItem(L.T("解锁：") + labels[key].Replace("&", "&&")) { Tag = key };
                    item.Click += delegate { RibbonAction(delegate { SetLocked(new List<string> { key }, false); }); };
                    entries.Add(item);
                }
            }
        }
    }
}
