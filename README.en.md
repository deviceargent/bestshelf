# DropShelf

A lateral "peek desktop" for Windows 11: it hides as a thin 7px sliver against
the left edge of the screen (vertically centered), and expands to a 288px
panel when the mouse gets close or when you start dragging something toward
it. It works as an intermediate drag & drop zone between the desktop/other
apps and a maximized browser.

## Features

- **Shelf**: drop files (real ones from Explorer, or virtual images straight
  from Chrome/Edge) and they wait in the shelf; drag them out to any app.
  Dragging a card to an Explorer folder **moves** it out of the shelf.
- **Locations strip**: bare-icon vertical rail with your Desktop, Downloads,
  Documents and Pictures folders — drop cards on them to move them there, or
  drop external content to save it directly into that folder. "This PC" sits
  between them as a decorative separator so you don't fumble between zones.
- **Localized UI**: English by default, with Spanish, Portuguese, French,
  German, Italian, Russian, Japanese, Simplified Chinese and Korean. It picks
  the OS display language automatically.
- **Installer** (Inno Setup): inherits the system language too, per-user by
  default (no admin prompt), Start Menu shortcut and optional launch-on-startup.

## How to build and run

You need the **.NET 8 SDK** (Desktop) on Windows: https://dotnet.microsoft.com/download

```powershell
dotnet build -c Release
dotnet bin\Release\net8.0-windows10.0.19041.0\DropShelf.exe
```

Or just open the folder with Visual Studio 2022 (File → Open → Folder) and hit
F5. No extra NuGet packages needed: everything is base .NET/WinForms +
P/Invoke to `user32.dll`, `dwmapi.dll`, `shell32.dll`, `kernel32.dll` and
`ole32.dll`, all of which ship with any Windows install.

The CI workflow also publishes a single-file exe and builds the installer
(`installer/DropShelf.iss`, needs Inno Setup 6.5+ for the bundled ISLs).

## What each file does

| File | Role |
|---|---|
| `Program.cs` | Entry point, prevents duplicate instances |
| `ShelfForm.cs` | Main window: geometry, expand/collapse, incoming drag & drop |
| `LocationButton.cs` | The fixed locations of the side rail (drop targets) |
| `ShelfFiles.cs` | Shared file ops: import / save virtual / move into any destination |
| `Localizer.cs` | Loads UI strings from embedded `i18n/*.json` matching the OS language |
| `NativeMethods.cs` | P/Invoke to DWM (Mica/Acrylic, rounded corners) and user32/shell32 |
| `VirtualFileReader.cs` | Reads images dragged from the browser (virtual files via COM) |
| `ThumbCard.cs` | Each file's card: rendering + native drag *outward* (move preferred) |
| `ThumbnailFactory.cs` | Generates the thumbnail (real image, shell icon or stock icon) |
| `i18n/*.json` | Translations: en, es, pt, fr, de, it, ru, ja, zh-CN, ko |

## The trickiest part: browser virtual files

When you drag an image from Windows Explorer, the system hands you a real
file (`CF_HDROP`) — trivial to handle.

When you drag an image **from a web page in Chrome/Edge**, the browser
doesn't have a file on disk yet: it gives you a name descriptor
(`FileGroupDescriptorW`) plus the content as a stream (`FileContents`) per
item. WinForms' public API (`IDataObject.GetData(string)`) doesn't let you
request a `FileContents` by index when there are multiple items, so
`VirtualFileReader.cs` casts the object to the raw COM `IDataObject`
(`System.Runtime.InteropServices.ComTypes.IDataObject`) and builds the
`FORMATETC` by hand — the same mechanism Windows Explorer itself uses
internally.

If while testing you find a browser or a particular image that doesn't
behave well here (e.g. SVGs served as text, or sites that block dragging),
let me know the specific case and I'll adjust it — this part depends on how
each site/browser builds its `IDataObject`, and there are variations between
Chrome, Edge, and Firefox that sometimes need a different fallback format.

## Ideas for future iterations (not included yet)

- System tray icon with a "clear shelf" / quit option
- Size limit / auto-cleanup of old files in the shelf folder
- Multi-monitor: today it positions itself on the monitor where the cursor
  is at startup; it could re-position dynamically if you move the browser
  window to another monitor
- Width/height/position (left vs right) configuration via a simple
  `settings.json` file, no config UI
