using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace DropShelf;

internal sealed class ShelfForm : Form
{
    // --- Geometría ---
    private const int CollapsedWidth = 7;
    private const int ExpandedWidth = 230;
    private const int PanelHeight = 460;
    private const int AnimStepMs = 12;
    private const int AnimStepPx = 18;
    private const int CollapseDelayMs = 350;

    private readonly FlowLayoutPanel _flow;
    private readonly Label _hint;
    private readonly System.Windows.Forms.Timer _animTimer = new() { Interval = AnimStepMs };
    private readonly System.Windows.Forms.Timer _collapseTimer = new() { Interval = CollapseDelayMs };
    private int _targetWidth = CollapsedWidth;
    private bool _isExpanded;
    private bool _internalDragActive;
    private readonly string _shelfFolder;

    internal ShelfForm()
    {
        _shelfFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DropShelf", "Shelf");
        Directory.CreateDirectory(_shelfFolder);

        // --- Config de ventana: sin borde, siempre encima, no roba foco, no sale en Alt-Tab ---
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        TopMost = true;
        BackColor = Color.FromArgb(24, 24, 27);
        DoubleBuffered = true;
        AllowDrop = true;

        _flow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = true,
            AutoScroll = true,
            Padding = new Padding(8),
            BackColor = Color.Transparent,
            AllowDrop = true,
            Visible = false
        };
        Controls.Add(_flow);

        _hint = new Label
        {
            Dock = DockStyle.Fill,
            Text = "Soltá\nacá",
            ForeColor = Color.FromArgb(210, 210, 215),
            TextAlign = ContentAlignment.MiddleCenter,
            Font = new Font("Segoe UI Semibold", 8f),
            Visible = false
        };
        Controls.Add(_hint);

        _animTimer.Tick += AnimTimer_Tick;
        _collapseTimer.Tick += (_, _) => { _collapseTimer.Stop(); if (!_internalDragActive) Collapse(); };

        MouseEnter += (_, _) => { _collapseTimer.Stop(); Expand(); };
        MouseLeave += (_, _) => _collapseTimer.Start();
        _flow.MouseEnter += (_, _) => { _collapseTimer.Stop(); Expand(); };
        _flow.MouseLeave += (_, _) => _collapseTimer.Start();

        DragEnter += ShelfForm_DragEnter;
        DragDrop += ShelfForm_DragDrop;
        DragLeave += (_, _) => _collapseTimer.Start();
        _flow.DragEnter += ShelfForm_DragEnter;
        _flow.DragDrop += ShelfForm_DragDrop;
        _flow.DragLeave += (_, _) => _collapseTimer.Start();

