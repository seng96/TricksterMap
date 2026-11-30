using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using TricksterMap.Data;

namespace TricksterMap
{
    public sealed class MapCollisionEditorForm : Form
    {
        public ConfigLayerEditService Edits { get; }
        private readonly CollisionCanvas canvas;
        private readonly ToolStripButton undo = new ToolStripButton("復原"), redo = new ToolStripButton("重做");
        private readonly ToolStripLabel state = new ToolStripLabel(), zoomValue = new ToolStripLabel();
        private readonly ToolStripStatusLabel position = new ToolStripStatusLabel();
        private readonly ToolStripStatusLabel sceneStatus = new ToolStripStatusLabel();
        private readonly ToolStripComboBox mode = Combo(84, "簡易預覽", "精細預覽");
        private readonly ToolStripButton overlay = new ToolStripButton("碰撞疊圖") { CheckOnClick = true };
        private readonly NumericUpDown brushSize = new NumericUpDown { Minimum = 1, Maximum = 128, Value = 1, Width = 52 };
        private bool verificationMode;
        private readonly MapDataInfo mapObjects;
        private string savedObjectState;
        private string sceneMessage = "精細場景尚未載入";
        protected override bool ShowWithoutActivation => verificationMode;
        public event EventHandler Edited;
        internal event EventHandler MapObjectsEdited;
        internal event Action<object> MapObjectEditRequested;
        internal event Action<MapObjectTool, Point> MapObjectCreateRequested;
        internal CollisionCanvas Canvas => canvas;
        public bool DetailedPreview
        {
            get => mode.SelectedIndex == 1;
            set => mode.SelectedIndex = value && canvas.ValidGridStep ? 1 : 0;
        }
        public int BrushDiameter
        {
            get => (int)brushSize.Value;
            set => brushSize.Value = Math.Max(1, Math.Min(128, value));
        }

        public MapCollisionEditorForm(ConfigLayer layer) : this(layer, null) { }

        internal MapCollisionEditorForm(ConfigLayer layer, MapDataInfo mapObjects)
        {
            Text = "TricksterMap 地圖編輯器";
            Edits = new ConfigLayerEditService(layer); canvas = new CollisionCanvas(Edits);
            this.mapObjects = mapObjects;
            if (mapObjects != null)
            {
                canvas.ObjectOverlay = new ViewportMapObjectOverlay(mapObjects, canvas.View);
                savedObjectState = MapEditFingerprint.Compute(mapObjects);
            }
            var first = BuildBrushToolbar(); var second = BuildViewToolbar();
            var status = new StatusStrip();
            position.Text = "滾輪縮放；中鍵／右鍵或空白鍵＋左鍵拖曳平移";
            position.Spring = true; position.TextAlign = ContentAlignment.MiddleLeft;
            sceneStatus.IsLink = true; sceneStatus.Click += (s, e) =>
                MessageBox.Show(this, sceneStatus.ToolTipText, "場景預覽狀態", MessageBoxButtons.OK, MessageBoxIcon.Information);
            status.Items.Add(position); status.Items.Add(sceneStatus);
            Controls.Add(canvas); Controls.Add(status); Controls.Add(second); Controls.Add(first);
            if (mapObjects != null) Controls.Add(BuildMapObjectToolbar());
            first.Dock = DockStyle.Top; second.Dock = DockStyle.Top;
            canvas.PositionChanged += value => position.Text = value;
            canvas.Changed += (s, e) => RefreshState();
            canvas.CollisionStrokeStarted += () =>
            {
                if (canvas.Detailed && canvas.SceneRenderer != null) overlay.Checked = true;
            };
            canvas.ObjectPositionsChanged += (s, e) => { RefreshState(); MapObjectsEdited?.Invoke(this, EventArgs.Empty); };
            canvas.ObjectEditRequested += item => MapObjectEditRequested?.Invoke(item);
            canvas.ObjectCreateRequested += (tool, location) => MapObjectCreateRequested?.Invoke(tool, location);
            canvas.MonsterSpawnPlacementRequested += PlaceMonsterSpawnPoints;
            canvas.ViewChanged += (s, e) => zoomValue.Text = (canvas.View.Zoom * 100).ToString("0.#") + "%";
            KeyPreview = true; KeyDown += HandleKeys;
            KeyUp += (s, e) => { if (e.KeyCode == Keys.Space) { canvas.SpacePanning = false; canvas.EndInteraction(); e.Handled = true; } };
            Deactivate += (s, e) => { canvas.SpacePanning = false; canvas.EndInteraction(); };
            mode.SelectedIndex = layer.BppX > 0 && layer.BppY > 0 ? 1 : 0;
            mode.Enabled = canvas.ValidGridStep;
            RefreshState(); RefreshSceneStatus();
        }

