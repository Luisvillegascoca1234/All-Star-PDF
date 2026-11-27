#nullable enable

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace AllStarPdf
{
    internal static partial class PdfTools
    {
        private static readonly HashSet<string> OfficeExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".doc", ".docx", ".odt", ".xls", ".xlsx", ".ods", ".ppt", ".pptx", ".odp"
        };

        internal static void OfficeToPdf(string source, string destination)
        {
            if (!OfficeExtensions.Contains(Path.GetExtension(source)))
                throw new ArgumentException("Selecciona un documento de Word, Excel, PowerPoint o su equivalente de LibreOffice.");

            ConvertWithLibreOffice(source, destination);
        }

        internal static void HtmlToPdf(string source, string destination)
        {
            string extension = Path.GetExtension(source);
            if (!extension.Equals(".html", StringComparison.OrdinalIgnoreCase) && !extension.Equals(".htm", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Selecciona un archivo HTML guardado en tu equipo.");

            ConvertWithLibreOffice(source, destination);
        }

        private static void ConvertWithLibreOffice(string source, string destination)
        {
            string input = Path.GetFullPath(source);
            if (!File.Exists(input))
                throw new FileNotFoundException("No se encontró el documento de entrada.");

            string converter = FindLibreOffice();
            WriteOutput(destination, new[] { input }, temporary =>
            {
                string sandbox = Path.Combine(Path.GetTempPath(), "AllStarPdf-Office-" + Guid.NewGuid().ToString("N"));
                string profile = Path.Combine(sandbox, "perfil");
                string output = Path.Combine(sandbox, "salida");
                Directory.CreateDirectory(output);
                try
                {
                    var start = new ProcessStartInfo
                    {
                        FileName = converter,
                        WorkingDirectory = Path.GetDirectoryName(converter),
                        UseShellExecute = false,
                        CreateNoWindow = true,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true,
                        Arguments = "--headless --nologo --nodefault --norestore " +
                            QuoteWindowsOption("-env:UserInstallation=" + new Uri(profile).AbsoluteUri) +
                            " --convert-to pdf --outdir " + QuoteWindowsOption(output) + " " + QuoteWindowsOption(input)
                    };

                    using (Process process = Process.Start(start) ??
                        throw new InvalidOperationException("Windows no pudo iniciar LibreOffice."))
                    {
                        process.BeginOutputReadLine();
                        process.BeginErrorReadLine();
                        if (!process.WaitForExit(180_000))
                        {
                            try { process.Kill(); }
                            catch (InvalidOperationException) { }
                            throw new InvalidOperationException("LibreOffice no terminó a tiempo. Revisa que el archivo se pueda abrir e inténtalo de nuevo.");
                        }

                        process.WaitForExit();
                        string converted = Path.Combine(output, Path.GetFileNameWithoutExtension(input) + ".pdf");
                        if (process.ExitCode != 0 || !File.Exists(converted) || new FileInfo(converted).Length == 0)
                            throw new InvalidDataException("LibreOffice no generó un PDF. Comprueba que el archivo no esté protegido y que LibreOffice pueda abrirlo.");

                        File.Copy(converted, temporary, overwrite: true);
                    }
                }
                finally
                {
                    try { Directory.Delete(sandbox, recursive: true); }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
            });
        }

        private static string FindLibreOffice()
        {
            string? overridePath = Environment.GetEnvironmentVariable("ALL_STAR_PDF_SOFFICE");
            if (overridePath != null && !string.IsNullOrWhiteSpace(overridePath))
            {
                if (Path.IsPathRooted(overridePath) && File.Exists(overridePath))
                    return Path.GetFullPath(overridePath);
                throw new InvalidOperationException("La ruta de LibreOffice indicada en ALL_STAR_PDF_SOFFICE no es válida.");
            }

            string[] programDirectories =
            {
                Environment.GetEnvironmentVariable("ProgramW6432") ?? "",
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)
            };
            foreach (string folder in programDirectories)
            {
                if (folder.Length == 0)
                    continue;
                string? converter = LibreOfficeInDirectory(Path.Combine(folder, "LibreOffice", "program"));
                if (converter != null)
                    return converter;
            }

            foreach (RegistryView view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
            {
                using (RegistryKey localMachine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view))
                using (RegistryKey? key = localMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\soffice.exe"))
                {
                    string? registered = key?.GetValue(null) as string;
                    if (registered != null && Path.IsPathRooted(registered))
                    {
                        string? converter = LibreOfficeInDirectory(Path.GetDirectoryName(registered) ?? "");
                        if (converter != null)
                            return converter;
                    }
                }
            }

            throw new InvalidOperationException("Instala LibreOffice para convertir archivos de Office o HTML a PDF. Descarga gratuita en libreoffice.org.");
        }

        private static string? LibreOfficeInDirectory(string folder)
        {
            if (folder.Length == 0)
                return null;
            foreach (string name in new[] { "soffice.com", "soffice.exe" })
            {
                string path = Path.Combine(folder, name);
                if (File.Exists(path))
                    return path;
            }
            return null;
        }

        private static string QuoteWindowsOption(string value)
        {
            // These arguments are paths or a file URI. Windows paths never contain embedded double quotes.
            if (value.IndexOf('"') >= 0)
                throw new ArgumentException("La ruta incluye un carácter no válido.");
            int backslashes = value.Length - value.TrimEnd('\\').Length;
            return "\"" + value + new string('\\', backslashes) + "\"";
        }

        internal static string[] ReadPdfText(string source)
        {
            return WithRenderedDocument(source, document =>
            {
                var pages = new string[document.PageCount];
                bool hasText = false;
                for (int index = 0; index < pages.Length; index++)
                {
                    pages[index] = document.ReadPageText(index);
                    hasText |= !string.IsNullOrWhiteSpace(pages[index]);
                }
                if (!hasText)
                    throw MissingPdfText();
                return pages;
            });
        }

        private static InvalidDataException MissingPdfText()
        {
            return new InvalidDataException("No se encontró texto seleccionable en el PDF. Si es un escaneo, aplica OCR primero.");
        }

        private sealed partial class RenderDocument
        {
            internal string ReadPageText(int pageIndex)
            {
                return WithTextPage(pageIndex, (text, bounds) =>
                {
                    int length = NativePdfText.FPDFText_GetBoundedText(text,
                        bounds.Left, bounds.Top, bounds.Right, bounds.Bottom, IntPtr.Zero, 0);
                    if (length <= 0)
                        return "";
                    IntPtr buffer = Marshal.AllocHGlobal(checked((length + 1) * 2));
                    try
                    {
                        int written = NativePdfText.FPDFText_GetBoundedText(text,
                            bounds.Left, bounds.Top, bounds.Right, bounds.Bottom, buffer, length + 1);
                        if (written <= 0)
                            return "";
                        int last = written - 1;
                        int textLength = Marshal.ReadInt16(buffer, last * 2) == 0 ? last : written;
                        return (Marshal.PtrToStringUni(buffer, textLength) ?? "").Replace("\r\n", "\n").Replace('\r', '\n');
                    }
                    finally
                    {
                        Marshal.FreeHGlobal(buffer);
                    }
                });
            }

            private T WithTextPage<T>(int pageIndex, Func<IntPtr, TextPageBounds, T> action)
            {
                IntPtr page = NativePdf.FPDF_LoadPage(handle, pageIndex);
                try
                {
                    ThrowIfReadFailed();
                    if (page == IntPtr.Zero || NativePdfText.FPDF_GetPageBoundingBox(page, out TextPageBounds bounds) == 0)
                        throw new InvalidDataException("No se pudo abrir una página para extraer el texto.");
                    IntPtr text = NativePdfText.FPDFText_LoadPage(page);
                    try
                    {
                        ThrowIfReadFailed();
                        if (text == IntPtr.Zero)
                            throw new InvalidDataException("No se pudo leer el texto de una página.");
                        T result = action(text, bounds);
                        ThrowIfReadFailed();
                        return result;
                    }
                    finally
                    {
                        if (text != IntPtr.Zero)
                            NativePdfText.FPDFText_ClosePage(text);
                    }
                }
                finally
                {
                    if (page != IntPtr.Zero)
                        NativePdf.FPDF_ClosePage(page);
                }
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct TextPageBounds
        {
            internal float Left, Top, Right, Bottom;
        }

        private static class NativePdfText
        {
            private const string Library = "pdfium.dll";
            private const DllImportSearchPath SearchPath = DllImportSearchPath.ApplicationDirectory | DllImportSearchPath.System32;

            [DefaultDllImportSearchPaths(SearchPath)]
            [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
            internal static extern int FPDF_GetPageBoundingBox(IntPtr page, out TextPageBounds bounds);

            [DefaultDllImportSearchPaths(SearchPath)]
            [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
            internal static extern IntPtr FPDFText_LoadPage(IntPtr page);

            [DefaultDllImportSearchPaths(SearchPath)]
            [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
            internal static extern void FPDFText_ClosePage(IntPtr textPage);

            [DefaultDllImportSearchPaths(SearchPath)]
            [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
            internal static extern int FPDFText_GetBoundedText(IntPtr textPage, double left, double top, double right,
                double bottom, IntPtr buffer, int units);

            [DefaultDllImportSearchPaths(SearchPath)]
            [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
            internal static extern int FPDFText_CountChars(IntPtr textPage);

            [DefaultDllImportSearchPaths(SearchPath)]
            [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
            internal static extern uint FPDFText_GetUnicode(IntPtr textPage, int index);

            [DefaultDllImportSearchPaths(SearchPath)]
            [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
            internal static extern int FPDFText_GetCharOrigin(IntPtr textPage, int index, out double x, out double y);

            [DefaultDllImportSearchPaths(SearchPath)]
            [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
            internal static extern int FPDFText_GetCharBox(IntPtr textPage, int index, out double left, out double right,
                out double bottom, out double top);
        }
    }
}
