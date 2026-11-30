using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using TricksterMap.Data;

namespace TricksterMap
{
    internal sealed partial class CollisionCanvas
    {
        internal ViewportMapObjectOverlay ObjectOverlay { get; set; }
        internal bool EditingMapObjects => ObjectOverlay != null && ObjectOverlay.Tool != MapObjectTool.Collision;
        internal event EventHandler ObjectPositionsChanged;
        internal event Action<object> ObjectEditRequested;
        internal event Action<MapObjectTool, Point> ObjectCreateRequested;
        internal event Action<MapObjectTool> ObjectToolRequested;
        internal event Action MonsterSpawnPlacementRequested;
        private ContextMenuStrip objectMenu;
        private bool rightClickPending;

        internal void ShowMapObjectStatus()
        {
            if (EditingMapObjects) PositionChanged?.Invoke(ObjectOverlay.SelectionText);
        }

        internal void ChangeObjectHistory(bool reverse)
        {
            Finish();
            if (ObjectOverlay?.ChangeHistory(reverse) == true)
            {
                ShowMapObjectStatus();
                ObjectPositionsChanged?.Invoke(this, EventArgs.Empty);
                Invalidate();
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyData == Keys.Delete && !panning && ObjectOverlay?.Dragging == false &&
                RemoveMapObject(ObjectOverlay.SelectedForRemoval))
            {
                e.SuppressKeyPress = true;
                return;
            }
            base.OnKeyDown(e);
        }

        internal void RecordMapObjectAddition(object item)
        {
            if (ObjectOverlay.RecordAddition(item)) PublishObjectChange(item);
        }

        internal void AddMonsterSpawnPoints(PointObject[] points)
        {
            ObjectOverlay.AddSpawnPoints(points);
            PublishObjectChange(points[0]);
            PositionChanged?.Invoke($"已新增 {points.Length} 個怪物生成點。可按 Ctrl+Z 整批復原。");
        }

        private bool RemoveMapObject(object item)
        {
            if (!ObjectOverlay.Remove(item)) return false;
            Finish();
            PublishObjectChange(item);
            return true;
        }

        private void PublishObjectChange(object item)
        {
            ObjectToolRequested?.Invoke(item is PointObject ? MapObjectTool.Point : MapObjectTool.Range);
            ShowMapObjectStatus();
            ObjectPositionsChanged?.Invoke(this, EventArgs.Empty);
            Invalidate();
        }

        private void Release(object sender, MouseEventArgs e)
        {
            bool changed = e.Button == MouseButtons.Left && ObjectOverlay?.Commit(e.Location) == true;
            bool menu = e.Button == MouseButtons.Right && rightClickPending && WithinRightClickThreshold(e.Location);
            Finish();
            if (menu) ShowMapObjectMenu(e.Location);
            if (changed)
            {
                ObjectPositionsChanged?.Invoke(this, EventArgs.Empty);
                ShowMapObjectStatus();
            }
        }

        private bool WithinRightClickThreshold(Point point)
            => Math.Abs(point.X - (double)panStart.X) < Math.Max(3, SystemInformation.DragSize.Width / 2.0) &&
                Math.Abs(point.Y - (double)panStart.Y) < Math.Max(3, SystemInformation.DragSize.Height / 2.0);

        private void ShowMapObjectMenu(Point pointer)
        {
            if (objectMenu == null) objectMenu = new ContextMenuStrip();
            foreach (var previous in objectMenu.Items.Cast<ToolStripItem>().ToArray()) previous.Dispose();
            objectMenu.Items.Clear();
            AddObjectMenuGroup("點位", ObjectOverlay.PointsAt(pointer).Reverse().Cast<object>().ToArray());
            AddObjectMenuGroup("範圍", ObjectOverlay.RangesAt(pointer).Reverse().Cast<object>().ToArray());
            var world = ObjectOverlay.WorldPositionAt(pointer);
            if (world.HasValue)
            {
                if (objectMenu.Items.Count > 0) objectMenu.Items.Add(new ToolStripSeparator());
                objectMenu.Items.Add(MenuItem("新增點位…", () => ObjectCreateRequested?.Invoke(MapObjectTool.Point, world.Value)));
                objectMenu.Items.Add(MenuItem("新增範圍…", () => ObjectCreateRequested?.Invoke(MapObjectTool.Range, world.Value)));
                var spawns = MenuItem("隨機分放怪物生成點…", () => MonsterSpawnPlacementRequested?.Invoke());
                spawns.Enabled = ValidGridStep;
                objectMenu.Items.Add(spawns);
            }
            if (!verifying && objectMenu.Items.Count > 0) objectMenu.Show(this, pointer);
        }

        private void AddObjectMenuGroup(string name, object[] targets)
        {
            if (targets.Length == 0) return;
            if (targets.Length == 1)
            {
                var target = targets[0];
                string caption = ObjectOverlay.MenuCaption(target);
                objectMenu.Items.Add(MenuItem("編輯 " + caption + "…", () => ObjectEditRequested?.Invoke(target)));
                objectMenu.Items.Add(MenuItem("移除 " + caption, () => RemoveMapObject(target)));
                return;
            }
            var group = new ToolStripMenuItem($"{name}（{targets.Length} 筆重疊）");
            foreach (var item in targets)
            {
                var target = new ToolStripMenuItem(ObjectOverlay.MenuCaption(item));
                target.DropDownItems.Add(MenuItem("編輯…", () => ObjectEditRequested?.Invoke(item)));
                target.DropDownItems.Add(MenuItem("移除", () => RemoveMapObject(item)));
                group.DropDownItems.Add(target);
            }
            objectMenu.Items.Add(group);
        }

        private ToolStripMenuItem MenuItem(string title, Action action)
        {
            var item = new ToolStripMenuItem(title);
            item.Click += (s, e) => { objectMenu.Close(); action(); };
            return item;
        }
    }
}
