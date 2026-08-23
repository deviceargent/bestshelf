using System.Drawing.Drawing2D;

namespace DropShelf;

/// <summary>
/// Una tarjetita cuadrada con la miniatura de un archivo guardado en el shelf.
/// - Mouse down + arrastrar más de SystemInformation.DragSize => dispara un
///   DoDragDrop nativo con CF_HDROP apuntando al archivo real en disco. Para
///   cualquier app destino (navegador, editor, Explorador) esto es indistinguible
///   de arrastrar el archivo desde el Explorador de Windows.
/// - Click derecho => menú contextual (Abrir, Ver en carpeta, Copiar, Borrar).
/// </summary>
internal sealed class ThumbCard : Panel
{
    internal string FilePath { get; }
    private readonly Image _thumb;
    private Point _dragStart;
    private bool _mouseDown;
    private bool _hover;

    private const int CardSize = 76;

    internal ThumbCard(string filePath, Image thumb)
    {
        FilePath = filePath;
        _thumb = thumb;

        Width = CardSize;
        Height = CardSize;
        Margin = new Padding(6);
        DoubleBuffered = true;
        Cursor = Cursors.Hand;
        BackColor = Color.Transparent;

        var menu = new ContextMenuStrip();
        menu.Items.Add(Localizer.T("menu.open"), null, (_, _) => OpenFile());
        menu.Items.Add(Localizer.T("menu.showInFolder"), null, (_, _) => ShowInExplorer());
        menu.Items.Add(Localizer.T("menu.copy"), null, (_, _) => CopyToClipboard());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(Localizer.T("menu.remove"), null, (_, _) => RemoveRequested?.Invoke(this, EventArgs.Empty));
        ContextMenuStrip = menu;

        MouseEnter += (_, _) => { _hover = true; Invalidate(); };
        MouseLeave += (_, _) => { _hover = false; Invalidate(); };
        MouseDown += ThumbCard_MouseDown;
        MouseMove += ThumbCard_MouseMove;
        MouseUp += (_, _) => _mouseDown = false;
        DoubleClick += (_, _) => OpenFile();
    }

    internal event EventHandler? RemoveRequested;
    internal event EventHandler? DragStarted;
    internal event EventHandler? DragEnded;

    private void ThumbCard_MouseDown(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        _mouseDown = true;
        _dragStart = e.Location;
    }

    private void ThumbCard_MouseMove(object? sender, MouseEventArgs e)
    {
        if (!_mouseDown) return;
        int dx = Math.Abs(e.X - _dragStart.X);
        int dy = Math.Abs(e.Y - _dragStart.Y);
        if (dx < SystemInformation.DragSize.Width && dy < SystemInformation.DragSize.Height) return;

        _mouseDown = false;
        if (!File.Exists(FilePath)) return;

        DragStarted?.Invoke(this, EventArgs.Empty);
        var data = new DataObject(DataFormats.FileDrop, new[] { FilePath });
        // Marcamos el drag como interno para que el shelf lo reconozca como no-op.
        data.SetData(ShelfForm.InternalDragFormat, true);

        // Preferimos mover (no copiar): el Explorador respeta este hint, así que soltar
        // en otra carpeta traslada el archivo y lo saca definitivamente del shelf.
        using var preferred = new MemoryStream(4);
        preferred.Write(BitConverter.GetBytes((int)DragDropEffects.Move), 0, 4);
        preferred.Position = 0;
        data.SetData("Preferred DropEffect", preferred);

        DoDragDrop(data, DragDropEffects.Copy | DragDropEffects.Move);
        DragEnded?.Invoke(this, EventArgs.Empty);

        // Si el destino movió el archivo fuera del shelf, acá ya no existe: la tarjeta desaparece.
        if (!File.Exists(FilePath))
            RemoveRequested?.Invoke(this, EventArgs.Empty);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _thumb.Dispose();
            ContextMenuStrip?.Dispose();
        }
        base.Dispose(disposing);
    }

    private void OpenFile()
    {
        if (!File.Exists(FilePath)) return;
        try
        {
            var psi = new System.Diagnostics.ProcessStartInfo(FilePath) { UseShellExecute = true };
            System.Diagnostics.Process.Start(psi);
        }
        catch (System.ComponentModel.Win32Exception)
        {
            // sin asociación para esta extensión: nada que hacer.
        }
    }

    private void ShowInExplorer()
    {
        if (!File.Exists(FilePath)) return;
        try
        {
            System.Diagnostics.Process.Start("explorer.exe", $"/select,\"{FilePath}\"");
        }
        catch (System.ComponentModel.Win32Exception)
        {
            // explorer no disponible: noop.
        }
    }

    private void CopyToClipboard()
    {
        if (!File.Exists(FilePath)) return;
        var files = new System.Collections.Specialized.StringCollection { FilePath };
        try
        {
            Clipboard.SetFileDropList(files);
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            // otro proceso tiene el portapapeles ocupado: reintento manual.
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;

        var bounds = new Rectangle(0, 0, Width - 1, Height - 1);
        using var path = RoundedRect(bounds, 10);

        using (var bg = new SolidBrush(_hover ? Color.FromArgb(60, 255, 255, 255) : Color.FromArgb(28, 255, 255, 255)))
            g.FillPath(bg, path);

        var imgRect = Rectangle.Inflate(bounds, -6, -6);
        using (var imgClip = RoundedRect(imgRect, 6))
        {
            var oldClip = g.Clip;
            g.SetClip(imgClip, CombineMode.Intersect);
            g.DrawImage(_thumb, imgRect);
            g.Clip = oldClip;
        }

        using var pen = new Pen(Color.FromArgb(_hover ? 140 : 70, 255, 255, 255), 1.2f);
        g.DrawPath(pen, path);
    }

    private static GraphicsPath RoundedRect(Rectangle bounds, int radius)
    {
        int d = radius * 2;
        var path = new GraphicsPath();
        path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
        path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
        path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}
