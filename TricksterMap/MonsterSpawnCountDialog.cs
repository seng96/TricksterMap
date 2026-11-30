using System.Drawing;
using System.Windows.Forms;

namespace TricksterMap
{
    internal sealed class MonsterSpawnCountDialog : Form
    {
        public int Count { get; private set; }

        public MonsterSpawnCountDialog(int available, int maximum)
        {
            Text = "隨機分放怪物生成點";
            ClientSize = new Size(390, 145);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            ShowInTaskbar = false;

            Controls.Add(new Label { Text = $"全圖有 {available:N0} 個可用格，本次最多可放置 {maximum:N0} 點。", AutoSize = true,
                Location = new Point(16, 16) });
            Controls.Add(new Label { Text = "生成點數量", AutoSize = true, Location = new Point(16, 58) });
            var count = new TextBox { Text = System.Math.Min(20, maximum).ToString(),
                Bounds = new Rectangle(110, 54, 135, 26), MaxLength = 10 };
            var apply = new Button { Text = "放置", Bounds = new Rectangle(201, 99, 80, 28) };
            apply.Click += (s, e) =>
            {
                if (!int.TryParse(count.Text, out int requested) || requested < 1 || requested > maximum)
                {
                    MessageBox.Show(this, $"請輸入 1 到 {maximum:N0} 之間的整數。", Text,
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                    count.SelectAll();
                    count.Focus();
                    return;
                }
                Count = requested;
                DialogResult = DialogResult.OK;
            };
            var cancel = new Button { Text = "取消", DialogResult = DialogResult.Cancel, Bounds = new Rectangle(290, 99, 80, 28) };
            Controls.AddRange(new Control[] { count, apply, cancel });
            AcceptButton = apply;
            CancelButton = cancel;
            ActiveControl = count;
            count.SelectAll();
            this.SetFonts();
        }
    }
}
