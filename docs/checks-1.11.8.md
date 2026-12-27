# 1.11.8 release checks

| Check | Observed result |
| --- | --- |
| Windows x86 app on x64 Windows, warnings as errors | Passed |
| Installer contents | Eight files matched the published folder, two Bee Swarm shortcuts verified |
| Packaged app | Two runs each of --check-headless and --stress returned zero |
| App detection | Empty, partial, existing and damaged app tests passed |
| Setup rendering | Reviewed light, dark and compact layouts without opening a window |
| Publisher downloads | Both downloaded into an isolated folder, passed Windows signature checks and were reused on repeat |
| Download failures | Rejected two invalid executables and honoured cancellation |
| Simulated 1.11.7 update | Staged signed 1.11.8, reused it, launched its headless checks, fell back on broken metadata or file |

No third-party installer was executed. A fresh Windows installation, the interactive viewer and a live macro run were outside these background checks.
