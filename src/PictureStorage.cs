using System;
using System.IO;
using System.IO.Compression;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml.Linq;

partial class PageLayout
{
    static readonly XNamespace wp = "http://schemas.openxmlformats.org/drawingml/2006/wordprocessingDrawing";
    static readonly XNamespace a = "http://schemas.openxmlformats.org/drawingml/2006/main";
    static readonly XNamespace pic = "http://schemas.openxmlformats.org/drawingml/2006/picture";
    const int Emu = 9525;
    readonly Dictionary<string, byte[]> added = new Dictionary<string, byte[]>();
    long drawingId;

    public Image Picture(BitmapSource source, double pixels)
    {
        // The undo stack serializes the image as XAML. Keep the bitmap in the document resources.
        var key = "bitmap" + Guid.NewGuid().ToString("N");
        doc.Resources[key] = source;
        var image = new Image
        {
            Width = Math.Max(1, pixels),
            Stretch = Stretch.Uniform,
            Cursor = System.Windows.Input.Cursors.Hand,
            ToolTip = "Нажмите, чтобы изменить картинку"
        };
        image.SetResourceReference(Image.SourceProperty, key);
        return image;
    }

    public static double PictureWidth(XElement drawing) =>
        ((double?)drawing.Descendants(wp + "extent").FirstOrDefault()?.Attribute("cx") ?? 5715000) / Emu;

    public static XElement Resized(XElement original, double pixels)
    {
        var copy = new XElement(original);
        var scale = pixels / Math.Max(1, PictureWidth(original));
        foreach (var size in copy.Descendants(wp + "extent").Concat(copy.Descendants(a + "xfrm").Elements(a + "ext")))
            foreach (var dim in new[] { "cx", "cy" })
                if (long.TryParse((string)size.Attribute(dim), out var n))
                    size.SetAttributeValue(dim, Math.Max(1, (long)Math.Round(n * scale)));
        return copy;
    }

    public XElement CreateDrawing(BitmapSource bitmap, double pixels)
    {
        if (drawingId == 0)
            drawingId = body.Descendants(wp + "docPr").Select(d => (long?)d.Attribute("id") ?? 0).DefaultIfEmpty().Max();
        var id = ++drawingId;
        string key = "img" + Guid.NewGuid().ToString("N");
        using (var data = new MemoryStream())
        {
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            encoder.Save(data);
            added[key] = data.ToArray();
        }
        long cx = (long)Math.Round(pixels * Emu);
        long cy = Math.Max(1, (long)Math.Round(pixels * Emu * bitmap.PixelHeight / bitmap.PixelWidth));
        var name = "Картинка " + id;
        var shape = new XElement(pic + "pic",
            new XElement(pic + "nvPicPr",
                new XElement(pic + "cNvPr", new XAttribute("id", id), new XAttribute("name", name)),
                new XElement(pic + "cNvPicPr")),
            new XElement(pic + "blipFill",
                new XElement(a + "blip", new XAttribute(r + "embed", key)),
                new XElement(a + "stretch", new XElement(a + "fillRect"))),
            new XElement(pic + "spPr",
                new XElement(a + "xfrm",
                    new XElement(a + "off", new XAttribute("x", 0), new XAttribute("y", 0)),
                    new XElement(a + "ext", new XAttribute("cx", cx), new XAttribute("cy", cy))),
                new XElement(a + "prstGeom", new XAttribute("prst", "rect"), new XElement(a + "avLst"))));
        return new XElement(w + "drawing",
            new XElement(wp + "inline",
                new XElement(wp + "extent", new XAttribute("cx", cx), new XAttribute("cy", cy)),
                new XElement(wp + "docPr", new XAttribute("id", id), new XAttribute("name", name)),
                new XElement(wp + "cNvGraphicFramePr", new XElement(a + "graphicFrameLocks", new XAttribute("noChangeAspect", 1))),
                new XElement(a + "graphic", new XElement(a + "graphicData", new XAttribute("uri", pic.NamespaceName), shape))));
    }

    void SavePictures(ZipArchive zip, XDocument result)
    {
        const string relPath = "word/_rels/document.xml.rels";
        const string typePath = "[Content_Types].xml";
        var used = new HashSet<string>(result.Descendants().Attributes().Where(x => x.Name.Namespace == r).Select(x => x.Value));
        var links = Load(zip, relPath)?.Root ?? new XElement(rel + "Relationships");
        var types = Load(zip, typePath).Root;
        bool changed = false;
        foreach (var pair in added.Where(x => used.Contains(x.Key)))
        {
            string target = "media/" + pair.Key + ".png";
            using (var output = zip.CreateEntry("word/" + target).Open())
                output.Write(pair.Value, 0, pair.Value.Length);
            links.Add(new XElement(rel + "Relationship", new XAttribute("Id", pair.Key),
                new XAttribute("Target", target), new XAttribute("Type", r.NamespaceName + "/image")));
            types.Add(new XElement(ct + "Override", new XAttribute("PartName", "/word/" + target),
                new XAttribute("ContentType", "image/png")));
            changed = true;
        }
        // Never remove media shared with another part (headers, footers, etc.).
        var old = new HashSet<string>(body.Descendants().Attributes(r + "embed").Select(x => x.Value));
        foreach (var link in links.Elements().ToArray())
        {
            string key = (string)link.Attribute("Id");
            string path = (string)link.Attribute("Target");
            if (!old.Contains(key) || used.Contains(key) || (string)link.Attribute("Type") != r.NamespaceName + "/image" ||
                (string)link.Attribute("TargetMode") == "External" || path == null || !path.StartsWith("media/"))
                continue;
            link.Remove();
            changed = true;
            var name = path.Split('/').Last();
            if (links.Elements().Any(x => ((string)x.Attribute("Target") ?? "").EndsWith("/" + name)))
                continue;
            if (zip.Entries.Where(e => e.FullName.EndsWith(".rels") && e.FullName != relPath)
                .Any(e => Load(zip, e.FullName).Descendants().Attributes("Target").Any(t => t.Value.EndsWith(name, StringComparison.OrdinalIgnoreCase))))
                continue;
            zip.GetEntry("word/" + path)?.Delete();
            types.Elements(ct + "Override").Where(x => (string)x.Attribute("PartName") == "/word/" + path).Remove();
        }
        if (changed)
        {
            Part(zip, relPath, links);
            Part(zip, typePath, types);
        }
    }
}
