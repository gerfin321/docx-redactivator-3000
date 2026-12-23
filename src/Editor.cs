using System;
using System.Linq;
using System.IO;
using System.Windows.Forms;
using System.Drawing;
using System.Text.RegularExpressions;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Threading;
partial class Editor : Form
{
    PageBox box = new PageBox(); PageLayout layout = new PageLayout(); bool fit;
    Color ink = Color.FromArgb(28, 38, 61), accent = Color.FromArgb(74, 68, 204);
    Label name = new Label(), stats = new Label(), state = new Label();
    Panel paper = new Panel(), desk = new Panel();
    FlowLayoutPanel bar = new FlowLayoutPanel(), head = new FlowLayoutPanel();
    ToolTip tips = new ToolTip();
    string file;
    bool dirty, copy, busy = false, loading;
    int zoom = 100;
    System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 300 };
    Button bold, italic, under;
    ComboBox fonts = new ComboBox(), sizes = new ComboBox();
    Button Btn(FlowLayoutPanel row, string text, int width, string tip, Action action, string family = "Segoe UI", float size = 10, FontStyle style = FontStyle.Regular)
    {
        var b = new Button { Text = text, Width = width, Height = 34, Margin = new Padding(2, 0, 2, 0), FlatStyle = FlatStyle.Flat, BackColor = row == head ? Color.FromArgb(49, 61, 86) : Color.White, ForeColor = row == head ? Color.White : ink, Cursor = Cursors.Hand, Font = new Font(family, size, style), TabStop = false };
        b.FlatAppearance.BorderSize = 0;
        b.Click += (s, e) => { box.Focus(); action(); };
        tips.SetToolTip(b, tip);
        row.Controls.Add(b);
        return b;
    }
    void Split()
    {
        bar.Controls.Add(new Panel { Width = 1, Height = 22, Margin = new Padding(4, 6, 4, 0), BackColor = Color.Gainsboro });
    }
    void Combo(ComboBox c, int width)
    {
        c.Width = width;
        c.FlatStyle = FlatStyle.Flat;
        c.Margin = new Padding(4, 4, 4, 0);
        c.DropDownStyle = ComboBoxStyle.DropDownList;
        bar.Controls.Add(c);
        c.SelectionChangeCommitted += (s, e) => { var v = c.SelectedItem.ToString(); box.Focus(); box.ChangeFont(c == fonts, v); RefreshStyle(); };
    }
    ComboBox theme = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 236, FlatStyle = FlatStyle.Flat, Margin = new Padding(0, 5, 0, 0) };
    PictureBox leftBanner = new PictureBox(), rightBanner = new PictureBox();
    void LayoutPage()
    {
        int width = desk.ClientSize.Width, h = Math.Max(1, desk.ClientSize.Height - 40);
        int desired = Math.Max(825, Math.Min(1600, layout.width / 15 + 140));
        int page = Math.Max(1, Math.Min(desired, theme.SelectedIndex > 0 ? width * 65 / 100 : width - 60));
        int side = (width - page) / 2;
        paper.SetBounds(side, 22, page, h);
        if (fit && layout.width > 0 && paper.Width > 200)
            FitWidth();
        leftBanner.SetBounds(8, 22, Math.Max(1, side - 16), h);
        rightBanner.SetBounds(side + page + 8, 22, Math.Max(1, side - 16), h);
    }
    void Banner(PictureBox view, string key)
    {
        var old = view.Image;
        view.Image = key == null ? null : new Bitmap(typeof(Editor), key);
        if (old != null)
            old.Dispose();
        view.Visible = key != null;
    }
    void ApplyStyle()
    {
        string id = theme.SelectedIndex == 1 ? "RemRam" : theme.SelectedIndex == 2 ? "PorohSlidan" : null;
        desk.SuspendLayout();
        Banner(leftBanner, id == null ? null : id + "Leftside.png");
        Banner(rightBanner, id == null ? null : id + "Rightside.png");
        LayoutPage();
        desk.ResumeLayout();
    }
    void InitStyles()
    {
        foreach (var view in new[] { leftBanner, rightBanner })
        {
            view.SizeMode = PictureBoxSizeMode.Zoom;
            view.TabStop = false;
            desk.Controls.Add(view);
        }
        theme.Items.AddRange(new object[] { "Базовый", "Рэм Рам", "Ненька мати рідна Україна" });
        theme.SelectedIndex = 0;
        theme.SelectedIndexChanged += (s, e) => ApplyStyle();
        theme.SelectionChangeCommitted += (s, e) =>
        {

            BeginInvoke(new Action(() => box.Focus()));
        };
        ApplyStyle();
    }
    public Editor(string path)
    {
        Icon = System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        Font = new Font("Segoe UI", 10);
        MinimumSize = new Size(970, 600);
        Size = new Size(1120, 800);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.White;
        ForeColor = ink;
        head.Dock = DockStyle.Top;
        head.Height = 64;
        head.Padding = new Padding(18, 15, 0, 0);
        head.BackColor = ink;
        head.WrapContents = false;
        head.Controls.Add(new Label { Text = "Докс-редактиватор 3000", Font = new Font("Segoe UI", 13, FontStyle.Bold), ForeColor = Color.White, Size = new Size(240, 34), TextAlign = ContentAlignment.MiddleLeft, Margin = Padding.Empty });
        name.Height = 34;
        name.TextAlign = ContentAlignment.MiddleCenter;
        name.AutoEllipsis = true;
        name.ForeColor = Color.Lavender;
        name.Margin = Padding.Empty;
        head.Controls.Add(name);
        Btn(head, "＋ Новый", 90, "Ctrl+N", () => Change(null));
        Btn(head, "Открыть", 92, "Ctrl+O", Open);
        Btn(head, "Сохранить", 110, "Ctrl+S", () => Save(false)).BackColor = accent;
        Btn(head, "Сохранить как…", 138, "Ctrl+Shift+S", () => Save(true));
        bar.Dock = DockStyle.Top;
        bar.Height = 54;
        bar.Padding = new Padding(16, 10, 0, 0);
        bar.WrapContents = false;
        Btn(bar, "↶", 36, "Отменить  Ctrl+Z", () => box.Undo(), "Segoe UI Symbol", 16);
        Btn(bar, "↷", 36, "Повторить  Ctrl+Y", () => box.Redo(), "Segoe UI Symbol", 16);
        Split();
        foreach (var f in FontFamily.Families)
            fonts.Items.Add(f.Name);
        foreach (var n in "8 9 10 11 12 13 14 16 18 20 22 24 26 28 32 36 40 48 56 64 72".Split(' '))
            sizes.Items.Add(n);
        Combo(fonts, 128);
        Combo(sizes, 55);
        Split();
        bold = Btn(bar, "Ж", 36, "Полужирный  Ctrl+B", () => Toggle(FontStyle.Bold), "Arial", 11, FontStyle.Bold);
        italic = Btn(bar, "К", 36, "Курсив  Ctrl+I", () => Toggle(FontStyle.Italic), "Arial", 12, FontStyle.Italic);
        under = Btn(bar, "Ч", 36, "Подчёркивание  Ctrl+U", () => Toggle(FontStyle.Underline), "Arial", 11, FontStyle.Underline);
        Btn(bar, "А", 36, "Цвет текста", () => { using (var d = new ColorDialog()) { if (d.ShowDialog() == DialogResult.OK) { box.PaintText(d.Color); Mark(); } } }, "Arial", 12, FontStyle.Bold).ForeColor = accent;
        Split();
        Btn(bar, "Слева", 62, "Ctrl+L", () => Align(HorizontalAlignment.Left));
        Btn(bar, "Центр", 64, "Ctrl+E", () => Align(HorizontalAlignment.Center));
        Btn(bar, "Справа", 70, "Ctrl+R", () => Align(HorizontalAlignment.Right));
        Btn(bar, "• Список", 85, "Маркированный список", () => { box.Bullets(); Mark(); });
        Split();
        Btn(bar, "Найти", 60, "Ctrl+F", FindText);
        InitPictures();
        var foot = new Panel { Dock = DockStyle.Bottom, Height = 42, Padding = new Padding(20, 4, 16, 4) };
        stats.Dock = DockStyle.Left;
        stats.Width = 230;
        state.Dock = DockStyle.Fill;
        stats.TextAlign = state.TextAlign = ContentAlignment.MiddleLeft;
        state.ForeColor = accent;
        var z = new FlowLayoutPanel { Dock = DockStyle.Right, Width = 160 };
        Btn(z, "−", 38, "Уменьшить", () => Zoom(-10), "Segoe UI", 14);
        var reset = Btn(z, "100%", 66, "100% / По ширине таблицы", () => { if (layout.width > 0 && !fit) FitWidth(); else Zoom(100 - zoom); });
        Btn(z, "+", 38, "Увеличить", () => Zoom(10), "Segoe UI", 14);

        var styles = new FlowLayoutPanel { Dock = DockStyle.Right, Width = 300, WrapContents = false };
        styles.Controls.Add(new Label { Text = "Стиль", Width = 56, Height = 34, TextAlign = ContentAlignment.MiddleCenter, Margin = Padding.Empty });
        styles.Controls.Add(theme);
        theme.ForeColor = accent;
        foot.Controls.AddRange(new Control[] { state, stats, z, styles });
        desk.BackColor = Color.FromArgb(233, 237, 245);
        desk.Dock = DockStyle.Fill;
        paper.BackColor = Color.White;
        paper.Padding = new Padding(65, 46, 46, 24);
        desk.Controls.Add(paper);
        var host = new System.Windows.Forms.Integration.ElementHost { Dock = DockStyle.Fill, Child = box };
        box.PreviewKeyDown += (s, e) => { if (System.Windows.Input.Keyboard.Modifiers.HasFlag(System.Windows.Input.ModifierKeys.Control)) { var k = e.Key; if (k == System.Windows.Input.Key.O || k == System.Windows.Input.Key.S || k == System.Windows.Input.Key.N || k == System.Windows.Input.Key.F) { e.Handled = true; if (k == System.Windows.Input.Key.O) Open(); else if (k == System.Windows.Input.Key.S) Save(System.Windows.Input.Keyboard.Modifiers.HasFlag(System.Windows.Input.ModifierKeys.Shift)); else if (k == System.Windows.Input.Key.N) Change(null); else FindText(); } } };
        paper.Controls.Add(host);
        Controls.AddRange(new Control[] { desk, foot, pictures, bar, head });
        EventHandler layoutHeader = (s, e) => name.Width = Math.Max(40, head.Width - 720);
        InitStyles();
        EventHandler layoutDesk = (s, e) => LayoutPage();
        head.Resize += layoutHeader;
        desk.Resize += layoutDesk;
        layoutHeader(null, null);
        layoutDesk(null, null);
        box.TextChanged += (s, e) => Mark();
        box.SelectionChanged += (s, e) => RefreshStyle();
        timer.Tick += (s, e) => { timer.Stop(); Count(); };
        FormClosing += (s, e) => { if (busy || !Confirm()) e.Cancel = true; };
        AllowDrop = true;
        DragEnter += (s, e) => { if (e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy; };
        DragDrop += (s, e) => { var p = ((string[])e.Data.GetData(DataFormats.FileDrop))[0]; if (!busy && p.EndsWith(".docx", StringComparison.OrdinalIgnoreCase)) Change(p); };
        Shown += (s, e) => { Change(path); box.Focus(); };
    }
    int Dpi()
    {
        using (var g = paper.CreateGraphics())
            return (int)g.DpiX;
    }
    void FitWidth()
    {
        int pct = Math.Max(20, Math.Min(100, (int)((paper.Width - paper.Padding.Horizontal - 26) * 144000.0 / (layout.width * Dpi()))));
        Zoom(pct - zoom);
        fit = true;
    }
    void Zoom(int delta)
    {
        fit = false;
        zoom = Math.Max(20, Math.Min(250, zoom + delta));
        box.ZoomFactor = zoom / 100f;
        ((FlowLayoutPanel)((Panel)stats.Parent).Controls[2]).Controls[1].Text = zoom + "%";
    }
    void Count()
    {
        stats.Text = "Слов  " + Regex.Matches(box.Text, @"\S+").Count + "      Знаков  " + box.TextLength;
    }
    void RefreshStyle()
    {
        using var f = box.SelectionFont;
        fonts.SelectedItem = f == null ? null : f.Name;
        sizes.SelectedItem = f == null ? null : f.Size.ToString();
        bold.BackColor = f != null && f.Bold ? Color.Lavender : Color.White;
        italic.BackColor = f != null && f.Italic ? Color.Lavender : Color.White;
        under.BackColor = f != null && f.Underline ? Color.Lavender : Color.White;
    }
    void SetFont(Font f)
    {
        box.SelectionFont = f;
        Mark();
        RefreshStyle();
    }
    void Toggle(FontStyle style)
    {
        box.Switch(style);
        RefreshStyle();
    }
    void Align(HorizontalAlignment a)
    {
        box.Align(a);
        Mark();
    }
    void Mark()
    {
        if (loading)
            return;
        dirty = true;
        Status();
        timer.Stop();
        timer.Start();
    }
    void Status()
    {
        name.Text = (dirty ? "●  " : "") + (file == null ? "Новый документ" : Path.GetFileName(file));
        Text = name.Text + " — Докс-редактиватор 3000 Portable";
        state.Text = dirty ? "Есть несохранённые изменения" : copy ? "Сохранение в копию" : file == null ? "Готово к работе" : "Сохранено";
    }
    void FindText()
    {
        var d = new Form { Text = "Найти", ClientSize = new Size(380, 58), StartPosition = FormStartPosition.CenterParent, FormBorderStyle = FormBorderStyle.FixedToolWindow };
        var t = new TextBox { Left = 12, Top = 15, Width = 245, Text = box.SelectedText, Font = Font };
        var b = new Button { Left = 265, Top = 13, Width = 104, Height = 30, Text = "Далее" };
        b.Click += (s, e) => { if (t.Text.Length == 0) return; int i = box.Search(t.Text); d.Text = i < 0 ? "Не найдено" : "Найти"; };
        d.Controls.AddRange(new Control[] { t, b });
        d.AcceptButton = b;
        d.ShowDialog(this);
        d.Dispose();
    }
    bool Confirm()
    {
        if (!dirty)
            return true;
        var r = MessageBox.Show(this, "Сохранить изменения в документе?", "Докс-редактиватор 3000", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
        return r == DialogResult.No || (r == DialogResult.Yes && Save(false));
    }
    void Open()
    {
        using (var d = new OpenFileDialog { Filter = "Документ DOCX|*.docx" })
            if (d.ShowDialog() == DialogResult.OK)
                Change(d.FileName);
    }
    void Change(string path)
    {
        if (!Confirm())
            return;
        try
        {
            loading = true;
            UseWaitCursor = true;
            var next = new PageLayout(path);
            ClearPicture();
            box.Document = next.doc;
            layout = next;
            file = path;
            copy = path != null;
            dirty = false;
            fit = layout.width > 0;
            LayoutPage();
            if (!fit)
                Zoom(100 - zoom);
            box.CaretPosition = box.Document.ContentStart;
            box.ScrollToHome();
        }
        catch (Exception ex) { MessageBox.Show("Не удалось открыть документ. " + ex.Message); }
        finally { loading = false; UseWaitCursor = false; Status(); Count(); RefreshStyle(); box.Focus(); }
    }
    bool Save(bool ask)
    {
        string target = file;
        if (ask || copy || file == null)
        {
            using (var d = new SaveFileDialog { Filter = "Документ DOCX|*.docx", DefaultExt = "docx", FileName = file == null ? "Документ.docx" : Path.GetFileNameWithoutExtension(file) + " — копия.docx", InitialDirectory = file == null ? "" : Path.GetDirectoryName(file), Title = "Сохранить DOCX. Сложная вёрстка может измениться" })
            {
                if (d.ShowDialog() != DialogResult.OK)
                    return false;
                target = d.FileName;
            }
        }
        string outp = Path.Combine(Path.GetDirectoryName(target), Guid.NewGuid() + ".docx");
        try
        {
            layout.Save(outp);
            if (File.Exists(target))
                File.Replace(outp, target, null);
            else
                File.Move(outp, target);
            file = target;
            copy = dirty = false;
            Status();
            return true;
        }
        catch (Exception ex) { MessageBox.Show("Не удалось сохранить документ. " + ex.Message); return false; }
        finally { File.Delete(outp); }
    }
    protected override bool ProcessCmdKey(ref Message msg, Keys key)
    {
        if (busy)
            return true;
        if (key == (Keys.Control | Keys.Shift | Keys.S))
        {
            Save(true);
            return true;
        }
        if ((key & Keys.Modifiers) == Keys.Control)
            switch (key & Keys.KeyCode)
            {
                case Keys.N:
                    Change(null);
                    return true;
                case Keys.O:
                    Open();
                    return true;
                case Keys.S:
                    Save(false);
                    return true;
                case Keys.F:
                    FindText();
                    return true;
                case Keys.B:
                    Toggle(FontStyle.Bold);
                    return true;
                case Keys.I:
                    Toggle(FontStyle.Italic);
                    return true;
                case Keys.U:
                    Toggle(FontStyle.Underline);
                    return true;
                case Keys.L:
                    Align(HorizontalAlignment.Left);
                    return true;
                case Keys.E:
                    Align(HorizontalAlignment.Center);
                    return true;
                case Keys.R:
                    Align(HorizontalAlignment.Right);
                    return true;
            }
        return base.ProcessCmdKey(ref msg, key);
    }
    [STAThread]
    public static void Main(string[] args)
    {
        Application.EnableVisualStyles();
        Application.Run(new Editor(args.Length > 0 ? Path.GetFullPath(args[0]) : null));
    }
}
