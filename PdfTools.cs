using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using PdfSharp.Pdf.Security;

namespace AllStarPdf;

internal static partial class PdfTools
{
    internal static void Merge(string[] sources, string destination)
    {
        if (sources.Length < 2)
            throw new ArgumentException("Selecciona al menos dos archivos PDF para unirlos.");

        using var result = new PdfDocument();
        foreach (string source in sources)
        {
            using var document = OpenPdf(source, PdfDocumentOpenMode.Import);
            IncludeVersion(result, document);
            foreach (PdfPage page in document.Pages)
                result.AddPage(page);
        }

        WriteOutput(destination, sources, result.Save);
    }

    internal static void SelectPages(string source, string range, string destination) =>
        SaveOrderedSelection(source, range, destination, requireAllPages: false);

    internal static void ReorderPages(string source, string range, string destination) =>
        SaveOrderedSelection(source, range, destination, requireAllPages: true);

    private static void SaveOrderedSelection(string source, string range, string destination, bool requireAllPages)
    {
        // A full permutation can keep the original document catalog and its references.
        using var stream = File.Open(source, FileMode.Open, FileAccess.Read, FileShare.Read);
        using var document = OpenPdf(source, PdfDocumentOpenMode.Import, stream: stream);
        List<int> selected = ParsePageRange(range, document.PageCount);
        if (requireAllPages && selected.Count != document.PageCount)
            throw new ArgumentException($"Para reordenar el PDF, indica sus {document.PageCount} páginas una vez cada una.");

        if (selected.Count == document.PageCount)
        {
            stream.Position = 0;
            using var result = OpenPdf(source, PdfDocumentOpenMode.Modify, stream: stream);
            var order = Enumerable.Range(0, result.PageCount).ToList();
            for (int position = 0; position < selected.Count; position++)
            {
                int oldIndex = order.IndexOf(selected[position], position);
                if (oldIndex == position)
                    continue;

                result.Pages.MovePage(oldIndex, position);
                order.RemoveAt(oldIndex);
                order.Insert(position, selected[position]);
            }

            WriteOutput(destination, new[] { source }, result.Save);
            return;
        }

        SavePages(source, document, selected, destination);
    }

    internal static void ExcludePages(string source, string range, string destination)
    {
        using var document = OpenPdf(source, PdfDocumentOpenMode.Import);
        var excluded = new HashSet<int>(ParsePageRange(range, document.PageCount));
        if (excluded.Count == document.PageCount)
            throw new ArgumentException("El PDF de salida debe conservar al menos una página.");

        IEnumerable<int> selected = Enumerable.Range(0, document.PageCount)
            .Where(index => !excluded.Contains(index));
        SavePages(source, document, selected, destination);
    }

    internal static void Rotate(string[] sources, int degrees, string outputDirectory)
    {
        int rotation = NormalizeRotation(degrees);
        if (rotation != 90 && rotation != 180 && rotation != 270)
            throw new ArgumentException("Selecciona un giro de 90°, 180° o 270°.");
        if (sources.Length == 0)
            throw new ArgumentException("Selecciona al menos un archivo PDF para girarlo.");

        foreach (string source in sources)
        {
            using var document = OpenPdf(source, PdfDocumentOpenMode.Modify);
            foreach (PdfPage page in document.Pages)
                page.Rotate = NormalizeRotation(NormalizeRotation(page.Rotate) + rotation);

            string name = Path.GetFileNameWithoutExtension(source) + "-girado.pdf";
            string destination = AvailableOutput(outputDirectory, name);
            WriteOutput(destination, sources, document.Save, replaceExisting: false);
        }
    }

    internal static void Split(string source, string outputDirectory)
    {
        using var document = OpenPdf(source, PdfDocumentOpenMode.Import);
        string name = Path.GetFileNameWithoutExtension(source);
        string format = "D" + document.PageCount.ToString(CultureInfo.InvariantCulture).Length;

        for (int pageIndex = 0; pageIndex < document.PageCount; pageIndex++)
        {
            string pageNumber = (pageIndex + 1).ToString(format, CultureInfo.InvariantCulture);
            string destination = AvailableOutput(outputDirectory, $"{name}-página-{pageNumber}.pdf");
            SavePages(source, document, new[] { pageIndex }, destination, replaceExisting: false);
        }
    }

