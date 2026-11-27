using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using PdfSharp;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

namespace AllStarPdf;

internal static partial class PdfTools
{
    internal static void CropMargins(string source, string margins, string destination)
    {
        string[] values = margins.Split('/');
        if (values.Length != 1 && values.Length != 4)
            throw new ArgumentException("Escribe un margen en milímetros o cuatro en el orden superior / derecho / inferior / izquierdo.");

        double[] points = values.Select(value => ReadMeasurement(value, 0, 10_000) * 72 / 25.4).ToArray();

        using var document = OpenPdf(source, PdfDocumentOpenMode.Modify);
        for (int index = 0; index < document.PageCount; index++)
        {
            PdfPage page = document.Pages[index];
            double userUnit = page.Elements.ContainsKey("/UserUnit") ? page.Elements.GetReal("/UserUnit") : 1;
            if (!(userUnit > 0) || double.IsInfinity(userUnit))
                throw new InvalidDataException($"La escala de la página {index + 1} no es válida.");

            double top = points[0] / userUnit;
            double right = points.Length == 1 ? top : points[1] / userUnit;
            double bottom = points.Length == 1 ? top : points[2] / userUnit;
            double left = points.Length == 1 ? top : points[3] / userUnit;
            PdfRectangle media = page.MediaBoxReadOnly;
            PdfRectangle crop = page.EffectiveCropBoxReadOnly;
            double x1 = Math.Max(media.X1, crop.X1);
            double y1 = Math.Max(media.Y1, crop.Y1);
            double x2 = Math.Min(media.X2, crop.X2);
            double y2 = Math.Min(media.Y2, crop.Y2);
            (double minX, double minY, double maxX, double maxY) = NormalizeRotation(page.Rotate) switch
            {
                90 => (x1 + top, y1 + left, x2 - bottom, y2 - right),
                180 => (x1 + right, y1 + top, x2 - left, y2 - bottom),
                270 => (x1 + bottom, y1 + right, x2 - top, y2 - left),
                _ => (x1 + left, y1 + bottom, x2 - right, y2 - top)
            };
            if (maxX - minX < 1 || maxY - minY < 1)
                throw new ArgumentException($"Los márgenes dejan sin espacio visible a la página {index + 1}.");

            page.CropBox = new PdfRectangle(new XPoint(minX, minY), new XPoint(maxX, maxY));
        }

        WriteOutput(destination, new[] { source }, document.Save);
    }

    internal static void StampSignature(string source, string signatureImage, string destination)
    {
        using var stream = File.Open(signatureImage, FileMode.Open, FileAccess.Read, FileShare.Read);
        int orientation;
        using (Image metadata = LoadSupportedImage(stream, Path.GetFileName(signatureImage)))
            orientation = ReadImageOrientation(metadata);
        stream.Position = 0;

        using var document = OpenPdf(source, PdfDocumentOpenMode.Modify);
        document.SetRequiredVersion(14);
        using var signature = XImage.FromStream(stream);
        PdfPage page = document.Pages[document.PageCount - 1];
        using (var graphics = XGraphics.FromPdfPage(page, XGraphicsPdfPageOptions.Append))
        {
            XSize size = SetVisiblePageTransform(graphics, page);
            bool swapAxes = orientation >= 5;
            int width = swapAxes ? signature.PixelHeight : signature.PixelWidth;
            int height = swapAxes ? signature.PixelWidth : signature.PixelHeight;
            double scale = Math.Min(Math.Min(144, size.Width * 0.30) / width,
                Math.Min(64, size.Height * 0.20) / height);
            double margin = Math.Min(25, Math.Min(size.Width, size.Height) * 0.08);
            graphics.TranslateTransform(size.Width - margin - width * scale / 2,
                size.Height - margin - height * scale / 2);
            graphics.RotateTransform(GetImageRotation(orientation));
            if (IsImageMirrored(orientation))
                graphics.ScaleTransform(-1, 1);

            double imageWidth = signature.PixelWidth * scale;
            double imageHeight = signature.PixelHeight * scale;
            graphics.DrawImage(signature, -imageWidth / 2, -imageHeight / 2, imageWidth, imageHeight);
        }

        WriteOutput(destination, new[] { source, signatureImage }, document.Save);
    }