        private void PlaceMonsterSpawnPoints()
        {
            canvas.EndInteraction();
            var placement = new MonsterSpawnPointPlacement(mapObjects, Edits.Layer);
            if (placement.AvailableCells == 0)
            {
                MessageBox.Show(this, "目前沒有未放置點位的可行走格。", "隨機分放怪物生成點",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (placement.MaximumCount == 0)
            {
                MessageBox.Show(this, $"目前地圖已達 {MonsterSpawnPointPlacement.MonsterPointLimit:N0} 個怪物生成點的讀取上限。",
                    "隨機分放怪物生成點", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            using (var dialog = new MonsterSpawnCountDialog(placement.AvailableCells, placement.MaximumCount))
                if (dialog.ShowDialog(this) == DialogResult.OK)
                    canvas.AddMonsterSpawnPoints(placement.Sample(dialog.Count, new Random()));
        }

        private ToolStrip BuildBrushToolbar()
        {
            var toolbar = new ToolStrip { GripStyle = ToolStripGripStyle.Hidden };
            var brush = Combo(118, "阻擋 Blocked", "可通行 Walkable"); brush.SelectedIndex = 0;
            brush.SelectedIndexChanged += (s, e) => { canvas.EndInteraction(); canvas.BrushValue = brush.SelectedIndex == 0 ? (byte)1 : (byte)0; };
            var shape = Combo(64, "方形", "圓形"); shape.SelectedIndex = 0;
            shape.SelectedIndexChanged += (s, e) => { canvas.EndInteraction(); canvas.CircleBrush = shape.SelectedIndex == 1; canvas.Invalidate(); };
            brushSize.ValueChanged += (s, e) => { canvas.EndInteraction(); canvas.BrushSize = (int)brushSize.Value; canvas.Invalidate(); };
            undo.Click += (s, e) => ChangeHistory(true);
            redo.Click += (s, e) => ChangeHistory(false);
            toolbar.Items.AddRange(new ToolStripItem[] { brush, new ToolStripLabel("筆刷(格)"),
                new ToolStripControlHost(brushSize), shape, new ToolStripSeparator(), undo, redo, state });
            return toolbar;
        }

        private ToolStrip BuildMapObjectToolbar()
        {
            var tools = new ToolStrip { GripStyle = ToolStripGripStyle.Hidden, Dock = DockStyle.Top };
            var edit = Combo(125, "碰撞筆刷", "點位 Point", "範圍 Range");
            var points = new ToolStripButton("顯示點位") { CheckOnClick = true, ForeColor = Color.DarkCyan };
            var ranges = new ToolStripButton("顯示範圍") { CheckOnClick = true, ForeColor = Color.SaddleBrown };
            points.CheckedChanged += (s, e) => SetMapObjectVisibility(points.Checked, ranges.Checked);
            ranges.CheckedChanged += (s, e) => SetMapObjectVisibility(points.Checked, ranges.Checked);
            edit.SelectedIndex = 0;
            canvas.ObjectToolRequested += tool =>
            {
                edit.SelectedIndex = (int)tool;
                if (tool == MapObjectTool.Point) points.Checked = true;
                else ranges.Checked = true;
            };
            edit.SelectedIndexChanged += (s, e) =>
            {
                canvas.EndInteraction();
                canvas.ObjectOverlay.Tool = (MapObjectTool)edit.SelectedIndex;
                if (canvas.ObjectOverlay.Tool == MapObjectTool.Point) points.Checked = true;
                if (canvas.ObjectOverlay.Tool == MapObjectTool.Range) ranges.Checked = true;
                canvas.ShowMapObjectStatus(); RefreshState();
            };
            tools.Items.AddRange(new ToolStripItem[] { new ToolStripLabel("地圖編輯"), edit, points, ranges,
                new ToolStripSeparator(), ViewportMapObjectLegend.Create() });
            return tools;
        }

        private void SetMapObjectVisibility(bool points, bool ranges)
        {
            canvas.EndInteraction();
            canvas.ObjectOverlay.ShowPoints = points;
            canvas.ObjectOverlay.ShowRanges = ranges;
            canvas.ShowMapObjectStatus(); canvas.Invalidate();
        }

        private void ChangeHistory(bool reverse)
        {
            canvas.EndInteraction();
            if (canvas.EditingMapObjects) canvas.ChangeObjectHistory(reverse);
            else if (reverse) Edits.Undo();
            else Edits.Redo();
            RefreshState();
        }

        private ToolStrip BuildViewToolbar()
        {
            var toolbar = new ToolStrip { GripStyle = ToolStripGripStyle.Hidden };
            mode.SelectedIndexChanged += (s, e) => { canvas.Detailed = mode.SelectedIndex == 1; RefreshSceneStatus(); };
            overlay.CheckedChanged += (s, e) => { canvas.ShowCollision = overlay.Checked; canvas.Invalidate(); };
            var opacity = new NumericUpDown { Minimum = 0, Maximum = 100, Value = 35, Increment = 5, Width = 48 };
            opacity.ValueChanged += (s, e) => { canvas.OverlayOpacity = (float)opacity.Value / 100; canvas.Invalidate(); };
            var grid = new ToolStripButton("格線") { CheckOnClick = true };
            grid.CheckedChanged += (s, e) => { canvas.ShowGrid = grid.Checked; canvas.Invalidate(); };
            var fit = new ToolStripButton("符合視窗"); fit.Click += (s, e) => canvas.FitMap();
            var reset = new ToolStripButton("1:1"); reset.Click += (s, e) => canvas.ResetView();
            toolbar.Items.AddRange(new ToolStripItem[] { mode, overlay, new ToolStripControlHost(opacity),
                new ToolStripLabel("%"), grid, new ToolStripSeparator(), fit, reset, zoomValue });
            return toolbar;
        }

        private static ToolStripComboBox Combo(int width, params object[] items)
        {
            var combo = new ToolStripComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = width, AutoSize = false };
            combo.Items.AddRange(items); return combo;
        }

        public void SetSceneRenderer(IMapSceneRenderer renderer)
        {
            canvas.EndInteraction(); canvas.SceneRenderer = renderer;
            if (renderer != null) sceneMessage = "場景預覽已載入";
            RefreshSceneStatus(); canvas.Invalidate();
        }

        public void SetSceneStatus(string message)
        {
            sceneMessage = string.IsNullOrWhiteSpace(message) ? "場景狀態未提供" : message;
            RefreshSceneStatus();
        }

        private void RefreshSceneStatus()
        {
            string[] warnings = canvas.SceneRenderer?.Warnings?.Distinct().ToArray() ?? new string[0];
            string status = !canvas.ValidGridStep ? "步長無效：僅簡易預覽，精細疊圖停用" : sceneMessage;
            if (warnings.Length != 0) status += "；" + warnings.Length + "項預覽限制";
            sceneStatus.Text = status.Length > 32 ? status.Substring(0, 32) + "…" : status;
            sceneStatus.ToolTipText = status + (warnings.Length == 0 ? "" : "\r\n" + string.Join("\r\n", warnings));
            overlay.Enabled = mode.SelectedIndex == 1;
        }

        private void HandleKeys(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space)
            {
                if (!canvas.SpacePanning) { canvas.EndInteraction(); canvas.SpacePanning = true; }
                e.Handled = true; e.SuppressKeyPress = true; return;
            }
            if (e.KeyCode == Keys.Escape) { canvas.EndInteraction(); canvas.ShowMapObjectStatus(); e.SuppressKeyPress = true; return; }
            if (!e.Control) return;
            if (e.KeyCode == Keys.Z) ChangeHistory(true);
            else if (e.KeyCode == Keys.Y) ChangeHistory(false);
            else if (e.KeyCode == Keys.D0) canvas.FitMap();
            else return;
            e.Handled = true; e.SuppressKeyPress = true; RefreshState();
        }

        public void MarkSaved()
        {
            canvas.EndInteraction(); Edits.MarkSaved();
            if (mapObjects != null) savedObjectState = MapEditFingerprint.Compute(mapObjects);
            RefreshState();
        }

        internal void RecordMapObjectDialogEdit(object original, object updated)
        {
            if (canvas.ObjectOverlay.RecordMetadataEdit(original, updated)) MapObjectsEdited?.Invoke(this, EventArgs.Empty);
            canvas.ShowMapObjectStatus(); RefreshState();
        }
        internal void VerifyBrushStroke() { canvas.VerifyBrushStroke(); }
        internal void VerifyViewportInteraction() { canvas.VerifyWheelAndPan(); }
        internal void PrepareVerificationView()
        {
            verificationMode = true; StartPosition = FormStartPosition.Manual;
            Location = new Point(-30000, -30000); ShowInTaskbar = false; Opacity = 0; Show();
            canvas.FitMap();
        }
        private void RefreshState()
        {
            undo.Enabled = canvas.EditingMapObjects ? canvas.ObjectOverlay.CanUndo : Edits.CanUndo;
            redo.Enabled = canvas.EditingMapObjects ? canvas.ObjectOverlay.CanRedo : Edits.CanRedo;
            bool mapDirty = mapObjects != null && MapEditFingerprint.Compute(mapObjects) != savedObjectState;
            state.Text = Edits.IsDirty || mapDirty ? "未儲存" : "已儲存";
            canvas.RefreshData(); Edited?.Invoke(this, EventArgs.Empty);
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing) canvas.SceneRenderer = null; // Shared renderer lifecycle belongs to the document owner.
            base.Dispose(disposing);
        }
    }
}
