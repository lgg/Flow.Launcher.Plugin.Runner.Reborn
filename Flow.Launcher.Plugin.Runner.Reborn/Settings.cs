using System.Collections.ObjectModel;
using System.Text.Json.Serialization;
using Flow.Launcher.Plugin.Runner.Reborn.Infrastructure;

namespace Flow.Launcher.Plugin.Runner.Reborn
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

        // All persisted members are immutable strings or value types. Keep
        // a result's command independent of later in-place host edits.
        internal Command Snapshot() => (Command)MemberwiseClone();

        [JsonIgnore]
        public bool UnlimitedTerms
        {
          get { return CommandArguments.HasWildcard(ArgumentsFormat); }
        }

        [JsonIgnore]
        public int TermsCount
        {
            get
            {
                return CommandArguments.Count(ArgumentsFormat);
            }
        }
    }
  public class Settings
    {
        public ObservableCollection<Command> Commands { get; set; } = new();
        public bool IncludeKeywordMatch { get; set; } = true;
        public bool PrioritizeExactShortcuts { get; set; } = true;
    }
}
