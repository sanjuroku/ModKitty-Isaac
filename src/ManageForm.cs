// The window for adding and removing mods, opened from the list, and the question before removing one.
using System;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace ModKitty
{
    public sealed class ManageForm : Form
    {
        public static ManageForm Instance;
        public readonly DataGridView Grid;
        public readonly Button RemoveButton;

        public static void Open()
        {
            if (Ui.IsOpen(Instance)) { Instance.Activate(); return; }
            Mod selected = ModListForm.Instance.Selected;
            Instance = new ManageForm();
            Instance.UpdateRows(selected == null ? null : selected.Id);
            Instance.Show(ModListForm.Instance);
        }

        ManageForm()
        {
            Ui.Begin(this, Strings.T("ManageMods"));
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = MaximizeBox = MinimizeBox = false;
            ClientSize = new Size(480, 420);
            MinimumSize = new Size(400, 300);
            KeyPreview = true;
            var layout = Ui.Add(this, new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(12, 10, 12, 8) });
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Grid = ModListForm.NewGrid(layout, "Game", 52, "Name", 28, "Version", 20);
            Grid.KeyDown += (sender, e) => { if (e.KeyCode == Keys.Delete) { e.Handled = true; Log.Try("Removing a mod", AskToRemove); } };
            Ui.Note(layout, Strings.T("DropHint"));

            FlowLayoutPanel bar = Ui.Row(layout);
            Ui.Button(bar, Strings.T("Import") + "...", Package.Select);
            RemoveButton = Ui.Button(bar, Strings.T("Remove") + "...", AskToRemove);
            Ui.Button(bar, Strings.T("OpenFolder"), () => Process.Start(App.ModsDir));

            KeyDown += (sender, e) => { if (e.KeyCode == Keys.Escape) Close(); };
            Package.EnableDrop(this);
            Ui.Complete(this);
        }

        public Mod Selected { get { return Grid.SelectedRows.Count > 0 ? Mods.Find((string)Grid.SelectedRows[0].Tag) : null; } }

        // Selects the given mod, or keeps the selection.
        public void UpdateRows(string select = null)
        {
            string selected = !string.IsNullOrEmpty(select) ? select : Grid.SelectedRows.Count > 0 ? (string)Grid.SelectedRows[0].Tag : null;
            Grid.Rows.Clear();
            foreach (Mod mod in Mods.All.Values.OrderBy(mod => mod.Game, StringComparer.CurrentCultureIgnoreCase).ThenBy(mod => mod.Name, StringComparer.CurrentCultureIgnoreCase))
            {
                DataGridViewRow row = Grid.Rows[Grid.Rows.Add(mod.Game, mod.Name, mod.Version)];
                row.Tag = mod.Id;
                if (mod.Id.Equals(selected, StringComparison.OrdinalIgnoreCase)) Grid.CurrentCell = row.Cells[0];
            }
            RemoveButton.Enabled = Grid.Rows.Count > 0;
        }

        void AskToRemove()
        {
            Mod mod = Selected;
            if (mod == null) return;
            using (var form = new RemoveForm(mod)) if (form.ShowDialog(this) == DialogResult.OK) Package.Remove(mod, form.WithData.Checked);
        }
    }

    public sealed class RemoveForm : Form
    {
        public readonly CheckBox WithData;

        public RemoveForm(Mod mod)
        {
            FlowLayoutPanel stack = Ui.BeginDialog(this, Strings.T("RemoveTitle"));
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            Ui.Label(stack, Strings.T("RemoveAsk", mod.Title), 420, true);
            Ui.Note(stack, string.Join("\n", new[] { Strings.T("RemoveNote"), mod.Leftover }.Where(text => text != "")), 420);
            WithData = Ui.CheckBox(stack, Strings.T("RemoveData"), false);
            FlowLayoutPanel buttons = Ui.Row(stack);
            buttons.Anchor = AnchorStyles.Right;
            Ui.Button(buttons, Strings.T("Remove")).DialogResult = DialogResult.OK;
            Button cancel = Ui.Button(buttons, Strings.T("Cancel"));
            cancel.DialogResult = DialogResult.Cancel;
            CancelButton = cancel;
            ActiveControl = cancel;
            Ui.Complete(this);
        }
    }
}
