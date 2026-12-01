// Own a hidden real WPF HWND with the exact host type identity expected by
// the production adapter. Only the final isolated lifetime fixture creates an Application.
namespace Flow.Launcher;

internal sealed class MainWindow : System.Windows.Window { }
