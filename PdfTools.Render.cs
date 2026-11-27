#nullable enable

using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using PdfSharp;
using PdfSharp.Drawing;
using PdfSharp.Pdf;

namespace AllStarPdf
{
    internal static partial class PdfTools
    {
        private const int MaximumRenderDimension = 4096;
        private const double JpegPixelsPerPoint = 150.0 / 72.0;
        private static readonly object PdfiumLock = new object();

        internal static int GetPreviewPageCount(string source)
        {
            return WithRenderedDocument(source, document => document.PageCount);
        }

        internal static Bitmap Preview(string source, int pageIndex, int maxDimension)
        {
            if (maxDimension < 1)
                throw new ArgumentOutOfRangeException(nameof(maxDimension));

            int limit = Math.Min(maxDimension, MaximumRenderDimension);
            return WithRenderedDocument(source, document => document.Render(pageIndex, limit, double.PositiveInfinity));
        }

        internal static Bitmap PreviewImage(string source, int maxDimension)
        {
            if (maxDimension < 1)
                throw new ArgumentOutOfRangeException(nameof(maxDimension));

            using (var stream = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var image = LoadSupportedImage(stream, Path.GetFileName(source)))
            {
                int orientation = ReadImageOrientation(image);
                int limit = Math.Min(maxDimension, MaximumRenderDimension);
                double scale = Math.Min(1, limit / (double)Math.Max(image.Width, image.Height));
                int width = Math.Max(1, (int)Math.Round(image.Width * scale));
                int height = Math.Max(1, (int)Math.Round(image.Height * scale));
                var bitmap = orientation >= 5 ? new Bitmap(height, width) : new Bitmap(width, height);
                try
                {
                    using (var graphics = Graphics.FromImage(bitmap))
                    {
                        graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        graphics.TranslateTransform(bitmap.Width / 2f, bitmap.Height / 2f);
                        graphics.RotateTransform(GetImageRotation(orientation));
                        if (IsImageMirrored(orientation))
                            graphics.ScaleTransform(-1, 1);

                        graphics.DrawImage(image, -width / 2f, -height / 2f, width, height);
                    }

                    return bitmap;
                }
                catch
                {
                    bitmap.Dispose();
                    throw;
                }
            }
        }

        internal static void PdfToJpeg(string source, string outputDirectory)
        {
            WithRenderedDocument(source, document =>
            {
                var codec = Array.Find(ImageCodecInfo.GetImageEncoders(), candidate => candidate.FormatID == ImageFormat.Jpeg.Guid);
                if (codec == null)
                    throw new InvalidOperationException("El codificador JPEG de Windows no está disponible.");

                string baseName = Path.GetFileNameWithoutExtension(source);
                int pages = document.PageCount;
                string pageFormat = "D" + Math.Max(2, pages.ToString(CultureInfo.InvariantCulture).Length);
                var inputs = new[] { source };
                using (var settings = new EncoderParameters(1))
                {
                    settings.Param[0] = new EncoderParameter(Encoder.Quality, 92L);
                    for (int index = 0; index < pages; index++)
                    {
                        string pageNumber = (index + 1).ToString(pageFormat, CultureInfo.InvariantCulture);
                        string output = AvailableOutput(outputDirectory, baseName + "-pagina-" + pageNumber + ".jpg");
                        using (Bitmap image = document.Render(index, MaximumRenderDimension, JpegPixelsPerPoint))
                            WriteOutput(output, inputs, path => image.Save(path, codec, settings), replaceExisting: false);
                    }
                }

                return pages;
            });
        }

        internal static void ImagesToPdf(string[] sources, string destination)
        {
            if (sources == null || sources.Length == 0)
                throw new ArgumentException("Selecciona al menos una imagen JPG o PNG.", nameof(sources));

            WriteOutput(destination, sources, path =>
            {
                using (var document = new PdfDocument())
                {
                    foreach (string source in sources)
                        AddImagePage(document, source);

                    document.Save(path);
                }
            });
        }

