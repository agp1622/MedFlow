# Implementation Plan

Branch `060-cors-allowed-hosts`, issue #82.

- `Configuration/HostingConfigValidator` called from `Program.cs` before JWT setup.
- `appsettings.json`: remove placeholder origin, `AllowedHosts: localhost`.
- README config table and security checklist.
- Tests: `HostingConfigValidatorTests`.
