# RP6 ScreenPad

Retroid Pocket 6를 USB-C 케이블 하나로 Windows 휴대용 PC(리전고2 등)의 **확장 화면 + Xbox 360 패드**로 쓰는 도구. Wi-Fi·블루투스·스트리밍 앱 없이 USB(Android Open Accessory 2.0)로만 통신한다.

- 확장 화면: 1280×720 60fps, 가상 모니터(SudoVDA) → FFmpeg 하드웨어 H.264 → RP6 MediaCodec
- 패드: RP6 버튼·스틱·트리거 → ViGEmBus 가상 Xbox 360 패드
- 미니맵 돋보기(`RP6Minimap.exe`): 주 모니터의 지정 영역을 RP6 화면에 확대 표시
- 케이블을 뽑았다 꽂으면 자동 재연결

개발 PC(Intel QSV)에서 검증했다. 리전고2(AMD AMF)에서는 아직 실행해 보지 않았다.

## 내려받기

[Releases](../../releases)에서:

| 파일 | 어디에 |
|---|---|
| `RP6Probe.apk` | RP6에 설치 |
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
.\android\build.ps1    # dist\RP6Probe.apk
.\windows\build.ps1    # dist\RP6Pad.exe, RP6Minimap.exe (ViGEm client는 NuGet에서 받아 해시 확인)
.\windows\Package.ps1  # dist\release\ 의 릴리스 파일
```

설계와 측정 기록: [`docs/RP6-Legion-Go-2-USB-PRD.md`](docs/RP6-Legion-Go-2-USB-PRD.md)

## 만든 방법

msi9claw가 방향을 정하고 실기 시험을 했으며, 코드와 문서는 AI 코딩 에이전트가 작성했다. 초기 작업은 GPT-6.3 Astra, 이후 작업은 Claude로 진행했다(둘 다 Gajae Code 에이전트 환경).

## 라이선스

이 프로젝트 코드는 MIT([`LICENSE`](LICENSE)). 서드파티 구성 요소와 라이선스는 [`THIRD-PARTY-NOTICES.md`](THIRD-PARTY-NOTICES.md).