        Load += (_, _) => { PositionAtLeftEdge(CollapsedWidth); LoadExistingFiles(); };
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            // WS_EX_TOOLWINDOW: no aparece en Alt-Tab. WS_EX_NOACTIVATE: nunca roba el foco
            // de la ventana con la que estás trabajando (clave: así el navegador maximizado
            // sigue recibiendo el foco de teclado mientras el shelf está visible).
            cp.ExStyle |= NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_NOACTIVATE;
            return cp;
        }
    }

    protected override bool ShowWithoutActivation => true;

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        NativeMethods.ApplyWin11Chrome(Handle, darkMode: true, acrylic: true);
    }

    // ---------------- Posicionamiento ----------------

    private void PositionAtLeftEdge(int width)
    {
        NativeMethods.GetCursorPos(out var pt);
        IntPtr mon = NativeMethods.MonitorFromPoint(pt, NativeMethods.MONITOR_DEFAULTTONEAREST);
        var mi = new NativeMethods.MONITORINFO { cbSize = Marshal.SizeOf<NativeMethods.MONITORINFO>() };
        NativeMethods.GetMonitorInfo(mon, ref mi);

        int x = mi.rcWork.Left;
        int y = mi.rcWork.Top + (mi.rcWork.Height - PanelHeight) / 2;

        NativeMethods.SetWindowPos(Handle, NativeMethods.HWND_TOPMOST, x, y, width, PanelHeight,
            NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_SHOWWINDOW);
    }

    // ---------------- Expandir / colapsar ----------------

    private void Expand()
    {
        if (_isExpanded) return;
        _isExpanded = true;
        _hint.Visible = false;
        _flow.Visible = true;
        _targetWidth = ExpandedWidth;
        _animTimer.Start();
    }

    private void Collapse()
    {
        if (!_isExpanded) return;
        _isExpanded = false;
        _flow.Visible = false;
        _hint.Visible = _flow.Controls.Count == 0;
        _targetWidth = CollapsedWidth;
        _animTimer.Start();
    }

    private void AnimTimer_Tick(object? sender, EventArgs e)
    {
        int current = Width;
        if (current == _targetWidth)
        {
            _animTimer.Stop();
            return;
        }

        int next = current < _targetWidth
            ? Math.Min(current + AnimStepPx, _targetWidth)
            : Math.Max(current - AnimStepPx, _targetWidth);

        PositionAtLeftEdge(next);

        if (!_isExpanded && next == CollapsedWidth)
            _hint.Visible = _flow.Controls.Count == 0;
    }

    // ---------------- Drag & drop entrante ----------------

    private void ShelfForm_DragEnter(object? sender, DragEventArgs e)
    {
        _collapseTimer.Stop();
        Expand();

        bool hasRealFiles = e.Data?.GetDataPresent(DataFormats.FileDrop) == true;
        bool hasVirtualFiles = e.Data != null && VirtualFileReader.TryReadVirtualFiles(e.Data) != null;
        e.Effect = (hasRealFiles || hasVirtualFiles) ? DragDropEffects.Copy : DragDropEffects.None;
    }

    private void ShelfForm_DragDrop(object? sender, DragEventArgs e)
    {
        if (e.Data == null) return;

        // Caso 1: archivo real (viene del Explorador, o ya estaba en disco)
        if (e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            if (e.Data.GetData(DataFormats.FileDrop) is string[] paths)
            {
                foreach (var path in paths)
                    ImportExistingFile(path);
            }
        }
        else
        {
            // Caso 2: archivo virtual (imagen arrastrada desde el navegador)
            var virtualFiles = VirtualFileReader.TryReadVirtualFiles(e.Data);
            if (virtualFiles != null)
            {
                foreach (var vf in virtualFiles)
                    SaveVirtualFile(vf);
            }
        }

        _collapseTimer.Start();
    }

    // ---------------- Manejo de archivos ----------------

    private void SaveVirtualFile(VirtualFileReader.VirtualFile vf)
    {
        string dest = UniquePath(Path.Combine(_shelfFolder, vf.FileName));
        File.WriteAllBytes(dest, vf.Content);
        AddCard(dest);
    }

    private void ImportExistingFile(string sourcePath)
    {
        try
        {
            if (Directory.Exists(sourcePath)) return; // no manejamos carpetas, solo archivos
            string dest = UniquePath(Path.Combine(_shelfFolder, Path.GetFileName(sourcePath)));
            File.Copy(sourcePath, dest, overwrite: false);
            AddCard(dest);
        }
        catch
        {
            // archivo bloqueado / permisos / lo que sea: lo ignoramos silenciosamente,
            // no vale la pena romper la experiencia por un archivo puntual.
        }
    }

    private static string UniquePath(string path)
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

    private void LoadExistingFiles()
    {
        foreach (var file in Directory.EnumerateFiles(_shelfFolder).OrderByDescending(File.GetCreationTime))
            AddCard(file);
        _hint.Visible = _flow.Controls.Count == 0;
    }

    private void AddCard(string filePath)
    {
        Image thumb = ThumbnailFactory.GetThumbnail(filePath, 96);
        var card = new ThumbCard(filePath, thumb) { Margin = new Padding(6) };
        card.RemoveRequested += (_, _) =>
        {
            try { File.Delete(filePath); } catch { /* noop */ }
            _flow.Controls.Remove(card);
            card.Dispose();
            _hint.Visible = _isExpanded == false && _flow.Controls.Count == 0;
        };
        card.DragStarted += (_, _) => { _internalDragActive = true; _collapseTimer.Stop(); };
        card.DragEnded += (_, _) => { _internalDragActive = false; _collapseTimer.Start(); };

        _flow.Controls.Add(card);
        _flow.Controls.SetChildIndex(card, 0); // más nuevo primero
        _hint.Visible = false;
    }
}
