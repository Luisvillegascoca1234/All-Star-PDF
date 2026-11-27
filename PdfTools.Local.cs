using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using PdfSharp.Pdf.Signatures;

namespace AllStarPdf;

internal static partial class PdfTools
{
    internal static void SplitRanges(string source, string groups, string outputDirectory)
    {
        if (string.IsNullOrWhiteSpace(groups))
        {
            Split(source, outputDirectory);
            return;
        }

        using var document = OpenPdf(source, PdfDocumentOpenMode.Import);
        var selections = groups.Split('/').Select(group => ParsePageRange(group, document.PageCount)).ToArray();
        string name = Path.GetFileNameWithoutExtension(source);
        for (int index = 0; index < selections.Length; index++)
        {
            string destination = AvailableOutput(outputDirectory, $"{name}-parte-{index + 1:D2}.pdf");
            SavePages(source, document, selections[index], destination, replaceExisting: false);
        }
    }

    internal static void Repair(string source, string destination)
    {
        string tool = QpdfExecutable();
        CheckQpdfEncryption(tool, source);
        WriteOutput(destination, new[] { source }, temporary =>
        {
            int exitCode = RunLocalUtility(tool, 180000, Path.GetFullPath(source), temporary);
            if ((exitCode != 0 && exitCode != 3) || !File.Exists(temporary) ||
                RunLocalUtility(tool, 180000, "--check", temporary) != 0)
                throw new InvalidDataException("No se pudo reconstruir una estructura PDF válida a partir de este archivo.");

            _ = GetPreviewPageCount(temporary);
        });
    }

