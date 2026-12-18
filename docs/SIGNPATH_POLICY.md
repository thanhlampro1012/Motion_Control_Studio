# Code Signing Policy — Motion Control Studio

This document defines the official code signing policy for **Motion Control Studio** in compliance with the **SignPath Foundation** Free Open-Source Code Signing program.

> *Free code signing provided by [SignPath.io](https://signpath.io/), certificate by [SignPath Foundation](https://signpath.org/).*

## 1. Roles & Governance
- **Committers & Maintainers:** Project Owner (`@thanhlampro1012`) and vetted maintainers listed in the repository commit history.
- **Reviewers:** Independent code review prior to stable releases following [AGENTS.md](../AGENTS.md) and [docs/11_QUALITY_GATES.md](11_QUALITY_GATES.md).
- **Signing Approvers:** Only the Project Owner (`@thanhlampro1012`) is authorized to approve release signing requests in SignPath.

## 2. Trusted Build System & Scope
- All signed binaries MUST originate exclusively from clean-room builds executed by GitHub Actions in this public repository (`.github/workflows/release-package.yml` on protected `main` branch or signed release tags `v*`).
- Local developer builds are NEVER submitted for SignPath release signing.
- Signed artifacts include:
  - `MotionControlStudio-v2.0-Native-Setup-win-x64.exe`
  - `MotionControlStudio-Setup-win-x64.exe`
  - `MotionControlStudio.exe`, `motion_worker_native.exe`, and `motion_worker.exe` inside verified release archives.

## 3. Privacy & Security Guarantee
- Motion Control Studio is **100% offline, local-first software** with zero network clients (`SYS-07` verified automatically in CI), zero telemetry, and zero disk storage of webcam frames or personal data.
- Full Privacy Policy: [PRIVACY.md](../PRIVACY.md)
- Vulnerability Disclosure & Security Policy: [SECURITY.md](../SECURITY.md)

## 4. Activating SignPath in GitHub Actions (Owner Setup)
Once SignPath Foundation approves the repository:
1. Install the SignPath GitHub App on `thanhlampro1012/Motion_Control_Studio`.
2. Add the GitHub Repository Secret:
   - `SIGNPATH_API_TOKEN`
3. Add the GitHub Repository Variables (`Settings → Secrets and variables → Actions → Variables`):
   - `SIGNPATH_ENABLED` = `true`
   - `SIGNPATH_ORGANIZATION_ID` = `<your-signpath-org-guid>`
   - `SIGNPATH_PROJECT_SLUG` = `motion-control-studio`
   - `SIGNPATH_POLICY_SLUG` = `release-signing`
4. Trigger `.github/workflows/release-package.yml` on `main` — signed artifacts will be produced automatically in the `motion-control-studio-win-x64-signed` artifact bundle.
