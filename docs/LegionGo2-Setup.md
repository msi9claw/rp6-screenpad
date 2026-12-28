# 리전고2 설치 순서 (RP6 ScreenPad)

리전고2 실기에서 AMD AMF 영상 전송과 패드 통신을 확인했다. RP6에서 자동 입력으로 탭과 드래그를 시험했다.

## 0. 전제

- RP6: `RP6Touch.apk` 설치됨, **USB 디버깅 상시 켬**(2026-12-17 결정). USB 모드는 "파일 전송"과 "데이터 전송 안 함" 모두 가능.
- 케이블: 데이터 지원 USB-C to C, 리전고2에 직결.
- 리전고2: Windows 11 x64, 관리자 계정.

## 1. 내려받기

GitHub 저장소의 Releases에서 내려받는다. 저장소가 비공개이면 소유 계정으로 로그인한 브라우저에서만 보인다.

- `RP6ScreenPad-windows.zip`: 리전고2용.
- `RP6Touch.apk`: RP6용. RP6 브라우저에서 받아 설치하거나(출처를 알 수 없는 앱 설치 허용 필요), zip 안의 같은 파일을 `adb install`로 넣는다.

zip을 쓰기 가능한 폴더(예: `C:\RP6ScreenPad`)에 푼다. 파일 속성의 "차단 해제"를 먼저 체크하면 실행 경고가 줄어든다. 이후 명령은 그 폴더에서 실행한다. 스크립트는 실행 정책 때문에 아래 형식으로 실행한다.

```powershell
powershell -ExecutionPolicy Bypass -File .\Setup.ps1
```

## 2. 드라이버·도구 설치 (PC당 1회)

```powershell
powershell -ExecutionPolicy Bypass -File .\Setup.ps1 -Install
```

빠진 것만 각 게시자의 GitHub 릴리스에서 받아 SHA-256을 확인한 뒤 설치한다. ViGEmBus와 Apollo는 각자의 설치 화면(라이선스 동의, 관리자 승인)이 그대로 뜨므로 따라가면 된다. 이미 있는 것은 건너뛴다. 개발 PC에서는 다운로드·해시 확인과 FFmpeg 배치, "이미 설치됨" 분기만 실행해 봤고 두 설치 파일을 실제로 실행하는 부분은 미검증.

수동으로 하려면 아래 출처에서 같은 파일을 받는다.

| 대상 | 파일 | 비고 |
|---|---|---|
| ViGEmBus 1.22.0 (가상 Xbox 패드) | `ViGEmBus_1.22.0_x64_x86_arm64.exe` (SHA-256 `89220A78…014C6A`) | 프로젝트는 지원 종료·보관 상태. 설치 파일은 Nefarius Software Solutions 서명(유효). 출처: <https://github.com/nefarius/ViGEmBus/releases/tag/v1.22.0> |
| SudoVDA (가상 모니터) | `Apollo-0.4.6.exe` | **설치 파일에 코드 서명이 없어** Windows SmartScreen 경고가 뜬다. 내려받은 파일의 SHA-256은 GitHub 릴리스가 공개한 값과 일치했다(`42B2AEFA…F5021A`). 출처: <https://github.com/ClassicOldSong/Apollo/releases/tag/v0.4.6>. 단독 배포판을 찾지 못했다. 드라이버만 사용하며 Apollo 스트리밍은 쓰지 않는다. 드라이버 게시자는 `sudovda@su.mk` 자체 서명이라 설치 과정에서 그 인증서를 신뢰하게 된다. Apollo를 지워도 드라이버가 남는지는 미검증. |
| FFmpeg 8.1.2 (전체 빌드) | `ffmpeg-8.1.2-full_build.zip`의 `bin\ffmpeg.exe` | 출처: <https://github.com/GyanD/codexffmpeg/releases/tag/8.1.2>. 약 270MB. `-Install`은 `ffmpeg.exe`만 `RP6Pad.exe` 옆에 둔다. 개발 PC에서 검증한 것과 같은 빌드(GPL-3.0). 없으면 PATH의 ffmpeg를 찾는다. |

이 세 가지는 릴리스에 넣지 않고(재배포하지 않음) 설치하는 PC가 게시자에게서 직접 받는다. 라이선스는 `THIRD-PARTY-NOTICES.md`.

Secure Boot나 드라이버 서명 검사는 끄지 않는다.

## 3. 점검

```powershell
powershell -ExecutionPolicy Bypass -File .\Setup.ps1
```

각 항목이 `OK`인지 표로 보여 준다(읽기 전용). `Hardware H.264 encoder`는 QSV → AMF → NVENC 순으로 실제 인코딩을 시험해 첫 번째로 성공한 것을 쓴다. 리전고2에서 AMF 동작을 확인했다. 여기서 `MISSING`이면 GPU 드라이버를 최신으로 올린 뒤 다시 점검한다.

## 4. RP6 USB 연결 (PC당 1회)

1. `RP6ScreenPad.exe` 실행 후 **시작** 클릭(창을 그대로 둔다).
2. 잠금 해제한 RP6를 꽂는다. 송신기가 RP6를 액세서리 모드로 전환한다. 앱 선택 창에서 RP6 Touch를 선택한다. RP6에 액세서리 허용 창이 뜨면 "항상"을 체크하고 허용한다.
3. 다른 터미널에서 `powershell -ExecutionPolicy Bypass -File .\Setup.ps1 -Bind` 실행, 관리자 승인.
   - "Composite driver replaced"가 나오면 케이블을 뽑았다 꽂고 `-Bind`를 한 번 더 실행한다(다른 제조사 드라이버가 먼저 잡은 경우).
   - "Accessory interface bound to WinUSB"가 나오면 끝이다.
