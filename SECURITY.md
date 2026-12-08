# Security Policy

GhostCodeOverlay is a local-only Windows desktop utility built with native .NET 8 WPF and Win32 APIs.

## Reporting a Vulnerability

Use the repository's **Security → Advisories → Report a vulnerability** option when private reporting is available. If it is unavailable, open a minimal issue asking for a private contact route without disclosing exploit steps or sensitive data publicly.

Include your Windows build number (`winver`), reproduction steps, expected behavior, and impact.

## Boundaries

- Only the current `main` branch and latest release build are maintained.
- GhostCodeOverlay makes no network requests and collects no telemetry.
- Capture invisibility relies on Windows `SetWindowDisplayAffinity` (`WDA_EXCLUDEFROMCAPTURE` / `0x11`) backed by an in-app fail-closed watchdog. OS versions older than Windows 10 2004 (build 19041), kernel/driver-level capture tools, external HDMI capture cards, and physical cameras are outside the application's security boundary.
- Settings (`settings.json`) and the last custom snippet (`last_script.txt`) are stored locally in plain text under `%LocalAppData%\GhostCodeOverlay\`. Do not paste production secrets or credentials into the teleprompter script buffer.
