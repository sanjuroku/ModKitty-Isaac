// Shared building blocks for the windows.
using System;
using System.Drawing;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ModKitty
{
    public static class Ui
    {
        [DllImport("user32")] static extern bool SetProcessDPIAware();
        [DllImport("user32")] static extern bool ShowWindow(IntPtr window, int command);
        public static readonly Color LineColor = Color.FromArgb(205, 205, 205), SelectionColor = Color.FromArgb(217, 234, 249);
        static Icon icon;

        public static void Prepare()
        {
            SetProcessDPIAware();
            Application.EnableVisualStyles();
        }

        public static Icon Icon { get { return icon ?? (icon = new Icon(Assembly.GetExecutingAssembly().GetManifestResourceStream("icon.ico"), SystemInformation.SmallIconSize)); } }
        public static Font Font(float size = 9, FontStyle style = FontStyle.Regular) { return new Font("Microsoft YaHei UI", size, style); }

        public static T Add<T>(Control parent, T control) where T : Control
        {
            if (parent != null) parent.Controls.Add(control);
            return control;
        }

        public static Label Label(Control parent, string text) { return Add(parent, new Label { Text = text, AutoSize = true, UseMnemonic = false, Margin = new Padding(3, 7, 3, 3) }); }
        public static Label Label(Control parent, string text, int width, bool bold)
        {
            Label label = Label(parent, text);
            label.MaximumSize = new Size(width, 0);
            if (bold) label.Font = Font(9, FontStyle.Bold);
            return label;
        }
        public static Label Note(Control parent, string text, int width = 0)
        {
            Label label = Label(parent, text);
            label.ForeColor = Color.DimGray;
            label.MaximumSize = new Size(width, 0);
            return label;
        }

        public static CheckBox CheckBox(Control parent, string text, bool value)
        {
            return Add(parent, new CheckBox { Text = text, Checked = value, AutoSize = true, UseMnemonic = false, Margin = new Padding(6, 6, 3, 3) });
        }

        public static Button Button(Control parent, string text, Action click = null)
        {
            Button button = Add(parent, new Button { Text = text, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(8, 2, 8, 2), UseMnemonic = false });
            if (click != null) button.Click += (sender, e) => Log.Try("Button '" + text + "'", click);
            return button;
        }

        static FlowLayoutPanel Stack(Control parent, FlowDirection direction)
        {
            return Add(parent, new FlowLayoutPanel { FlowDirection = direction, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Margin = Padding.Empty });
        }
        public static FlowLayoutPanel Row(Control parent) { return Stack(parent, FlowDirection.LeftToRight); }
        public static FlowLayoutPanel Column(Control parent) { return Stack(parent, FlowDirection.TopDown); }

        // A bold title with a line, and a stack for the controls below it
        public static FlowLayoutPanel Group(Control parent, string text, int width)
        {
            var header = Add(parent, new TableLayoutPanel { ColumnCount = 2, Size = new Size(width, 28), Margin = new Padding(0, 6, 0, 0) });
            header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            Label title = Label(header, text);
            title.Font = Font(9, FontStyle.Bold);
            title.Anchor = AnchorStyles.Left;
            title.Margin = new Padding(3);
            Line(header);
            return Column(parent);
        }
        public static Label Line(Control parent) { return Add(parent, new Label { AutoSize = false, Height = 1, BackColor = LineColor, Anchor = AnchorStyles.Left | AnchorStyles.Right }); }

        public static void Begin(Form form, string text)
        {
            form.SuspendLayout();
            form.Text = text;
            form.Icon = Icon;
            form.Font = Font();
        }

        // A small window that takes its size from its contents
        public static FlowLayoutPanel BeginDialog(Form form, string text)
        {
            Begin(form, text);
            form.FormBorderStyle = FormBorderStyle.FixedDialog;
            form.MaximizeBox = form.MinimizeBox = false;
            form.AutoSize = true;
            form.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            FlowLayoutPanel stack = Column(form);
            stack.Padding = new Padding(12, 10, 12, 10);
            return stack;
        }

        // Call after all controls are added: scales the layout to the screen DPI.
        public static void Complete(Form form)
        {
            form.AutoScaleDimensions = new SizeF(96, 96);
            form.AutoScaleMode = AutoScaleMode.Dpi;
            form.ResumeLayout(false);
            form.PerformLayout();
        }

        public static bool IsOpen(Form form) { return form != null && !form.IsDisposed; }

        // The window that messages belong to
        public static Form Owner { get { return IsOpen(ManageForm.Instance) ? (Form)ManageForm.Instance : IsOpen(ModListForm.Instance) ? ModListForm.Instance : null; } }

        // Replaced in the tests
        public static Action<string> Message = text => MessageBox.Show(Owner, text, App.Name, MessageBoxButtons.OK, MessageBoxIcon.None);

        // The tool can be started hidden, and Windows hides its first window too.
        // A dummy window takes that, so the first real one is visible.
        public static void ResetHiddenStart() { using (var form = new Form()) ShowWindow(form.Handle, 0); }
    }
}
