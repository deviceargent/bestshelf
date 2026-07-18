namespace DropShelf;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        // Un solo mutex global: si ya hay una instancia corriendo, no abrimos otra.
        using var mutex = new Mutex(true, "DropShelf.SingleInstance.Mutex", out bool isNew);
        if (!isNew)
        {
            MessageBox.Show("DropShelf ya está corriendo (mirá cerca del borde izquierdo de la pantalla).",
                "DropShelf", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        ApplicationConfiguration.Initialize();
        Application.Run(new ShelfForm());
    }
}