        private static void AddImagePage(PdfDocument document, string source)
        {
            using (var stream = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                int orientation;
                using (Image metadata = LoadSupportedImage(stream, Path.GetFileName(source)))
                    orientation = ReadImageOrientation(metadata);

                stream.Position = 0;

                using (var image = XImage.FromStream(stream))
                {
                    bool swapAxes = orientation >= 5;
                    int width = swapAxes ? image.PixelHeight : image.PixelWidth;
                    int height = swapAxes ? image.PixelWidth : image.PixelHeight;
                    var page = document.AddPage();
                    page.Size = PageSize.A4;
                    page.Orientation = width > height ? PageOrientation.Landscape : PageOrientation.Portrait;

                    using (var graphics = XGraphics.FromPdfPage(page))
                    {
                        double scale = Math.Min(graphics.PageSize.Width / width, graphics.PageSize.Height / height);
                        double drawWidth = image.PixelWidth * scale;
                        double drawHeight = image.PixelHeight * scale;
                        graphics.TranslateTransform(graphics.PageSize.Width / 2, graphics.PageSize.Height / 2);
                        graphics.RotateTransform(GetImageRotation(orientation));
                        if (IsImageMirrored(orientation))
                            graphics.ScaleTransform(-1, 1);

                        graphics.DrawImage(image, -drawWidth / 2, -drawHeight / 2, drawWidth, drawHeight);
                    }
                }
            }
        }

        private static Image LoadSupportedImage(Stream stream, string fileName)
        {
            Image image;
            try
            {
                image = Image.FromStream(stream, useEmbeddedColorManagement: false, validateImageData: false);
            }
            catch (ArgumentException exception)
            {
                throw new InvalidDataException("No se pudo abrir la imagen '" + fileName + "'.", exception);
            }

            try
            {
                if (image.RawFormat.Guid != ImageFormat.Jpeg.Guid && image.RawFormat.Guid != ImageFormat.Png.Guid)
                    throw new InvalidDataException("La imagen '" + fileName + "' debe estar en formato JPG o PNG.");

                if ((long)image.Width * image.Height > 40_000_000)
                    throw new InvalidDataException("La imagen '" + fileName + "' excede los 40 megapíxeles permitidos.");

                return image;
            }
            catch
            {
                image.Dispose();
                throw;
            }
        }

        private static int ReadImageOrientation(Image image)
        {
            const int orientationTag = 0x0112;
            if (Array.IndexOf(image.PropertyIdList, orientationTag) < 0)
                return 1;

            byte[] value = image.GetPropertyItem(orientationTag).Value;
            int orientation = value.Length == 2 ? BitConverter.ToUInt16(value, 0) : 1;
            return orientation >= 1 && orientation <= 8 ? orientation : 1;
        }

        private static int GetImageRotation(int orientation)
        {
            switch (orientation)
            {
                case 3:
                case 4:
                    return 180;
                case 5:
                case 8:
                    return 270;
                case 6:
                case 7:
                    return 90;
                default:
                    return 0;
            }
        }

        private static bool IsImageMirrored(int orientation)
        {
            return orientation == 2 || orientation == 4 || orientation == 5 || orientation == 7;
        }

        private static T WithRenderedDocument<T>(string source, Func<RenderDocument, T> action)
        {
            // PDFium requires a mutex across all calls, even when they concern different documents.
            lock (PdfiumLock)
            {
                try
                {
                    NativePdf.FPDF_InitLibrary();
                }
                catch (DllNotFoundException exception)
                {
                    throw new InvalidOperationException("No se encontró el componente de visualización de PDF.", exception);
                }
                catch (BadImageFormatException exception)
                {
                    throw new InvalidOperationException("El componente de visualización no corresponde a esta versión de la aplicación.", exception);
                }

                try
                {
                    using (var document = new RenderDocument(source))
                        return action(document);
                }
                finally
                {
                    NativePdf.FPDF_DestroyLibrary();
                }
            }
        }

        private sealed partial class RenderDocument : IDisposable
        {
            private readonly FileStream stream;
            private readonly NativePdf.ReadBlock reader;
            private readonly byte[] readBuffer = new byte[64 * 1024];
            private IntPtr handle;
            private Exception? readFailure;

