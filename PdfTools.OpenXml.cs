#nullable enable

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace AllStarPdf
{
    internal static partial class PdfTools
    {
        private const string OfficeRel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        private const string ContentTypeBase = "application/vnd.openxmlformats-officedocument.";
        private static readonly XNamespace Rel = OfficeRel;
        private static readonly XNamespace PackageRel = "http://schemas.openxmlformats.org/package/2006/relationships";
        private static readonly XNamespace ContentTypes = "http://schemas.openxmlformats.org/package/2006/content-types";
        private static readonly XNamespace W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
        private static readonly XNamespace S = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        private static readonly XNamespace P = "http://schemas.openxmlformats.org/presentationml/2006/main";
        private static readonly XNamespace A = "http://schemas.openxmlformats.org/drawingml/2006/main";
        private static readonly Regex ExcelEscapes = new Regex(@"_(?=x[0-9a-fA-F]{4}_)", RegexOptions.CultureInvariant);

        internal static void PdfToWord(string source, string destination)
        {
            string[] pages = ReadPdfText(source);
            WriteOfficePackage(source, destination, archive =>
            {
                WriteContentTypes(archive, new[] { ("word/document.xml", "wordprocessingml.document.main") });
                WriteLinks(archive, "_rels/.rels", new[] { Link(1, "officeDocument", "word/document.xml") });
                using (var document = OpenXmlPart(archive, "word/document.xml"))
                {
                    document.WriteStartElement("w", "document", W.NamespaceName);
                    document.WriteStartElement("w", "body", W.NamespaceName);
                    for (int index = 0; index < pages.Length; index++)
                    {
                        if (index > 0)
                            new XElement(W + "p", new XElement(W + "r", new XElement(W + "br", new XAttribute(W + "type", "page")))).WriteTo(document);
                        foreach (string line in pages[index].Split('\n'))
                        {
                            string text = SafeXmlText(line).Replace('\t', ' ');
                            new XElement(W + "p", new XElement(W + "r",
                                new XElement(W + "t", new XAttribute(XNamespace.Xml + "space", "preserve"), text))).WriteTo(document);
                        }
                    }
                    new XElement(W + "sectPr",
                        new XElement(W + "pgSz", new XAttribute(W + "w", 11906), new XAttribute(W + "h", 16838)),
                        new XElement(W + "pgMar", new XAttribute(W + "top", 1134), new XAttribute(W + "right", 1134),
                            new XAttribute(W + "bottom", 1134), new XAttribute(W + "left", 1134),
                            new XAttribute(W + "header", 567), new XAttribute(W + "footer", 567), new XAttribute(W + "gutter", 0))).WriteTo(document);
                    document.WriteEndElement();
                    document.WriteEndElement();
                }
            });
        }

        internal static void PdfToExcel(string source, string destination)
        {
            WriteOfficePackage(source, destination, archive => WithRenderedDocument(source, document =>
            {
                var types = new List<(string, string)> { ("xl/workbook.xml", "spreadsheetml.sheet.main") };
                var links = new List<XElement>();
                var workbook = new XElement(S + "sheets");
                bool hasText = false;
                for (int index = 0; index < document.PageCount; index++)
                {
                    int number = index + 1;
                    string filename = $"sheet{number}.xml";
                    string part = "xl/worksheets/" + filename;
                    types.Add((part, "spreadsheetml.worksheet"));
                    links.Add(Link(number, "worksheet", "worksheets/" + filename));
                    workbook.Add(new XElement(S + "sheet", new XAttribute("name", "Página " + number),
                        new XAttribute("sheetId", number), new XAttribute(Rel + "id", LinkId(number))));

                    string?[][] rows = document.ReadTableRows(index);
                    hasText |= rows.Length > 0;
                    WriteWorksheet(archive, part, rows);
                }
                if (!hasText)
                    throw MissingPdfText();

                WriteContentTypes(archive, types);
                WriteLinks(archive, "_rels/.rels", new[] { Link(1, "officeDocument", "xl/workbook.xml") });
                WriteLinks(archive, "xl/_rels/workbook.xml.rels", links);
                WritePart(archive, "xl/workbook.xml", new XElement(S + "workbook",
                    new XAttribute(XNamespace.Xmlns + "r", Rel), workbook));
                return true;
            }));
        }

        private static void WriteWorksheet(ZipArchive archive, string part, string?[][] rows)
        {
            if (rows.Length > 1_048_576 || rows.Any(row => row.Length > 16_384))
                throw new InvalidDataException("Una página del PDF excede el tamaño máximo de una hoja de Excel.");

            using (var worksheet = OpenXmlPart(archive, part))
            {
                worksheet.WriteStartElement("worksheet", S.NamespaceName);
                worksheet.WriteStartElement("sheetData", S.NamespaceName);
                for (int rowIndex = 0; rowIndex < rows.Length; rowIndex++)
                {
                    var row = new XElement(S + "row", new XAttribute("r", rowIndex + 1));
                    for (int column = 0; column < rows[rowIndex].Length; column++)
                    {
                        string? value = rows[rowIndex][column];
                        if (value == null || value.Length == 0)
                            continue;
                        string text = ExcelEscapes.Replace(SafeXmlText(value), "_x005F_");
                        if (text.Length > 32_767)
                            throw new InvalidDataException("Una celda de texto supera el límite de 32.767 caracteres de Excel.");
                        string address = ExcelColumn(column + 1) + (rowIndex + 1).ToString(CultureInfo.InvariantCulture);
                        row.Add(new XElement(S + "c", new XAttribute("r", address), new XAttribute("t", "inlineStr"),
                            new XElement(S + "is", new XElement(S + "t", new XAttribute(XNamespace.Xml + "space", "preserve"), text))));
                    }
                    row.WriteTo(worksheet);
                }
                worksheet.WriteEndElement();
                worksheet.WriteEndElement();
            }
        }

        private static string ExcelColumn(int index)
        {
            string letters = "";
            while (index > 0)
            {
                index--;
                letters = (char)('A' + index % 26) + letters;
                index /= 26;
            }
            return letters;
        }

        internal static void PdfToPowerPoint(string source, string destination)
        {
            WriteOfficePackage(source, destination, archive => WithRenderedDocument(source, document =>
            {
                const int slideWidth = 12_192_000;
                const int slideHeight = 6_858_000;
                var types = new List<(string, string)>
                {
                    ("ppt/presentation.xml", "presentationml.presentation.main"),
                    ("ppt/slideMasters/slideMaster1.xml", "presentationml.slideMaster"),
                    ("ppt/slideLayouts/slideLayout1.xml", "presentationml.slideLayout"),
                    ("ppt/theme/theme1.xml", "theme")
                };
                var links = new List<XElement> { Link(1, "slideMaster", "slideMasters/slideMaster1.xml") };
                var slides = new XElement(P + "sldIdLst");
                for (int index = 0; index < document.PageCount; index++)
                {
                    int number = index + 1;
                    string slide = $"slide{number}.xml";
                    string image = $"page{number}.png";
                    types.Add(("ppt/slides/" + slide, "presentationml.slide"));
                    links.Add(Link(number + 1, "slide", "slides/" + slide));
                    slides.Add(new XElement(P + "sldId", new XAttribute("id", 255 + number),
                        new XAttribute(Rel + "id", LinkId(number + 1))));
                    using (Bitmap bitmap = document.Render(index, 2400, 150.0 / 72.0))
                    {
                        double scale = Math.Min(slideWidth / (double)bitmap.Width, slideHeight / (double)bitmap.Height);
                        int width = Math.Max(1, (int)Math.Round(bitmap.Width * scale));
                        int height = Math.Max(1, (int)Math.Round(bitmap.Height * scale));
                        XElement picture = SlidePicture(number, (slideWidth - width) / 2, (slideHeight - height) / 2, width, height);
                        WritePart(archive, "ppt/slides/" + slide, new XElement(P + "sld",
                            new XAttribute(XNamespace.Xmlns + "r", Rel),
                            new XElement(P + "cSld", SlideTree(picture)), new XElement(P + "clrMapOvr", new XElement(A + "masterClrMapping"))));
                        using (var png = new MemoryStream())
                        using (Stream target = archive.CreateEntry("ppt/media/" + image, CompressionLevel.NoCompression).Open())
                        {
                            bitmap.Save(png, ImageFormat.Png);
                            png.Position = 0;
                            png.CopyTo(target);
                        }
                    }
                    WriteLinks(archive, "ppt/slides/_rels/" + slide + ".rels",
                        new[] { Link(1, "slideLayout", "../slideLayouts/slideLayout1.xml"), Link(2, "image", "../media/" + image) });
                }

                WriteContentTypes(archive, types, png: true);
                WriteLinks(archive, "_rels/.rels", new[] { Link(1, "officeDocument", "ppt/presentation.xml") });
                WriteLinks(archive, "ppt/_rels/presentation.xml.rels", links);
                WritePart(archive, "ppt/presentation.xml", new XElement(P + "presentation",
                    new XAttribute(XNamespace.Xmlns + "r", Rel),
                    new XElement(P + "sldMasterIdLst", new XElement(P + "sldMasterId",
                        new XAttribute("id", 2_147_483_648L), new XAttribute(Rel + "id", LinkId(1)))),
                    slides,
                    new XElement(P + "sldSz", new XAttribute("cx", slideWidth), new XAttribute("cy", slideHeight),
                        new XAttribute("type", "screen16x9")),
                    new XElement(P + "notesSz", new XAttribute("cx", 6_858_000), new XAttribute("cy", 9_144_000))));
                WriteSlideTemplates(archive);
                return true;
            }));
        }

        private static XElement SlideTree(params XElement[] content)
        {
            return new XElement(P + "spTree",
                new XElement(P + "nvGrpSpPr", new XElement(P + "cNvPr", new XAttribute("id", 1), new XAttribute("name", "")),
                    new XElement(P + "cNvGrpSpPr"), new XElement(P + "nvPr")),
                new XElement(P + "grpSpPr"), content);
        }

        private static XElement SlidePicture(int pageNumber, int x, int y, int width, int height)
        {
            return new XElement(P + "pic",
                new XElement(P + "nvPicPr",
                    new XElement(P + "cNvPr", new XAttribute("id", 2), new XAttribute("name", "Página " + pageNumber),
                        new XAttribute("descr", "Imagen de la página " + pageNumber + " del PDF")),
                    new XElement(P + "cNvPicPr", new XElement(A + "picLocks", new XAttribute("noChangeAspect", 1))),
                    new XElement(P + "nvPr")),
                new XElement(P + "blipFill", new XElement(A + "blip", new XAttribute(Rel + "embed", LinkId(2))),
                    new XElement(A + "stretch", new XElement(A + "fillRect"))),
                new XElement(P + "spPr", new XElement(A + "xfrm",
                        new XElement(A + "off", new XAttribute("x", x), new XAttribute("y", y)),
                        new XElement(A + "ext", new XAttribute("cx", width), new XAttribute("cy", height))),
                    new XElement(A + "prstGeom", new XAttribute("prst", "rect"), new XElement(A + "avLst"))));
        }

        private static void WriteSlideTemplates(ZipArchive archive)
        {
            WritePart(archive, "ppt/slideMasters/slideMaster1.xml", new XElement(P + "sldMaster",
                new XAttribute(XNamespace.Xmlns + "r", Rel),
                new XElement(P + "cSld", SlideTree()),
                new XElement(P + "clrMap",
                    new XAttribute("bg1", "lt1"), new XAttribute("tx1", "dk1"), new XAttribute("bg2", "lt2"), new XAttribute("tx2", "dk2"),
                    Enumerable.Range(1, 6).Select(index => new XAttribute("accent" + index, "accent" + index)),
                    new XAttribute("hlink", "hlink"), new XAttribute("folHlink", "folHlink")),
                new XElement(P + "sldLayoutIdLst", new XElement(P + "sldLayoutId",
                    new XAttribute("id", 2_147_483_649L), new XAttribute(Rel + "id", LinkId(1))))));
            WriteLinks(archive, "ppt/slideMasters/_rels/slideMaster1.xml.rels",
                new[] { Link(1, "slideLayout", "../slideLayouts/slideLayout1.xml"), Link(2, "theme", "../theme/theme1.xml") });
            WritePart(archive, "ppt/slideLayouts/slideLayout1.xml", new XElement(P + "sldLayout",
                new XAttribute("type", "blank"), new XAttribute("preserve", 1), new XElement(P + "cSld", SlideTree()),
                new XElement(P + "clrMapOvr", new XElement(A + "masterClrMapping"))));
            WriteLinks(archive, "ppt/slideLayouts/_rels/slideLayout1.xml.rels", new[] { Link(1, "slideMaster", "../slideMasters/slideMaster1.xml") });
            WritePart(archive, "ppt/theme/theme1.xml", SlideTheme());
        }

        private static XElement SlideTheme()
        {
            string[] colors = { "dk1:182C32", "lt1:FFFFFF", "dk2:1F4146", "lt2:EFF4F5", "accent1:00695D", "accent2:327F8A",
                "accent3:E8A45A", "accent4:536B9E", "accent5:6B7880", "accent6:7A956B", "hlink:0657A1", "folHlink:5D3785" };
            var colorScheme = new XElement(A + "clrScheme", new XAttribute("name", "All-Star PDF"),
                colors.Select(color => new XElement(A + color.Substring(0, color.IndexOf(':')),
                    new XElement(A + "srgbClr", new XAttribute("val", color.Substring(color.IndexOf(':') + 1))))));
            var fontScheme = new XElement(A + "fontScheme", new XAttribute("name", "Arial"),
                new[] { "majorFont", "minorFont" }.Select(name => new XElement(A + name,
                    new XElement(A + "latin", new XAttribute("typeface", "Arial")),
                    new XElement(A + "ea", new XAttribute("typeface", "")), new XElement(A + "cs", new XAttribute("typeface", "")))));
            var formatScheme = new XElement(A + "fmtScheme", new XAttribute("name", "All-Star PDF"),
                new XElement(A + "fillStyleLst", Enumerable.Range(0, 3).Select(_ => ThemeFill())),
                new XElement(A + "lnStyleLst", new[] { 6350, 12700, 19050 }.Select(width =>
                    new XElement(A + "ln", new XAttribute("w", width), ThemeFill()))),
                new XElement(A + "effectStyleLst", Enumerable.Range(0, 3).Select(_ =>
                    new XElement(A + "effectStyle", new XElement(A + "effectLst")))),
                new XElement(A + "bgFillStyleLst", Enumerable.Range(0, 3).Select(_ => ThemeFill())));
            return new XElement(A + "theme", new XAttribute("name", "All-Star PDF"),
                new XElement(A + "themeElements", colorScheme, fontScheme, formatScheme));
        }

        private static XElement ThemeFill()
        {
            return new XElement(A + "solidFill", new XElement(A + "schemeClr", new XAttribute("val", "phClr")));
        }

        private static void WriteOfficePackage(string source, string destination, Action<ZipArchive> writer)
        {
            WriteOutput(destination, new[] { source }, temporary =>
            {
                using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
                using (var archive = new ZipArchive(stream, ZipArchiveMode.Create))
                    writer(archive);
            });
        }

        private static void WriteContentTypes(ZipArchive archive, IEnumerable<(string Part, string Type)> parts, bool png = false)
        {
            var root = new XElement(ContentTypes + "Types",
                new XElement(ContentTypes + "Default", new XAttribute("Extension", "rels"),
                    new XAttribute("ContentType", "application/vnd.openxmlformats-package.relationships+xml")),
                new XElement(ContentTypes + "Default", new XAttribute("Extension", "xml"), new XAttribute("ContentType", "application/xml")));
            if (png)
                root.Add(new XElement(ContentTypes + "Default", new XAttribute("Extension", "png"), new XAttribute("ContentType", "image/png")));
            root.Add(parts.Select(part => new XElement(ContentTypes + "Override",
                new XAttribute("PartName", "/" + part.Part), new XAttribute("ContentType", ContentTypeBase + part.Type + "+xml"))));
            WritePart(archive, "[Content_Types].xml", root);
        }

        private static XElement Link(int id, string type, string target)
        {
            return new XElement(PackageRel + "Relationship", new XAttribute("Id", LinkId(id)),
                new XAttribute("Type", OfficeRel + "/" + type), new XAttribute("Target", target));
        }

        private static string LinkId(int index) => "rId" + index.ToString(CultureInfo.InvariantCulture);

        private static void WriteLinks(ZipArchive archive, string name, IEnumerable<XElement> links)
        {
            WritePart(archive, name, new XElement(PackageRel + "Relationships", links));
        }

        private static void WritePart(ZipArchive archive, string name, XElement xml)
        {
            using (var writer = OpenXmlPart(archive, name))
                xml.Save(writer);
        }

        private static XmlWriter OpenXmlPart(ZipArchive archive, string name)
        {
            return XmlWriter.Create(archive.CreateEntry(name, CompressionLevel.Optimal).Open(),
                new XmlWriterSettings { Encoding = new UTF8Encoding(false), CloseOutput = true });
        }

        private static string SafeXmlText(string value)
        {
            var filtered = new StringBuilder(value.Length);
            for (int index = 0; index < value.Length; index++)
            {
                char current = value[index];
                if (XmlConvert.IsXmlChar(current))
                    filtered.Append(current);
                else if (char.IsHighSurrogate(current) && index + 1 < value.Length && char.IsLowSurrogate(value[index + 1]))
                    filtered.Append(current).Append(value[++index]);
            }
            return filtered.ToString();
        }

        private sealed partial class RenderDocument
        {
            internal string?[][] ReadTableRows(int pageIndex)
            {
                return WithTextPage(pageIndex, (page, bounds) =>
                {
                    var glyphs = new List<TableGlyph>();
                    bool spaceBefore = false;
                    int count = NativePdfText.FPDFText_CountChars(page);
                    for (int index = 0; index < count; index++)
                    {
                        uint unicode = NativePdfText.FPDFText_GetUnicode(page, index);
                        if (unicode == 0 || unicode > 0x10FFFF || unicode >= 0xD800 && unicode <= 0xDFFF)
                            continue;
                        string text = char.ConvertFromUtf32((int)unicode);
                        if (string.IsNullOrWhiteSpace(text))
                        {
                            spaceBefore = unicode != '\r' && unicode != '\n';
                            continue;
                        }
                        if (NativePdfText.FPDFText_GetCharOrigin(page, index, out double x, out double y) == 0 ||
                            NativePdfText.FPDFText_GetCharBox(page, index, out double left, out double right, out double bottom, out double top) == 0 ||
                            right < bounds.Left || left > bounds.Right || bottom > bounds.Top || top < bounds.Bottom ||
                            !Finite(x) || !Finite(y) || !Finite(left) || !Finite(right))
                            continue;
                        glyphs.Add(new TableGlyph(text, Math.Min(x, left), Math.Max(x, right), y, spaceBefore));
                        spaceBefore = false;
                    }

                    var rows = new List<List<TableCell>>();
                    List<TableGlyph>? currentRow = null;
                    double baseline = 0;
                    foreach (TableGlyph glyph in glyphs.OrderByDescending(entry => entry.Baseline))
                    {
                        if (currentRow == null || Math.Abs(glyph.Baseline - baseline) > 2.25)
                        {
                            if (currentRow != null)
                                rows.Add(FindCells(currentRow));
                            currentRow = new List<TableGlyph>();
                            baseline = glyph.Baseline;
                        }
                        currentRow.Add(glyph);
                    }
                    if (currentRow != null)
                        rows.Add(FindCells(currentRow));
                    if (rows.Count == 0)
                        return Array.Empty<string?[]>();

                    var anchor = rows.OrderByDescending(row => row.Count).First();
                    var boundaries = new double[Math.Max(0, anchor.Count - 1)];
                    for (int index = 0; index < boundaries.Length; index++)
                        boundaries[index] = (anchor[index].Right + anchor[index + 1].Left) / 2;
                    return rows.Select(row => AlignCells(row, boundaries)).ToArray();
                });
            }
        }

        private static List<TableCell> FindCells(List<TableGlyph> glyphs)
        {
            double[] widths = glyphs.Select(glyph => glyph.Right - glyph.Left).Where(width => width > 0).OrderBy(width => width).ToArray();
            double splitGap = Math.Max(12, widths.Length > 0 ? widths[widths.Length / 2] * 2.5 : 12);
            var cells = new List<TableCell>();
            var text = new StringBuilder();
            double left = 0, right = 0;
            foreach (TableGlyph glyph in glyphs.OrderBy(glyph => glyph.Left))
            {
                double gap = glyph.Left - right;
                if (text.Length > 0 && gap >= splitGap)
                {
                    cells.Add(new TableCell(text.ToString(), left, right));
                    text.Clear();
                }
                if (text.Length == 0)
                {
                    left = glyph.Left;
                    right = glyph.Right;
                }
                else if (glyph.SpaceBefore)
                    text.Append(' ');
                text.Append(glyph.Text);
                right = Math.Max(glyph.Right, right);
            }
            if (text.Length > 0)
                cells.Add(new TableCell(text.ToString(), left, right));
            return cells;
        }

        private static string?[] AlignCells(List<TableCell> row, double[] boundaries)
        {
            var cells = new string?[boundaries.Length + 1];
            int column = 0;
            foreach (TableCell cell in row)
            {
                while (column < boundaries.Length && cell.Left > boundaries[column])
                    column++;
                cells[column] = cells[column] == null ? cell.Text : cells[column] + " " + cell.Text;
            }
            return cells;
        }

        private static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);

        private readonly struct TableGlyph
        {
            internal TableGlyph(string text, double left, double right, double baseline, bool spaceBefore)
            {
                Text = text;
                Left = left;
                Right = right;
                Baseline = baseline;
                SpaceBefore = spaceBefore;
            }

            internal string Text { get; }
            internal double Left { get; }
            internal double Right { get; }
            internal double Baseline { get; }
            internal bool SpaceBefore { get; }
        }

        private readonly struct TableCell
        {
            internal TableCell(string text, double left, double right)
            {
                Text = text;
                Left = left;
                Right = right;
            }

            internal string Text { get; }
            internal double Left { get; }
            internal double Right { get; }
        }
    }
}
