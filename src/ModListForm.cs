// The window with all mods and the options of the selected one.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace ModKitty
{
    public sealed class ModListForm : Form
    {
        const int ListWidth = 700, DetailHeight = 172;   // at a screen scale of 100 %
        public const string OtherGames = "*";            // tag of the row that shows or hides the mods of games that are not installed

        public static ModListForm Instance;
        public readonly DataGridView Grid;
        public readonly Panel Details;
        public bool Expanded { get; private set; }
        readonly Font bold = Ui.Font(9, FontStyle.Bold);
        readonly float scale;
        bool loading = true;
        string order = "";
        HashSet<string> open = new HashSet<string>();
        Size saved;

        // Shows the given mod, or the one of an open game.
        public static void Open(string select = null)
        {
            Mods.UpdateInstalled();
            if (string.IsNullOrEmpty(select)) select = Sorted().Where(mod => Mods.IsOpen(mod.Id)).Select(mod => mod.Id).FirstOrDefault();
            if (Ui.IsOpen(Instance))
            {
                if (Instance.WindowState == FormWindowState.Minimized) Instance.WindowState = FormWindowState.Normal;
                if (select != null) Instance.UpdateRows(select);
                Instance.Activate();
                return;
            }
            Instance = new ModListForm();
            Instance.UpdateRows(select);
            // The height of the rows is only known once the window is shown.
            Instance.Opacity = 0;
            Instance.Show();
            Instance.SetSize();
            Instance.Opacity = 1;
            Instance.Activate();
        }

        // Reads the mods again.
        public static void Reload(string select = null)
        {
            Mods.Load();
            Mods.UpdateRuns();
            if (Ui.IsOpen(Instance)) Instance.UpdateRows(select);
            if (Ui.IsOpen(ManageForm.Instance)) ManageForm.Instance.UpdateRows(select);
        }

        ModListForm()
        {
            Ui.Begin(this, App.Name + " " + App.Version + " - " + Strings.T("ModList"));
            StartPosition = FormStartPosition.Manual;
            ClientSize = new Size(ListWidth + 24, 480);
            MinimumSize = new Size(520, 420);
            var layout = Ui.Add(this, new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Padding = new Padding(12, 10, 12, 8) });
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, DetailHeight));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 13));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            Grid = NewGrid(layout, "Enabled", 9, "Game", 40, "Name", 20, "Status", 31);
            Grid.CellClick += (sender, e) => { if (e.RowIndex >= 0 && (e.ColumnIndex == 0 || IsOther(Grid.Rows[e.RowIndex]))) Switch(Grid.Rows[e.RowIndex]); };
            Grid.KeyDown += (sender, e) => { if (e.KeyCode == Keys.Space && Grid.SelectedRows.Count > 0) { e.Handled = true; Switch(Grid.SelectedRows[0]); } };
            Grid.SelectionChanged += (sender, e) => Log.Try("Showing a mod", UpdateDetails);

            Details = Ui.Add(layout, new Panel { Dock = DockStyle.Fill, AutoScroll = true, Margin = new Padding(0, 4, 0, 0) });
            Details.SizeChanged += (sender, e) => Log.Try("Resizing the window", UpdateDetailWidth);
            Ui.Line(layout);

            FlowLayoutPanel bar = Ui.Row(layout);
            CheckBox autoStart = Ui.CheckBox(bar, Strings.T("AutoStart"), Setup.StartsWithWindows());
            autoStart.Margin = new Padding(3, 6, 8, 3);
            autoStart.CheckedChanged += (sender, e) => Log.Try("Changing the automatic start", () => Setup.SetStartWithWindows(autoStart.Checked));
            CheckBox updates = Ui.CheckBox(bar, Strings.T("AutoUpdate"), App.Settings.CheckUpdates);
            updates.Margin = new Padding(3, 6, 16, 3);
            updates.CheckedChanged += (sender, e) => Log.Try("Changing the update check", () => { App.Settings.CheckUpdates = updates.Checked; App.Settings.Save(); });
            Ui.Button(bar, Strings.T("ManageMods") + "...", ManageForm.Open);
            Ui.Button(bar, Strings.T("Refresh"), () => Reload());
            Ui.Button(bar, Strings.T("OpenLog"), () => Process.Start(App.LogFile));

            Package.EnableDrop(this);
            Ui.Complete(this);
            scale = layout.RowStyles[1].Height / DetailHeight;
            ResizeEnd += (sender, e) => Log.Try("Saving the window size", SaveSize);
            Disposed += (sender, e) => bold.Dispose();
        }

        // Names and shares of the width
        public static DataGridView NewGrid(Control parent, params object[] columns)
        {
            var grid = Ui.Add(parent, new DataGridView
            {
                Dock = DockStyle.Fill, AllowUserToAddRows = false, AllowUserToDeleteRows = false, AllowUserToResizeRows = false, RowHeadersVisible = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect, MultiSelect = false, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells,
                ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize, BackgroundColor = SystemColors.Window, BorderStyle = BorderStyle.FixedSingle,
                CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal, ReadOnly = true, GridColor = Ui.LineColor
            });
            grid.DefaultCellStyle.Padding = new Padding(2, 4, 2, 4);
            grid.DefaultCellStyle.SelectionBackColor = Ui.SelectionColor;
            grid.DefaultCellStyle.SelectionForeColor = SystemColors.ControlText;
            for (int i = 0; i < columns.Length; i += 2)
            {
                string name = (string)columns[i];
                DataGridViewColumn column = name == "Enabled" ? new DataGridViewCheckBoxColumn() : (DataGridViewColumn)new DataGridViewTextBoxColumn();
                column.Name = name;
                column.HeaderText = Strings.T("Column" + name);
                column.FillWeight = (int)columns[i + 1];
                column.SortMode = DataGridViewColumnSortMode.NotSortable;
                grid.Columns.Add(column);
            }
            return grid;
        }

        // Mods of open games come first, those of games that are not installed last. Mods of one game are together.
        public static List<Mod> Sorted()
        {
            return Mods.All.Values.OrderBy(mod => !Mods.IsOpen(mod.Id)).ThenBy(mod => !Mods.IsInstalled(mod.Id))
                .ThenBy(mod => mod.Game, StringComparer.CurrentCultureIgnoreCase).ThenBy(mod => mod.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }
        static string Order() { return string.Join("|", Sorted().Select(mod => mod.Id + " " + Mods.IsInstalled(mod.Id))); }

        static bool IsOther(DataGridViewRow row) { return OtherGames.Equals(row.Tag); }
        static bool IsMissing(DataGridViewRow row) { return !IsOther(row) && !Mods.IsInstalled((string)row.Tag); }
        public Mod Selected { get { return Grid.SelectedRows.Count > 0 ? Mods.Find((string)Grid.SelectedRows[0].Tag) : null; } }

        static string StatusText(Mod mod)
        {
            string status = Mods.StatusOf(mod);
            return Strings.T(status == "StatusWaiting" && !Mods.IsInstalled(mod.Id) ? "StatusNotInstalled" : status);
        }

        public void UpdateStatus()
        {
            foreach (DataGridViewRow row in Grid.Rows)
            {
                Mod mod = Mods.Find((string)row.Tag);
                if (mod == null) continue;
                string text = StatusText(mod);
                if ((string)row.Cells["Status"].Value != text) { row.Cells["Status"].Value = text; SetFont(row, mod); }
            }
            // A game was opened or closed.
            if (order != Order()) UpdateRows(Mods.All.Keys.FirstOrDefault(id => Mods.IsOpen(id) && !open.Contains(id)));
        }

        void SetFont(DataGridViewRow row, Mod mod) { row.DefaultCellStyle.Font = Mods.StatusOf(mod) == "StatusRunning" ? bold : null; }

        // Shows or hides the rows below the one for games that are not installed.
        void SetOther(bool expanded)
        {
            Expanded = expanded;
            int count = 0;
            foreach (DataGridViewRow row in Grid.Rows) if (IsMissing(row)) { row.Visible = expanded; count++; }
            foreach (DataGridViewRow row in Grid.Rows) if (IsOther(row)) row.Cells["Game"].Value = (expanded ? "\u25BE " : "\u25B8 ") + Strings.T("OtherGames", count);
        }

        void Switch(DataGridViewRow row)
        {
            if (IsOther(row)) { SetOther(!Expanded); return; }
            Mod mod = Mods.Find((string)row.Tag);
            if (mod == null || !mod.Valid) return;
            Log.Try("Switching a mod", () => { Mods.SetEnabled(mod, !(bool)row.Cells[0].Value); row.Cells[0].Value = Mods.IsEnabled(mod); UpdateStatus(); });
        }

        // Selects the given mod, or keeps the selection.
        public void UpdateRows(string select = null)
        {
            string selected = !string.IsNullOrEmpty(select) ? select : Grid.SelectedRows.Count > 0 ? (string)Grid.SelectedRows[0].Tag : null;
            order = Order();
            open = new HashSet<string>(Mods.Games.Keys);
            loading = true;
            Grid.Rows.Clear();
            string game = null;
            bool other = false;
            foreach (Mod mod in Sorted())
            {
                if (!Mods.IsInstalled(mod.Id) && !other)
                {
                    other = true;
                    DataGridViewRow head = Grid.Rows[Grid.Rows.Add(false, "", "", "")];
                    head.Tag = OtherGames;
                    head.Cells[0].Style.Padding = new Padding(2000, 0, 0, 0);   // moves the box out of sight; another type of cell here makes the grid hang
                    head.DefaultCellStyle.ForeColor = Color.DimGray;
                }
                DataGridViewRow row = Grid.Rows[Grid.Rows.Add(mod.Valid && Mods.IsEnabled(mod), mod.Game != game ? mod.Game : "", mod.Name, StatusText(mod))];   // the game only once
                game = mod.Game;
                row.Tag = mod.Id;
                SetFont(row, mod);
            }
            if (other) SetOther(Expanded || (Mods.Find(selected) != null && !Mods.IsInstalled(selected)) || !Mods.Installed.ContainsValue(true));
            foreach (DataGridViewRow row in Grid.Rows) if (row.Visible && string.Equals((string)row.Tag, selected, StringComparison.OrdinalIgnoreCase)) Grid.CurrentCell = row.Cells[1];
            loading = false;
            UpdateDetails();
        }

        void AddOption(Control parent, Mod mod, ModOption option)
        {
            object value = Mods.OptionValue(mod, option);
            Action<object> change = chosen => Log.Try("Changing an option", () => { Mods.SetOption(mod, option.Name, chosen); UpdateStatus(); });
            if (option.IsCheck)
            {
                CheckBox check = Ui.CheckBox(parent, option.Text, (bool)value);
                check.CheckedChanged += (sender, e) => change(check.Checked);
                return;
            }
            FlowLayoutPanel row = Ui.Row(parent);
            Ui.Label(row, option.Text).MinimumSize = new Size(90, 0);
            var box = Ui.Add(row, new ComboBox { Width = 200, DropDownStyle = ComboBoxStyle.DropDownList, Margin = new Padding(3, 4, 3, 3) });
            box.Items.AddRange(option.Choices.Select(choice => (object)choice.Text).ToArray());
            box.SelectedIndex = option.Choices.FindIndex(choice => string.Equals(Convert.ToString(choice.Value), Convert.ToString(value), StringComparison.OrdinalIgnoreCase));
            box.SelectedIndexChanged += (sender, e) => change(option.Choices[box.SelectedIndex].Value);
        }

        void UpdateDetails()
        {
            if (loading) return;
            Mod mod = Selected;
            bool other = mod == null && Grid.SelectedRows.Count > 0;
            Details.SuspendLayout();
            foreach (Control old in Details.Controls.Cast<Control>().ToArray()) { Details.Controls.Remove(old); old.Dispose(); }
            FlowLayoutPanel outer = Ui.Column(null);
            FlowLayoutPanel stack = Ui.Group(outer, mod != null ? mod.Title : Strings.T(other ? "OtherGamesTitle" : "ModList"), ListWidth);
            Ui.Label(stack, mod != null ? mod.Description : Strings.T(other ? "OtherGamesNote" : "NoMods"));
            if (mod != null)
            {
                foreach (ModOption option in mod.Options) AddOption(stack, mod, option);
                Ui.Note(stack, string.Join(" · ", new[] { mod.Keys, mod.Version != "" ? Strings.T("Version", mod.Version) : "" }.Where(text => text != "")));
            }
            // Controls added to an open window are not scaled by the form.
            if (scale != 1) outer.Scale(new SizeF(scale, scale));
            Details.Controls.Add(outer);
            UpdateDetailWidth();
            Details.ResumeLayout(true);
        }

        // The title line and the texts follow the width of the window.
        void UpdateDetailWidth()
        {
            if (Details.Controls.Count == 0) return;
            int width = Details.ClientSize.Width - (int)(24 * scale);   // leaves room for a scroll bar
            if (width < 100) return;
            Control.ControlCollection parts = Details.Controls[0].Controls;
            parts[0].Width = width;
            foreach (Label label in parts[1].Controls.OfType<Label>()) label.MaximumSize = new Size(width, 0);
            Details.PerformLayout();   // otherwise the scroll bar of the wider contents stays
        }

        // The size at the screen scale of 100 %: the one the user chose, otherwise large enough for all mods.
        void SetSize()
        {
            Rectangle area = Screen.FromControl(this).WorkingArea;
            float width = Width, height = Height + Grid.ColumnHeadersHeight + Grid.Rows.GetRowsHeight(DataGridViewElementStates.Visible) + 4 - Grid.Height;
            if (App.Settings.Window != null) { width = App.Settings.Window.Value.Width * scale; height = App.Settings.Window.Value.Height * scale; }
            Size = new Size((int)Math.Round(Math.Min(width, area.Width)), (int)Math.Round(Math.Min(height, area.Height)));
            Location = new Point(area.X + (area.Width - Width) / 2, area.Y + (area.Height - Height) / 2);
            saved = Size;
        }

        public void SaveSize()
        {
            if (WindowState != FormWindowState.Normal || Size == saved) return;
            saved = Size;
            App.Settings.Window = new Size((int)Math.Round(Width / scale), (int)Math.Round(Height / scale));
            App.Settings.Save();
        }
    }
}
