# All-Star PDF 0.2

Herramientas de escritorio en español para documentos PDF. Los archivos se procesan en el equipo. El programa funciona sin cuenta, suscripción ni clave de API. Las herramientas de archivos locales funcionan sin conexión una vez disponibles sus complementos.

## Instalar o abrir la aplicación

1. Consulta **Configuración → Sistema → Acerca de → Tipo de sistema** en Windows.
2. Ejecuta `All-Star-PDF-Setup-x86.exe` para Windows 10 de 32 bits o `All-Star-PDF-Setup-x64.exe` para Windows 10 y 11 con procesador Intel o AMD de 64 bits.
3. Abre **All-Star PDF** desde el menú Inicio. Puedes quitarla desde **Configuración → Aplicaciones**.

El instalador usa la carpeta de aplicaciones de tu cuenta y funciona sin permisos de administrador. Los instaladores carecen de firma digital. Para usar la versión portátil, elige el ZIP de tu arquitectura, extráelo completo y abre `All-Star PDF.exe` en la carpeta extraída.

Ambos paquetes usan [.NET Framework 4.8](https://learn.microsoft.com/en-us/dotnet/framework/get-started/system-requirements), incluido en Windows 10 22H2. Windows 11 incluye 4.8 o 4.8.1. Los ejecutables de 32 y 64 bits se probaron en Windows 11 x64. La validación en equipos con Windows 10 y Windows 11 ARM64 queda pendiente.

### Complementos gratuitos

- **Office y HTML local a PDF** usan LibreOffice. Instala la versión para tu Windows. También puedes indicar una copia portátil mediante la variable `ALL_STAR_PDF_SOFFICE`, con la ruta completa a `soffice.exe` o `soffice.com`. La conversión de PDF a DOCX, XLSX y PPTX viene en el ZIP. [Descarga oficial de LibreOffice](https://es.libreoffice.org/descarga/libreoffice/) · [Archivos oficiales por versión y arquitectura](https://download.documentfoundation.org/libreoffice/stable/)
- **OCR** trae Tesseract y los modelos de español e inglés. Si Windows indica que falta Visual C++, instala el paquete gratuito que coincida con el ZIP de All-Star PDF. [Microsoft Visual C++ x86](https://aka.ms/vc14/vc_redist.x86.exe) · [Microsoft Visual C++ x64](https://aka.ms/vc14/vc_redist.x64.exe)
- **PDF/A-2b** usa una instalación local de Ghostscript. La prueba se realizó con Ghostscript 10.08.0 y la conformidad de los archivos de prueba se comprobó con veraPDF. [Descarga oficial de Ghostscript](https://ghostscript.com/releases/gsdnld.html) · [veraPDF](https://verapdf.org/software/)

## Herramientas

| Herramienta | Uso |
| --- | --- |
| Unir | Añade PDF y arréglalos en el orden de salida. |
| Dividir | Deja el campo vacío para un PDF por página, o escribe grupos como `1-3 / 4,6`. |
| Extraer, eliminar y reordenar | Selecciona páginas con números o rangos. Para reordenar incluye cada página una vez. |
| Rotar y recortar | Gira el documento completo o introduce márgenes en milímetros. Para un recorte asimétrico escribe `arriba / derecha / abajo / izquierda`. |
| Comparar | Genera un PDF de comparación visual de dos archivos y resalta diferencias. |
| Comprimir y reparar | QPDF ofrece compresión sin pérdida y dos perfiles que pueden volver a codificar imágenes. La reparación intenta reconstruir archivos con daños recuperables. |
| OCR | Añade texto seleccionable en páginas escaneadas. El reconocimiento depende de la nitidez y el idioma. Las páginas con texto seleccionable existente se conservan y se omiten durante el reconocimiento. |
| Imágenes a PDF y PDF a JPG | Crea un PDF a partir de JPG o PNG, o exporta las páginas completas a JPG. |
| Extraer imágenes | Guarda en PNG las imágenes incrustadas en páginas y grupos anidados. Usa las dimensiones originales de la imagen. Las máscaras separadas de transparencia quedan fuera de la extracción. |
| Office y HTML a PDF | Admite Word, Excel, PowerPoint, OpenDocument y archivos HTML locales mediante LibreOffice. |
| Página web a PDF | Imprime una dirección HTTP o HTTPS con Edge o Chrome instalado. Las páginas en línea requieren conexión y se abren con un perfil temporal de navegador. |
| PDF a Word | Genera un DOCX de texto seleccionable, con un salto de página por cada página del PDF. La maquetación compleja se simplifica. |
| PDF a Excel | Coloca texto seleccionable en celdas de un XLSX a partir de la posición visual de las columnas. Está pensado para tablas sencillas y los valores se escriben como texto. |
| PDF a PowerPoint | Coloca la imagen de cada página en una diapositiva PPTX. |
| PDF a Markdown y resumen | Exporta texto seleccionable o genera un resumen extractivo con referencias de página. Para escaneos, primero aplica OCR. |
| PDF a PDF/A | Convierte a PDF/A-2b con un perfil sRGB para el archivo a largo plazo. |
| Añadir texto, numerar y marcar | Añade texto posicionado en una página, números de página o una marca de agua de texto. |
| Rellenar formulario | Introduce `nombre=valor` por línea para campos AcroForm de texto y casillas. Los campos de texto admiten caracteres de Europa occidental. |
| Proteger y desbloquear | Cifra con AES-256 o quita la protección con la contraseña de propietario. |
| Censurar | Dibuja rectángulos sobre la vista previa. La salida es un PDF nuevo con las zonas eliminadas de las imágenes de página, sin texto seleccionable ni estructuras interactivas del original. |
| Firma manuscrita | Añade un JPG o PNG de tu firma al final del PDF. |
| Firma con certificado | Firma localmente con un PFX o P12 que contenga su clave privada. La confianza depende del certificado del firmante y del lector de PDF. |
| Flujos de trabajo | Encadena operaciones. Escribe un paso por línea, por ejemplo `recortar \| 5`, `numerar`, `marca \| Borrador`, `ocr \| spa`, `comprimir`. Usa **Guardar** y **Abrir** para reutilizar el flujo. |

Al combinar, dividir, eliminar o extraer páginas, revisa los marcadores y campos de formulario del resultado. Algunas estructuras interactivas pertenecen al documento original y pueden perderse al copiar las páginas. Guardar cambios en un PDF firmado puede invalidar sus firmas. Los PDF de gran tamaño pueden exigir más memoria de la disponible en equipos de 32 bits.

## Compilar en Windows

Instala el SDK de .NET 10. La primera compilación de los paquetes descarga las versiones fijadas de NuGet y los binarios públicos de QPDF, cuyos hashes verifica el script.

```powershell
.\Build.ps1
.\Build-Installers.ps1
```

`Build.ps1` genera ambos ZIP en `dist`. El parámetro `-OutputDirectory` indica otra carpeta de salida y `-ToolCache` permite reutilizar los ZIP oficiales de QPDF ya descargados.

`Build-Installers.ps1` crea los dos instaladores a partir de esos ZIP. Usa [NSIS](https://nsis.sourceforge.io/) y descarga una copia portátil verificada si el compilador no está disponible. Puedes indicar una copia que ya tengas con `-MakensisPath`.