    internal static bool Compress(string source, string destination)
    {
        using var sourceStream = File.Open(source, FileMode.Open, FileAccess.Read, FileShare.Read);
        using var document = OpenPdf(source, PdfDocumentOpenMode.Modify, stream: sourceStream);
        document.Options.FlateEncodeMode = PdfFlateEncodeMode.BestCompression;
        document.Options.CompressContentStreams = true;

        // Encode only unfiltered streams. Existing image encodings and color data remain intact.
        foreach (PdfObject item in document.Internals.GetAllObjects())
        {
            if (item is not PdfDictionary dictionary || dictionary.Stream is not { Length: > 128 } stream ||
                dictionary.Elements.ContainsKey("/Filter") || dictionary.Elements.ContainsKey("/DecodeParms"))
                continue;

            string type = dictionary.Elements.GetName("/Type");
            if (type == "/Metadata" || type == "/XRef" || type == "/ObjStm")
                continue;

            byte[] original = stream.Value;
            stream.Zip();
            if (stream.Length + 24L >= original.Length)
            {
                stream.Value = original;
                dictionary.Elements.Remove("/Filter");
            }
        }

        bool reduced = false;
        WriteOutput(destination, new[] { source }, temporary =>
        {
            document.Save(temporary);
            reduced = new FileInfo(temporary).Length < sourceStream.Length;
            if (!reduced)
            {
                sourceStream.Position = 0;
                using var destinationStream = File.Create(temporary);
                sourceStream.CopyTo(destinationStream);
            }
        });
        return reduced;
    }

    internal static void Protect(string source, string password, string destination)
    {
        if (string.IsNullOrWhiteSpace(password))
            throw new ArgumentException("Escribe una contraseña para proteger el PDF.");
        if (Encoding.UTF8.GetByteCount(password) > 127)
            throw new ArgumentException("La contraseña excede el límite del formato PDF. Usa una más corta.");

        using var document = OpenPdf(source, PdfDocumentOpenMode.Modify);
        document.SecurityHandler.SetEncryptionToV5();
        document.SecuritySettings.UserPassword = password;
        document.SecuritySettings.OwnerPassword = password;
        WriteOutput(destination, new[] { source }, document.Save);
    }

    internal static void Unlock(string source, string password, string destination)
    {
        if (string.IsNullOrEmpty(password))
            throw new ArgumentException("Escribe la contraseña de propietario del PDF.");

        using var document = OpenPdf(source, PdfDocumentOpenMode.Modify, password);
        document.SecurityHandler.SetEncryptionToNoneAndResetPasswords();
        WriteOutput(destination, new[] { source }, document.Save);
    }

    internal static void AddPageNumbers(string source, string destination)
    {
        using var document = OpenPdf(source, PdfDocumentOpenMode.Modify);
        for (int index = 0; index < document.PageCount; index++)
        {
            using var graphics = XGraphics.FromPdfPage(document.Pages[index], XGraphicsPdfPageOptions.Append);
            XSize size = SetVisiblePageTransform(graphics, document.Pages[index]);
            double fontSize = Math.Min(11, Math.Min(size.Width, size.Height) * 0.08);
            var font = new XFont("Arial", fontSize, XFontStyleEx.Regular);
            double baseline = size.Height - Math.Min(24, size.Height * 0.12);
            string number = (index + 1).ToString(CultureInfo.InvariantCulture);
            double textWidth = graphics.MeasureString(number, font).Width;
            graphics.DrawString(number, font, XBrushes.Black, (size.Width - textWidth) / 2, baseline);
        }

        WriteOutput(destination, new[] { source }, document.Save);
    }

    internal static void AddWatermark(string source, string text, string destination)
    {
        text = text?.Trim() ?? string.Empty;
        if (text.Length == 0 || text.Length > 120 || text.Any(char.IsControl))
            throw new ArgumentException("Escribe una marca de agua de una línea, con hasta 120 caracteres.");

        using var document = OpenPdf(source, PdfDocumentOpenMode.Modify);
        document.SetRequiredVersion(14); // Transparency was introduced in PDF 1.4.
        var referenceFont = new XFont("Arial", 36, XFontStyleEx.Bold);
        var brush = new XSolidBrush(XColor.FromArgb(72, 61, 84, 111));
        foreach (PdfPage page in document.Pages)
        {
            using var graphics = XGraphics.FromPdfPage(page, XGraphicsPdfPageOptions.Append);
            XSize size = SetVisiblePageTransform(graphics, page);
            double referenceWidth = Math.Max(1, graphics.MeasureString(text, referenceFont).Width);
            double maxWidth = Math.Min(size.Width * 0.8, size.Height * 1.25);
            var font = new XFont("Arial", Math.Min(52, 36 * maxWidth / referenceWidth), XFontStyleEx.Bold);
            var center = new XPoint(size.Width / 2, size.Height / 2);
            graphics.RotateAtTransform(-32, center);
            var area = new XRect(0, 0, size.Width, size.Height);
            graphics.DrawString(text, font, brush, area, XStringFormats.Center);
        }

        WriteOutput(destination, new[] { source }, document.Save);
    }

