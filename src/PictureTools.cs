using System;
using System.IO;
using System.Windows.Forms;
using System.Windows.Documents;
using System.Windows.Media.Imaging;
using System.Xml.Linq;
using W = System.Windows;
using Input = System.Windows.Input;
using Picture = System.Windows.Controls.Image;

partial class Editor
{
    readonly FlowLayoutPanel pictures = new FlowLayoutPanel();
    readonly Label dimensions = new Label();
    InlineUIContainer selected;
    bool moving;

    void InitPictures()
    {
        Btn(bar, "Картинка", 86, "Вставить картинку  Ctrl+Shift+I", () => BrowsePicture(false)).ForeColor = accent;
        pictures.Dock = DockStyle.Top;
        pictures.Height = bar.Height;
        pictures.Padding = bar.Padding;
        pictures.WrapContents = false;
        pictures.Visible = false;
        dimensions.Size = new System.Drawing.Size(134, 34);
        dimensions.TextAlign = System.Drawing.ContentAlignment.MiddleCenter;
        dimensions.ForeColor = accent;
        pictures.Controls.Add(dimensions);
        Btn(pictures, "−", 38, "Уменьшить", () => ResizePicture(1 / 1.2), "Segoe UI", 14);
        Btn(pictures, "+", 38, "Увеличить", () => ResizePicture(1.2), "Segoe UI", 14);
        Btn(pictures, "По ширине", 100, "Подогнать под ширину текста", () => ResizePicture(0));
        Btn(pictures, "Переместить", 116, "Затем щёлкните в нужном месте текста", () =>
        {
            moving = true;
            state.Text = "Укажите место в тексте · Esc — отмена";
            box.Cursor = Input.Cursors.Cross;
        });
        Btn(pictures, "Заменить", 90, "Выбрать другой файл", () => BrowsePicture(true));
        Btn(pictures, "Копировать", 108, "Ctrl+C", () => CopyPicture(false));
        Btn(pictures, "Удалить", 82, "Delete", DeletePicture).ForeColor = System.Drawing.Color.Firebrick;
        Btn(pictures, "Готово", 85, "Esc", FinishPicture).ForeColor = accent;
        box.PreviewMouseLeftButtonDown += (s, e) =>
        {
            if (moving && selected != null)
            {
                var target = box.GetPositionFromPoint(e.GetPosition(box), true);
                if (target != null)
                    MovePicture(target);
                e.Handled = true;
            }
            else if (e.OriginalSource is Picture image && image.Parent is InlineUIContainer node)
            {
                SelectPicture(node);
                e.Handled = true;
            }
            else
                ClearPicture();
        };
        box.SelectionChanged += (s, e) => ClearPicture();
        box.PreviewKeyDown += (s, e) =>
        {
            bool ctrl = Input.Keyboard.Modifiers.HasFlag(Input.ModifierKeys.Control);
            if (ctrl && e.Key == Input.Key.I && Input.Keyboard.Modifiers.HasFlag(Input.ModifierKeys.Shift))
            {
                e.Handled = true;
                BrowsePicture(false);
            }
            else if (ctrl && e.Key == Input.Key.V)
            {
                try
                {
                    if (!W.Clipboard.ContainsImage())
                        return;
                    e.Handled = true;
                    var bmp = W.Clipboard.GetImage();
                    if (bmp != null)
                        InsertPicture(bmp, false);
                }
                catch (Exception err) { PictureError(err); }
            }
            else if (selected != null)
            {
                if (e.Key == Input.Key.Escape)
                    FinishPicture();
                else if (e.Key == Input.Key.Delete || e.Key == Input.Key.Back)
                    DeletePicture();
                else if (ctrl && (e.Key == Input.Key.C || e.Key == Input.Key.X))
                    CopyPicture(e.Key == Input.Key.X);
                else
                    return;
                e.Handled = true;
            }
        };
    }

    void PictureError(Exception ex) => MessageBox.Show(this, ex.Message, "Не удалось обработать картинку", MessageBoxButtons.OK, MessageBoxIcon.Warning);

