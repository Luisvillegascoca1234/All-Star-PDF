#nullable enable

using System;
using System.IO;

namespace AllStarPdf
{
    internal static partial class PdfTools
    {
        internal static void WebPageToPdf(string url, string destination)
        {
            if (url == null || url.Length > 16_384 ||
                !Uri.TryCreate(url.Trim(), UriKind.Absolute, out Uri? page) ||
                (page.Scheme != Uri.UriSchemeHttp && page.Scheme != Uri.UriSchemeHttps) ||
                page.Host.Length == 0 || page.UserInfo.Length != 0)
                throw new ArgumentException("Escribe una dirección http:// o https:// completa, sin usuario ni contraseña.");

            string browser = FindPrintBrowser();
            WriteOutput(destination, Array.Empty<string>(), temporary =>
            {
                string profileRoot = Path.Combine(Path.GetTempPath(), "AllStarPdf-Web-" + Guid.NewGuid().ToString("N"));
                string profile = Path.Combine(profileRoot, "perfil");
                string output = Path.Combine(profileRoot, "pagina.pdf");
                Directory.CreateDirectory(profileRoot);
                try
                {
                    int exitCode = RunLocalUtility(browser, 60_000,
                        "--headless", "--no-first-run", "--no-default-browser-check",
                        "--disable-background-networking", "--disable-sync", "--no-pdf-header-footer", "--timeout=25000",
                        "--user-data-dir=" + profile, "--print-to-pdf=" + output, page.AbsoluteUri);
                    if (exitCode != 0 || !File.Exists(output) || new FileInfo(output).Length == 0)
                        throw new InvalidDataException("El navegador no pudo generar el PDF. Comprueba que la página esté disponible sin iniciar sesión.");

                    GetPreviewPageCount(output);
                    File.Copy(output, temporary, overwrite: true);
                }
                finally
                {
                    try { Directory.Delete(profileRoot, recursive: true); }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
            });
        }

        private static string FindPrintBrowser()
        {
            string[] locations =
            {
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                Environment.GetEnvironmentVariable("ProgramW6432") ?? "",
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
            };
            string[] executables =
            {
                @"Microsoft\Edge\Application\msedge.exe",
                @"Google\Chrome\Application\chrome.exe"
            };
            foreach (string executable in executables)
            {
                foreach (string location in locations)
                {
                    if (location.Length == 0)
                        continue;
                    string path = Path.Combine(location, executable);
                    if (File.Exists(path))
                        return path;
                }
            }
            throw new InvalidOperationException("Instala Microsoft Edge o Google Chrome para convertir páginas web a PDF.");
        }
    }
}
