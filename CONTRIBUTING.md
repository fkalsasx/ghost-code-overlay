# Contributing to GhostCodeOverlay

Thanks for your interest in improving **GhostCodeOverlay**!

## Development Setup
- Windows 10 (build 19041 / 2004+) or Windows 11
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)

```powershell
dotnet build -c Release
```

## Running Verification Tests Before Opening a PR
Please run both built-in harnesses and verify zero warnings/errors:

```powershell
# Verify WDA_EXCLUDEFROMCAPTURE (0x11) shield
.\bin\Release\net8.0-windows\GhostCodeOverlay.exe --self-test

# Verify 30-step pixel-geometry overlap & no-slide test
.\bin\Release\net8.0-windows\GhostCodeOverlay.exe --test-overlap
```

## Pull Request Guidelines
- Keep dependencies at **zero** external NuGet packages (pure native .NET 8 WPF + Win32).
- Never weaken fail-closed capture exclusion (`WDA_EXCLUDEFROMCAPTURE` before first paint + watchdog).
- Keep the corner control dock non-activating (`WS_EX_NOACTIVATE`) so target editors never lose focus.
