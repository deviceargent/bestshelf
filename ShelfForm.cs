using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace DropShelf;

internal sealed class ShelfForm : Form
{
    // --- Geometría ---
    private const int CollapsedWidth = 7;
    private const int ExpandedWidth = 288;
    private const int PanelHeight = 460;
    private const int LocationsWidth = 48;
    private const int AnimStepMs = 12;
    private const int AnimStepPx = 18;
    private const int CollapseDelayMs = 350;

    // Marca en el DataObject para reconocer drags originados en nuestras propias tarjetas.
    internal const string InternalDragFormat = "DropShelf.InternalDrag";

    private readonly FlowLayoutPanel _flow;
    private readonly FlowLayoutPanel _locations;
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
            Text = Localizer.T("ui.hint"),
            ForeColor = Color.FromArgb(210, 210, 215),
            TextAlign = ContentAlignment.MiddleCenter,
            Font = new Font("Segoe UI Semibold", 8f),
            Visible = false
        };
        Controls.Add(_hint);

        // --- Tira vertical de ubicaciones (estilo panel de navegación del Explorador) ---
        _locations = new FlowLayoutPanel
        {
            Dock = DockStyle.Left,
            Width = LocationsWidth,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoScroll = false,
            BackColor = Color.Transparent,
            Visible = false
        };
        foreach (var button in BuildLocationButtons())
            _locations.Controls.Add(button);
        Controls.Add(_locations);

        _animTimer.Tick += AnimTimer_Tick;
        _collapseTimer.Tick += (_, _) =>
        {
            // Los hijos (tarjetas) son HWNDs propios: entrar en una tarjeta dispara
            // MouseLeave del panel aunque el cursor siga adentro. Si el cursor sigue
            // dentro del cliente, no colapsamos y esperamos al próximo tick.
            if (ClientRectangle.Contains(PointToClient(Cursor.Position))) return;
            _collapseTimer.Stop();
            if (!_internalDragActive) Collapse();
        };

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
        _locations.Visible = true;
        _flow.Visible = true;
        _targetWidth = ExpandedWidth;
        _animTimer.Start();
    }

    private void Collapse()
    {
        if (!_isExpanded) return;
        _isExpanded = false;
        _flow.Visible = false;
        _locations.Visible = false;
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

        bool isInternal = e.Data?.GetDataPresent(InternalDragFormat) == true;
        bool hasRealFiles = !isInternal && e.Data?.GetDataPresent(DataFormats.FileDrop) == true;
        // En DragEnter solo preguntamos si el formato está presente (QueryGetData);
        // leer los bytes completos ocurre recién en el Drop.
        bool hasVirtualFiles = !isInternal && e.Data != null && VirtualFileReader.HasVirtualFiles(e.Data);
        e.Effect = (hasRealFiles || hasVirtualFiles) ? DragDropEffects.Copy : DragDropEffects.None;
    }

    private void ShelfForm_DragDrop(object? sender, DragEventArgs e)
    {
        if (e.Data == null) return;

        try
        {
            // Soltar una tarjeta nuestra sobre el shelf: no-op (evita duplicar el archivo).
            if (e.Data.GetDataPresent(InternalDragFormat)) return;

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
        }
        catch
        {
            // Un drop que falla (formato inesperado, COM enojado) no debe tirar abajo la app.
        }

        _collapseTimer.Start();
    }

    // ---------------- Manejo de archivos ----------------

    private void SaveVirtualFile(VirtualFileReader.VirtualFile vf)
    {
        string? dest = ShelfFiles.SaveVirtualInto(_shelfFolder, vf);
        if (dest != null) AddCard(dest);
    }

    private void ImportExistingFile(string sourcePath)
    {
        string? dest = ShelfFiles.ImportInto(_shelfFolder, sourcePath);
        if (dest != null) AddCard(dest);
    }

    /// <summary>
    /// Ubicaciones fijas de la tira lateral: carpetas conocidas del usuario como
    /// destinos de drop, y "Este equipo" como separador visual sin acción.
    /// Orden: Escritorio / Descargas / Documentos | [PC] | Imágenes.
    /// </summary>
    private List<LocationButton> BuildLocationButtons()
    {
        var buttons = new List<LocationButton>();

        void Add(string? folder, Image? icon) => buttons.Add(new LocationButton(folder, icon));

        string? desktop = SafeFolderPath(Environment.SpecialFolder.Desktop);
        if (desktop != null) Add(desktop, ThumbnailFactory.GetShellIcon(desktop, 32, padIcon: false));

        string? downloads = NativeMethods.GetKnownFolderPath(NativeMethods.FOLDERID_Downloads);
        if (downloads != null && Directory.Exists(downloads))
            Add(downloads, ThumbnailFactory.GetShellIcon(downloads, 32, padIcon: false));

        string? documents = SafeFolderPath(Environment.SpecialFolder.MyDocuments);
        if (documents != null) Add(documents, ThumbnailFactory.GetShellIcon(documents, 32, padIcon: false));

        // Separador visual: ícono de "Este equipo", placeholder sin acción ni etiqueta.
        Add(null, ThumbnailFactory.GetStockIcon(NativeMethods.SIID_COMPUTER, 32));

        string? pictures = SafeFolderPath(Environment.SpecialFolder.MyPictures);
        if (pictures != null) Add(pictures, ThumbnailFactory.GetShellIcon(pictures, 32, padIcon: false));

        return buttons;
    }

    private static string? SafeFolderPath(Environment.SpecialFolder folder)
    {
        try
        {
            string path = Environment.GetFolderPath(folder);
            return !string.IsNullOrEmpty(path) && Directory.Exists(path) ? path : null;
        }
        catch
        {
            return null;
        }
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
        card.MouseEnter += (_, _) => { _collapseTimer.Stop(); Expand(); };

        _flow.Controls.Add(card);
        _flow.Controls.SetChildIndex(card, 0); // más nuevo primero
        _hint.Visible = false;
    }
}
