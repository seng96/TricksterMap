using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using TricksterMap.Data;

namespace TricksterMap
{
    internal sealed partial class CollisionCanvas
    {
        internal void VerifyPointAndRangeGestures()
        {
            var previousOverlay = ObjectOverlay;
            var fixture = new MapDataInfo { MapSizeX = 255, MapSizeY = 255 };
            var point = new PointObject { Type = 0x7e, Id = 35, MapId = 153, Options = 90, X = 80, Y = 80 };
            var range = new RangeObject { Type = 0, Id = 9, Destination = 153, Options = 92, X1 = 90, Y1 = 110, X2 = 160, Y2 = 170 };
            fixture.PointObjects.Add(point); fixture.RangeObjects.Add(range);
            fixture.PointObjects.Add(new PointObject { Type = 0x04, Id = 21, X = 35, Y = 100 });
            fixture.PointObjects.Add(new PointObject { Type = 0x03, Id = 177, X = 230, Y = 145 });
            fixture.PointObjects.Add(new PointObject { Type = 0x01, MapId = 153, X = 120, Y = 140 });
            ObjectOverlay = new ViewportMapObjectOverlay(fixture, View) { Tool = MapObjectTool.Point };
            double zoom = View.Zoom, ox = View.OriginX, oy = View.OriginY;
            verifying = true;
            try
            {
                View.ZoomAt(0, 0, 1.5);
                View.Pan(20 - View.OriginX, 20 - View.OriginY);
                VerifyHoverDetails();
                VerifyRightClickActions(fixture);
                var start = new Point(140, 140); var moved = new Point(170, 158);
                TestGesture(start, moved, false);
                MapEditorVerification.Require(point.X == 80 && point.Y == 80, "A hidden point was moved.");
                ObjectOverlay.ShowPoints = true;
                TestGesture(start, moved, true);
                MapEditorVerification.Require(point.X == 80 && point.Y == 80, "Cancelling a point drag changed the model.");
                TestGesture(start, moved, false);
                MapEditorVerification.Require(point.X == 100 && point.Y == 92 && point.Type == 0x7e &&
                    point.Id == 35 && point.MapId == 153 && point.Options == 90, "Point drag changed metadata or projected wrong coordinates.");
                ObjectOverlay.ChangeHistory(true);
                MapEditorVerification.Require(point.X == 80 && point.Y == 80, "Point drag did not undo.");
                ObjectOverlay.ChangeHistory(false);
                MapEditorVerification.Require(point.X == 100 && point.Y == 92, "Point drag did not redo.");

                ObjectOverlay.Tool = MapObjectTool.Range;
                start = new Point(200, 230); moved = new Point(230, 248);
                TestGesture(start, moved, false);
                MapEditorVerification.Require(range.X1 == 90 && range.Y1 == 110, "A hidden range was moved.");
                ObjectOverlay.ShowRanges = true;
                TestGesture(start, moved, false);
                MapEditorVerification.Require(range.X1 == 110 && range.Y1 == 122 && range.X2 == 180 && range.Y2 == 182,
                    "Range translation did not preserve dimensions.");
                TestGesture(new Point(290,293), new Point(308,317), false);
                MapEditorVerification.Require(range.X1 == 110 && range.Y1 == 122 && range.X2 == 192 && range.Y2 == 198 &&
                    range.Id == 9 && range.Destination == 153 && range.Options == 92, "Range resize changed the wrong endpoint or its metadata.");
                ObjectOverlay.ChangeHistory(true);
                MapEditorVerification.Require(range.X2 == 180 && range.Y2 == 182, "Range resize did not undo.");
                VerifyDeleteKey(fixture, range);
                VerifyMonsterSpawnPlacement(fixture);
            }
            finally
            {
                ObjectOverlay = previousOverlay; Finish(); verifying = false;
                View.ZoomAt(0, 0, zoom); View.Pan(ox - View.OriginX, oy - View.OriginY); Invalidate();
            }
        }