    private static XSize SetVisiblePageTransform(XGraphics graphics, PdfPage page)
    {
        PdfRectangle media = page.MediaBoxReadOnly;
        PdfRectangle crop = page.EffectiveCropBoxReadOnly;
        double left = Math.Max(media.X1, crop.X1);
        double right = Math.Min(media.X2, crop.X2);
        double bottom = Math.Max(media.Y1, crop.Y1);
        double top = Math.Min(media.Y2, crop.Y2);
        if (right <= left || top <= bottom)
            throw new InvalidDataException("Una página del PDF tiene unas dimensiones no válidas.");

        // PDFsharp's drawing coordinates use the media height and point downwards.
        // Translate and rotate that canvas so the overlay follows the visible crop box.
        double mediaHeight = page.Height.Point;
        int rotation = NormalizeRotation(page.Rotate);
        XMatrix transform = rotation switch
        {
            90 => new XMatrix(0, -1, 1, 0, left, mediaHeight - bottom),
            180 => new XMatrix(-1, 0, 0, -1, right, mediaHeight - bottom),
            270 => new XMatrix(0, 1, -1, 0, right, mediaHeight - top),
            _ => new XMatrix(1, 0, 0, 1, left, mediaHeight - top)
        };
        graphics.MultiplyTransform(transform);
        return rotation == 90 || rotation == 270
            ? new XSize(top - bottom, right - left)
            : new XSize(right - left, top - bottom);
    }

    private static int NormalizeRotation(int degrees) => (degrees % 360 + 360) % 360;

