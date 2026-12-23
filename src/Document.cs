using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml.Linq;
using D = System.Drawing;
using F = System.Windows.Forms;
class PageBox : RichTextBox
{
    public PageBox()
    {
        BorderThickness = new Thickness(0);
        Padding = new Thickness(0);
        AcceptsTab = true;
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
        IsInactiveSelectionHighlightEnabled = true;
        AllowDrop = false;
        DataObject.AddPastingHandler(this, (s, e) => { if (e.DataObject.GetDataPresent(DataFormats.UnicodeText)) e.FormatToApply = DataFormats.UnicodeText; else e.CancelCommand(); });
    }
    public D.Font BaseFont = new D.Font("Calibri", 12);
    public D.Font SelectionFont
    {
        get
        {
            var p = Selection;
            var family = p.GetPropertyValue(TextElement.FontFamilyProperty) as FontFamily;
            var size = p.GetPropertyValue(TextElement.FontSizeProperty);
            var flags = D.FontStyle.Regular;
            if (Equals(p.GetPropertyValue(TextElement.FontWeightProperty), FontWeights.Bold))
                flags |= D.FontStyle.Bold;
            if (Equals(p.GetPropertyValue(TextElement.FontStyleProperty), FontStyles.Italic))
                flags |= D.FontStyle.Italic;
            if ((p.GetPropertyValue(Inline.TextDecorationsProperty) as TextDecorationCollection)?.Count > 0)
                flags |= D.FontStyle.Underline;
            try
            {
                return new D.Font(family?.Source ?? "Calibri", size is double n ? (float)(n * .75) : 12, flags);
            }
            catch { return BaseFont; }
        }
        set
        {
            Selection.ApplyPropertyValue(TextElement.FontFamilyProperty, new FontFamily(value.Name));
            Selection.ApplyPropertyValue(TextElement.FontSizeProperty, value.Size * 4.0 / 3);
            Selection.ApplyPropertyValue(TextElement.FontWeightProperty, value.Bold ? FontWeights.Bold : FontWeights.Normal);
            Selection.ApplyPropertyValue(TextElement.FontStyleProperty, value.Italic ? FontStyles.Italic : FontStyles.Normal);
            Selection.ApplyPropertyValue(Inline.TextDecorationsProperty, value.Underline ? TextDecorations.Underline : new TextDecorationCollection());
        }
    }
    public void PaintText(D.Color c) => Selection.ApplyPropertyValue(TextElement.ForegroundProperty, new SolidColorBrush(Color.FromRgb(c.R, c.G, c.B)));
    public void Align(F.HorizontalAlignment a) => Selection.ApplyPropertyValue(Block.TextAlignmentProperty, a == F.HorizontalAlignment.Center ? TextAlignment.Center : a == F.HorizontalAlignment.Right ? TextAlignment.Right : TextAlignment.Left);
    public void ChangeFont(bool family, string value)
    {
        if (family)
            Selection.ApplyPropertyValue(TextElement.FontFamilyProperty, new FontFamily(value));
        else
            Selection.ApplyPropertyValue(TextElement.FontSizeProperty, double.Parse(value) * 4 / 3);
    }
    public void Switch(D.FontStyle style)
    {
        var cmd = style == D.FontStyle.Bold ? EditingCommands.ToggleBold : style == D.FontStyle.Italic ? EditingCommands.ToggleItalic : EditingCommands.ToggleUnderline;
        cmd.Execute(null, this);
    }
    public void Bullets() => EditingCommands.ToggleBullets.Execute(null, this);
    public float ZoomFactor
    {
        set
        {
            LayoutTransform = new ScaleTransform(value, value);
        }
    }
    public string Text => new TextRange(Document.ContentStart, Document.ContentEnd).Text.TrimEnd('\r', '\n');
    public int TextLength => Text.Length;
    public string SelectedText => Selection.Text;
    public int Search(string needle)
    {
        var start = Selection.End;
        for (int j = 0; j < 2; j++)
        {
            var p = j == 0 ? start : Document.ContentStart;
            while (p != null)
            {
                if (p.GetPointerContext(LogicalDirection.Forward) == TextPointerContext.Text)
                {
                    var s = p.GetTextInRun(LogicalDirection.Forward);
                    int i = s.IndexOf(needle, StringComparison.OrdinalIgnoreCase);
                    if (i >= 0)
                    {
                        Selection.Select(p.GetPositionAtOffset(i), p.GetPositionAtOffset(i + needle.Length));
                        p.Paragraph?.BringIntoView();
                        return i;
                    }
                }
                p = p.GetNextContextPosition(LogicalDirection.Forward);
            }
        }
        return -1;
    }
}
class PageLayout
{
    static readonly XNamespace w = "http://schemas.openxmlformats.org/wordprocessingml/2006/main", r = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    static readonly XNamespace rel = "http://schemas.openxmlformats.org/package/2006/relationships", ct = "http://schemas.openxmlformats.org/package/2006/content-types";
    public int width;
    public FlowDocument doc = new FlowDocument { FontFamily = new FontFamily("Calibri"), FontSize = 16, PagePadding = new Thickness(3), TextAlignment = TextAlignment.Left };
    byte[] original;
    XDocument xml;
    XElement body;
    Dictionary<string, XElement> styles = new Dictionary<string, XElement>();
    Dictionary<Paragraph, (XElement source, string snapshot)> known = new Dictionary<Paragraph, (XElement, string)>();
    Dictionary<string, string> images = new Dictionary<string, string>();
    ZipArchive package;
    static XDocument Load(ZipArchive z, string path)
    {
        var entry = z.GetEntry(path);
        if (entry == null)
            return null;
        if (entry.Length > 64000000)
            throw new InvalidDataException("Слишком большой XML.");
        using (var input = entry.Open())
            return XDocument.Load(input, LoadOptions.PreserveWhitespace);
    }
    static string Attr(XElement x, string name = "val") => (string)x?.Attribute(w + name);
    static int Num(XElement x, string name = "val", int fallback = 0) => int.TryParse(Attr(x, name), out int n) ? n : fallback;
    static SolidColorBrush Paint(string hex)
    {
        if (hex == null || hex.Length != 6 || !int.TryParse(hex, System.Globalization.NumberStyles.HexNumber, null, out var c))
            return null;
        return new SolidColorBrush(Color.FromRgb((byte)(c >> 16), (byte)(c >> 8), (byte)c));
    }
    public PageLayout(string path = null)
    {
        if (path == null)
        {
            xml = new XDocument(new XElement(w + "document", new XAttribute(XNamespace.Xmlns + "w", w.NamespaceName), new XElement(w + "body", new XElement(w + "p"), new XElement(w + "sectPr", new XElement(w + "pgSz", new XAttribute(w + "w", 11906), new XAttribute(w + "h", 16838))))));
            body = xml.Root.Element(w + "body");
            doc.Blocks.Add(new Paragraph { Margin = new Thickness(0, 0, 0, 6) });
            return;
        }
        original = File.ReadAllBytes(path);
        using (package = new ZipArchive(new MemoryStream(original), ZipArchiveMode.Read))
        {
            xml = Load(package, "word/document.xml");
            body = xml?.Root?.Element(w + "body") ?? throw new InvalidDataException("Неподдерживаемый формат DOCX.");
            var st = Load(package, "word/styles.xml");
            if (st != null)
                foreach (var style in st.Root.Elements(w + "style"))
                    styles[Attr(style, "styleId") ?? ""] = style;
            var links = Load(package, "word/_rels/document.xml.rels");
            if (links != null)
                foreach (var link in links.Root.Elements())
                    if ((string)link.Attribute("TargetMode") != "External")
                        images[(string)link.Attribute("Id")] = (string)link.Attribute("Target");
            foreach (var element in body.Elements())
            {
                if (element.Name == w + "p")
                    doc.Blocks.Add(Para(element));
                if (element.Name == w + "tbl")
                    doc.Blocks.Add(Grid(element));
            }
            if (doc.Blocks.Count == 0)
                doc.Blocks.Add(new Paragraph());
            if (width > 0)
                doc.PageWidth = Math.Max(670, width / 15.0 + 10);
            foreach (var p in known.Keys.ToArray())
                known[p] = (known[p].source, WritePara(p).ToString(SaveOptions.DisableFormatting));
        }
    }
    void Format(TextElement t, XElement pr)
    {
        if (pr == null)
            return;
        var font = Attr(pr.Element(w + "rFonts"), "ascii");
        if (!string.IsNullOrEmpty(font))
            t.FontFamily = new FontFamily(font);
        int size = Num(pr.Element(w + "sz"));
        if (size > 0)
            t.FontSize = Math.Min(1500, size * 2.0 / 3);
        bool On(string tag) => !new[] { "0", "false", "off", "none" }.Contains(Attr(pr.Element(w + tag)));
        if (pr.Element(w + "b") != null)
            t.FontWeight = On("b") ? FontWeights.Bold : FontWeights.Normal;
        if (pr.Element(w + "i") != null)
            t.FontStyle = On("i") ? FontStyles.Italic : FontStyles.Normal;
        if (t is Inline inline && On("u") && pr.Element(w + "u") != null)
            inline.TextDecorations = TextDecorations.Underline;
        var color = Paint(Attr(pr.Element(w + "color")));
        if (color != null)
            t.Foreground = color;
    }
    Paragraph Para(XElement src)
    {
        var p = new Paragraph { Margin = new Thickness(0, 0, 0, src.Parent.Name == w + "tc" ? 0 : 6) };
        known[p] = (src, null);
        var pr = src.Element(w + "pPr");
        styles.TryGetValue(Attr(pr?.Element(w + "pStyle")) ?? "Normal", out var style);
        Format(p, style?.Element(w + "rPr"));
        var align = Attr(pr?.Element(w + "jc")) ?? Attr(style?.Element(w + "pPr")?.Element(w + "jc"));
        p.TextAlignment = align == "center" ? TextAlignment.Center : align == "right" ? TextAlignment.Right : align == "both" ? TextAlignment.Justify : TextAlignment.Left;
        foreach (var x in src.Descendants(w + "r").Where(a => a.Ancestors(w + "p").First() == src && !a.Ancestors(w + "del").Any()))
        {
            foreach (var item in x.Elements())
            {
                if (item.Name == w + "drawing")
                {
                    ImageRun(p, item);
                    continue;
                }
                if (item.Name == w + "br" || item.Name == w + "cr")
                {
                    p.Inlines.Add(new LineBreak { Tag = item });
                    continue;
                }
                if (item.Name != w + "t" && item.Name != w + "tab")
                    continue;
                var run = new Run(item.Name == w + "tab" ? "\t" : item.Value) { Tag = x };
                var rp = x.Element(w + "rPr");
                if (styles.TryGetValue(Attr(rp?.Element(w + "rStyle")) ?? "", out var rs))
                    Format(run, rs.Element(w + "rPr"));
                if (x.Parent.Name == w + "hyperlink")
                {
                    run.Foreground = Brushes.RoyalBlue;
                    run.TextDecorations = TextDecorations.Underline;
                }
                Format(run, rp);
                p.Inlines.Add(run);
            }
        }
        return p;
    }
    void ImageRun(Paragraph p, XElement item)
    {
        var id = (string)item.Descendants().Attributes(r + "embed").FirstOrDefault();
        if (id == null || !images.TryGetValue(id, out var path))
            return;
        var entry = package.GetEntry(path.StartsWith("/") ? path.Substring(1) : "word/" + path);
        if (entry == null)
            return;
        try
        {
            using (var input = entry.Open())
            {
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.DecodePixelWidth = 1100;
                bmp.StreamSource = input;
                bmp.EndInit();
                bmp.Freeze();
                var extent = item.Descendants().FirstOrDefault(z => z.Name.LocalName == "extent");
                double pixels = ((double?)extent?.Attribute("cx") ?? 5715000) / 9525;
                var image = new Image { Source = bmp, Width = Math.Max(1, Math.Min(pixels, 640)), Stretch = Stretch.Uniform };
                p.Inlines.Add(new InlineUIContainer(image) { Tag = item });
            }
        }
        catch (Exception) { p.Inlines.Add(new Run("[Изображение]") { Tag = item }); }
    }
    Table Grid(XElement src)
    {
        var t = new Table { CellSpacing = 0, Margin = new Thickness(0, 5, 0, 8), Tag = src };
        var g = new TableRowGroup();
        t.RowGroups.Add(g);
        int total = 0;
        foreach (var col in src.Element(w + "tblGrid")?.Elements(w + "gridCol") ?? Enumerable.Empty<XElement>())
        {
            int n = Math.Max(210, Math.Min(30000, Num(col, "w", 1500)));
            total += n;
            t.Columns.Add(new TableColumn { Width = new GridLength(n / 15.0) });
        }
        width = Math.Max(width, total);
        foreach (var row in src.Elements(w + "tr"))
        {
            var tr = new TableRow { Tag = row };
            g.Rows.Add(tr);
            foreach (var x in row.Elements(w + "tc"))
            {
                var pr = x.Element(w + "tcPr");
                var cell = new TableCell { Tag = x, ColumnSpan = Math.Max(1, Math.Min(1000, Num(pr?.Element(w + "gridSpan")))), Padding = new Thickness(3, 2, 3, 2), BorderThickness = new Thickness(.5), BorderBrush = Brushes.SlateGray, Background = Paint(Attr(pr?.Element(w + "shd"), "fill")) ?? Brushes.White };
                tr.Cells.Add(cell);
                foreach (var child in x.Elements())
                {
                    if (child.Name == w + "p")
                        cell.Blocks.Add(Para(child));
                    if (child.Name == w + "tbl")
                        cell.Blocks.Add(Grid(child));
                }
                if (cell.Blocks.Count == 0)
                    cell.Blocks.Add(new Paragraph());
            }
        }
        return t;
    }
    static XElement Val(string name, object value) => new XElement(w + name, new XAttribute(w + "val", value));
    static XElement RunNode(Run run, string text)
    {
        var rp = new XElement(w + "rPr", new XElement(w + "rFonts", new XAttribute(w + "ascii", run.FontFamily.Source), new XAttribute(w + "hAnsi", run.FontFamily.Source)),
        Val("b", run.FontWeight.ToOpenTypeWeight() >= 600 ? 1 : 0), Val("i", run.FontStyle == FontStyles.Italic ? 1 : 0));
        if (run.Foreground is SolidColorBrush color)
            rp.Add(Val("color", color.Color.ToString().Substring(3)));
        rp.Add(Val("sz", Math.Round(run.FontSize * 1.5)), Val("u", run.TextDecorations?.Count > 0 ? "single" : "none"));
        var node = new XElement(w + "r", rp);
        foreach (var s in System.Text.RegularExpressions.Regex.Split(text, "([\t\r\n])"))
        {
            if (s == "\t")
                node.Add(new XElement(w + "tab"));
            else if (s == "\n" || s == "\r")
                node.Add(new XElement(w + "br"));
            else if (s != "")
                node.Add(new XElement(w + "t", new XAttribute(XNamespace.Xml + "space", "preserve"), s));
        }
        if (run.Tag is XElement src && src.Parent?.Name == w + "hyperlink")
            return new XElement(w + "hyperlink", src.Parent.Attributes(), node);
        return node;
    }
    static IEnumerable<XElement> Inlines(InlineCollection collection)
    {
        foreach (var line in collection)
        {
            if (line.Tag is XElement item && item.Name == w + "drawing")
                yield return new XElement(w + "r", item);
            else if (line is Run run)
                yield return RunNode(run, run.Text);
            else if (line is Span span)
            {
                foreach (var sub in Inlines(span.Inlines))
                    yield return sub;
            }
            else if (line is LineBreak)
                yield return new XElement(w + "r", line.Tag as XElement ?? new XElement(w + "br"));
        }
    }
    XElement WritePara(Paragraph p)
    {
        known.TryGetValue(p, out var orig);
        var old = orig.source?.Element(w + "pPr");
        var props = old == null ? new XElement(w + "pPr") : new XElement(old);
        string align = p.TextAlignment == TextAlignment.Center ? "center" : p.TextAlignment == TextAlignment.Right ? "right" : p.TextAlignment == TextAlignment.Justify ? "both" : "left";
        var jc = Val("jc", align);
        if (props.Element(w + "jc") != null)
            props.Element(w + "jc").ReplaceWith(jc);
        else if (props.Elements().FirstOrDefault(x => x.Name == w + "sectPr" || x.Name == w + "rPr") is XElement last)
            last.AddBeforeSelf(jc);
        else
            props.Add(jc);
        var result = new XElement(w + "p", props, Inlines(p.Inlines));
        if (orig.snapshot != null && result.ToString(SaveOptions.DisableFormatting) == orig.snapshot)
            return new XElement(orig.source);
        return result;
    }
    IEnumerable<XElement> BlocksOut(BlockCollection blocks)
    {
        foreach (var b in blocks)
        {
            if (b is Paragraph p)
                yield return WritePara(p);
            else if (b is Table table)
            {
                var src = table.Tag as XElement;
                var t = new XElement(w + "tbl", src?.Attributes(), src?.Elements().Where(x => x.Name != w + "tr"));
                foreach (var group in table.RowGroups)
                    foreach (var row in group.Rows)
                    {
                        var origin = row.Tag as XElement;
                        var tr = new XElement(w + "tr", origin?.Attributes(), origin?.Elements().Where(x => x.Name != w + "tc"));
                        t.Add(tr);
                        foreach (var cell in row.Cells)
                            tr.Add(new XElement(w + "tc", (cell.Tag as XElement)?.Attributes(), (cell.Tag as XElement)?.Element(w + "tcPr"), BlocksOut(cell.Blocks)));
                    }
                yield return t;
            }
            else if (b is List list)
            {
                int i = 1;
                foreach (var li in list.ListItems)
                {
                    var nodes = BlocksOut(li.Blocks).ToList();
                    var first = nodes.FirstOrDefault();
                    if (first != null && first.Name == w + "p")
                    {
                        var bullet = new XElement(w + "r", new XElement(w + "t", new XAttribute(XNamespace.Xml + "space", "preserve"), list.MarkerStyle == TextMarkerStyle.Decimal ? (i++) + ". " : "• "));
                        var pr = first.Element(w + "pPr");
                        if (pr != null)
                            pr.AddAfterSelf(bullet);
                        else
                            first.AddFirst(bullet);
                    }
                    foreach (var node in nodes)
                        yield return node;
                }
            }
            else if (b is Section section)
            {
                foreach (var node in BlocksOut(section.Blocks))
                    yield return node;
            }
        }
    }
    static void Part(ZipArchive z, string name, XNode node)
    {
        z.GetEntry(name)?.Delete();
        using (var output = z.CreateEntry(name).Open())
        {
            using (var writer = System.Xml.XmlWriter.Create(output, new System.Xml.XmlWriterSettings { Encoding = new System.Text.UTF8Encoding(false) }))
                node.WriteTo(writer);
        }
    }
    public void Save(string path)
    {
        var result = new XDocument(xml);
        var dest = result.Root.Element(w + "body");
        var content = BlocksOut(doc.Blocks).ToList();
        foreach (var other in body.Elements().Where(x => x.Name != w + "p" && x.Name != w + "tbl" && x.Name != w + "sectPr"))
            content.Insert(Math.Min(content.Count, other.ElementsBeforeSelf().Count()), new XElement(other));
        dest.ReplaceNodes(content, body.Element(w + "sectPr"));
        if (original != null)
            File.WriteAllBytes(path, original);
        else
            using (File.Create(path))
            {
            }
        using (var z = ZipFile.Open(path, ZipArchiveMode.Update))
        {
            if (original == null)
            {
                Part(z, "[Content_Types].xml", new XElement(ct + "Types",
                new XElement(ct + "Default", new XAttribute("Extension", "rels"), new XAttribute("ContentType", "application/vnd.openxmlformats-package.relationships+xml")),
                new XElement(ct + "Default", new XAttribute("Extension", "xml"), new XAttribute("ContentType", "application/xml")),
                new XElement(ct + "Override", new XAttribute("PartName", "/word/document.xml"), new XAttribute("ContentType", "application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml"))));
                Part(z, "_rels/.rels", new XElement(rel + "Relationships", new XElement(rel + "Relationship", new XAttribute("Id", "rId1"), new XAttribute("Type", r.NamespaceName + "/officeDocument"), new XAttribute("Target", "word/document.xml"))));
            }
            Part(z, "word/document.xml", result);
        }
    }
}
