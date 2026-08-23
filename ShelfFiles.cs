namespace DropShelf;

/// <summary>
/// Operaciones de archivo compartidas entre el shelf y los botones de ubicación:
/// importar archivos reales, guardar archivos virtuales del navegador y rutas
/// únicas destino. Todas las operaciones apuntan a la carpeta destino que se pasa
/// por parámetro y devuelven el path final generado (o null si fallaron).
/// </summary>
internal static class ShelfFiles
{
    /// <summary>Copia un archivo real a destDir. Silencioso si falla (bloqueado/permisos).</summary>
    internal static string? ImportInto(string destDir, string sourcePath)
    {
        try
        {
            if (Directory.Exists(sourcePath)) return null; // no manejamos carpetas, solo archivos
            string dest = UniquePath(Path.Combine(destDir, Path.GetFileName(sourcePath)));
            File.Copy(sourcePath, dest, overwrite: false);
            return dest;
        }
        catch
        {
            // archivo bloqueado / permisos / lo que sea: lo ignoramos silenciosamente,
            // no vale la pena romper la experiencia por un archivo puntual.
            return null;
        }
    }

    /// <summary>Guarda un archivo virtual (del navegador) en destDir. Silencioso si falla.</summary>
    internal static string? SaveVirtualInto(string destDir, VirtualFileReader.VirtualFile vf)
    {
        try
        {
            string dest = UniquePath(Path.Combine(destDir, vf.FileName));
            File.WriteAllBytes(dest, vf.Content);
            return dest;
        }
        catch
        {
            // sin espacio / permisos: ignoramos este archivo puntual.
            return null;
        }
    }

    /// <summary>Mueve un archivo del shelf a destDir (File.Move resuelve cross-volume solo).</summary>
    internal static string? MoveInto(string destDir, string sourcePath)
    {
        try
        {
            if (!File.Exists(sourcePath)) return null;
            string dest = UniquePath(Path.Combine(destDir, Path.GetFileName(sourcePath)));
            File.Move(sourcePath, dest);
            return dest;
        }
        catch
        {
            return null;
        }
    }

    internal static string UniquePath(string path)
    {
        if (!File.Exists(path)) return path;
        string dir = Path.GetDirectoryName(path)!;
        string name = Path.GetFileNameWithoutExtension(path);
        string ext = Path.GetExtension(path);
        int i = 1;
        string candidate;
        do
        {
            candidate = Path.Combine(dir, $"{name} ({i}){ext}");
            i++;
        } while (File.Exists(candidate));
        return candidate;
    }
}
