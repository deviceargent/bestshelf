using System.Drawing.Drawing2D;

namespace DropShelf;

/// <summary>
/// Botón de la tira lateral de ubicaciones. Ícono desnudo, sin etiqueta.
/// - Con DestFolder: acepta drops. Una tarjeta propia se MUEVE a esa carpeta
///   (y desaparece del shelf); un drop externo se COPIA ahí sin destruir nada,
///   y los archivos virtuales del navegador se guardan directo en destino.
/// - Sin DestFolder ("Este equipo"): placeholder decorativo que separa zonas.
/// </summary>
internal sealed class LocationButton : Panel
{
    private const int ButtonSize = 40;
    private const int IconSize = 24;
    private readonly Image? _icon;
    private bool _hover;

    internal string? DestFolder { get; }

    internal LocationButton(string? destFolder, Image? icon)
    {
        DestFolder = destFolder;
        _icon = icon;

        Width = ButtonSize;
        Height = ButtonSize;
        Margin = new Padding(4, 3, 4, 3);
        DoubleBuffered = true;
        BackColor = Color.Transparent;

        MouseEnter += (_, _) => { _hover = true; Invalidate(); };
        MouseLeave += (_, _) => { _hover = false; Invalidate(); };

        if (destFolder == null) return; // placeholder: sin comportamiento

        AllowDrop = true;
        DragEnter += LocationButton_DragEnter;
        DragDrop += LocationButton_DragDrop;
    }

    private void LocationButton_DragEnter(object? sender, DragEventArgs e)
    {
        if (e.Data == null || DestFolder == null) return;
        if (!Directory.Exists(DestFolder)) { e.Effect = DragDropEffects.None; return; }

        // Tarjetas propias: efecto Move (van a salir del shelf).
        // Externos: solo preguntamos presencia de formatos (QueryGetData), sin leer bytes.
        if (e.Data.GetDataPresent(ShelfForm.InternalDragFormat))
            e.Effect = DragDropEffects.Move;
        else if (e.Data.GetDataPresent(DataFormats.FileDrop) || VirtualFileReader.HasVirtualFiles(e.Data))
            e.Effect = DragDropEffects.Copy;
        else
            e.Effect = DragDropEffects.None;
    }

    private void LocationButton_DragDrop(object? sender, DragEventArgs e)
    {
        if (e.Data == null || DestFolder == null) return;

        try
        {
            if (e.Data.GetData(DataFormats.FileDrop) is string[] paths && paths.Length > 0)
            {
                bool internalDrag = e.Data.GetDataPresent(ShelfForm.InternalDragFormat);
                foreach (var path in paths)
                {
                    if (internalDrag)
                        ShelfFiles.MoveInto(DestFolder, path);       // sale del shelf; la tarjeta se quita sola
                    else
                        ShelfFiles.ImportInto(DestFolder, path);     // copia no destructiva del origen
                }
            }
            else
            {
                var virtualFiles = VirtualFileReader.TryReadVirtualFiles(e.Data);
                if (virtualFiles != null)
                    foreach (var vf in virtualFiles)
                        ShelfFiles.SaveVirtualInto(DestFolder, vf);
            }
        }
        catch
        {
            // un drop que falla no debe tirar abajo la app.
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _icon?.Dispose();
        base.Dispose(disposing);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;

        var bounds = new Rectangle(0, 0, Width - 1, Height - 1);
        using var path = RoundedRect(bounds, 8);

        using (var bg = new SolidBrush(_hover ? Color.FromArgb(50, 255, 255, 255) : Color.FromArgb(16, 255, 255, 255)))
            g.FillPath(bg, path);

        if (_icon != null)
        {
            var rect = new Rectangle((Width - IconSize) / 2, (Height - IconSize) / 2, IconSize, IconSize);
            g.DrawImage(_icon, rect);
        }
    }

    private static GraphicsPath RoundedRect(Rectangle bounds, int radius)
    {
        int d = radius * 2;
        var p = new GraphicsPath();
        p.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
        p.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
        p.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
        p.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }
}