        private void VerifyRightClickActions(MapDataInfo fixture)
        {
            ObjectOverlay.ShowPoints = ObjectOverlay.ShowRanges = true;
            var pointer = new Point(200, 230);
            var range = fixture.RangeObjects[0];
            var bounds = ObjectOverlay.Bounds(ViewportMapObjectPositions.Read(range));
            MapEditorVerification.Require(bounds == RectangleF.FromLTRB(155,185,260,275) &&
                bounds.Contains(pointer), "Range preview did not cover its actual projected bounds.");
            Start(this, new MouseEventArgs(MouseButtons.Right, 1, pointer.X, pointer.Y, 0));
            Release(this, new MouseEventArgs(MouseButtons.Right, 1, pointer.X, pointer.Y, 0));
            MapEditorVerification.Require(objectMenu.Items[0].Text.StartsWith("編輯 點位") &&
                objectMenu.Items[1].Text.StartsWith("移除 點位") && objectMenu.Items[2].Text.StartsWith("編輯 範圍") &&
                objectMenu.Items[3].Text.StartsWith("移除 範圍"), "Overlapping objects did not get independent actions.");
            object picked = null;
            Action<object> capture = item => picked = item;
            ObjectEditRequested += capture;
            try { objectMenu.Items[2].PerformClick(); }
            finally { ObjectEditRequested -= capture; }
            MapEditorVerification.Require(picked == range, "Right-click action targeted the wrong map record.");
            var after = new RangeObject { Type = 0x06, Id = 12, Destination = range.Destination,
                Options = range.Options, X1 = 92, Y1 = 105, X2 = 160, Y2 = 170 };
            new RangeObjectService().Update(fixture, 0, after);
            MapEditorVerification.Require(ObjectOverlay.RecordMetadataEdit(range, after) &&
                ObjectOverlay.ChangeHistory(true) && fixture.RangeObjects[0] == range &&
                ObjectOverlay.ChangeHistory(false) && fixture.RangeObjects[0] == after &&
                ObjectOverlay.ChangeHistory(true) && fixture.RangeObjects[0] == range,
                "Right-click field edits did not undo or redo as a unit.");
            objectMenu.Items[3].PerformClick();
            MapEditorVerification.Require(fixture.RangeObjects.Count == 0 && ObjectOverlay.ChangeHistory(true) &&
                fixture.RangeObjects.Single() == range, "Context removal did not restore the original range.");
            VerifyContextCreation(fixture);
            ObjectOverlay.ShowPoints = ObjectOverlay.ShowRanges = false;
        }

        private void VerifyContextCreation(MapDataInfo fixture)
        {
            ShowMapObjectMenu(new Point(80, 80));
            var original = fixture.PointObjects.ToArray();
            var point = new PointObject { Type = 4, Id = 99 };
            Action<MapObjectTool, Point> create = (tool, location) =>
            {
                MapEditorVerification.Require(tool == MapObjectTool.Point && location == new Point(40, 40),
                    "Context creation did not use the zoomed map coordinates.");
                point.X = location.X; point.Y = location.Y;
                new PointObjectService().Add(fixture, point);
                RecordMapObjectAddition(point);
            };
            ObjectCreateRequested += create;
            try { objectMenu.Items.Cast<ToolStripItem>().Single(item => item.Text == "新增點位…").PerformClick(); }
            finally { ObjectCreateRequested -= create; }
            MapEditorVerification.Require(fixture.PointObjects.Last() == point && ObjectOverlay.ChangeHistory(true) &&
                fixture.PointObjects.SequenceEqual(original) && ObjectOverlay.ChangeHistory(false) &&
                fixture.PointObjects.Last() == point && ObjectOverlay.ChangeHistory(true),
                "Context creation did not undo and redo.");

            var range = new RangeObject { Type = 0, Id = 99 };
            Action<MapObjectTool, Point> createRange = (tool, location) =>
            {
                MapEditorVerification.Require(tool == MapObjectTool.Range && location == new Point(40, 40),
                    "Range creation targeted the wrong tool or map position.");
                new RangeObjectService().Add(fixture, range);
                RecordMapObjectAddition(range);
            };
            ObjectCreateRequested += createRange;
            try { objectMenu.Items.Cast<ToolStripItem>().Single(item => item.Text == "新增範圍…").PerformClick(); }
            finally { ObjectCreateRequested -= createRange; }
            MapEditorVerification.Require(fixture.RangeObjects.Last() == range && ObjectOverlay.ChangeHistory(true) &&
                !fixture.RangeObjects.Contains(range) && ObjectOverlay.ChangeHistory(false) &&
                fixture.RangeObjects.Last() == range && ObjectOverlay.ChangeHistory(true),
                "Range creation did not undo and redo.");

            ShowMapObjectMenu(new Point(0, 0));
            MapEditorVerification.Require(objectMenu.Items.Count == 0, "Context creation appeared outside the map.");
        }

