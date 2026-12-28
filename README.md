# RP6 ScreenPad

Retroid Pocket 6를 USB-C 케이블 하나로 Windows 휴대용 PC(리전고2 등)의 **확장 화면 + Xbox 360 패드**로 쓰는 도구. Wi-Fi·블루투스·스트리밍 앱 없이 USB(Android Open Accessory 2.0)로만 통신한다.

- 확장 화면: 1280×720 60fps, 가상 모니터(SudoVDA) → FFmpeg 하드웨어 H.264 → RP6 MediaCodec
- 패드: RP6 버튼·스틱·트리거 → ViGEmBus 가상 Xbox 360 패드
- 미니맵 돋보기(`RP6Minimap.exe`): 주 모니터의 지정 영역을 RP6 화면에 확대 표시
- Windows 앱에서 시작/중지. 시작한 동안만 케이블 재연결 시 자동 복구

리전고2(AMD AMF)에서 720p 확장 화면과 패드 통신을 확인했다. RP6 Touch에서 한 손가락 탭과 드래그를 지원한다. 멀티터치는 지원하지 않는다.

## v0.3.0 사용법

Windows 송신기와 RP6 Touch를 함께 업데이트한다. 기존 RP6 USB 진단 앱과 함께 설치할 수 있다. USB 연결 시 RP6 Touch를 선택한다. 기존 앱이 자동 실행되면 Android 설정에서 해당 앱의 기본 연결을 해제한다.

최초 설정 후 `RP6ScreenPad.exe`(또는 `Start-RP6.cmd`)를 열고 **시작**을 누른다. 앱 실행이나 USB 연결만으로는 화면 전송을 시작하지 않는다. **중지**를 누르거나 창을 닫으면 송신기를 종료하고 확장 화면과 패드를 정리한다. 중지 후 일반 파일 전송으로 돌아가려면 USB 케이블을 다시 연결한다. `Stop-RP6.cmd`로도 중지할 수 있다.

이전 버전에서 자동 시작을 등록했다면 먼저 `Stop-RP6.cmd`로 기존 송신기를 중지하고, 새 파일을 덮어쓴 뒤 `Autostart.ps1`을 다시 실행한다. 기존 바로가기가 **대기 상태의 앱 창**을 여는 방식으로 교체된다. 자동 시작이 필요 없으면 `Autostart.ps1 -Remove`로 해제한다. 이전 바로가기를 그대로 두면 기존 자동 연결이 유지된다.

화면이 하나만 보이면 가상 모니터가 연결된 동안 Win+P에서 확장을 선택한다. 시작 후 USB 연결 시 실행 중인 adb 서버가 종료되므로 다른 디버깅 작업을 먼저 마친다.

## 내려받기

[Releases](../../releases)에서:

| 파일 | 어디에 |
|---|---|
| `RP6Touch.apk` | RP6에 설치 |
| `RP6ScreenPad-windows.zip` | Windows PC에 풀기 |

아래 세 가지는 릴리스에 포함하지 않는다. zip을 푼 폴더에서 `powershell -ExecutionPolicy Bypass -File .\Setup.ps1 -Install`을 실행하면 빠진 것만 게시자에게서 받아 해시 확인 후 설치한다.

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
```

설계와 측정 기록: [`docs/RP6-Legion-Go-2-USB-PRD.md`](docs/RP6-Legion-Go-2-USB-PRD.md)

## 만든 방법

msi9claw가 방향을 정하고 실기 시험을 했으며, 코드와 문서는 AI 코딩 에이전트가 작성했다. 초기 작업은 GPT-6.3 Astra, 이후 작업은 Claude로 진행했다(둘 다 Gajae Code 에이전트 환경).

## 라이선스

이 프로젝트 코드는 MIT([`LICENSE`](LICENSE)). 서드파티 구성 요소와 라이선스는 [`THIRD-PARTY-NOTICES.md`](THIRD-PARTY-NOTICES.md).