    private static PdfDocument OpenPdf(string source, PdfDocumentOpenMode mode, string? password = null,
        Stream? stream = null)
    {
        PdfDocument document;
        try
        {
            if (stream is not null)
                document = PdfReader.Open(stream, password, mode);
            else if (password is null)
                document = PdfReader.Open(source, mode);
            else
                document = PdfReader.Open(source, password, mode);
        }
        catch (PdfReaderException exception)
        {
            string name = Path.GetFileName(source);
            string message = exception.Message;
            if (message.IndexOf("owner password", StringComparison.OrdinalIgnoreCase) >= 0)
                throw new InvalidDataException($"«{name}» requiere la contraseña de propietario.", exception);
            if (message.IndexOf("password", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                string reason = password is null ? "está protegido con contraseña" : "no se pudo abrir con esa contraseña";
                throw new InvalidDataException($"«{name}» {reason}.", exception);
            }

            throw new InvalidDataException($"No se pudo leer «{name}». El PDF puede estar dañado o usar un formato no compatible.", exception);
        }

        // PDFsharp resets the active encryption on open. Detect its original dictionary so normal
        // editing cannot silently remove encryption from files with an empty opening password.
        if (password is null && document.Internals.GetAllObjects().Any(item => item is PdfStandardSecurityHandler))
        {
            document.Dispose();
            throw new InvalidDataException($"«{Path.GetFileName(source)}» está protegido. Desbloquéalo primero.");
        }

        if (document.PageCount == 0)
        {
            document.Dispose();
            throw new InvalidDataException($"«{Path.GetFileName(source)}» no contiene páginas.");
        }

        return document;
    }

    private static void SavePages(string source, PdfDocument input, IEnumerable<int> pageIndices,
        string destination, bool replaceExisting = true)
    {
        using var result = new PdfDocument();
        IncludeVersion(result, input);
        foreach (int index in pageIndices)
            result.AddPage(input.Pages[index]);

        WriteOutput(destination, new[] { source }, result.Save, replaceExisting);
    }

    private static void IncludeVersion(PdfDocument destination, PdfDocument source)
    {
        if (source.Version > destination.Version)
            destination.Version = source.Version;
    }

    private static List<int> ParsePageRange(string range, int pageCount)
    {
        if (string.IsNullOrWhiteSpace(range))
            throw new ArgumentException("Escribe las páginas con un formato como 1, 3-5, 8.");

        var indices = new List<int>();
        var seen = new HashSet<int>();
        foreach (string token in range.Split(','))
        {
            string[] ends = token.Trim().Split('-', '–');
            int start = ReadPageNumber(ends[0], pageCount);
            int end = ends.Length switch
            {
                1 => start,
                2 => ReadPageNumber(ends[1], pageCount),
                _ => throw new ArgumentException($"El rango «{token.Trim()}» no es válido. Usa un formato como 2-5.")
            };

            int step = start <= end ? 1 : -1;
            for (int page = start; ; page += step)
            {
                if (!seen.Add(page))
                    throw new ArgumentException($"La página {page} aparece más de una vez en la selección.");

                indices.Add(page - 1);
                if (page == end)
                    break;
            }
        }

        return indices;
    }

    private static int ReadPageNumber(string value, int pageCount)
    {
        if (!int.TryParse(value.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int page) ||
            page < 1 || page > pageCount)
            throw new ArgumentException($"Escribe números de página entre 1 y {pageCount} con un formato como 1, 3-5.");

        return page;
    }

    private static string AvailableOutput(string directory, string fileName)
    {
        if (!Directory.Exists(directory))
            throw new DirectoryNotFoundException("La carpeta de destino no existe.");

        string path = Path.Combine(directory, fileName);
        string name = Path.GetFileNameWithoutExtension(fileName);
        string extension = Path.GetExtension(fileName);
        for (int suffix = 2; File.Exists(path) || Directory.Exists(path); suffix++)
            path = Path.Combine(directory, $"{name} ({suffix}){extension}");

        return path;
    }

    private static void WriteOutput(string destination, IEnumerable<string> sources, Action<string> writer,
        bool replaceExisting = true)
    {
        destination = Path.GetFullPath(destination);
        string directory = Path.GetDirectoryName(destination) ??
            throw new ArgumentException("Selecciona una carpeta de destino válida.");
        if (!Directory.Exists(directory))
            throw new DirectoryNotFoundException("La carpeta de destino no existe.");

        RejectSourceOverwrite(destination, sources);
        string temporary = Path.Combine(directory, $".all-star-pdf-{Guid.NewGuid():N}.tmp");
        try
        {
            writer(temporary);
            if (replaceExisting && File.Exists(destination))
            {
                RejectSourceOverwrite(destination, sources);
                File.Replace(temporary, destination, null);
            }
            else
            {
                File.Move(temporary, destination);
            }
        }
        finally
        {
            try { File.Delete(temporary); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    private static void RejectSourceOverwrite(string destination, IEnumerable<string> sources)
    {
        FileIdentity? destinationIdentity = File.Exists(destination) ? GetFileIdentity(destination) : null;
        foreach (string source in sources)
        {
            if (string.Equals(Path.GetFullPath(source), destination, StringComparison.OrdinalIgnoreCase) ||
                destinationIdentity is { } identity && GetFileIdentity(source) is { } sourceIdentity &&
                identity.Volume == sourceIdentity.Volume && identity.IndexHigh == sourceIdentity.IndexHigh &&
                identity.IndexLow == sourceIdentity.IndexLow)
                throw new IOException("Elige un archivo de salida diferente para conservar el original.");
        }
    }

    private static FileIdentity? GetFileIdentity(string path)
    {
        // Check links and alternate Windows paths in addition to the ordinary path comparison.
        using var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return GetFileInformationByHandle(stream.SafeFileHandle, out FileIdentity identity) ? identity : null;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetFileInformationByHandle(SafeFileHandle handle, out FileIdentity information);

    [StructLayout(LayoutKind.Sequential)]
    private struct FileIdentity
    {
        public uint Attributes;
        public System.Runtime.InteropServices.ComTypes.FILETIME CreationTime;
        public System.Runtime.InteropServices.ComTypes.FILETIME AccessTime;
        public System.Runtime.InteropServices.ComTypes.FILETIME WriteTime;
        public uint Volume;
        public uint SizeHigh;
        public uint SizeLow;
        public uint LinkCount;
        public uint IndexHigh;
        public uint IndexLow;
    }
}