    void BrowsePicture(bool replace)
    {
        using var dlg = new OpenFileDialog { Filter = "Картинки|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.tiff", Title = replace ? "Заменить картинку" : "Вставить картинку" };
        if (dlg.ShowDialog(this) != DialogResult.OK)
            return;
        try
        {
            using var stream = File.OpenRead(dlg.FileName);
            var bmp = BitmapDecoder.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0];
            InsertPicture(bmp, replace);
        }
        catch (Exception err) { PictureError(err); }
    }

    void ClearPicture()
    {
        if (selected == null)
            return;
        selected = null;
        moving = false;
        box.ClearValue(W.FrameworkElement.CursorProperty);
        pictures.Visible = false;
        bar.Visible = true;
        Status();
    }

    void FinishPicture()
    {
        var node = selected;
        ClearPicture();
        if (node?.Parent != null)
            box.CaretPosition = node.ElementEnd;
        box.Focus();
    }

    void SelectPicture(InlineUIContainer node)
    {
        ClearPicture();
        box.Focus();
        box.Selection.Select(node.ElementStart, node.ElementEnd);
        selected = node;
        var image = (Picture)node.Child;
        var source = (BitmapSource)image.Source;
        dimensions.Text = $"{image.Width:0} × {image.Width * source.PixelHeight / source.PixelWidth:0} px";
        bar.Visible = false;
        pictures.Visible = true;
        node.BringIntoView();
    }

    double AvailableWidth()
    {
        double width = layout.doc.PageWidth;
        if (double.IsNaN(width))
        {

            width = Math.Min(610, box.ActualWidth - 24);
        }
        return Math.Max(32, width - 10);
    }

    void InsertPicture(BitmapSource bmp, bool replace)
    {
        var old = selected;
        double width = replace && old != null ? ((Picture)old.Child).Width : Math.Min(AvailableWidth(), Math.Min(bmp.PixelWidth, 560.0 * bmp.PixelWidth / bmp.PixelHeight));
        var drawing = layout.CreateDrawing(bmp, width);
        PutPicture(bmp, drawing, replace && old != null ? old.ElementStart : box.Selection.End, replace ? old : null);
    }

    void PutPicture(BitmapSource bmp, XElement drawing, TextPointer at, InlineUIContainer old)
    {
        var image = layout.Picture(bmp, PageLayout.PictureWidth(drawing));
        ClearPicture();
        InlineUIContainer node;
        using (box.DeclareChangeBlock())
        {
            var pos = at.GetInsertionPosition(LogicalDirection.Forward);
            node = new InlineUIContainer(image, pos) { Tag = drawing };
            if (old != null)
                new TextRange(old.ElementStart, old.ElementEnd).Text = "";
        }
        SelectPicture(node);
        Mark();
    }

    void MovePicture(TextPointer target)
    {
        var old = selected;
        if (old == null)
            return;
        if (target.CompareTo(old.ElementStart) >= 0 && target.CompareTo(old.ElementEnd) <= 0)
        {
            FinishPicture();
            return;
        }
        PutPicture((BitmapSource)((Picture)old.Child).Source, (XElement)old.Tag, target, old);
    }

    void ResizePicture(double factor)
    {
        var old = selected;
        if (old == null)
            return;
        var image = (Picture)old.Child;
        double width = factor == 0 ? AvailableWidth() : Math.Max(8, Math.Min(4096, image.Width * factor));
        PutPicture((BitmapSource)image.Source, PageLayout.Resized((XElement)old.Tag, width), old.ElementStart, old);
    }

    void DeletePicture()
    {
        var old = selected;
        if (old == null)
            return;
        ClearPicture();
        new TextRange(old.ElementStart, old.ElementEnd).Text = "";
        box.Focus();
    }

    void CopyPicture(bool cut)
    {
        if (selected == null)
            return;
        try
        {
            W.Clipboard.SetImage((BitmapSource)((Picture)selected.Child).Source);
            if (cut)
                DeletePicture();
        }
        catch (Exception err) { PictureError(err); }
    }
}
