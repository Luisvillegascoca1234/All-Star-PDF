#nullable enable

using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using PdfSharp.Drawing;
using PdfSharp.Pdf.IO;

namespace AllStarPdf;

internal static partial class PdfTools
{
    private const int OcrDpi = 300;
    private const int OcrPageTimeoutMs = 180_000;

    internal static void RecognizeText(string source, string destination, string language,
        Action<int, int>? progress = null)
    {
        if (language is not ("spa" or "eng" or "spa+eng"))
            throw new ArgumentException("Selecciona español, inglés o ambos idiomas para el OCR.", nameof(language));

        WriteOutput(destination, new[] { source }, path => WithRenderedDocument(source, rendered =>
        {
            using var document = OpenPdf(source, PdfDocumentOpenMode.Modify);
            if (document.PageCount != rendered.PageCount)
                throw new InvalidDataException("No se pudieron relacionar las páginas del PDF con su vista previa.");

            string? executable = null;
            for (int index = 0; index < document.PageCount; index++)
            {
                if (!rendered.ReadPageText(index).Any(char.IsLetterOrDigit))
                {
                    if (executable is null)
                    {
                        if (rendered.HasDigitalSignatures)
                            throw new InvalidOperationException("Añadir texto invalidaría las firmas digitales de este PDF.");

                        executable = FindOcrEngine(language);
                    }

                    using Bitmap bitmap = rendered.Render(index, MaximumRenderDimension, OcrDpi / 72.0);
                    using MemoryStream layer = MakeOcrLayer(executable, bitmap, language, index + 1);
                    using var form = XPdfForm.FromStream(layer);
                    var page = document.Pages[index];
                    using var graphics = XGraphics.FromPdfPage(page, XGraphicsPdfPageOptions.Append);
                    XSize visibleSize = SetVisiblePageTransform(graphics, page);
                    graphics.DrawImage(form, 0, 0, visibleSize.Width, visibleSize.Height);
                }

                progress?.Invoke(index + 1, document.PageCount);
            }

            if (executable is null)
                File.Copy(source, path);
            else
                document.Save(path);

            return true;
        }));
    }

    private static string FindOcrEngine(string language)
    {
        string directory = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ocr");
        string executable = Path.Combine(directory, "tesseract.exe");
        if (!File.Exists(executable) || !File.Exists(Path.Combine(directory, "tesseract55.dll")) ||
            !File.Exists(Path.Combine(directory, "leptonica-1.87.0.dll")))
            throw new InvalidOperationException("Faltan archivos del motor de OCR. Extrae de nuevo el paquete completo de All-Star PDF.");

        foreach (string item in language.Split('+'))
        {
            if (!File.Exists(Path.Combine(directory, "tessdata", item + ".traineddata")))
                throw new InvalidOperationException("Falta el idioma de OCR seleccionado. Extrae de nuevo el paquete completo de All-Star PDF.");
        }

        string system = Environment.SystemDirectory;
        if (!File.Exists(Path.Combine(system, "msvcp140.dll")) ||
            !File.Exists(Path.Combine(system, "vcruntime140.dll")) ||
            (Environment.Is64BitProcess && !File.Exists(Path.Combine(system, "vcruntime140_1.dll"))))
            throw MissingOcrRuntime();

        return executable;
    }

    private static MemoryStream MakeOcrLayer(string executable, Bitmap bitmap, string language, int pageNumber)
    {
        using var encoded = new MemoryStream();
        bitmap.Save(encoded, ImageFormat.Png);
        encoded.Position = 0;

        var start = new ProcessStartInfo(executable)
        {
            Arguments = "stdin stdout --tessdata-dir tessdata -l " + language + " --dpi " +
                OcrDpi.ToString(CultureInfo.InvariantCulture) + " -c textonly_pdf=1 -c tessedit_create_pdf=1",
            WorkingDirectory = Path.GetDirectoryName(executable),
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        start.EnvironmentVariables["OMP_THREAD_LIMIT"] = "2";

        using var process = new Process { StartInfo = start };
        try
        {
            process.Start();
        }
        catch (Win32Exception exception)
        {
            if (exception.NativeErrorCode is 126 or 127 or 14001)
                throw MissingOcrRuntime();

            throw new InvalidOperationException("No se pudo iniciar el motor de OCR.", exception);
        }

        var layer = new MemoryStream();
        Task write = SendOcrImage(encoded, process.StandardInput.BaseStream);
        Task read = process.StandardOutput.BaseStream.CopyToAsync(layer);
        Task diagnostics = process.StandardError.BaseStream.CopyToAsync(Stream.Null);
        try
        {
            if (!process.WaitForExit(OcrPageTimeoutMs))
                throw new IOException($"El OCR tardó demasiado en procesar la página {pageNumber}.");

            if (process.ExitCode is unchecked((int)0xc0000135) or unchecked((int)0xc0000139))
                throw MissingOcrRuntime();

            if (process.ExitCode != 0)
                throw new InvalidDataException($"El motor de OCR no pudo reconocer la página {pageNumber}.");

            Task.WhenAll(write, read, diagnostics).GetAwaiter().GetResult();
            if (layer.Length == 0)
                throw new InvalidDataException($"El motor de OCR no generó la capa de texto de la página {pageNumber}.");

            layer.Position = 0;
            return layer;
        }
        catch
        {
            if (!process.HasExited)
            {
                try { process.Kill(); }
                catch (InvalidOperationException) { }
            }

            try { Task.WhenAll(write, read, diagnostics).GetAwaiter().GetResult(); }
            catch (IOException) { }
            layer.Dispose();
            throw;
        }
    }

    private static async Task SendOcrImage(Stream encoded, Stream input)
    {
        using (input)
            await encoded.CopyToAsync(input).ConfigureAwait(false);
    }

    private static InvalidOperationException MissingOcrRuntime() =>
        new("Para usar el OCR, instala o actualiza Microsoft Visual C++ Redistributable v14 para " +
            (Environment.Is64BitProcess ? "64 bits (x64)." : "32 bits (x86)."));

    private sealed partial class RenderDocument
    {
        internal bool HasDigitalSignatures
        {
            get
            {
                int count = NativeOcrPdf.FPDF_GetSignatureCount(handle);
                ThrowIfReadFailed();
                for (int index = 0; index < count; index++)
                {
                    IntPtr signature = NativeOcrPdf.FPDF_GetSignatureObject(handle, index);
                    uint bytes = signature == IntPtr.Zero ? 0 :
                        NativeOcrPdf.FPDFSignatureObj_GetContents(signature, IntPtr.Zero, 0);
                    ThrowIfReadFailed();
                    if (bytes > 0)
                        return true;
                }

                return false;
            }
        }
    }

    private static class NativeOcrPdf
    {
        [DefaultDllImportSearchPaths(DllImportSearchPath.ApplicationDirectory | DllImportSearchPath.System32)]
        [DllImport("pdfium.dll", CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        internal static extern int FPDF_GetSignatureCount(IntPtr document);

        [DefaultDllImportSearchPaths(DllImportSearchPath.ApplicationDirectory | DllImportSearchPath.System32)]
        [DllImport("pdfium.dll", CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        internal static extern IntPtr FPDF_GetSignatureObject(IntPtr document, int index);

        [DefaultDllImportSearchPaths(DllImportSearchPath.ApplicationDirectory | DllImportSearchPath.System32)]
        [DllImport("pdfium.dll", CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        internal static extern uint FPDFSignatureObj_GetContents(IntPtr signature, IntPtr buffer, uint length);
    }
}
