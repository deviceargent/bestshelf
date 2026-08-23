using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using ComIDataObject = System.Runtime.InteropServices.ComTypes.IDataObject;

namespace DropShelf;

/// <summary>
/// Cuando arrastrás una imagen desde Chrome/Edge, el navegador NO te da un archivo real
/// en disco: te da un "descriptor" (nombre sugerido) + un stream de bytes en memoria,
/// bajo los formatos de portapapeles "FileGroupDescriptorW" y "FileContents".
/// WinForms no expone esto por su API pública (DataObject.GetData(string) no alcanza
/// porque FileContents necesita indicar el índice del ítem), así que bajamos al
/// IDataObject de COM crudo, tal cual lo usa el propio Explorador de Windows.
/// </summary>
internal static class VirtualFileReader
{
    private const string CFSTR_FILEDESCRIPTORW = "FileGroupDescriptorW";
    private const string CFSTR_FILECONTENTS = "FileContents";

    // Tamaño fijo de un FILEDESCRIPTORW en bytes (layout oficial de shlobj.h).
    private const int FileDescriptorSize = 592;
    private const int FileNameOffset = 72; // offset de cFileName dentro del struct
    private const int MaxFileName = 260;

    internal record VirtualFile(string FileName, byte[] Content);

    /// <summary>
    /// Pregunta barata: ¿el IDataObject trae el formato de archivos virtuales?
    /// Solo hace QueryGetData, no lee ningún byte. Para usar en DragEnter;
    /// los contenidos se leen recién en el Drop con TryReadVirtualFiles.
    /// </summary>
    internal static bool HasVirtualFiles(System.Windows.Forms.IDataObject wfData)
    {
        if (wfData is not ComIDataObject comData) return false;
        try
        {
            return HasFormat(comData, CFSTR_FILEDESCRIPTORW);
        }
        catch
        {
            // COM puede lanzar si el origen ya no está vivo.
            return false;
        }
    }

    /// <summary>
    /// Intenta extraer archivos virtuales del IDataObject de un evento de drag&drop.
    /// Devuelve null si el origen no trae este formato (ej: viene de un Explorador normal,
    /// en cuyo caso hay que usar DataFormats.FileDrop, que sí es un archivo real).
    /// </summary>
    internal static List<VirtualFile>? TryReadVirtualFiles(System.Windows.Forms.IDataObject wfData)
    {
        try
        {
            if (wfData is not ComIDataObject comData) return null;
            if (!HasFormat(comData, CFSTR_FILEDESCRIPTORW)) return null;

            var names = ReadFileNames(comData);
            if (names.Count == 0) return null;

            var results = new List<VirtualFile>(names.Count);
            for (int i = 0; i < names.Count; i++)
            {
                byte[]? bytes = ReadFileContents(comData, i);
                if (bytes != null)
                    results.Add(new VirtualFile(SanitizeFileName(names[i]), bytes));
            }
            return results.Count > 0 ? results : null;
        }
        catch
        {
            // Cualquier fallo de COM (origen muerto, formato inesperado) => null.
            return null;
        }
    }

    private static bool HasFormat(ComIDataObject comData, string format)
    {
        short cf = (short)DataFormats.GetFormat(format).Id;
        var fmt = new FORMATETC
        {
            cfFormat = cf,
            ptd = IntPtr.Zero,
            dwAspect = DVASPECT.DVASPECT_CONTENT,
            lindex = -1,
            tymed = TYMED.TYMED_HGLOBAL
        };
        return comData.QueryGetData(ref fmt) == 0; // S_OK
    }

