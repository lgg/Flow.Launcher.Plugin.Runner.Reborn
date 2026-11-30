# Twenty-sixth source-only audit — Terminal target semantics

Baseline: `155d5feaac372bb780250876ea36736059c5fc13`. No build, test execution, workflow dispatch or release.

**Finding (medium, placement correctness): negative Terminal window IDs other than -1 could permit existing-window relocation even when Terminal explicitly creates a new window.** Also, uppercase NEW is a name, not the reserved lowercase keyword. Compared actual dispatch code in Terminal 1.22.11141.0 (stoi, negative int32 maps to new) and 1.23.13503.0/main (complete signed int64, negative maps to new). Only the common signed int32 negative range and exact lowercase new receive the optional hint. Version-dependent negative prefixes and out-of-range IDs conservatively disable old-window relocation without a hint. Preserve original caller arguments and named/zero target handling. Nine new source-defined regression cases (290 expected in 17 files), not executed.

References:
- https://github.com/microsoft/terminal/blob/v1.22.11141.0/src/cascadia/TerminalApp/AppLogic.cpp
- https://github.com/microsoft/terminal/blob/v1.23.13503.0/src/cascadia/WindowsTerminal/WindowEmperor.cpp
- https://github.com/microsoft/terminal/blob/main/src/inc/til/string.h

Reviewed current roadmap, argument parsing/formatting, Terminal command splitting and dispatch semantics, placement coordination/polling and Terminal fixtures. No additional critical or compile-blocking defect established in these reviewed areas. Real Terminal/monitor behavior and compilation remain pending on the authorized Windows runner.
