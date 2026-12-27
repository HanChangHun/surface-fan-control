# Surface Fan

Adjust each fan on a Surface Laptop Studio 2 running Windows x64. Control requires administrator access and a [matching driver and firmware](docs/README-details.md#compatibility). Other configurations support diagnostics only.

[Download v0.11.0](https://github.com/HanChangHun/surface-fan-control/releases/tag/v0.11.0) · [한국어](#한국어-빠른-시작)

<img src="assets/ui-preview.png" alt="Surface Fan controls with sample readings" width="640">

- **Release v0.11.0** sets a minimum RPM. Run the unsigned installer or extract the portable ZIP and open `SurfaceFanControl.exe`.
- **Development v0.12.3** sets a maximum RPM. Below 3,300 RPM, fan 2 receives a **stop request**. A zero reading does not confirm that it stopped. Firmware can override limits for thermal protection.

Closing the window leaves control active. Choose **Both automatic** to return control to firmware or **Exit** in the tray to restore and quit.

## 한국어 빠른 시작

공개 버전 v0.11.0은 팬별 최소 RPM을 설정합니다. 설치 파일을 실행하거나 ZIP을 풀고 `SurfaceFanControl.exe`를 실행하세요. 실행 파일은 서명되지 않았으며, 팬 제어에는 관리자 권한과 호환되는 드라이버·펌웨어가 필요합니다.

개발 버전 v0.12.3은 최대 RPM을 설정합니다. 팬 2에 3,300 RPM 미만을 입력하면 **정지를 요청**합니다. 0 RPM 표시만으로 실제 정지 여부를 알 수 없으며, 온도가 높으면 펌웨어가 설정을 바꿀 수 있습니다.

창을 닫아도 제어가 계속됩니다. 자동 제어로 되돌리고 앱을 닫으려면 트레이에서 **종료**를 선택하세요.

[Compatibility, recovery and builds](docs/README-details.md) · [Low-speed tests](docs/low-speed-findings.md) · [MIT license](LICENSE)