    internal static bool CompressWithProfile(string source, string destination, int profile)
    {
        string tool = QpdfExecutable(required: profile != 0);
        if (!File.Exists(tool))
            return Compress(source, destination);
        CheckQpdfEncryption(tool, source);
        var options = new List<string> { "--object-streams=generate", "--compression-level=9", "--recompress-flate" };
        switch (profile)
        {
            case 0: break;
            case 1: options.AddRange(new[] { "--optimize-images", "--jpeg-quality=83" }); break;
            case 2: options.AddRange(new[] { "--optimize-images", "--jpeg-quality=62" }); break;
            default: throw new ArgumentException("Selecciona un nivel de compresión válido.");
        }

        using var original = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read);
        bool reduced = false;
        WriteOutput(destination, new[] { source }, temporary =>
        {
            var arguments = options.Concat(new[] { Path.GetFullPath(source), temporary }).ToArray();
            int exitCode = RunLocalUtility(tool, 180000, arguments);
            if (!File.Exists(temporary) || (exitCode != 0 &&
                (exitCode != 3 || RunLocalUtility(tool, 180000, "--check", temporary) != 0)))
                throw new InvalidDataException("No se pudo comprimir el PDF. Si está dañado, prueba Reparar PDF.");
            reduced = new FileInfo(temporary).Length < original.Length;
            if (reduced)
            {
                _ = GetPreviewPageCount(temporary);
                return;
            }

            using var output = File.Create(temporary);
            original.CopyTo(output);
        });
        return reduced;
    }

    private static string QpdfExecutable(bool required = true)
    {
        string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "qpdf", "qpdf.exe");
        if (required && !File.Exists(path))
            throw new InvalidOperationException("Falta el módulo QPDF. Extrae el ZIP completo en una carpeta.");
        return path;
    }

    private static void CheckQpdfEncryption(string tool, string source)
    {
        // --is-encrypted returns 0 when encrypted and 2 for unencrypted files or errors.
        int result = RunLocalUtility(tool, 30000, "--is-encrypted", Path.GetFullPath(source));
        if (result == 0)
            throw new InvalidDataException("El documento está cifrado. Desbloquéalo con su contraseña antes de continuar.");
        if (result != 2)
            throw new InvalidDataException("No se pudo examinar la protección del documento PDF.");
    }

    private static int RunLocalUtility(string executable, int timeout, params string[] arguments)
    {
        var settings = new ProcessStartInfo(executable, string.Join(" ", arguments.Select(EscapeWindowsArgument)))
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            WorkingDirectory = Path.GetDirectoryName(executable) ?? AppDomain.CurrentDomain.BaseDirectory
        };
        try
        {
            using var process = Process.Start(settings) ?? throw new InvalidOperationException("No se pudo iniciar la herramienta local.");
            process.OutputDataReceived += (_, _) => { };
            process.ErrorDataReceived += (_, _) => { };
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            if (!process.WaitForExit(timeout))
            {
                try { process.Kill(); }
                catch (InvalidOperationException) { }
                throw new IOException("La herramienta local superó el tiempo de procesamiento.");
            }
            process.WaitForExit();
            return process.ExitCode;
        }
        catch (System.ComponentModel.Win32Exception exception)
        {
            throw new InvalidOperationException("No se pudo iniciar el componente local. Comprueba su instalación.", exception);
        }
    }

    private static string EscapeWindowsArgument(string argument) =>
        "\"" + Regex.Replace(argument, "(\\\\*)(\"|$)", match =>
            match.Groups[1].Value + match.Groups[1].Value + (match.Groups[2].Value == "\"" ? "\\\"" : "")) + "\"";

    internal static void SignWithCertificate(string source, string certificateFile, string password, string destination)
    {
        X509Certificate2 certificate;
        try
        {
            certificate = new X509Certificate2(certificateFile, password, X509KeyStorageFlags.EphemeralKeySet);
        }
        catch (CryptographicException exception)
        {
            throw new InvalidDataException("No se pudo abrir el certificado. Comprueba que sea un PFX/P12 válido y verifica su contraseña.", exception);
        }

        using (certificate)
        using (var document = OpenPdf(source, PdfDocumentOpenMode.Modify))
        {
            if (!certificate.HasPrivateKey)
                throw new InvalidDataException("El certificado PFX/P12 debe incluir su clave privada.");
            DateTime now = DateTime.Now;
            if (now < certificate.NotBefore || now > certificate.NotAfter)
                throw new InvalidDataException("El certificado todavía no es válido o ya venció.");
            if (document.Internals.GetAllObjects().OfType<PdfDictionary>()
                .Any(dictionary => dictionary.Elements.ContainsKey("/ByteRange") && dictionary.Elements.ContainsKey("/Contents")))
                throw new InvalidDataException("El PDF ya tiene una firma digital. Se necesita firma incremental para conservarla.");

            var options = new DigitalSignatureOptions { PageIndex = 0, AppName = "All-Star PDF" };
            _ = DigitalSignatureHandler.ForDocument(document, new PdfSharpDefaultSigner(certificate, PdfMessageDigestType.SHA256), options);
            WriteOutput(destination, new[] { source, certificateFile }, document.Save);
        }
    }

    internal static void Redact(string source, string parameters, string destination)
    {
        // Build an independent PDF from flattened pixels so original text, objects and metadata cannot be recovered from the output.
        using var original = OpenPdf(source, PdfDocumentOpenMode.Import);
        var regions = ParseRedactionRegions(parameters, original.PageCount);
        WriteOutput(destination, new[] { source }, temporary =>
        {
            WithRenderedDocument(source, renderer =>
            {
                if (renderer.PageCount != original.PageCount)
                    throw new InvalidDataException("No se pudo verificar la correspondencia de las páginas para la censura.");
                using var result = new PdfDocument();
                for (int index = 0; index < renderer.PageCount; index++)
                {
                    using Bitmap bitmap = renderer.Render(index, MaximumRenderDimension, 180.0 / 72.0);
                    if (regions.TryGetValue(index, out var pageRegions))
                    {
                        using var painter = Graphics.FromImage(bitmap);
                        foreach (RectangleF area in pageRegions)
                        {
                            int left = (int)Math.Floor(area.Left * bitmap.Width);
                            int top = (int)Math.Floor(area.Top * bitmap.Height);
                            int right = (int)Math.Ceiling(area.Right * bitmap.Width);
                            int bottom = (int)Math.Ceiling(area.Bottom * bitmap.Height);
                            painter.FillRectangle(Brushes.Black, Rectangle.FromLTRB(left, top, right, bottom));
                        }
                    }

                    PdfPage sourcePage = original.Pages[index];
                    PdfRectangle crop = sourcePage.EffectiveCropBoxReadOnly;
                    bool rotated = NormalizeRotation(sourcePage.Rotate) % 180 != 0;
                    PdfPage page = result.AddPage();
                    page.Width = XUnit.FromPoint(rotated ? crop.Height : crop.Width);
                    page.Height = XUnit.FromPoint(rotated ? crop.Width : crop.Height);
                    using var image = XImage.FromGdiPlusImage(bitmap);
                    using var canvas = XGraphics.FromPdfPage(page);
                    canvas.DrawImage(image, 0, 0, page.Width.Point, page.Height.Point);
                }

                result.Save(temporary);
                return renderer.PageCount;
            });
        });
    }

    internal static Dictionary<int, List<RectangleF>> ParseRedactionRegions(string text, int pageCount)
    {
        var result = new Dictionary<int, List<RectangleF>>();
        foreach (string line in text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
        {
            if (string.IsNullOrWhiteSpace(line))
                continue;
            string[] values = line.Split('/');
            if (values.Length != 5)
                throw new ArgumentException("Escribe cada zona como página / izquierda / arriba / ancho / alto.");
            int index = ReadPageNumber(values[0], pageCount) - 1;
            float left = RedactionPercentage(values[1]), top = RedactionPercentage(values[2]);
            float width = RedactionPercentage(values[3]), height = RedactionPercentage(values[4]);
            if (width <= 0 || height <= 0 || left + width > 1.000001 || top + height > 1.000001)
                throw new ArgumentException("La zona de censura debe tener un tamaño positivo y estar completamente dentro de la página.");
            if (!result.TryGetValue(index, out var regions))
            {
                regions = new List<RectangleF>();
                result.Add(index, regions);
            }
            regions.Add(new RectangleF(left, top, width, height));
        }

        if (result.Count == 0)
            throw new ArgumentException("Añade al menos una zona de censura.");
        return result;
    }

    private static float RedactionPercentage(string value)
    {
        if (!float.TryParse(value.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture, out float number) || float.IsNaN(number) || number < 0 || number > 100)
            throw new ArgumentException("Usa porcentajes entre 0 y 100 para definir la zona de censura.");
        return number / 100;
    }

    internal static void ExportMarkdown(string source, string destination)
    {
        string[] pages = ReadPdfText(source);
        WriteOutput(destination, new[] { source }, temporary =>
        {
            using var writer = new StreamWriter(temporary, false, new UTF8Encoding(false));
            for (int index = 0; index < pages.Length; index++)
            {
                writer.WriteLine($"## Página {index + 1}");
                writer.WriteLine();
                writer.WriteLine(pages[index].Trim().Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;"));
                writer.WriteLine();
            }
        });
    }

    internal static void Summarize(string source, string destination)
    {
        string[] pages = ReadPdfText(source);
        var sentences = pages.SelectMany((text, index) => Regex.Split(text, @"(?<=[.!?])\s+|\r?\n\s*\r?\n")
            .Select(sentence => (Text: Regex.Replace(sentence.Trim(), @"\s+", " "), Page: index + 1)))
            .Where(sentence => sentence.Text.Length > 15)
            .Take(5000)
            .GroupBy(sentence => sentence.Text, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.First())
            .Select(sentence => (sentence.Text, sentence.Page, Words: SummaryWords(sentence.Text)))
            .Where(sentence => sentence.Words.Length > 0)
            .ToArray();

        if (sentences.Length == 0)
            throw new InvalidDataException("El documento no contiene frases suficientes para generar un resumen.");

        var frequency = sentences.SelectMany(sentence => sentence.Words).GroupBy(word => word)
            .ToDictionary(group => group.Key, group => group.Count());
        int count = Math.Min(7, Math.Max(1, (sentences.Length + 3) / 4));
        var selected = sentences.Select((sentence, index) => (sentence, index,
                Score: sentence.Words.Sum(word => Math.Log(1 + frequency[word])) / Math.Sqrt(sentence.Words.Length)))
            .OrderByDescending(item => item.Score).Take(count).OrderBy(item => item.index);
        WriteOutput(destination, new[] { source }, temporary =>
        {
            using var writer = new StreamWriter(temporary, false, new UTF8Encoding(false));
            foreach (var item in selected)
                writer.WriteLine($"[Página {item.sentence.Page}] {item.sentence.Text}{Environment.NewLine}");
        });
    }

    private static readonly HashSet<string> SummaryStopWords = new HashSet<string>(
        "about after also before between could from have into more must once only other over should than that their them then there these they those through under upon very were what when where which while will with would acerca ambos antes aquello cada como contra cual cuando deberá donde durante ellas ellos entre estas estos este esto forma hacia hasta dicho dicha mismo misma otras otros para pero puede pueden porque según sobre sido siempre también tanto todas todos tras usted".Split(' '),
        StringComparer.OrdinalIgnoreCase);

    private static string[] SummaryWords(string text) => Regex.Matches(text.ToLowerInvariant(), @"\p{L}{4,}")
        .Cast<Match>().Select(match => match.Value).Where(word => !SummaryStopWords.Contains(word)).Distinct().ToArray();
}
