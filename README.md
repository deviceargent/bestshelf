🇦🇷 Español (este documento) | 🇬🇧 [English](README.en.md)
# DropShelf

Un "peek desktop" lateral para Windows 11: vive escondido como una tira fina de
7px pegada al borde izquierdo de la pantalla (centrada verticalmente), y se
expande a un panel de 288px cuando el mouse se acerca o cuando empezás a
arrastrar algo hacia ahí. Sirve como zona intermedia de drag & drop entre el
escritorio/otras apps y el navegador maximizado.

## Funcionalidades

- **Shelf**: soltá archivos (reales desde el Explorador, o imágenes virtuales
  directas de Chrome/Edge) y quedan esperando; arrastralos hacia cualquier app.
  Arrastrar una tarjeta a una carpeta del Explorador la **mueve** fuera del shelf.
- **Tira de ubicaciones**: columna vertical con íconos desnuros de Escritorio,
  Descargas, Documentos e Imágenes — soltá tarjetas encima para moverlas ahí, o
  soltá contenido externo para guardarlo directo en esa carpeta. "Este equipo"
  queda entre medio como separador decorativo para no confundir zonas.
- **UI localizada**: inglés por defecto, con español, portugués, francés,
  alemán, italiano, ruso, japonés, chino simplificado y coreano. Toma el idioma
  de interfaz del sistema automáticamente.
- **Instalador** (Inno Setup): hereda el idioma del sistema, instala por usuario
  por defecto (sin UAC), acceso directo en el menú inicio y auto-arranque opcional.

## Cómo compilar y correr

Necesitás el **.NET 8 SDK** (Desktop) en Windows: https://dotnet.microsoft.com/download

```powershell
dotnet build -c Release
dotnet bin\Release\net8.0-windows10.0.19041.0\DropShelf.exe
```

O simplemente abrí la carpeta con Visual Studio 2022 (File → Open → Folder) y
apretá F5. No hace falta ningún paquete NuGet adicional: todo es .NET/WinForms
base + P/Invoke a `user32.dll`, `dwmapi.dll`, `shell32.dll`, `kernel32.dll` y
`ole32.dll`, que vienen con cualquier Windows.

El workflow de CI también publica un exe single-file y arma el instalador
(`installer/DropShelf.iss`, requiere Inno Setup 6.5+ por los ISL incluidos).

## Qué hace cada archivo

| Archivo | Rol |
|---|---|
| `Program.cs` | Entry point, evita instancias duplicadas |
| `ShelfForm.cs` | La ventana principal: geometría, expandir/colapsar, drag&drop entrante |
| `LocationButton.cs` | Las ubicaciones fijas de la tira lateral (destinos de drop) |
| `ShelfFiles.cs` | Operaciones de archivo compartidas: importar / guardar virtual / mover a destino |
| `Localizer.cs` | Carga las cadenas de UI desde `i18n/*.json` embebidos según idioma del sistema |
| `NativeMethods.cs` | P/Invoke a DWM (Mica/Acrylic, esquinas), user32 y shell32 |
| `VirtualFileReader.cs` | Lee imágenes arrastradas desde el navegador (archivos virtuales vía COM) |
| `ThumbCard.cs` | La tarjeta de cada archivo: pintado + drag nativo *hacia afuera* (prefiere mover) |
| `ThumbnailFactory.cs` | Genera la miniatura (imagen real, ícono de shell o ícono de stock) |
| `i18n/*.json` | Traducciones: en, es, pt, fr, de, it, ru, ja, zh-CN, ko |

## El punto más delicado: archivos virtuales del navegador

Cuando arrastrás una imagen desde el Explorador de Windows, el sistema te da
un archivo real (`CF_HDROP`) — trivial de manejar, y ya está soportado.

Cuando arrastrás una imagen **desde una página web en Chrome/Edge**, el
navegador no tiene un archivo en disco todavía: te pasa un descriptor de
nombre (`FileGroupDescriptorW`) más el contenido en un stream (`FileContents`)
por cada ítem. La API pública de WinForms (`IDataObject.GetData(string)`) no
permite pedir un `FileContents` por índice cuando hay varios ítems, así que
`VirtualFileReader.cs` castea el objeto al `IDataObject` de COM crudo
(`System.Runtime.InteropServices.ComTypes.IDataObject`) y arma el `FORMATETC`
a mano — es el mismo mecanismo interno que usa el propio Explorador.

Si al testear ves que algún navegador o alguna imagen puntual no cae bien acá
(por ejemplo, imágenes SVG servidas como texto, o sitios que bloquean el drag),
avisame con el caso concreto y lo ajusto — esta parte depende de cómo cada
sitio/navegador arma el `IDataObject`, y hay variaciones entre Chrome, Edge y
Firefox que a veces requieren un formato de respaldo distinto.

## Ideas para siguientes iteraciones (no incluidas todavía)

- Icono en la bandeja del sistema con opción de "vaciar shelf" / salir
- Límite de tamaño / auto-limpieza de archivos viejos en la carpeta shelf
- Multi-monitor: hoy se posiciona en el monitor donde está el cursor al
  iniciar; podría re-posicionarse dinámicamente si movés la ventana del
  navegador a otro monitor
- Configuración de ancho/alto/posición (izquierda vs derecha) vía un archivo
  `settings.json` simple, sin UI de configuración
