# QPDF 12.4.2 para Windows

All-Star PDF ejecuta los binarios oficiales de QPDF compilados con MinGW. La carpeta incluye los avisos de QPDF, de sus bibliotecas enlazadas estáticamente y del entorno de ejecución que se distribuye junto al ejecutable.

This software is based in part on the work of the Independent JPEG Group.

| Componente | Versión | Aviso incluido |
| --- | --- | --- |
| QPDF | 12.4.2 | `QPDF-LICENSE.txt` y `QPDF-NOTICE.md` |
| OpenSSL | 3.6.4 | `OpenSSL-LICENSE.txt` |
| libjpeg-turbo | 3.2.0 | `libjpeg-turbo-LICENSE.md` y `libjpeg-turbo-README.ijg` |
| zlib | 1.3.2 | `zlib-LICENSE.txt` |
| libgcc y libstdc++ de MSYS2 | 16.2.0-4 | `GCC-COPYING3.txt` y `GCC-COPYING.RUNTIME.txt` |
| winpthreads de MSYS2 y entorno de ejecución MinGW-w64 | 14.0.0.r426.g4564ee4b5-1 | `winpthreads-COPYING.txt` y `MinGW-w64-COPYING.RUNTIME.txt` |

## Paquetes de origen

- [QPDF para x86](https://github.com/qpdf/qpdf/releases/download/v12.4.2/qpdf-12.4.2-mingw32.zip) — SHA-256 `6af53218eec293debb21e8036a95dfda0d690eef09f2f9023a22db0e3ad061fa`.
- [QPDF para x64](https://github.com/qpdf/qpdf/releases/download/v12.4.2/qpdf-12.4.2-mingw64.zip) — SHA-256 `773d2fa0c7d161e2271430734338e560a07b25d0edf11ceee8e53de435012766`.

## Código fuente

- [QPDF 12.4.2](https://github.com/qpdf/qpdf/releases/download/v12.4.2/qpdf-12.4.2.tar.gz)
- [OpenSSL 3.6.4](https://github.com/openssl/openssl/tree/openssl-3.6.4)
- [libjpeg-turbo 3.2.0](https://github.com/libjpeg-turbo/libjpeg-turbo/tree/3.2.0)
- [zlib 1.3.2](https://github.com/madler/zlib/tree/v1.3.2)
- [GCC 16.2.0-4 con las recetas y los parches de MSYS2](https://repo.msys2.org/mingw/sources/mingw-w64-gcc-16.2.0-4.src.tar.zst)
- [MinGW-w64 winpthreads con la receta de MSYS2](https://repo.msys2.org/mingw/sources/mingw-w64-winpthreads-14.0.0.r426.g4564ee4b5-1.src.tar.zst)
