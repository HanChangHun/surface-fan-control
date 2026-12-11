# Surface Fan

<img src="assets/surface-fan-256.png" alt="Surface Fan icon" width="80" height="80">

Per-fan minimum-RPM requests for Surface devices on Windows. **v0.11.0 is a regular release with signed in-app updates.** Fan controls currently support one validated Surface Laptop Studio 2 configuration; other models can save a read-only compatibility report to help expand support. Fixed RPM and maximum-RPM control are not supported.

**[Download v0.11.0](https://github.com/HanChangHun/surface-fan-control/releases/tag/v0.11.0)** · [All releases](https://github.com/HanChangHun/surface-fan-control/releases) · [Report compatibility](https://github.com/HanChangHun/surface-fan-control/issues/new?template=compatibility.yml)

Future regular releases can be downloaded, verified, installed, and restarted from the app without opening a browser.

## 한국어 빠른 시작

1. [v0.11.0 릴리스](https://github.com/HanChangHun/surface-fan-control/releases/tag/v0.11.0)에서 설치 파일 또는 휴대용 ZIP을 받습니다. ZIP은 압축을 풀고 `SurfaceFanControl.exe`를 실행합니다.
2. 앱 실행에는 관리자 권한이 필요합니다. 현재 배포 파일은 코드 서명이 없는 실험 버전입니다.
3. 팬마다 **자동 / 최소 RPM**을 선택합니다. **0~100 슬라이더**는 최소 RPM을 요청하며, 고정 속도나 상한이 아닙니다. 요청 RPM과 실제 RPM을 함께 확인하세요.
4. **0%는 하한 해제**입니다. 정지를 의미하지 않습니다. 일반 슬라이더 조작은 다른 팬에 명령을 보내거나 두 팬의 상태를 전환하지 않습니다. **고급 → 두 팬 정지 시도 · 실험**만 두 팬의 상태를 잠시 전환하고 기존 요청을 다시 보냅니다. 정지 유지는 보장되지 않습니다.
5. 설정 메뉴의 **고급 → 진단 저장**으로 호환성 제보용 자료를 만들 수 있습니다. 지원하지 않는 기종에서도 이 기능을 사용할 수 있습니다. 파일은 자동 전송되지 않습니다.
6. X 버튼과 최소화는 트레이로 숨깁니다. 완전히 닫으려면 설정 메뉴 또는 트레이의 **종료**를 선택하세요. 자동 시작은 기본적으로 꺼져 있으며 체크해서 켤 수 있습니다.
7. 새 버전이 있으면 앱 안의 **업데이트 및 재시작**을 누르세요. 다운로드·서명 검증·설치·재실행이 이어지며 GitHub나 설치 EXE를 직접 열 필요가 없습니다. 실행 5초 뒤와 이후 하루마다 조용히 확인하고, 설정의 **업데이트 확인**으로 직접 확인할 수도 있습니다. 설치는 버튼을 눌렀을 때만 시작합니다.

v0.7.0에서는 임의로 넣었던 **45°C 및 시작 온도 대비 +5°C 제한을 제거**했습니다. Surface 센서 온도는 참고용이며 CPU 코어 온도가 아닙니다. 이 앱은 팬의 기계적인 떨림이나 고장을 수리하지 않습니다.

Compact dark interface with controls first. The preview uses sample readings.

<img src="assets/ui-preview.png" alt="Surface Fan interface with sample readings" width="720">

## What the controls do

- Each fan has its own **Automatic / Minimum RPM** switch and **0–100** slider. Automatic mode hides the slider and request label.
- **Automatic** releases that fan's minimum-RPM request and leaves its operation to firmware.
- **1–100** requests a minimum of `value × 110 RPM`: for example, 15 requests 1,650 RPM and 30 requests 3,300 RPM. The percentage is a UI scale, not PWM duty.
- **0** releases that fan's minimum request, exactly like Automatic at the protocol level. It does not stop the fan.
- Actual RPM is displayed separately for each fan. A request is not a fixed-speed command or a speed ceiling; firmware can keep the fan faster.
- Routine edits send only the changed minimum request. They never pulse the global fan state or rewrite the unchanged fan. Mouse drags send after release; keyboard edits are debounced.
- **Advanced → Try stopping both fans (experimental)** explicitly pulses the global fan state, then restores both selected requests. This may only stop the fans briefly; it does not hold either fan off. Versions before 0.10.0 also pulsed this state implicitly during low-speed edits.
- The UI compares actual RPM against the last transmitted request after at least five seconds and three consistent samples: near, above, or below the request. The tolerance is the larger of 200 RPM and 8%. These are observations, not acknowledgments from firmware. Above-request operation is allowed by minimum-request semantics; below-request readings receive an amber indicator. Request transmission alone is never labeled “applied.”
- **Both automatic** releases both requests. Closing the window or minimizing hides it in the tray and keeps fan control running. Use **Exit** in the tray menu or the settings menu's Exit command to restore the normal fan state, release both requests, and quit.
- Double-click the fan tray icon, or launch Surface Fan again, to reopen the existing window.
- **Start with Windows** is opt-in. Because fan control requires administrator rights, it uses a task for the current user's sign-in rather than the ordinary Startup folder. It starts in the tray with both fans automatic; manual RPM settings are not restored at sign-in.
- **Check for updates** checks regular releases only. A compact in-app notice offers **Update and restart**; download progress, signature and checksum checks, silent installation, and relaunch happen in the app. Startup and daily checks never install automatically. Before replacement, the app releases fan requests and exits its watchdog normally. App updates require the installed edition; portable ZIP users still replace their files manually.

The app communicates through the installed Microsoft Surface Serial Hub driver. **PawnIO is not required.** It does not change CPU performance, Windows power profiles, or firmware temperature limits.

## Compatibility

| Configuration | Status |
| --- | --- |
| Surface Laptop Studio 2 with the exact driver below | Fan controls enabled after additional fan-response checks |
| Other Surface models or different driver builds | Compatibility diagnostics only; fan controls remain unavailable |

Validated driver: **SurfaceSerialHubDriver 9.165.4.0**

```text
SHA-256: A9FB214F925EBCFEFD4119D0B31741AB7B04EAE312E99D100891AF508D8A6D11
```

The app is a 64-bit Windows .NET Framework application and requires administrator permission to run. It is currently unsigned. Microsoft driver and firmware files are not included.

Compatibility reports contain the product model, Windows version, process bitness, administrator status, and installed driver version/hash. They do not open the Surface device or send firmware commands. Serial numbers, usernames, computer names, personal paths, and device instance IDs are excluded. Review a report before posting it; saving one never uploads it automatically.

## What has been observed

Testing has been limited to one Surface Laptop Studio 2. Separate minimum-RPM requests were observed to raise one fan toward 3,300 RPM while the other remained near 3,000 RPM.

Earlier experiments reached approximately 1,900–2,000 RPM after a global transition and also observed both fans stopping. **The later independent-control test did not reproduce low speed or stopping:** fan 1 remained near 3,000 RPM despite low/stop requests. Consequently, low-speed and stop controls remain experimental. A successful request transmission does not prove the requested RPM was reached. Fan numbers have not been mapped to physical left/right positions.

The 11,000-RPM slider endpoint comes from the device's reported configuration; it has not been verified as an achievable physical speed. This app does not repair a rattling fan or another mechanical fault.

## Temperature and recovery behavior

v0.7.0 removes the app's arbitrary **45°C** and **baseline +5°C** restrictions and the associated forced 28% setting. Temperature readings are informational: the UI shows the highest available Surface sensor reading and its sensor number. These are not CPU core temperatures. If temperature reads fail, the UI reports that readings are unavailable and preserves the selected fan settings.

A separate watchdog attempts to restore the normal fan state and request 3,000 RPM for both fans after abnormal app termination, roughly eight seconds without a heartbeat, or a transition lasting more than three seconds. Normal exit instead releases both minimum requests. The watchdog is a recovery mechanism, not a guarantee of cooling or successful hardware response. There is no application temperature cutoff in this release.

## Build and test

Run these commands from the repository root on Windows. The build uses the local .NET Framework C# compiler; no NuGet packages or separate .NET SDK are needed.

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
.\test.ps1
```

The application output is `dist\app\SurfaceFanControl.exe`. Self-tests check software behavior without issuing fan commands; they do not establish hardware compatibility.

## Publishing signed updates

Regular releases include the installer, portable ZIP, checksums, `update.json`, and `update.sig`. The application embeds an RSA-2048 public key; the detached signature covers the exact manifest bytes and its installer version, URL, size, and SHA-256. Invalid signatures or payloads are rejected before installation. This update signature is separate from Windows Authenticode; the executable remains unsigned by a public Windows certificate.

The signing key lives outside the repository at `%LOCALAPPDATA%\SurfaceFanRelease\update-signing-key.xml`. Back it up privately; do not commit it or generate a replacement for an existing update channel. After building an installer, run `packaging\sign-update.ps1 -Installer <installer-path> -Version <version>`, then upload both metadata files with the matching release assets. CI builds and tests do not need the private key.

The checked-in app icon is available as SVG, PNG and a multiresolution Windows ICO in `assets`. To regenerate it, run `python assets/generate_icon.py` with Pillow installed. Normal application builds use the existing ICO and do not require Python.

Installer packaging additionally requires Inno Setup 6 or 7. The script searches common installation locations and `PATH`; use `-CompilerPath` to specify another `ISCC.exe` location.

```powershell
powershell -ExecutionPolicy Bypass -File .\packaging\build-installer.ps1 -AppSource .\dist\app -OutputRoot .\dist
```

This produces `dist\SurfaceFan-0.11.0-Setup-x64.exe` with the default version.

Use the release's SHA-256 checksum file to verify downloaded assets. Build outputs and personal runtime logs are not part of the source repository.

## Helping add other Surface models

The goal is broader Surface support, with model-specific evidence and explicit compatibility checks. A report from an unsupported model is useful even when fan control is unavailable.

1. Save the app's compatibility report.
2. Open a [compatibility issue](https://github.com/HanChangHun/surface-fan-control/issues/new?template=compatibility.yml) with the product model, app version, and reviewed report.
3. If you have observations, distinguish the requested RPM from the actual RPM and describe whether stopping or low speed persisted.

Contributions to diagnostics, documentation, tests, and verified model-specific implementations are welcome. A compatibility report does not automatically enable a model, and support for every Surface generation is not promised. Share relevant source changes and summarized observations; exclude proprietary driver/firmware files and personal diagnostic logs.

## License

The authored application source is available under the [MIT License](LICENSE). This project is independent of Microsoft and is not an official Surface utility.