    private static List<string> ReadFileNames(ComIDataObject comData)
    {
        var names = new List<string>();
        short cf = (short)DataFormats.GetFormat(CFSTR_FILEDESCRIPTORW).Id;
        var fmt = new FORMATETC
        {
            cfFormat = cf,
            ptd = IntPtr.Zero,
            dwAspect = DVASPECT.DVASPECT_CONTENT,
            lindex = -1,
            tymed = TYMED.TYMED_HGLOBAL
        };

        comData.GetData(ref fmt, out STGMEDIUM medium);
        try
        {
            IntPtr ptr = GlobalLock(medium.unionmember);
            try
            {
                int count = Marshal.ReadInt32(ptr); // primeros 4 bytes: cItems
                for (int i = 0; i < count; i++)
                {
                    IntPtr entryPtr = ptr + 4 + (i * FileDescriptorSize) + FileNameOffset;
                    string name = Marshal.PtrToStringUni(entryPtr, MaxFileName).TrimEnd('\0');
                    names.Add(name);
                }
            }
            finally
            {
                GlobalUnlock(medium.unionmember);
            }
        }
        finally
        {
            ReleaseStgMedium(ref medium);
        }
        return names;
    }

    private static byte[]? ReadFileContents(ComIDataObject comData, int index)
    {
        short cf = (short)DataFormats.GetFormat(CFSTR_FILECONTENTS).Id;

        // Probamos primero IStream (lo más común para imágenes de navegador),
        // y si el origen no lo soporta, caemos a HGLOBAL.
        foreach (var tymed in new[] { TYMED.TYMED_ISTREAM, TYMED.TYMED_HGLOBAL })
        {
            var fmt = new FORMATETC
            {
                cfFormat = cf,
                ptd = IntPtr.Zero,
                dwAspect = DVASPECT.DVASPECT_CONTENT,
                lindex = index,
                tymed = tymed
            };

            if (comData.QueryGetData(ref fmt) != 0) continue;

            comData.GetData(ref fmt, out STGMEDIUM medium);
            try
            {
                if (medium.tymed == TYMED.TYMED_ISTREAM)
                {
                    var stream = (IStream)Marshal.GetObjectForIUnknown(medium.unionmember);
                    return ReadAllFromIStream(stream);
                }
                if (medium.tymed == TYMED.TYMED_HGLOBAL)
                {
                    return ReadAllFromHGlobal(medium.unionmember);
                }
            }
            finally
            {
                ReleaseStgMedium(ref medium);
            }
        }
        return null;
    }

    private static byte[] ReadAllFromIStream(IStream stream)
    {
        // No confiamos en cbSize del Stat: algunos orígenes reportan 0 (o un valor
        // enorme) y pedir STATSTG con nombre filtra memoria (pwcsName nunca se
        // libera). Leemos por chunks hasta EOF y armamos el buffer al vuelo.
        using var output = new MemoryStream();
        var buffer = new byte[65536];
        IntPtr bytesReadPtr = Marshal.AllocHGlobal(sizeof(int));
        try
        {
            while (true)
            {
                stream.Read(buffer, buffer.Length, bytesReadPtr);
                int read = Marshal.ReadInt32(bytesReadPtr);
                if (read <= 0) break;
                output.Write(buffer, 0, read);
                if (output.Length > int.MaxValue) throw new IOException("Archivo virtual demasiado grande.");
            }
        }
        finally
        {
            Marshal.FreeHGlobal(bytesReadPtr);
            Marshal.ReleaseComObject(stream);
        }
        return output.ToArray();
    }

    private static byte[] ReadAllFromHGlobal(IntPtr hGlobal)
    {
        IntPtr ptr = GlobalLock(hGlobal);
        try
        {
            int size = (int)GlobalSize(hGlobal);
            var buffer = new byte[size];
            Marshal.Copy(ptr, buffer, 0, size);
            return buffer;
        }
        finally
        {
            GlobalUnlock(hGlobal);
        }
    }

    private static string SanitizeFileName(string name)
    {
        foreach (char c in Path.GetInvalidFileNameChars())
            name = name.Replace(c, '_');
        return string.IsNullOrWhiteSpace(name) ? $"imagen_{Guid.NewGuid():N}.png" : name;
    }

    [DllImport("kernel32.dll")]
    private static extern IntPtr GlobalLock(IntPtr hMem);

    [DllImport("kernel32.dll")]
    private static extern bool GlobalUnlock(IntPtr hMem);

    [DllImport("kernel32.dll")]
    private static extern UIntPtr GlobalSize(IntPtr hMem);

    [DllImport("ole32.dll")]
    private static extern void ReleaseStgMedium(ref STGMEDIUM medium);
}