            internal RenderDocument(string path)
            {
                stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                reader = Read;
                try
                {
                    if (stream.Length > uint.MaxValue)
                        throw new InvalidDataException("Los PDF de más de 4 GB exceden el límite del visor.");

                    var access = new NativePdf.FileAccess
                    {
                        Length = (uint)stream.Length,
                        GetBlock = Marshal.GetFunctionPointerForDelegate(reader)
                    };
                    handle = NativePdf.FPDF_LoadCustomDocument(ref access, IntPtr.Zero);
                    uint error = handle == IntPtr.Zero ? NativePdf.FPDF_GetLastError() : 0;
                    ThrowIfReadFailed();
                    if (handle == IntPtr.Zero)
                    {
                        if (error == 4)
                            throw new InvalidDataException("El PDF está protegido. Usa la herramienta Desbloquear PDF con la contraseña correspondiente.");
                        if (error == 5)
                            throw new InvalidDataException("El visor no admite el método de cifrado de este PDF.");

                        throw new InvalidDataException("No se pudo abrir el PDF. El archivo podría estar dañado o tener un formato incompatible.");
                    }

                    PageCount = NativePdf.FPDF_GetPageCount(handle);
                    ThrowIfReadFailed();
                    if (PageCount <= 0)
                        throw new InvalidDataException("El documento no contiene páginas que se puedan visualizar.");
                }
                catch
                {
                    Dispose();
                    throw;
                }
            }

            internal int PageCount { get; }

            internal Bitmap Render(int pageIndex, int maxDimension, double pixelsPerPoint)
            {
                if (pageIndex < 0 || pageIndex >= PageCount)
                    throw new ArgumentOutOfRangeException(nameof(pageIndex), "La página seleccionada no existe.");

                IntPtr page = NativePdf.FPDF_LoadPage(handle, pageIndex);
                try
                {
                    ThrowIfReadFailed();
                    if (page == IntPtr.Zero)
                        throw new InvalidDataException("No se pudo cargar la página seleccionada.");

                    double width = NativePdf.FPDF_GetPageWidthF(page);
                    double height = NativePdf.FPDF_GetPageHeightF(page);
                    if (!(width > 0 && height > 0) || double.IsInfinity(width) || double.IsInfinity(height))
                        throw new InvalidDataException("El tamaño de la página del PDF no es válido.");

                    double scale = Math.Min(pixelsPerPoint, maxDimension / Math.Max(width, height));
                    int pixelWidth = Math.Max(1, (int)Math.Round(width * scale));
                    int pixelHeight = Math.Max(1, (int)Math.Round(height * scale));
                    return RenderBitmap(page, pixelWidth, pixelHeight);
                }
                finally
                {
                    if (page != IntPtr.Zero)
                        NativePdf.FPDF_ClosePage(page);
                }
            }

            private Bitmap RenderBitmap(IntPtr page, int width, int height)
            {
                var bitmap = new Bitmap(width, height, PixelFormat.Format32bppRgb);
                try
                {
                    var bounds = new Rectangle(0, 0, width, height);
                    BitmapData memory = bitmap.LockBits(bounds, ImageLockMode.WriteOnly, bitmap.PixelFormat);
                    try
                    {
                        IntPtr buffer = NativePdf.FPDFBitmap_CreateEx(width, height, NativePdf.OpaqueBgr, memory.Scan0, memory.Stride);
                        if (buffer == IntPtr.Zero)
                            throw new InvalidOperationException("No se pudo preparar la página para la visualización.");

                        try
                        {
                            if (NativePdf.FPDFBitmap_FillRect(buffer, 0, 0, width, height, uint.MaxValue) == 0)
                                throw new InvalidOperationException("No se pudo preparar el fondo de la página.");

                            NativePdf.FPDF_RenderPageBitmap(buffer, page, 0, 0, width, height, 0, NativePdf.RenderFlags);
                            ThrowIfReadFailed();
                        }
                        finally
                        {
                            NativePdf.FPDFBitmap_Destroy(buffer);
                        }
                    }
                    finally
                    {
                        bitmap.UnlockBits(memory);
                    }

                    return bitmap;
                }
                catch
                {
                    bitmap.Dispose();
                    throw;
                }
            }

