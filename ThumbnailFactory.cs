using System.Runtime.InteropServices;

namespace DropShelf;

/// <summary>
/// Genera la miniatura de un archivo para mostrar en la tarjeta:
/// - Si es una imagen soportada por GDI+, usa la imagen real (con downscale).
/// - Si no, pide a shell32 el icono asociado al tipo de archivo (igual que el Explorador).
/// </summary>
internal static class ThumbnailFactory
{
    private static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".webp", ".tif", ".tiff", ".ico"
    };

    internal static Image GetThumbnail(string filePath, int size)
    {
        string ext = Path.GetExtension(filePath);
        if (ImageExtensions.Contains(ext))
        {
            try
            {
                using var original = Image.FromFile(filePath);
                return ResizeCropSquare(original, size);
            }
            catch
            {
                // archivo de imagen corrupto/no soportado por GDI+ (ej: webp en algunos casos):
                // caemos al icono genérico de abajo.
            }
        }

        return GetShellIcon(filePath, size);
    }

    private static Image ResizeCropSquare(Image src, int size)
    {
        var bmp = new Bitmap(size, size);
        using var g = Graphics.FromImage(bmp);
        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;

        // Recorte central para que el thumbnail sea cuadrado sin deformar la imagen.
        float srcRatio = (float)src.Width / src.Height;
        Rectangle srcRect;
        if (srcRatio > 1)
        {
            int w = src.Height;
            srcRect = new Rectangle((src.Width - w) / 2, 0, w, src.Height);
        }
        else
        {
            int h = src.Width;
            srcRect = new Rectangle(0, (src.Height - h) / 2, src.Width, h);
        }

        g.DrawImage(src, new Rectangle(0, 0, size, size), srcRect, GraphicsUnit.Pixel);
        return bmp;
    }

    /// <summary>
    /// Ícono de shell para un path existente (archivo o carpeta). Con pad=true lo
    /// encoge con margen (estética de tarjeta); con pad=false ocupa todo el lienzo
    /// (íconos chicos de la tira de ubicaciones).
    /// </summary>
    internal static Image GetShellIcon(string filePath, int size, bool padIcon = true)
    {
        var shfi = new SHFILEINFO();
        uint flags = SHGFI_ICON | SHGFI_LARGEICON;
        IntPtr result = SHGetFileInfo(filePath, 0, ref shfi, (uint)Marshal.SizeOf<SHFILEINFO>(), flags);

        if (result != IntPtr.Zero && shfi.hIcon != IntPtr.Zero)
        {
            try
            {
                using var icon = Icon.FromHandle(shfi.hIcon);
                return IconToBitmap(icon, size, padIcon);
            }
            finally
            {
                DestroyIcon(shfi.hIcon);
            }
        }

        // Último recurso: un cuadrado gris liso.
        return FallbackBitmap(size);
    }

    /// <summary>Ícono de stock del sistema (SIID_*) para elementos sin path real.</summary>
    internal static Image GetStockIcon(int siid, int size)
    {
        var info = new NativeMethods.SHSTOCKICONINFO();
        info.cbSize = (uint)Marshal.SizeOf<NativeMethods.SHSTOCKICONINFO>();
        int hr = NativeMethods.SHGetStockIconInfo((uint)siid, NativeMethods.SHGSI_ICON, ref info);

        if (hr == 0 && info.hIcon != IntPtr.Zero)
        {
            try
            {
                using var icon = Icon.FromHandle(info.hIcon);
                return IconToBitmap(icon, size, padIcon: false);
            }
            finally
            {
                DestroyIcon(info.hIcon);
            }
        }

        return FallbackBitmap(size);
    }

    private static Bitmap IconToBitmap(Icon icon, int size, bool padIcon)
    {
        var bmp = new Bitmap(size, size);
        using (var g = Graphics.FromImage(bmp))
        {
            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            int margin = padIcon ? size / 4 : 0;
            g.DrawIcon(icon, new Rectangle(margin, margin, size - margin * 2, size - margin * 2));
        }
        return bmp;
    }

    private static Bitmap FallbackBitmap(int size)
    {
        var fallback = new Bitmap(size, size);
        using (var g = Graphics.FromImage(fallback))
            g.Clear(Color.FromArgb(70, 70, 75));
        return fallback;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SHFILEINFO
    {
        public IntPtr hIcon;
        public int iIcon;
        public uint dwAttributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string szDisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
        public string szTypeName;
    }

    private const uint SHGFI_ICON = 0x100;
    private const uint SHGFI_LARGEICON = 0x0;

    [DllImport("shell32.dll", CharSet = CharSet.Auto)]
    private static extern IntPtr SHGetFileInfo(string pszPath, uint dwFileAttributes, ref SHFILEINFO psfi, uint cbSizeFileInfo, uint uFlags);

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr hIcon);
}