4. 몇 초 안에 RP6에 확장 화면이 뜨고 Windows에 Xbox 360 컨트롤러가 생긴다.

개발 PC에서는 이 단계를 수동 명령으로 수행했고, `-Bind`로 묶은 자동 경로는 "이미 완료됨" 분기만 실행해 봤다. 미검증.

## 5. 시작/중지와 로그인 시 앱 열기

`RP6ScreenPad.exe` 또는 `Start-RP6.cmd`로 Windows 앱을 연다. 앱은 대기 상태로 열리고 **시작**을 눌러야 USB 전환과 화면 전송이 시작된다. **중지** 또는 창 닫기로 송신기를 종료하고 확장 화면과 패드를 정리한다. 중지 뒤 파일 전송을 하려면 케이블을 다시 연결한다. 시작한 동안에는 케이블을 다시 꽂으면 자동 재연결한다.

```powershell
powershell -ExecutionPolicy Bypass -File .\Autostart.ps1          # 등록
powershell -ExecutionPolicy Bypass -File .\Autostart.ps1 -Remove  # 해제
```

로그인할 때 앱 창만 열리고 **시작**을 누르기 전에는 USB를 건드리지 않는다. 이전 자동 시작 등록이 있다면 `Stop-RP6.cmd`로 기존 송신기를 중지하고 새 파일로 업데이트한 후 위 등록 명령을 다시 실행하여 바로가기를 교체한다. 해제 명령만으로 이미 실행 중인 송신기가 중지되지는 않는다. 재부팅 후 동작은 미검증. 수동 종료는 `Stop-RP6.cmd` 또는 `.\RP6Pad.exe --screen stop`.

진단용 `.\RP6Pad.exe --screen auto`는 여전히 즉시 송신기를 시작하므로 일반 실행에는 앱을 사용한다.

## 6. 미니맵 돋보기 (선택)

`RP6Minimap.exe`는 주 모니터의 지정 영역을 RP6 확장 화면에 확대해 보여 주는 별도 프로그램이다. 송신기와 독립이며, 끄면 RP6는 평소의 확장 화면으로 돌아간다.

- 첫 실행: 주 모니터 화면이 그대로 뜨고 그 위에 선택 상자가 나온다. 상자를 끌어 옮기고 모서리를 끌어 크기를 맞춘 뒤 `선택`(Enter)을 누른다. `취소`는 Esc. 게임을 미니맵이 보이는 상태로 띄워 놓고 실행한다.
- 이후 실행: 저장된 영역(`minimap.txt`)으로 바로 시작한다. 다시 고르려면 `RP6Minimap.exe --select`, 좌표로 지정하려면 `--region x,y,너비,높이`.
- RP6 화면 위로 마우스를 올리면 왼쪽 위에 `영역 다시 선택`·`종료` 버튼이 나타난다. 트레이 아이콘 우클릭 메뉴에도 같은 항목이 있다.
- 보조 화면이 없으면 숨어서 기다리고, RP6가 붙으면 나타난다.
- 영역은 하나만 저장한다(게임별 저장 없음). 독점 전체 화면 게임은 잡히지 않을 수 있으니 테두리 없는 창 모드를 쓴다. 실제 게임에서의 동작과 성능 영향은 미검증.

## 7. 알아 둘 동작

- **시작**한 상태에서 RP6를 연결할 때 이 PC의 `adb` 프로세스를 종료한다(수용한 제약). 대기/중지 상태에서는 종료하지 않는다.
- 가상 모니터는 1280×720 60Hz 확장 화면으로 추가된다. 위치·배율은 Windows 디스플레이 설정에서 바꾼다. 복제로 바꾸거나 주 모니터를 옮기면 송신기가 세션을 끝내고 다시 시도한다.
- 케이블을 뽑으면 패드를 중립으로 돌리고 가상 모니터를 제거한다. 다시 꽂으면 4~5초 안에 복구된다(개발 PC 실측).
- Chrome 기반 게임패드 테스터는 창을 가려진 것으로 오판해 패드를 못 볼 수 있다. 게임과는 무관하다. 상세는 PRD 9절.
- 로그: 같은 폴더의 `screen.log`.

## 8. 문제 해결

| 증상 | 확인 |
|---|---|
| `Waiting for RP6`에서 멈춤 | RP6의 USB 디버깅, 케이블(데이터 지원), 다른 포트 |
| `No working hardware H.264 encoder` | GPU 드라이버 갱신, `ffmpeg -encoders`에 `h264_amf` 유무 |
| `No SudoVDA interface` | 2절의 가상 모니터 드라이버 |
| 패드가 안 생김 | 2절의 ViGEmBus, `Setup.ps1` 표 |
| `OPEN OK` 뒤 `Session ended: OUT/IN Win32=121` 반복 | RP6 앱이 실행 중인지, 액세서리 허용을 눌렀는지 |
| 화면은 나오는데 끊김 | `screen.log`의 fps·`pad N/s` 값을 기록해 둔다 |
