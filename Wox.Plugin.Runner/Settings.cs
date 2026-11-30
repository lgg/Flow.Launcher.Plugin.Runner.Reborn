using System.Collections.ObjectModel;
using Wox.Plugin.Runner.Infrastructure;

namespace Wox.Plugin.Runner
{
  public enum PlacementMode { SystemDefault, FlowLauncher, MouseCursor, PrimaryMonitor, SpecificMonitor }
  public enum CommandIconMode { Automatic, Custom, Default }

  public class Command
    {
        public string Shortcut { get; set; } = "";
        public string Description { get; set; } = "";
        public string Path { get; set; } = "";
        public string WorkingDirectory { get; set; } = "";
        public string ArgumentsFormat { get; set; } = "";
        public bool RunAsAdministrator { get; set; } = false;
        public bool HideConsoleWindow { get; set; }
        public PlacementMode WindowPlacement { get; set; }
        public string MonitorDevice { get; set; } = "";
        public bool MoveExistingWindow { get; set; }
        public CommandIconMode IconMode { get; set; }
        public string CustomIconPath { get; set; } = "";

        public bool UnlimitedTerms
        {
          get { return ArgumentsFormat != null && ArgumentsFormat.Contains("{*}"); }
        }

        public int TermsCount
        {
            get
            {
                if (ArgumentsFormat == null) return 0;

                // arbitrarily high count for correctish ordering
                if (UnlimitedTerms)
                {
                  return 20;
                }

                // return the number of {} terms
                return CommandArguments.Count(ArgumentsFormat);
            }
        }
    }
  public class Settings
    {
        public ObservableCollection<Command> Commands { get; set; } = new();
    }
}
