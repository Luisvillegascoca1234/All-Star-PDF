# Componentes de OCR

Los binarios de Windows para x86 y x64 se obtienen del paquete [TesseractOCR 5.5.4](https://www.nuget.org/packages/TesseractOCR/5.5.4). El paquete incluye Tesseract 5.5.4 y Leptonica 1.87.0. Se distribuyen los binarios nativos de la arquitectura correspondiente.

Los modelos `eng.traineddata` y `spa.traineddata` corresponden a la versión 4.1.0 de [tessdata_fast](https://github.com/tesseract-ocr/tessdata_fast/tree/65727574dfcd264acbb0c3e07860e4e9e9b22185).

Las licencias adjuntas incluyen los códecs identificados por `tesseract --version` en los binarios para ambas arquitecturas.

| Códec | Versión | Origen |
| --- | --- | --- |
| giflib | 6.1.3 | [giflib](https://sourceforge.net/projects/giflib/) |
| libjpeg-turbo | 3.2.1 | [libjpeg-turbo](https://github.com/libjpeg-turbo/libjpeg-turbo/tree/3.2.1) |
| libpng | 1.6.59 | [libpng](https://github.com/pnggroup/libpng/tree/v1.6.59) |
| libtiff | 4.7.2 | [libtiff](https://download.osgeo.org/libtiff/) |
| zlib | 1.4 | [zlib](https://github.com/madler/zlib/tree/v1.4) |
| libwebp | 1.6.0 | [libwebp](https://github.com/webmproject/libwebp/tree/v1.6.0) |
| OpenJPEG | 2.5.4 | [OpenJPEG](https://github.com/uclouvain/openjpeg/tree/v2.5.4) |

El motor necesita Microsoft Visual C++ Redistributable v14 de la arquitectura de la aplicación, disponible en el sitio de Microsoft. [Descargas de Microsoft Visual C++](https://learn.microsoft.com/es-es/cpp/windows/latest-supported-vc-redist/)
