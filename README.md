# Surface Fan

<img src="assets/surface-fan-256.png" alt="Surface Fan icon" width="80" height="80">

Per-fan controls for Surface devices on Windows. **This branch contains the local v0.12.3 development build, with direct maximum-RPM input and an explicit fan 2 stop fallback for limits below 3,300 RPM.** It uses the existing Microsoft driver. Entering 500 or 1,000 requests stopping; it does not implement continuous rotation at those speeds. Firmware RPM responses can be stale or reset to zero, so a zero response does not confirm physical stopping. This build is not yet a public release. [Read the measurement findings](docs/low-speed-findings.md).

**[Download v0.11.0](https://github.com/HanChangHun/surface-fan-control/releases/tag/v0.11.0)** · [All releases](https://github.com/HanChangHun/surface-fan-control/releases) · [Report compatibility](https://github.com/HanChangHun/surface-fan-control/issues/new?template=compatibility.yml)

Future regular releases can be downloaded, verified, installed, and restarted from the app without opening a browser.

## 한국어 빠른 시작

1. [v0.11.0 릴리스](https://github.com/HanChangHun/surface-fan-control/releases/tag/v0.11.0)에서 설치 파일 또는 휴대용 ZIP을 받습니다. ZIP은 압축을 풀고 `SurfaceFanControl.exe`를 실행합니다.
2. 팬 제어에는 관리자 권한이 필요합니다. v0.12.3 로컬 빌드는 시작 메뉴의 **Surface Fan** 또는 `SurfaceFan.exe`로 엽니다. 이미 승인한 자동 시작 작업이 활성화돼 있으면 그 작업으로 실행하여 반복 UAC를 줄입니다. 첫 실행이나 사용할 작업이 없는 경우에는 UAC가 필요할 수 있습니다. Windows의 UAC 설정을 바꿀 필요는 없습니다. 현재 실행 파일은 공개 Windows 인증서로 서명되지 않았습니다.
3. 공개 v0.11.0은 **최소 RPM** 방식입니다. 이 브랜치의 v0.12.3은 **자동 / 최대 RPM** 방식입니다. 슬라이더 또는 숫자 입력으로 상한을 지정합니다. 숫자는 Enter 또는 다른 곳을 클릭하면 반영됩니다. 팬 1은 **3,300~7,500 RPM**, 팬 2는 **0~7,500 RPM**을 입력할 수 있습니다. 펌웨어의 열 관리가 요청보다 우선할 수 있으며, 화면의 RPM은 펌웨어 응답값입니다.
4. **팬 2에 3,300 RPM 미만을 입력하면 정지 요청으로 처리합니다.** 화면에도 **1,000 RPM 이하 · 정지 요청**처럼 표시합니다. 500·1,000 RPM으로 계속 회전시키는 기능이 아닙니다. **0 RPM 응답만으로 실제 정지를 확인할 수는 없습니다.** 한 팬의 정지 처리가 다른 팬의 RPM 갱신에 영향을 줄 수 있는 펌웨어 경로가 확인됐습니다. 바꾼 팬에만 명령을 보냅니다.
5. 설정 메뉴의 **고급 → 진단 저장**으로 호환성 제보용 자료를 만들 수 있습니다. 지원하지 않는 기종에서도 이 기능을 사용할 수 있습니다. 파일은 자동 전송되지 않습니다.
6. X 버튼과 최소화는 트레이로 숨깁니다. 완전히 닫으려면 설정 메뉴 또는 트레이의 **종료**를 선택하세요. 자동 시작은 기본적으로 꺼져 있으며 체크해서 켤 수 있습니다.
7. 새 버전이 있으면 앱 안의 **업데이트 및 재시작**을 누르세요. 다운로드·서명 검증·설치·재실행이 이어지며 GitHub나 설치 EXE를 직접 열 필요가 없습니다. 실행 5초 뒤와 이후 하루마다 조용히 확인하고, 설정의 **업데이트 확인**으로 직접 확인할 수도 있습니다. 설치는 버튼을 눌렀을 때만 시작합니다.

v0.7.0에서는 임의로 넣었던 **45°C 및 시작 온도 대비 +5°C 제한을 제거**했습니다. Surface 센서 온도는 참고용이며 CPU 코어 온도가 아닙니다. 이 앱은 팬의 기계적인 떨림이나 고장을 수리하지 않습니다.

Compact dark interface with controls first. The preview uses sample readings.

<img src="assets/ui-preview.png" alt="Surface Fan interface with sample readings" width="720">

## What the controls do

- Each fan has an **Automatic / Maximum RPM** switch. Automatic mode hides the slider and request label.
- **Automatic** clears that fan's acoustic ceiling and minimum-RPM request, leaving operation to firmware.
- Slider and numeric field both use actual RPM units. The slider steps by 100 RPM; the numeric field accepts exact integer RPM values. Requests of **3,300–7,500 RPM** use the increasing branch of the exact device's quadratic acoustic model. This is not PWM duty or a minimum request.
- Fan 2 limits **below 3,300 RPM** explicitly fall back to a **stop request**. This sends acoustic value **3**, which selects the firmware's zero-target branch on the pinned configuration. The UI identifies the fallback. Acoustic value **0** releases the override and is used by **Automatic**; it is not the stop command. Fan 1 has no stop fallback and rejects limits below 3,300. Continuous 500 or 1,000 RPM rotation remains unsupported.
- Firmware-reported RPM is displayed separately. A maximum request allows slower operation; it does not force a fixed speed. The RPM response is a firmware cache, not a fresh measurement for every query. Firmware's critical thermal path can exceed the ceiling.
- Routine edits clear the changed fan's old minimum request and send its acoustic ceiling, then verify the readback. They never pulse the global fan state or rewrite the unchanged fan. Mouse drags send after release; keyboard edits are debounced.
- The UI waits at least **35 seconds and three consistent nonzero samples** before classifying ceiling responses. Any response above the entered maximum is labeled **상한 초과 응답**; the previous 200 RPM / 8% tolerance has been removed. Zero is shown as **0 RPM 응답** and does not establish successful stopping or ceiling control. Low-cap stop requests with nonzero responses show **회전 응답**. Nonzero labels also describe responses, not proof of fresh measurement or that this app caused a reduction. A readback change from another controller triggers automatic recovery; the app does not repeatedly fight firmware.
- **Both automatic** releases both requests. Closing the window or minimizing hides it in the tray and keeps fan control running. Use **Exit** in the tray menu or the settings menu's Exit command to restore the normal fan state, release both requests, and quit.
- Double-click the fan tray icon, or launch Surface Fan again, to reopen the existing window.
- The development build's **`SurfaceFan.exe` launcher** first opens the existing window. If the app is not running, it can reuse the exact, enabled startup task already approved for the current user. An approved task receives permission for that user to run it, without granting permission to change its action. Missing, disabled, or inaccessible tasks fall back to a normal UAC launch. The launcher does not enable startup or change Windows UAC policy.
- **Start with Windows** is opt-in. Because fan control requires administrator rights, it uses a task for the current user's sign-in rather than the ordinary Startup folder. It starts in the tray with both fans automatic; manual RPM settings are not restored at sign-in.
- An explicit fresh controller launch with `--fan2-cap 1000` applies that fan 2 limit once after device validation, watchdog startup, and old-request release. It uses the same low-cap stop fallback. Ordinary launches and sign-in remain automatic. An already-running instance is only opened and reports that the new command-line request was not applied.
- **Check for updates** checks regular releases only. A compact in-app notice offers **Update and restart**; download progress, signature and checksum checks, silent installation, and relaunch happen in the app. Startup and daily checks never install automatically. Before replacement, the app releases fan requests and exits its watchdog normally. App updates require the installed edition; portable ZIP users still replace their files manually.

The app communicates through the installed Microsoft Surface Serial Hub driver. **PawnIO is not required.** It does not change CPU performance, Windows power profiles, or firmware temperature limits.

## Compatibility

| Configuration | Status |
| --- | --- |
| Surface Laptop Studio 2 with the exact driver and SAM firmware below | Development ceiling requests and experimental fan 2 stop, after configuration and coefficient checks |
| Other Surface models or different driver builds | Compatibility diagnostics only; fan controls remain unavailable |

Validated driver: **SurfaceSerialHubDriver 9.165.4.0**

```text
SHA-256: A9FB214F925EBCFEFD4119D0B31741AB7B04EAE312E99D100891AF508D8A6D11
```

Pinned SAM firmware: **13.101.139.0**, current UEFI revision **D00658B**, resource **FE8944FA-53E7-46B0-AE19-15BBAE2705D7**. The installed firmware image is also checked against SHA-256 `352A206D25F9D964DD83946126D5C7BA968F31944BBDDB569CD183272C9A471A`. Both fans' coefficients must match. Merely finding an old firmware file does not satisfy the current-device revision check.

The app is a 64-bit Windows .NET Framework application. Its fan controller runs with administrator permission; the launcher itself runs at the user's normal privilege level. It is currently unsigned. Microsoft driver and firmware files are not included.

Compatibility reports contain the product model, Windows version, process bitness, administrator status, and installed driver version/hash. They do not open the Surface device or send firmware commands. Serial numbers, usernames, computer names, personal paths, and device instance IDs are excluded. Review a report before posting it; saving one never uploads it automatically.

## What has been observed

Testing has been limited to one Surface Laptop Studio 2. Separate minimum-RPM requests were observed to raise one fan toward 3,300 RPM while the other remained near 3,000 RPM.

Earlier experiments returned approximately 1,900–2,000 RPM for several seconds after a global transition. The test then explicitly requested 3,000 RPM; it did not demonstrate a spontaneous return to that speed. These observations do not establish a reliable 500 or 1,000 RPM control path. Fan numbers have not been mapped to physical left/right positions.

On December 11, three bounded attempts sought a controlled 4,400 → approximately 3,720 → 4,400 RPM comparison. The first accepted and read back the acoustic override; all RPM readings remained zero. Two further attempts reasserted normal policy and added bounded CPU activity, but the baseline still remained zero, so they skipped the ceiling phase. Every probe confirmed recovery. **These trials do not establish physical regulation to a nonzero ceiling or a fixed RPM.** The previous 11,000-RPM endpoint has been replaced by the model range above.

A later bounded test returned approximately **4,355 RPM → 0 RPM → 4,343 RPM** for fan 2 when its acoustic override was set to **3** and then cleared. Fan 1's responses remained near **4,361 RPM**, with a 4,400 RPM minimum request active for both fans. This establishes a reversible change in firmware responses, not independent confirmation of physical stopping. Recovery restored the acoustic baseline and normal policy, and both minimum-clear commands were acknowledged. The app clears the changed fan's old minimum before sending a ceiling or stop request, so its sequence differs from this test.

A subsequent fan-2-only low-speed trial returned zero throughout despite reported noise; the noise ceased after the requests were released. Read-only diagnostics then confirmed a **20% minimum controller output** for both fans. Both RPM and PWM query values are caches, and a shared sampling timer can make one fan's responses stale when the other fan is stopped. The trial did not verify 500 or 1,000 RPM operation or identify a mechanical fault. [Detailed findings and limitations](docs/low-speed-findings.md).

A successful command readback is separate from a physical RPM change. Firmware can resume a stopped fan or exceed a ceiling when its thermal policy requires it. This app does not repair a rattling fan or another mechanical fault.

## Temperature and recovery behavior

v0.7.0 removes the app's arbitrary **45°C** and **baseline +5°C** restrictions and the associated forced 28% setting. Temperature readings are informational: the UI shows the highest available Surface sensor reading and its sensor number. These are not CPU core temperatures. If temperature reads fail, the UI reports that readings are unavailable and preserves the selected fan settings.

A separate watchdog clears both acoustic ceilings and minimum requests and restores normal policy after abnormal termination or roughly eight seconds without a heartbeat. It verifies the parent executable and creation time before terminating an unresponsive writer, retains the app's single-instance mutex, and repeats recovery for at least 20 seconds after an abnormal exit. Recovery failures keep the gate closed and retry. Normal exit and updates clear requests and let the watchdog exit normally. A failed release immediately signals recovery. These mechanisms are not a guarantee of cooling or driver responsiveness. The application adds no temperature cutoff; the bounded research probes used separate trial-only limits.

## Build and test

Run these commands from the repository root on Windows. The build uses the local .NET Framework C# compiler; no NuGet packages or separate .NET SDK are needed.

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
.\test.ps1
```

Launch the development build with `dist\app\SurfaceFan.exe`; `SurfaceFanControl.exe` is its elevated controller. Self-tests check software behavior without issuing fan commands; they do not establish hardware compatibility.

## Publishing signed updates

Regular releases include the installer, portable ZIP, checksums, `update.json`, and `update.sig`. The application embeds an RSA-2048 public key; the detached signature covers the exact manifest bytes and its installer version, URL, size, and SHA-256. Invalid signatures or payloads are rejected before installation. This update signature is separate from Windows Authenticode; the executable remains unsigned by a public Windows certificate.

The signing key lives outside the repository at `%LOCALAPPDATA%\SurfaceFanRelease\update-signing-key.xml`. Back it up privately; do not commit it or generate a replacement for an existing update channel. After building an installer, run `packaging\sign-update.ps1 -Installer <installer-path> -Version <version>`, then upload both metadata files with the matching release assets. CI builds and tests do not need the private key.

The checked-in app icon is available as SVG, PNG and a multiresolution Windows ICO in `assets`. To regenerate it, run `python assets/generate_icon.py` with Pillow installed. Normal application builds use the existing ICO and do not require Python.

Installer packaging additionally requires Inno Setup 6 or 7. The script searches common installation locations and `PATH`; use `-CompilerPath` to specify another `ISCC.exe` location.

```powershell
powershell -ExecutionPolicy Bypass -File .\packaging\build-installer.ps1 -AppSource .\dist\app -OutputRoot .\dist
```

This produces `dist\SurfaceFan-0.12.3-Setup-x64.exe` with the development branch default version.

Use the release's SHA-256 checksum file to verify downloaded assets. Build outputs and personal runtime logs are not part of the source repository.

## Helping add other Surface models

The goal is broader Surface support, with model-specific evidence and explicit compatibility checks. A report from an unsupported model is useful even when fan control is unavailable.

1. Save the app's compatibility report.
2. Open a [compatibility issue](https://github.com/HanChangHun/surface-fan-control/issues/new?template=compatibility.yml) with the product model, app version, and reviewed report.
3. If you have observations, distinguish the requested RPM from the actual RPM and describe whether stopping or low speed persisted.

Contributions to diagnostics, documentation, tests, and verified model-specific implementations are welcome. A compatibility report does not automatically enable a model, and support for every Surface generation is not promised. Share relevant source changes and summarized observations; exclude proprietary driver/firmware files and personal diagnostic logs.

## License

The authored application source is available under the [MIT License](LICENSE). This project is independent of Microsoft and is not an official Surface utility.
