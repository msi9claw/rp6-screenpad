# RP6 ScreenPad

Retroid Pocket 6를 USB-C 케이블 하나로 Windows 휴대용 PC(리전고2 등)의 **확장 화면 + Xbox 360 패드**로 쓰는 도구. Wi-Fi·블루투스·스트리밍 앱 없이 USB(Android Open Accessory 2.0)로만 통신한다.

- 확장 화면: 1280×720 60fps, 가상 모니터(SudoVDA) → FFmpeg 하드웨어 H.264 → RP6 MediaCodec
- 패드: RP6 버튼·스틱·트리거 → ViGEmBus 가상 Xbox 360 패드
- 미니맵 돋보기(`RP6Minimap.exe`): 주 모니터의 지정 영역을 RP6 화면에 확대 표시
- Windows 앱에서 시작/중지. 시작한 동안만 케이블 재연결 시 자동 복구

리전고2(AMD AMF)에서 720p 확장 화면과 패드 통신을 확인했다. RP6 Touch에서 한 손가락 탭과 드래그를 지원한다. 멀티터치는 지원하지 않는다.

## v0.4.0 사용법 — 설치부터 설정까지 GUI

1. [최신 릴리스](https://github.com/msi9claw/rp6-screenpad/releases/latest)의 **`RP6ScreenPad-Setup.exe`**를 실행하고 **설치 / 업데이트**를 누른다. 업데이트할 때는 기존 설치 폴더를 선택한다.
2. **앱 열기 → 연결 준비 → 필수 구성 요소 설치**를 누르고 설치 화면 안내를 따른다. 이미 설치된 항목은 건너뛴다.
3. RP6에 `RP6Touch.apk`를 설치하고 USB 디버깅을 켠다. v0.2.0 이후 RP6 Touch 앱은 그대로 사용해도 된다.
4. USB를 연결하고 Windows 앱에서 **연결 시작**을 누른다. RP6에서 액세서리 연결을 허용한다. 최초 연결에 문제가 있으면 **USB 연결 설정**을 누른다.

앱 실행이나 USB 연결만으로는 화면 전송을 시작하지 않는다. **중지**를 누르거나 창을 닫으면 송신기를 종료하고 확장 화면과 패드를 정리한다. 중지 후 일반 파일 전송으로 돌아가려면 USB 케이블을 다시 연결한다. 설치·점검·자동 시작 설정에 명령어 입력은 필요 없다.

자동 시작은 앱의 **Windows 로그인 시 앱 열기** 체크박스로 켜고 끈다. 이전 자동 연결이 남아 있으면 **기존 백그라운드 연결 중지 → 이전 자동 시작 설정 교체**를 누른다. 설치 프로그램으로 업데이트하면 선택한 설정에 맞춰 자동 시작 바로가기도 교체한다.

**연결 점검**은 드라이버·영상 도구·USB 상태를 표로 보여 주고, **활동 기록**에는 연결 과정과 오류가 표시된다. **도움말 / 업데이트**에서 새 설치 파일과 Android APK 위치를 열 수 있다. 새 버전 업데이트는 설치 파일을 받아 실행하는 방식이다.

화면이 하나만 보이면 가상 모니터가 연결된 동안 Win+P에서 확장을 선택한다. 시작 후 USB 연결 시 실행 중인 adb 서버가 종료되므로 다른 디버깅 작업을 먼저 마친다.

## 내려받기

[Releases](../../releases)에서:

| 파일 | 어디에 |
|---|---|
| `RP6ScreenPad-Setup.exe` | Windows 설치 / 업데이트 (권장) |
| `RP6Touch.apk` | RP6에 설치 |
| `RP6ScreenPad-windows.zip` | 설치 프로그램 없이 직접 풀어 쓰는 경우 |

아래 세 가지는 릴리스에 포함하지 않는다. 앱의 **필수 구성 요소 설치** 버튼을 누르면 빠진 것만 게시자에게서 받아 해시 확인 후 설치한다. 각 드라이버의 설치·라이선스·관리자 승인 화면은 해당 설치 프로그램에서 진행한다.

| 소프트웨어 | 받는 곳 |
|---|---|
| ViGEmBus 1.22.0 | <https://github.com/nefarius/ViGEmBus/releases/tag/v1.22.0> |
| Apollo 0.4.6 (SudoVDA 가상 모니터 드라이버 포함) | <https://github.com/ClassicOldSong/Apollo/releases/tag/v0.4.6> |
| FFmpeg 8.1.2 full build | <https://github.com/GyanD/codexffmpeg/releases/tag/8.1.2> |

설치 순서는 [`docs/LegionGo2-Setup.md`](docs/LegionGo2-Setup.md). 요구 사항: RP6의 USB 디버깅 켬, 데이터 지원 USB-C 케이블, Windows 11 x64.

## 소스에서 빌드

Windows, JDK 17, Android SDK(platform 36, build-tools 36.0.0). .NET Framework 4.x의 `csc.exe`를 쓰므로 Visual Studio나 Gradle은 필요 없다.

```powershell
.\android\build.ps1    # dist\RP6Touch.apk
.\windows\build.ps1    # dist\RP6ScreenPad.exe, RP6Pad.exe, RP6Minimap.exe
.\windows\Package.ps1  # dist\release\ 의 릴리스 파일
.\windows\Test-Launcher.ps1 # USB/실제 자동 시작 설정을 건드리지 않는 GUI 테스트
.\windows\Test-Installer.ps1 # 임시 폴더에서 설치/업데이트/복구 테스트
```

설계와 측정 기록: [`docs/RP6-Legion-Go-2-USB-PRD.md`](docs/RP6-Legion-Go-2-USB-PRD.md)

## 만든 방법

msi9claw가 방향을 정하고 실기 시험을 했으며, 코드와 문서는 AI 코딩 에이전트가 작성했다. 초기 작업은 GPT-6.3 Astra, 이후 작업은 Claude로 진행했다(둘 다 Gajae Code 에이전트 환경).

## 라이선스

이 프로젝트 코드는 MIT([`LICENSE`](LICENSE)). 서드파티 구성 요소와 라이선스는 [`THIRD-PARTY-NOTICES.md`](THIRD-PARTY-NOTICES.md).
