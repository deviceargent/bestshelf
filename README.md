🇦🇷 Español (este documento) | 🇬🇧 [English](README.en.md)
# DropShelf

Un "peek desktop" lateral para Windows 11: vive escondido como una tira fina de
7px pegada al borde izquierdo de la pantalla (centrada verticalmente), y se
expande a un panel de 230px cuando el mouse se acerca o cuando empezás a
arrastrar algo hacia ahí. Sirve como zona intermedia de drag & drop entre el
escritorio/otras apps y el navegador maximizado.

## Cómo compilar y correr

Necesitás el **.NET 8 SDK** (Desktop) en Windows: https://dotnet.microsoft.com/download

```powershell
cd DropShelf
dotnet build -c Release
dotnet bin\Release\net8.0-windows10.0.19041.0\DropShelf.exe
```

O simplemente abrí la carpeta con Visual Studio 2022 (File → Open → Folder) y
apretá F5. No hace falta ningún paquete NuGet adicional: todo es .NET/WinForms
base + P/Invoke a `user32.dll`, `dwmapi.dll`, `shell32.dll`, `kernel32.dll` y
`ole32.dll`, que vienen con cualquier Windows.

**No lo pude compilar ni testear yo acá** porque este sandbox es Linux y esto
apunta a `net8.0-windows` (WinForms + APIs de escritorio no existen fuera de
Windows). Es código escrito con cuidado y patrones bien establecidos, pero
esperá tener que iterar un poco una vez que lo corras en tu máquina —
especialmente la parte de archivos virtuales (ver abajo).

## Qué hace cada archivo

| Archivo | Rol |
|---|---|
| `Program.cs` | Entry point, evita instancias duplicadas |
| `ShelfForm.cs` | La ventana principal: geometría, expandir/colapsar, drag&drop entrante |
| `NativeMethods.cs` | P/Invoke a DWM (Mica/Acrylic, esquinas redondeadas) y user32 (posición, estilos) |
| `VirtualFileReader.cs` | Lee imágenes arrastradas desde el navegador (archivos virtuales vía COM) |
| `ThumbCard.cs` | La tarjetita de cada archivo: pintado + drag nativo *hacia afuera* |
| `ThumbnailFactory.cs` | Genera la miniatura (imagen real o ícono de shell) |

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
- Arrancar con Windows (entrada en el Registro o acceso directo en `shell:startup`)
- Límite de tamaño / auto-limpieza de archivos viejos en la carpeta shelf
- Multi-monitor: hoy se posiciona en el monitor donde está el cursor al
  iniciar; podría re-posicionarse dinámicamente si movés la ventana del
  navegador a otro monitor
- Configuración de ancho/alto/posición (izquierda vs derecha) vía un archivo
  `settings.json` simple, sin UI de configuración
