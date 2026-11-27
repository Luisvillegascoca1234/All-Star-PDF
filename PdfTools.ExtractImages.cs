using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;

namespace AllStarPdf;

internal static partial class PdfTools
{
    internal static void ExtractEmbeddedImages(string source, string outputDirectory)
    {
        if (!Directory.Exists(outputDirectory))
            throw new DirectoryNotFoundException("La carpeta de destino no existe.");

        WithRenderedDocument(source, document =>
        {
            document.ExportImages(source, outputDirectory);
            return true;
        });
    }

    private sealed partial class RenderDocument
    {
        private const int ImageObjectType = 3;
        private const int FormObjectType = 5;
        private const int MaximumImageFormDepth = 24;
        private const int MaximumEmbeddedImageDimension = 16_384;
        private const int MaximumEmbeddedImagePixels = 24_000_000;

        internal void ExportImages(string source, string outputDirectory)
        {
            if (NativeImages.FPDF_GetSecurityHandlerRevision(handle) != -1)
                throw new InvalidDataException("Desbloquea el PDF con la contraseña de propietario antes de extraer sus imágenes.");

            string prefix = Path.GetFileNameWithoutExtension(source);
            string format = "D" + Math.Max(2, PageCount.ToString(CultureInfo.InvariantCulture).Length);
            string[] sources = { source };
            int saved = 0;
            int skipped = 0;
            for (int pageIndex = 0; pageIndex < PageCount; pageIndex++)
            {
                IntPtr page = NativePdf.FPDF_LoadPage(handle, pageIndex);
                try
                {
                    ThrowIfReadFailed();
                    if (page == IntPtr.Zero)
                        throw new InvalidDataException($"No se pudo abrir la página {pageIndex + 1}.");

                    string pageNumber = (pageIndex + 1).ToString(format, CultureInfo.InvariantCulture);
                    int imageIndex = 0;
                    VisitImageObjects(page, false, 0, image =>
                    {
                        string imageNumber = (++imageIndex).ToString("D2", CultureInfo.InvariantCulture);
                        string fileName = $"{prefix}-página-{pageNumber}-imagen-{imageNumber}.png";
                        if (TryExportImage(image, outputDirectory, fileName, sources))
                            saved++;
                        else
                            skipped++;
                    });
                }
                finally
                {
                    if (page != IntPtr.Zero)
                        NativePdf.FPDF_ClosePage(page);
                }
            }

            if (skipped > 0)
                throw new InvalidDataException($"Se guardaron {saved} imágenes. No se pudieron extraer {skipped} por su tamaño o formato.");
            if (saved == 0)
                throw new InvalidDataException("El PDF no contiene imágenes incrustadas en sus páginas.");
        }

        private void VisitImageObjects(IntPtr container, bool isForm, int depth, Action<IntPtr> action)
        {
            if (depth > MaximumImageFormDepth)
                throw new InvalidDataException("El PDF supera la profundidad de formularios que admite la extracción de imágenes.");

            int count = isForm ? NativeImages.FPDFFormObj_CountObjects(container) : NativeImages.FPDFPage_CountObjects(container);
            ThrowIfReadFailed();
            if (count < 0)
                throw new InvalidDataException("No se pudieron leer los objetos de una página del PDF.");

            for (int index = 0; index < count; index++)
            {
                IntPtr item = isForm ? NativeImages.FPDFFormObj_GetObject(container, (uint)index) : NativeImages.FPDFPage_GetObject(container, index);
                if (item == IntPtr.Zero)
                    continue;

                switch (NativeImages.FPDFPageObj_GetType(item))
                {
                    case ImageObjectType:
                        action(item);
                        break;
                    case FormObjectType:
                        VisitImageObjects(item, true, depth + 1, action);
                        break;
                }
            }
            ThrowIfReadFailed();
        }