        private void VerifyDeleteKey(MapDataInfo fixture, RangeObject range)
        {
            ObjectOverlay.ShowRanges = false;
            OnKeyDown(new KeyEventArgs(Keys.Delete));
            MapEditorVerification.Require(fixture.RangeObjects.Contains(range), "Delete removed a hidden range.");
            ObjectOverlay.ShowRanges = true;
            var key = new KeyEventArgs(Keys.Delete);
            OnKeyDown(key);
            MapEditorVerification.Require(key.SuppressKeyPress && !fixture.RangeObjects.Contains(range) &&
                ObjectOverlay.ChangeHistory(true) && fixture.RangeObjects.Single() == range &&
                range.Options == 92 && ObjectOverlay.ChangeHistory(false) && fixture.RangeObjects.Count == 0,
                "Delete did not remove, undo, and redo the selected range.");

            ObjectOverlay.Tool = MapObjectTool.Point;
            var point = fixture.PointObjects[0];
            ObjectOverlay.Begin(new Point(170, 158));
            ObjectOverlay.Cancel();
            OnKeyDown(new KeyEventArgs(Keys.Delete));
            MapEditorVerification.Require(!fixture.PointObjects.Contains(point) && ObjectOverlay.ChangeHistory(true) &&
                fixture.PointObjects[0] == point, "Delete did not restore the point at its original index.");
        }

        private void VerifyMonsterSpawnPlacement(MapDataInfo fixture)
        {
            var layer = new ConfigLayer { Type = 1, X = 4, Y = 1, BppX = 16, BppY = 16, Data = new byte[] { 0, 1, 0, 0 } };
            fixture.ConfigLayers.Add(layer);
            var original = fixture.PointObjects.ToArray();
            ShowMapObjectMenu(new Point(80, 80));
            var item = objectMenu.Items.Cast<ToolStripItem>().Single(entry => entry.Text == "隨機分放怪物生成點…");
            PointObject[] added = null;
            Action generate = () =>
            {
                added = new MonsterSpawnPointPlacement(fixture, layer).Sample(2, new Random(17));
                AddMonsterSpawnPoints(added);
            };
            MonsterSpawnPlacementRequested += generate;
            try { item.PerformClick(); }
            finally { MonsterSpawnPlacementRequested -= generate; }
            MapEditorVerification.Require(added != null && fixture.PointObjects.SequenceEqual(original.Concat(added)) &&
                ObjectOverlay.ChangeHistory(true) && fixture.PointObjects.SequenceEqual(original) &&
                ObjectOverlay.ChangeHistory(false) && fixture.PointObjects.SequenceEqual(original.Concat(added)),
                "Random monster spawning did not run from the context menu or undo and redo as one batch.");
        }

        private void VerifyHoverDetails()
        {
            MapEditorVerification.Require(ViewportObjectMarkerStyle.ForPoint(0x04).Color !=
                ViewportObjectMarkerStyle.ForPoint(0x03).Color, "NPC and monster spawn colors match.");
            ObjectOverlay.ShowPoints = true;
            ObjectOverlay.ShowRanges = true;
            ObjectOverlay.Tool = MapObjectTool.Collision;
            MovePointer(this, new MouseEventArgs(MouseButtons.None, 0, 73, 170, 0));
            var info = ObjectOverlay.HoverDetails;
            MapEditorVerification.Require(info.Any(line => line.Contains("ID 21") && line.Contains("0x04")) &&
                info.Any(line => line.Contains("X 35") && line.Contains("Y 100")), "NPC hover fields were missing.");
            MovePointer(this, new MouseEventArgs(MouseButtons.None, 0, 365, 238, 0));
            MapEditorVerification.Require(ObjectOverlay.HoverDetails.Any(line => line.Contains("177") && line.Contains("0x03")),
                "Monster spawn tooltip was not independently identified.");
            MovePointer(this, new MouseEventArgs(MouseButtons.None, 0, 200, 230, 0));
            MapEditorVerification.Require(ObjectOverlay.HoverDetails.Any(line => line.Contains("0x01")),
                "The point badge did not take precedence over an overlapping range.");
            ObjectOverlay.Tool = MapObjectTool.Range;
            MovePointer(this, new MouseEventArgs(MouseButtons.None, 0, 200, 230, 0));
            info = ObjectOverlay.HoverDetails;
            MapEditorVerification.Require(info.Any(line => line.Contains("X1 90") && line.Contains("Y1 110")) &&
                info.Any(line => line.Contains("X2 160") && line.Contains("Y2 170")) &&
                info.Any(line => line.Contains("153") && line.Contains("0x0000005C")), "Range hover fields were missing.");
            ObjectOverlay.ShowRanges = false;
            MapEditorVerification.Require(ObjectOverlay.HoverDetails.Length == 0, "A hidden range produced hover text.");
            ObjectOverlay.ShowPoints = false;
            ObjectOverlay.Tool = MapObjectTool.Point;
            ObjectOverlay.ClearHover();
        }

        private void TestGesture(Point start, Point end, bool cancel)
        {
            Start(this, new MouseEventArgs(MouseButtons.Left, 1, start.X, start.Y, 0));
            MovePointer(this, new MouseEventArgs(MouseButtons.Left, 0, end.X, end.Y, 0));
            if (cancel) Finish();
            else Release(this, new MouseEventArgs(MouseButtons.Left, 1, end.X, end.Y, 0));
        }
    }
}