            private int Read(IntPtr _, uint position, IntPtr target, uint size)
            {
                try
                {
                    stream.Position = position;
                    while (size > 0)
                    {
                        int count = stream.Read(readBuffer, 0, (int)Math.Min(size, (uint)readBuffer.Length));
                        if (count == 0)
                            throw new EndOfStreamException();

                        Marshal.Copy(readBuffer, 0, target, count);
                        target = IntPtr.Add(target, count);
                        size -= (uint)count;
                    }

                    return 1;
                }
                catch (Exception exception)
                {
                    // Report callback failures after control has returned to managed code.
                    readFailure = exception;
                    return 0;
                }
            }

            private void ThrowIfReadFailed()
            {
                if (readFailure != null)
                    throw new IOException("No se pudieron leer los datos del archivo PDF.", readFailure);
            }

            public void Dispose()
            {
                try
                {
                    if (handle != IntPtr.Zero)
                    {
                        NativePdf.FPDF_CloseDocument(handle);
                        handle = IntPtr.Zero;
                    }
                }
                finally
                {
                    stream.Dispose();
                    GC.KeepAlive(reader);
                }
            }
        }

        private static class NativePdf
        {
            private const string Library = "pdfium.dll";
            private const DllImportSearchPath SearchPath = DllImportSearchPath.ApplicationDirectory | DllImportSearchPath.System32;
            internal const int OpaqueBgr = 3;
            internal const int RenderFlags = 0x01 | 0x200; // Annotations and a limited image cache.

            [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
            internal delegate int ReadBlock(IntPtr context, uint position, IntPtr target, uint size);

            [StructLayout(LayoutKind.Sequential)]
            internal struct FileAccess
            {
                internal uint Length;
                internal IntPtr GetBlock;
                internal IntPtr Context;
            }

            [DefaultDllImportSearchPaths(SearchPath)]
            [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
            internal static extern void FPDF_InitLibrary();

            [DefaultDllImportSearchPaths(SearchPath)]
            [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
            internal static extern void FPDF_DestroyLibrary();

            [DefaultDllImportSearchPaths(SearchPath)]
            [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
            internal static extern IntPtr FPDF_LoadCustomDocument(ref FileAccess access, IntPtr password);

            [DefaultDllImportSearchPaths(SearchPath)]
            [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
            internal static extern uint FPDF_GetLastError();

            [DefaultDllImportSearchPaths(SearchPath)]
            [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
            internal static extern void FPDF_CloseDocument(IntPtr document);

            [DefaultDllImportSearchPaths(SearchPath)]
            [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
            internal static extern int FPDF_GetPageCount(IntPtr document);

            [DefaultDllImportSearchPaths(SearchPath)]
            [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
            internal static extern IntPtr FPDF_LoadPage(IntPtr document, int index);

            [DefaultDllImportSearchPaths(SearchPath)]
            [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
            internal static extern void FPDF_ClosePage(IntPtr page);

            [DefaultDllImportSearchPaths(SearchPath)]
            [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
            internal static extern float FPDF_GetPageWidthF(IntPtr page);

            [DefaultDllImportSearchPaths(SearchPath)]
            [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
            internal static extern float FPDF_GetPageHeightF(IntPtr page);

            [DefaultDllImportSearchPaths(SearchPath)]
            [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
            internal static extern IntPtr FPDFBitmap_CreateEx(int width, int height, int format, IntPtr buffer, int stride);

            [DefaultDllImportSearchPaths(SearchPath)]
            [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
            internal static extern int FPDFBitmap_FillRect(IntPtr bitmap, int left, int top, int width, int height, uint color);

            [DefaultDllImportSearchPaths(SearchPath)]
            [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
            internal static extern void FPDF_RenderPageBitmap(IntPtr bitmap, IntPtr page, int x, int y, int width, int height, int rotation, int flags);

            [DefaultDllImportSearchPaths(SearchPath)]
            [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
            internal static extern void FPDFBitmap_Destroy(IntPtr bitmap);
        }
    }
}