    internal static void AddText(string source, string parameters, string destination)
    {
        string[] values = parameters.Split(new[] { '|' }, 4);
        if (values.Length != 4 || !int.TryParse(values[0].Trim(), out int pageNumber))
            throw new ArgumentException("Usa página | x | y | texto. Ejemplo 1 | 12 | 25 | Revisado.");

        double xPercent = ReadMeasurement(values[1], 0, 95);
        double yPercent = ReadMeasurement(values[2], 0, 95);
        string text = values[3].Trim();
        if (text.Length < 1 || text.Length > 250 || text.Any(char.IsControl))
            throw new ArgumentException("Escribe un texto de una línea, con hasta 250 caracteres.");

        using var document = OpenPdf(source, PdfDocumentOpenMode.Modify);
        if (pageNumber < 1 || pageNumber > document.PageCount)
            throw new ArgumentException($"Escribe un número de página entre 1 y {document.PageCount}.");

        PdfPage page = document.Pages[pageNumber - 1];
        using (var graphics = XGraphics.FromPdfPage(page, XGraphicsPdfPageOptions.Append))
        {
            XSize size = SetVisiblePageTransform(graphics, page);
            double x = size.Width * xPercent / 100;
            double y = size.Height * yPercent / 100;
            var standardFont = new XFont("Arial", 12);
            double textWidth = graphics.MeasureString(text, standardFont).Width;
            double fontSize = Math.Min(12, Math.Min(size.Height - y, 12 * (size.Width - x) / Math.Max(1, textWidth)));
            if (fontSize < 4)
                throw new ArgumentException("El texto no cabe en esa posición. Elige otra posición o escribe un texto más corto.");

            graphics.DrawString(text, new XFont("Arial", fontSize), XBrushes.Black,
                new XRect(x, y, size.Width - x, size.Height - y), XStringFormats.TopLeft);
        }

        WriteOutput(destination, new[] { source }, document.Save);
    }

    private static double ReadMeasurement(string input, double minimum, double maximum)
    {
        if (!double.TryParse(input.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture, out double value) || double.IsNaN(value) || value < minimum || value > maximum)
            throw new ArgumentException($"Escribe valores numéricos entre {minimum} y {maximum}.");

        return value;
    }

    internal static void ComparePdfs(string first, string second, string destination)
    {
        const int renderSize = 1152;
        WriteOutput(destination, new[] { first, second }, path => WithRenderedDocument(first, original =>
        {
            using var modified = new RenderDocument(second);
            using var report = new PdfDocument();
            report.Info.Title = "Comparación visual de PDF";
            int pages = Math.Max(original.PageCount, modified.PageCount);
            for (int pageIndex = 0; pageIndex < pages; pageIndex++)
            {
                using Bitmap? left = pageIndex < original.PageCount ? original.Render(pageIndex, renderSize, 2) : null;
                using Bitmap? right = pageIndex < modified.PageCount ? modified.Render(pageIndex, renderSize, 2) : null;
                DrawComparisonPage(report, pageIndex, pages, left, right);
            }

            report.Save(path);
            return pages;
        }));
    }

    private static void DrawComparisonPage(PdfDocument report, int index, int total, Bitmap? left, Bitmap? right)
    {
        PdfPage page = report.AddPage();
        page.Size = PageSize.A4;
        page.Orientation = PageOrientation.Landscape;
        using var graphics = XGraphics.FromPdfPage(page);
        const double margin = 25;
        const double gap = 16;
        double width = (graphics.PageSize.Width - margin * 2 - gap) / 2;
        double height = graphics.PageSize.Height - 98;
        var first = DrawComparisonSide(graphics, left, "Primer PDF", new XRect(margin, 72, width, height));
        var second = DrawComparisonSide(graphics, right, "Segundo PDF", new XRect(margin + width + gap, 72, width, height));

        string status;
        var marker = new XPen(XColor.FromArgb(194, 37, 54), 1.15);
        if (left is null || right is null)
        {
            status = left is null ? "Página añadida" : "Página eliminada";
            graphics.DrawRectangle(marker, left is null ? second : first);
        }
        else if (left.Size != right.Size)
        {
            status = "Dimensiones de página diferentes";
            graphics.DrawRectangle(marker, first);
            graphics.DrawRectangle(marker, second);
        }
        else
        {
            List<Rectangle> changes = FindVisualChanges(left, right);
            status = changes.Count == 0 ? "Sin diferencias visuales detectadas" : "Diferencias visuales resaltadas";
            foreach (Rectangle change in changes)
            {
                foreach (XRect area in new[] { first, second })
                {
                    double scaleX = area.Width / left.Width;
                    double scaleY = area.Height / left.Height;
                    graphics.DrawRectangle(marker, area.X + change.X * scaleX, area.Y + change.Y * scaleY,
                        change.Width * scaleX, change.Height * scaleY);
                }
            }
        }

        var heading = new XFont("Arial", 14, XFontStyleEx.Bold);
        var detail = new XFont("Arial", 10);
        graphics.DrawString($"Comparación visual · Página {index + 1} de {total}", heading, XBrushes.Black, margin, 27);
        graphics.DrawString(status, detail, XBrushes.Black, margin, 45);
    }

