// Own a hidden real WPF HWND with the exact host type identity expected by
// the production adapter. Never create a global WPF Application singleton.
namespace Flow.Launcher;

internal sealed class MainWindow : System.Windows.Window { }
