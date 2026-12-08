Describe the change and why it is needed.

Validation performed:

- [ ] `dotnet build -c Release` succeeds with zero errors
- [ ] `GhostCodeOverlay.exe --self-test` passes (`WDA_EXCLUDEFROMCAPTURE` `0x11` check)
- [ ] `GhostCodeOverlay.exe --test-overlap` passes (30-step geometry & no-slide check)
- [ ] Zero external NuGet dependencies preserved
- [ ] Fail-closed `0x11` affinity and non-activating dock (`WS_EX_NOACTIVATE`) behavior preserved