        private bool TryExportImage(IntPtr image, string outputDirectory, string fileName, string[] sources)
        {
            int hasSize = NativeImages.FPDFImageObj_GetImagePixelSize(image, out uint originalWidth, out uint originalHeight);
            ThrowIfReadFailed();
            if (hasSize == 0 || !AcceptableImageSize(originalWidth, originalHeight))
                return false;

            IntPtr bitmap = NativeImages.FPDFImageObj_GetBitmap(image);
            try
            {
                ThrowIfReadFailed();
                if (bitmap == IntPtr.Zero)
                    return false;

                int width = NativeImages.FPDFBitmap_GetWidth(bitmap);
                int height = NativeImages.FPDFBitmap_GetHeight(bitmap);
                int stride = NativeImages.FPDFBitmap_GetStride(bitmap);
                IntPtr pixels = NativeImages.FPDFBitmap_GetBuffer(bitmap);
                PixelFormat format = NativeImages.FPDFBitmap_GetFormat(bitmap) switch
                {
                    1 => PixelFormat.Format8bppIndexed,
                    2 => PixelFormat.Format24bppRgb,
                    3 => PixelFormat.Format32bppRgb,
                    4 => PixelFormat.Format32bppArgb,
                    5 => PixelFormat.Format32bppPArgb,
                    _ => PixelFormat.Undefined
                };
                if (!AcceptableImageSize(unchecked((uint)width), unchecked((uint)height)) ||
                    format == PixelFormat.Undefined || pixels == IntPtr.Zero ||
                    stride < width * (Image.GetPixelFormatSize(format) / 8) || (stride & 3) != 0)
                    return false;

                // GDI+ reads the existing PDFium buffer so extraction needs only one decoded bitmap.
                using var output = new Bitmap(width, height, stride, format, pixels);
                if (format == PixelFormat.Format8bppIndexed)
                {
                    ColorPalette palette = output.Palette;
                    for (int level = 0; level < palette.Entries.Length; level++)
                        palette.Entries[level] = Color.FromArgb(level, level, level);
                    output.Palette = palette;
                }

                string destination = AvailableOutput(outputDirectory, fileName);
                WriteOutput(destination, sources, path => output.Save(path, ImageFormat.Png), replaceExisting: false);
                return true;
            }
            finally
            {
                if (bitmap != IntPtr.Zero)
                    NativePdf.FPDFBitmap_Destroy(bitmap);
            }
        }

        private static bool AcceptableImageSize(uint width, uint height) =>
            width > 0 && height > 0 && width <= MaximumEmbeddedImageDimension && height <= MaximumEmbeddedImageDimension &&
            (ulong)width * height <= MaximumEmbeddedImagePixels;
    }

    private static class NativeImages
    {
        private const string Library = "pdfium.dll";
        private const DllImportSearchPath SearchPath = DllImportSearchPath.ApplicationDirectory | DllImportSearchPath.System32;

        [DefaultDllImportSearchPaths(SearchPath)]
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        internal static extern int FPDF_GetSecurityHandlerRevision(IntPtr document);

        [DefaultDllImportSearchPaths(SearchPath)]
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        internal static extern int FPDFPage_CountObjects(IntPtr page);

        [DefaultDllImportSearchPaths(SearchPath)]
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        internal static extern IntPtr FPDFPage_GetObject(IntPtr page, int index);

        [DefaultDllImportSearchPaths(SearchPath)]
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        internal static extern int FPDFPageObj_GetType(IntPtr pageObject);

        [DefaultDllImportSearchPaths(SearchPath)]
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        internal static extern int FPDFFormObj_CountObjects(IntPtr form);

        [DefaultDllImportSearchPaths(SearchPath)]
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        internal static extern IntPtr FPDFFormObj_GetObject(IntPtr form, uint index);

        [DefaultDllImportSearchPaths(SearchPath)]
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        internal static extern int FPDFImageObj_GetImagePixelSize(IntPtr image, out uint width, out uint height);

        [DefaultDllImportSearchPaths(SearchPath)]
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        internal static extern IntPtr FPDFImageObj_GetBitmap(IntPtr image);

        [DefaultDllImportSearchPaths(SearchPath)]
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        internal static extern int FPDFBitmap_GetWidth(IntPtr bitmap);

        [DefaultDllImportSearchPaths(SearchPath)]
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        internal static extern int FPDFBitmap_GetHeight(IntPtr bitmap);

        [DefaultDllImportSearchPaths(SearchPath)]
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        internal static extern int FPDFBitmap_GetStride(IntPtr bitmap);

        [DefaultDllImportSearchPaths(SearchPath)]
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        internal static extern int FPDFBitmap_GetFormat(IntPtr bitmap);

        [DefaultDllImportSearchPaths(SearchPath)]
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        internal static extern IntPtr FPDFBitmap_GetBuffer(IntPtr bitmap);
    }
}