    private static XRect DrawComparisonSide(XGraphics graphics, Bitmap? bitmap, string label, XRect bounds)
    {
        var font = new XFont("Arial", 10, XFontStyleEx.Bold);
        graphics.DrawString(label, font, XBrushes.Black, bounds.X, bounds.Y - 7);
        if (bitmap is null)
        {
            graphics.DrawRectangle(XPens.LightGray, bounds);
            graphics.DrawString("Sin página", font, XBrushes.Gray, bounds, XStringFormats.Center);
            return bounds;
        }

        double scale = Math.Min(bounds.Width / bitmap.Width, bounds.Height / bitmap.Height);
        double width = bitmap.Width * scale;
        double height = bitmap.Height * scale;
        var area = new XRect(bounds.X + (bounds.Width - width) / 2, bounds.Y, width, height);
        using var copy = (Bitmap)bitmap.Clone();
        using var image = XImage.FromGdiPlusImage(copy);
        graphics.DrawImage(image, area);
        graphics.DrawRectangle(XPens.LightGray, area);
        return area;
    }

    private static List<Rectangle> FindVisualChanges(Bitmap left, Bitmap right)
    {
        const int tile = 42;
        const int colorThreshold = 28;
        const int minimumPixels = 6;
        var bounds = new Rectangle(0, 0, left.Width, left.Height);
        var changes = new List<Rectangle>();
        int columns = (left.Width + tile - 1) / tile;
        var counts = new int[columns];
        var leftRow = new byte[left.Width * 4];
        var rightRow = new byte[right.Width * 4];

        BitmapData leftPixels = left.LockBits(bounds, ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
        try
        {
            BitmapData rightPixels = right.LockBits(bounds, ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
            try
            {
                for (int y = 0; y < left.Height; y++)
                {
                    Marshal.Copy(IntPtr.Add(leftPixels.Scan0, y * leftPixels.Stride), leftRow, 0, leftRow.Length);
                    Marshal.Copy(IntPtr.Add(rightPixels.Scan0, y * rightPixels.Stride), rightRow, 0, rightRow.Length);
                    for (int x = 0, pixel = 0; x < left.Width; x++, pixel += 4)
                    {
                        if (Math.Abs(leftRow[pixel] - rightRow[pixel]) > colorThreshold ||
                            Math.Abs(leftRow[pixel + 1] - rightRow[pixel + 1]) > colorThreshold ||
                            Math.Abs(leftRow[pixel + 2] - rightRow[pixel + 2]) > colorThreshold)
                            counts[x / tile]++;
                    }

                    if ((y + 1) % tile != 0 && y + 1 != left.Height)
                        continue;

                    for (int column = 0; column < columns; column++)
                    {
                        int x = column * tile;
                        int top = y / tile * tile;
                        if (counts[column] >= minimumPixels)
                            changes.Add(new Rectangle(x, top, Math.Min(tile, left.Width - x), y - top + 1));
                    }

                    Array.Clear(counts, 0, counts.Length);
                }
            }
            finally
            {
                right.UnlockBits(rightPixels);
            }
        }
        finally
        {
            left.UnlockBits(leftPixels);
        }

        return changes;
    }

    internal static void FillForm(string source, string fields, string destination)
    {
        Dictionary<string, string> values = ReadFieldAssignments(fields);
        using var document = OpenPdf(source, PdfDocumentOpenMode.Modify);
        PdfDictionary? form = document.Internals.Catalog.Elements.GetDictionary("/AcroForm");
        PdfArray? roots = form?.Elements.GetArray("/Fields");
        if (form is null || roots is null || roots.Elements.Count == 0)
            throw new InvalidDataException("El PDF no contiene campos de formulario interactivos.");
        if (form.Elements.ContainsKey("/XFA"))
            throw new InvalidDataException("El PDF contiene un formulario XFA. Esta herramienta admite formularios AcroForm.");

        var available = new List<EditableFormField>();
        CollectFormFields(roots, "", "", 0, available, new HashSet<PdfDictionary>());
        using var measurement = XGraphics.CreateMeasureContext(new XSize(1, 1), XGraphicsUnit.Point, XPageDirection.Downwards);
        foreach (var value in values)
        {
            EditableFormField[] matches = available.Where(field => field.Name == value.Key).ToArray();
            if (matches.Length == 0)
            {
                string examples = string.Join(", ", available.Select(field => field.Name).Distinct().Take(6));
                throw new ArgumentException(examples.Length == 0 ? $"No se encontró el campo «{value.Key}»." :
                    $"No se encontró el campo «{value.Key}». Puedes usar {examples}.");
            }
            if (matches.Length != 1)
                throw new InvalidDataException($"El formulario tiene varios campos con el nombre «{value.Key}».");

            EditableFormField field = matches[0];
            if ((field.Flags & 1) != 0)
                throw new InvalidDataException($"El campo «{field.Name}» es de solo lectura.");

            if (field.Type == "/Tx")
                SetTextFormField(document, measurement, field, value.Value);
            else if (field.Type == "/Btn" && (field.Flags & 0x18000) == 0)
                SetCheckboxFormField(field, value.Value);
            else
                throw new InvalidDataException($"El campo «{field.Name}» debe ser de texto o una casilla de verificación.");
        }

        if (!form.Elements.ContainsKey("/NeedAppearances"))
            form.Elements.SetBoolean("/NeedAppearances", false);
        WriteOutput(destination, new[] { source }, document.Save);
    }

    private static Dictionary<string, string> ReadFieldAssignments(string fields)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        using var reader = new StringReader(fields);
        string? line;
        while ((line = reader.ReadLine()) is not null)
        {
            if (string.IsNullOrWhiteSpace(line))
                continue;

            int separator = line.IndexOf('=');
            if (separator < 1 || string.IsNullOrWhiteSpace(line.Substring(0, separator)))
                throw new ArgumentException("Escribe el nombre y el valor de cada campo en una línea, con el formato campo=valor.");

            string name = line.Substring(0, separator).Trim();
            if (values.ContainsKey(name))
                throw new ArgumentException($"El campo «{name}» aparece más de una vez.");

            values.Add(name, line.Substring(separator + 1));
        }

        if (values.Count == 0)
            throw new ArgumentException("Escribe al menos un campo con el formato campo=valor.");

        return values;
    }

    private static void CollectFormFields(PdfArray entries, string parent, string inheritedType, int inheritedFlags,
        List<EditableFormField> fields, HashSet<PdfDictionary> visited)
    {
        for (int index = 0; index < entries.Elements.Count; index++)
        {
            PdfDictionary? entry = entries.Elements.GetDictionary(index);
            if (entry is null || !visited.Add(entry))
                continue;

            string shortName = entry.Elements.GetString("/T");
            string name = parent.Length == 0 ? shortName : parent + "." + shortName;
            string type = entry.Elements.GetName("/FT");
            if (type.Length == 0)
                type = inheritedType;
            int flags = entry.Elements.ContainsKey("/Ff") ? entry.Elements.GetInteger("/Ff") : inheritedFlags;
            var widgets = new List<PdfDictionary>();
            if (entry.Elements.GetName("/Subtype") == "/Widget")
                widgets.Add(entry);

            PdfArray? kids = entry.Elements.GetArray("/Kids");
            if (kids is not null)
            {
                for (int childIndex = 0; childIndex < kids.Elements.Count; childIndex++)
                {
                    PdfDictionary? child = kids.Elements.GetDictionary(childIndex);
                    if (child?.Elements.GetName("/Subtype") == "/Widget" && child.Elements.GetString("/T").Length == 0)
                    {
                        widgets.Add(child);
                        visited.Add(child);
                    }
                }
                CollectFormFields(kids, name, type, flags, fields, visited);
            }

            if (name.Length > 0 && type.Length > 0 && widgets.Count > 0)
                fields.Add(new EditableFormField(name, type, flags, entry, widgets));
        }
    }

    private static void SetTextFormField(PdfDocument document, XGraphics measurement, EditableFormField field, string value)
    {
        int maximumLength = field.Dictionary.Elements.GetInteger("/MaxLen");
        if (maximumLength > 0 && value.Length > maximumLength)
            throw new ArgumentException($"El campo «{field.Name}» admite como máximo {maximumLength} caracteres.");
        if (value.Any(char.IsControl))
            throw new ArgumentException($"El valor del campo «{field.Name}» contiene caracteres de control.");

        string displayed = (field.Flags & 0x2000) == 0 ? value : new string('•', value.Length);
        string encoded;
        try
        {
            var encoding = Encoding.GetEncoding(1252, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
            encoded = BitConverter.ToString(encoding.GetBytes(displayed)).Replace("-", "");
        }
        catch (EncoderFallbackException error)
        {
            throw new ArgumentException($"El campo «{field.Name}» contiene caracteres fuera del alfabeto latino compatible.", error);
        }

        field.Dictionary.Elements.SetString("/V", value);
        field.Dictionary.Elements.Remove("/RV");
        double referenceWidth = Math.Max(1, measurement.MeasureString(displayed, new XFont("Arial", 10)).Width);
        foreach (PdfDictionary widget in field.Widgets)
        {
            PdfRectangle rectangle = widget.Elements.GetRectangle("/Rect", false);
            double width = rectangle.Width;
            double height = rectangle.Height;
            if (width <= 2 || height <= 2)
                throw new InvalidDataException($"El área visible del campo «{field.Name}» no es válida.");

            double size = Math.Min(12, Math.Min(height * 0.70, (width - 4) * 10 / referenceWidth));
            if (displayed.Length > 0 && size < 3)
                throw new ArgumentException($"El valor no cabe en el campo «{field.Name}».");

            var font = new PdfDictionary(document);
            font.Elements.SetName("/Type", "/Font");
            font.Elements.SetName("/Subtype", "/Type1");
            font.Elements.SetName("/BaseFont", "/Helvetica");
            font.Elements.SetName("/Encoding", "/WinAnsiEncoding");
            var fonts = new PdfDictionary(document);
            fonts.Elements["/Helv"] = font;
            var resources = new PdfDictionary(document);
            resources.Elements["/Font"] = fonts;
            var appearance = new PdfDictionary(document);
            appearance.Elements.SetName("/Type", "/XObject");
            appearance.Elements.SetName("/Subtype", "/Form");
            appearance.Elements.SetRectangle("/BBox", new PdfRectangle(new XPoint(0, 0), new XPoint(width, height)));
            appearance.Elements["/Resources"] = resources;
            double baseline = (height - size) / 2 + size * 0.20;
            string instructions = FormattableString.Invariant(
                $"/Tx BMC q 0 0 {width:0.####} {height:0.####} re W n BT /Helv {Math.Max(1, size):0.####} Tf 0 g 2 {baseline:0.####} Td <{encoded}> Tj ET Q EMC");
            appearance.CreateStream(Encoding.ASCII.GetBytes(instructions));
            document.Internals.AddObject(appearance);

            PdfDictionary appearances = widget.Elements.GetDictionary("/AP") ?? new PdfDictionary(document);
            widget.Elements["/AP"] = appearances;
            appearances.Elements.SetReference("/N", appearance);
        }
    }

    private static void SetCheckboxFormField(EditableFormField field, string value)
    {
        bool check = value.Trim().ToLowerInvariant() switch
        {
            "sí" or "si" or "true" or "1" => true,
            "no" or "false" or "0" => false,
            _ => throw new ArgumentException($"Usa sí o no como valor de la casilla «{field.Name}».")
        };

        string? selected = null;
        foreach (PdfDictionary widget in field.Widgets)
        {
            PdfDictionary? states = widget.Elements.GetDictionary("/AP")?.Elements.GetDictionary("/N");
            string[] onStates = states?.Elements.KeyNames.Select(key => key.Value).Where(key => key != "/Off").ToArray()
                ?? Array.Empty<string>();
            if (states is null || !states.Elements.ContainsKey("/Off") || onStates.Length != 1)
                throw new InvalidDataException($"La casilla «{field.Name}» no tiene estados de apariencia compatibles.");

            if (check && selected is null)
                selected = onStates[0];
            widget.Elements.SetName("/AS", check && selected == onStates[0] ? selected : "/Off");
        }

        field.Dictionary.Elements.SetName("/V", selected ?? "/Off");
    }

    private sealed class EditableFormField
    {
        internal EditableFormField(string name, string type, int flags, PdfDictionary dictionary, List<PdfDictionary> widgets)
        {
            Name = name;
            Type = type;
            Flags = flags;
            Dictionary = dictionary;
            Widgets = widgets;
        }

        internal string Name { get; }
        internal string Type { get; }
        internal int Flags { get; }
        internal PdfDictionary Dictionary { get; }
        internal List<PdfDictionary> Widgets { get; }
    }
}
