#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Win32;
using PdfSharp.Pdf.IO;

namespace AllStarPdf;

internal static partial class PdfTools
{
    internal static void ConvertToPdfA(string source, string destination)
    {
        (string executable, string profile) = FindGhostscript();
        using var sourceStream = File.Open(source, FileMode.Open, FileAccess.Read, FileShare.Read);
        int pageCount;
        using (var document = OpenPdf(source, PdfDocumentOpenMode.Modify, stream: sourceStream))
            pageCount = document.PageCount;

        if (WithRenderedDocument(source, rendered => rendered.HasDigitalSignatures))
            throw new InvalidOperationException("La conversión invalidaría las firmas digitales de este PDF.");

        string definition = Path.GetTempFileName();
        try
        {
            WriteArchiveDefinition(definition, profile);
            WriteOutput(destination, new[] { source }, temporary =>
            {
                int result = RunLocalUtility(executable, 300_000, "-dBATCH", "-dNOPAUSE", "-dSAFER", "-dPDFSTOPONERROR",
                    "-sDEVICE=pdfwrite", "-dPDFA=2", "-dPDFACompatibilityPolicy=2", "-dEmbedAllFonts=true",
                    "-sColorConversionStrategy=RGB", "-sBlendConversionStrategy=Managed",
                    "--permit-file-read=" + profile, "-sOutputICCProfile=" + profile,
                    "-sOutputFile=" + temporary.Replace("%", "%%"), "-f", definition, Path.GetFullPath(source));
                if (result != 0 || !File.Exists(temporary))
                    throw new InvalidDataException("Ghostscript no pudo convertir este documento a PDF/A-2b.");

                VerifyArchiveOutput(temporary, pageCount);
            });
        }
        finally
        {
            try { File.Delete(definition); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    private static (string Executable, string Profile) FindGhostscript()
    {
        string[] executableNames = Environment.Is64BitOperatingSystem
            ? new[] { "gswin64c.exe", "gswin32c.exe" }
            : new[] { "gswin32c.exe" };
        foreach (string directory in GhostscriptDirectories().Distinct(StringComparer.OrdinalIgnoreCase))
        {
            string? installation = Path.GetDirectoryName(directory);
            if (installation is null)
                continue;

            string profile = Path.Combine(installation, "iccprofiles", "srgb.icc");
            if (!File.Exists(profile))
                continue;

            foreach (string name in executableNames)
            {
                string executable = Path.Combine(directory, name);
                if (File.Exists(executable))
                    return (executable, profile);
            }
        }

        throw new InvalidOperationException("Instala Ghostscript de Artifex para Windows con sus perfiles de color para convertir a PDF/A.");
    }

    private static IEnumerable<string> GhostscriptDirectories()
    {
        RegistryView[] views = Environment.Is64BitOperatingSystem
            ? new[] { RegistryView.Registry64, RegistryView.Registry32 }
            : new[] { RegistryView.Registry32 };
        foreach (RegistryView view in views)
        {
            foreach (RegistryHive hive in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
            {
                using var registry = RegistryKey.OpenBaseKey(hive, view);
                using var product = registry.OpenSubKey(@"SOFTWARE\GPL Ghostscript");
                if (product is null)
                    continue;

                foreach (string version in product.GetSubKeyNames().OrderByDescending(ParseGhostscriptVersion))
                {
                    using var installed = product.OpenSubKey(version);
                    if (installed?.GetValue("GS_DLL") is string library && Path.IsPathRooted(library) &&
                        Path.GetDirectoryName(library) is string directory)
                        yield return directory;
                }
            }
        }

        foreach (string variable in new[] { "ProgramW6432", "ProgramFiles", "ProgramFiles(x86)" })
        {
            string? programs = Environment.GetEnvironmentVariable(variable);
            if (string.IsNullOrWhiteSpace(programs) || !Path.IsPathRooted(programs))
                continue;

            string root = Path.Combine(programs, "gs");
            if (!Directory.Exists(root))
                continue;

            foreach (string directory in Directory.EnumerateDirectories(root, "gs*")
                .OrderByDescending(path => ParseGhostscriptVersion(Path.GetFileName(path).Substring(2))))
                yield return Path.Combine(directory, "bin");
        }
    }

    private static Version ParseGhostscriptVersion(string value) =>
        Version.TryParse(value, out Version? version) ? version : new Version(0, 0);

    private static void WriteArchiveDefinition(string path, string profile)
    {
        var info = new FileInfo(profile);
        if (info.Length < 128 || info.Length > 65_535)
            throw new InvalidDataException("El perfil de color sRGB de Ghostscript no es válido.");

        byte[] bytes = File.ReadAllBytes(profile);
        if (Encoding.ASCII.GetString(bytes, 16, 4) != "RGB " || Encoding.ASCII.GetString(bytes, 36, 4) != "acsp")
            throw new InvalidDataException("El perfil de color sRGB de Ghostscript no es válido.");

        string hex = BitConverter.ToString(bytes).Replace("-", string.Empty);
        using var definition = new StreamWriter(path, append: false, Encoding.ASCII);
        definition.WriteLine("%!PS-Adobe-3.0");
        definition.WriteLine("[/_objdef {icc_PDFA} /type /stream /OBJ pdfmark");
        definition.WriteLine("[{icc_PDFA} << /N 3 /Alternate /DeviceRGB >> /PUT pdfmark");
        definition.WriteLine("[{icc_PDFA} <");
        for (int offset = 0; offset < hex.Length; offset += 120)
            definition.WriteLine(hex.Substring(offset, Math.Min(120, hex.Length - offset)));
        definition.WriteLine("> /PUT pdfmark");
        definition.WriteLine("[/_objdef {intent_PDFA} /type /dict /OBJ pdfmark");
        definition.WriteLine("[{intent_PDFA} << /Type /OutputIntent /S /GTS_PDFA1 /DestOutputProfile {icc_PDFA}");
        definition.WriteLine("/OutputConditionIdentifier (sRGB) /Info (sRGB) /RegistryName (http://www.color.org) >> /PUT pdfmark");
        definition.WriteLine("[{Catalog} << /OutputIntents [ {intent_PDFA} ] >> /PUT pdfmark");
    }

    private static void VerifyArchiveOutput(string path, int pageCount)
    {
        using var document = OpenPdf(path, PdfDocumentOpenMode.Import);
        var catalog = document.Internals.Catalog;
        var intents = catalog.Elements.GetArray("/OutputIntents");
        var metadata = catalog.Elements.GetDictionary("/Metadata")?.Stream;
        if (document.PageCount != pageCount || intents is null || metadata is null)
            throw new InvalidDataException("El resultado no incluye todas las páginas o los datos requeridos para PDF/A-2b.");

        bool hasProfile = Enumerable.Range(0, intents.Elements.Count)
            .Select(index => intents.Elements.GetDictionary(index))
            .Any(item => item?.Elements.GetName("/S") == "/GTS_PDFA1" &&
                item.Elements.GetDictionary("/DestOutputProfile")?.Stream is not null);

        using var xml = new MemoryStream(metadata.UnfilteredValue);
        using var reader = XmlReader.Create(xml, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
        XDocument xmp = XDocument.Load(reader);
        XNamespace pdfa = "http://www.aiim.org/pdfa/ns/id/";
        if (!hasProfile || !HasArchiveId(xmp, pdfa + "part", "2") || !HasArchiveId(xmp, pdfa + "conformance", "B"))
            throw new InvalidDataException("El resultado no se identificó correctamente como PDF/A-2b.");
    }

    private static bool HasArchiveId(XDocument metadata, XName name, string expected) =>
        metadata.Descendants(name).Any(element => element.Value.Trim() == expected) ||
        metadata.Descendants().Attributes(name).Any(attribute => attribute.Value.Trim() == expected);
}
