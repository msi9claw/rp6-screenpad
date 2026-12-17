# 리전고2 × RP6 유선 보조 화면·게임패드 개발 정의서

**상태:** 기술 검토용 · **대상:** Windows 리전고2 + 순정 Android의 Retroid Pocket 6(RP6)  
**검토 대상:** 가능 여부, 가장 작은 실기 검증, 검증 통과 후 구현 구성. 아직 전체 앱 구현은 요청하지 않음.

## 1. 만들고 싶은 것

리전고2에서 게임을 실행한다. RP6를 리전고2와 **USB-C to USB-C 데이터 케이블 한 가닥**으로 연결하면, RP6는 Windows의 **독립 확장 모니터**가 되고 RP6의 내장 패드는 리전고2의 **Xbox 호환 XInput 패드**로 작동한다. 리전고2의 분리형 패드는 휴대하지 않는다.

예를 들어 리전고2 화면에 게임이나 에뮬레이터의 메인 화면을 띄우고, RP6에는 두 번째 화면이나 별도 창을 띄운 채 RP6의 버튼과 스틱으로 게임을 조작한다. 화면 복제나 RP6에서 PC 게임을 원격으로 단독 실행하는 것이 목적은 아니다.

## 2. 고정 요구사항

| 항목 | 요구사항 |
|---|---|
| 케이블 | 화면과 패드 입력을 **같은 C-to-C 케이블**로 전달. 첫 설계에 허브·캡처카드·랜 어댑터는 요구하지 않음. |
| 인터넷 | 외출 시 갤럭시 S23+ 핫스팟으로 **리전고2의 인터넷을 유지**. 집에서는 평소처럼 집 Wi-Fi 사용. 게임 화면과 패드 전송은 집에서도 USB만 사용하며, RP6 Wi-Fi가 꺼져 있어도 작동해야 함. |
| 화면 | Windows가 RP6를 별도 모니터로 인식. **확장** 모드, 리전고2 내장 화면은 계속 켜진 주 모니터. RP6 분리 시 창·화면 배치가 정상적으로 복구되어야 함. |
| 패드 | RP6 내장 ABXY, D패드, LB/RB, 스틱 2개 및 L3/R3, Start/Select, **독립 아날로그 LT/RT** 전달. Windows 게임이 XInput 장치로 인식해야 함. Windows에 버튼 정보만 들어오는 것으로는 완료 아님. |
| 사용 흐름 | 최초 1회 설치·권한 허용 이후 **케이블 연결 → RP6 앱 한 개 열기**. Windows에는 자동 시작하는 수신 프로그램/서명된 드라이버 허용. 평소 터미널, IP 입력, `ipconfig`, 별도 패드 앱 실행, 네트워크 전환은 금지. |
| 제외 | **Moonlight 기반, Sunshine/Apollo 게임 스트리밍, Wi-Fi/BT/Tailscale 화면·입력 전송은 도입하지 않음.** USB 테더링은 해당 RP6에서 설정이 보이지 않아 전제로 하지 않음. |
| 설치 안전성 | Android 일반 APK 설치 가능. 매번 USB 디버깅, 루팅, 부트로더 해제, 드라이버 서명 검사/Secure Boot 해제는 전제로 하지 않음. 실험용 진단 도구와 사용자용 배포 흐름을 분리. |

화면을 H.264 등으로 압축해 **USB로만** 보내는 것은 허용한다. 제외하는 것은 Moonlight 기반 게임 스트리밍과 무선 전송이지, 유선 화면 압축 자체가 아니다.

## 3. 현재 확인한 것

- **RP6에서 USB 테더링 메뉴를 찾지 못했다.** 이것이 USB 데이터 통신 또는 Android USB 액세서리 모드 전체 미지원이라는 뜻은 아니다.
- **구클로(MSI Claw A1M, Windows)**가 있어서 리전고2 수령 전 동일한 RP6로 테스트 가능하다. 결과는 리전고2 도착 후 다시 확인한다.
- 앞서 만든 Moonlight 기반 테스트 APK는 **새 조건에 맞지 않아 제외**한다. 수정 전 APK는 `testOnly` 때문에 일반 설치도 실패했으므로 새 APK는 일반 설치와 실행을 검증한다.
- spacedesk에는 별도 Android USB 직접 연결 모드가 있지만, 개발사 답변상 앱을 통한 게임패드 입력 전달을 지원하지 않는다. 화면만 되는 기성 앱을 전체 해결책으로 제시하지 말 것.
- RP6 순정 ROM의 **AOA 지원, Windows에서의 드라이버 바인딩, 실제 처리량, 입력 지연**은 아직 미검증이다.

## 4. 1순위 설계 가설: Android USB 액세서리 모드(AOA)

```text
Galaxy S23+ ── Wi-Fi(인터넷 전용) ── Windows 리전고2

Windows 리전고2                         RP6 단일 Android 앱
  가상 확장 모니터 ── 영상 ──────────▶ USB 수신 → 디코딩 → 화면
  가상 XInput 패드 ◀─ 버튼·스틱·트리거 ── Android 내장 입력 캡처
                         양방향 C-to-C 데이터 연결
```

- **USB 전송:** Windows를 USB 호스트, RP6를 Android USB 액세서리 모드의 기기로 둔다. Android `UsbManager.openAccessory()`의 양방향 bulk 전송을 1차 후보로 검토한다. Windows에서 액세서리 진입 전과 진입 후 장치에 각각 정상 접근할 수 있는지, WinUSB 등 **정식 서명된** 드라이버로 최초 설정을 줄일 수 있는지 확인한다.
- **Windows 화면:** IddCx 기반 가상 디스플레이로 Windows에 별도 모니터를 만들고, 그 화면만 캡처/인코딩한다. 기존 서명 드라이버 활용과 직접 배포의 설치 비용·서명·라이선스를 비교한다. 주 모니터 강제 전환은 금지한다.
- **RP6 앱:** Android의 내장 게임패드 입력과 영상 표면을 **같은 전면 Activity**에서 처리한다. 패드가 시스템 메뉴 대신 게임으로 가도록 키·축 매핑을 실제 RP6에서 확인한다. 특히 LT/RT를 디지털 버튼으로 강제하지 않는다.
- **Windows 입력:** 받은 버튼/축을 가상 XInput 장치로 내보낸다. 기존 서명된 가상 패드 구성 요소 사용 가능 여부, 유지보수 상태와 배포 조건을 먼저 확인한다. 케이블이 빠지거나 입력 수신이 끊기면 모든 버튼/축을 중립으로 돌려 붙잡힌 입력을 방지한다.
- **성능:** 영상 큐를 짧게 유지하고 입력이 영상 대기에 밀리지 않게 설계한다. 대역폭과 입력 지연을 함께 측정한 뒤 해상도/비트레이트를 결정한다. USB가 폰 핫스팟의 기본 경로, DNS, 인터넷 연결 설정을 바꾸지 않아야 한다.

## 5. 먼저 할 실기 검증과 통과 기준

| 단계 | 범위 | 통과 기준 |
|---|---|---|
| **0. USB 가능 판정** | 구클로 + RP6 + 데이터 케이블. 영상/가상 패드 드라이버 개발 없이 시작. 장치 초기 인식, AOA 전환, 재인식과 양방향 짧은 메시지만 확인. | Windows→RP6와 RP6→Windows가 모두 통과. RP6 Wi-Fi·BT를 끈 상태로 재연결해도 통과. 막히면 장치 열기·모드 전환·드라이버 바인딩·Android 권한 중 어디서 끝나는지 기록. |
| **1. 입력 단독** | RP6 앱에서 내장 패드 입력을 Windows로 전송, 가상 XInput 패드 한 개로 출력. | XInput 테스트 도구에서 장치 확인. 좌우 스틱, LT/RT 개별 감압 입력 확인. 실제 Windows 게임 1개에서 조작. 연결이 끊기면 입력이 중립으로 돌아옴. |
| **2. 화면 단독** | 가상 모니터 한 대를 띄워 USB로 전송. **720p/60fps**를 1차 목표로 삼되 실기 측정 후 조정. | Windows 디스플레이 설정에 별도 화면이 보이고 창을 이쪽으로 보낼 수 있음. 주 모니터가 유지됨. 실제 FPS·끊김·지연을 기록. |
| **3. 동시·이동 테스트** | 2차 화면 재생 중 내장 패드를 계속 사용. 집 Wi-Fi와 폰 핫스팟 환경 각각에서 확인. 리전고2 도착 후 재현. | RP6 Wi-Fi·BT를 끄고도 화면과 패드가 동시에 20분 이상 동작하는 것을 목표로 함. 리전고2 인터넷 유지 확인. 분리/재연결 3회와 절전 복귀 시험. 이후 앱/케이블 외에 IP 입력이나 별도 앱 실행이 없어야 함. |

**중단 기준:** 0단계에서 RP6 순정 ROM과 Windows 조합으로 안정적인 양방향 USB 통신을 만들지 못하면 전체 앱 개발을 먼저 진행하지 말 것. 다른 **직접 USB 방식**을 제안할 경우 초기 설정, 순정 RP6 지원 근거, 필요한 Windows 드라이버와 서명, 보안·배포 비용을 함께 비교할 것. 무선 또는 Moonlight로 돌아가는 안은 제외한다.

## 6. Claude Fable에 요청할 답변

1. 이 구성에서 가장 먼저 깨질 수 있는 가정을 짚고, **RP6 펌웨어 지원이 아직 미확인인 부분**과 문서상 가능한 부분을 구분해줘.
2. 구클로와 RP6로 지금 시도할 **최소 AOA 양방향 테스트**를 정의해줘. PC·Android에 각각 필요한 것, 확인할 로그, 성공/실패 판별 기준, 원상복구 방법을 포함해줘. 드라이버 전체 교체나 보안 설정 해제를 기본 해법으로 삼지 말아줘.
3. 0단계를 통과했다는 가정하에, **서명된 Windows 가상 화면/가상 XInput 구성 요소를 재사용하는 방법**과 직접 개발해야 하는 부분을 구분해줘. 비슷한 기성 앱이 있으면 일곱 조건을 실제로 전부 만족하는지 먼저 검증해줘.
4. 결론을 **추천 경로 1개 / 대안 1개 / 지금 할 실기 테스트 / 진행·중단 조건** 순서로 써줘. 당장 전체 코드를 생성하지 말고, 구현 착수 전 결정만 도와줘.

### 공식 참고 자료

- [Android Open Accessory 프로토콜](https://source.android.com/docs/core/interaction/accessories/protocol) · [Android USB Accessory API](https://developer.android.com/develop/connectivity/usb/accessory)
- [Microsoft WinUSB 설치 방식](https://learn.microsoft.com/en-us/windows-hardware/drivers/usbcon/automatic-installation-of-winusb)
- [Microsoft IddCx 개요](https://learn.microsoft.com/en-us/windows-hardware/drivers/display/indirect-display-driver-model-overview) · [IddSample](https://learn.microsoft.com/en-us/samples/microsoft/windows-driver-samples/indirect-display-driver-sample/) · [XInput](https://learn.microsoft.com/en-us/windows/win32/xinput/)
- [spacedesk Android USB 연결](https://manual.spacedesk.net/AndroidUSBCableConnection.html) · [spacedesk 지원 포럼: 게임패드 미지원 답변](https://www.spacedesk.net/support-forum/topic/control-problem-with-gamepad-from-viewer-monitor/)

## 7. 실기 전 결정 및 0단계 진단 키트

### 추천: 순정 AOA + 기존 WinUSB 바인딩부터 확인

가장 먼저 막힐 곳은 **일반 USB 모드에서 Windows가 전환 요청을 보낼 수 있는지**다. MTP 파일 전송 성공만으로는 충분하지 않다. WinUSB 자동 설치에는 보통 펌웨어의 `WINUSB` 호환 ID가 필요하다. 전환 전후 장치 ID가 달라지므로 각각 확인한다. 진단기의 `BINDING`은 이 경로가 막혔다는 뜻이지 RP6의 AOA 미지원 판정이 아니다.

[AOA 명세](https://source.android.com/docs/core/interaction/accessories/aoa)상 PC가 호스트이며 요청 51 → 52 → 53 후 액세서리로 재열거된다. Android 앱 단독으로 PC의 초기 요청을 대신하지 못한다. RP6의 실제 USB 역할, ROM 구현, 권한 유지, 양방향 속도는 미확인이다.

0단계 통과 후에만 [Virtual Display Driver](https://github.com/VirtualDrivers/Virtual-Display-Driver)(저장소 MIT)와 [ViGEmBus](https://github.com/nefarius/ViGEmBus)(저장소 BSD-3-Clause, Xbox 360 에뮬레이션)를 각각 실험 후보로 본다. 설치 전 해당 릴리스의 카탈로그 서명·게시자·Windows 11 호환성·재배포 조건을 따로 확인한다. [ViGEmBus는 지원 종료 및 구 업데이트 구성 보안 경고](https://docs.nefarius.at/projects/ViGEm/End-of-Life/)가 있어 제품 기본 의존성으로 채택하지 않는다. 서명된 유지보수 대안이 없으면 자체 드라이버의 개발·서명·업데이트 비용을 별도 판단한다. IddSample은 완제품이 아니다. 모니터 생성/회수 제어, 해당 화면 캡처·압축, USB 다중화, Android 표시·입력, 축 매핑과 수신 타임아웃 중립화는 직접 구현 대상이다. spacedesk는 패드 조건 탈락이다.

### 대안: 동일 AOA, 해당 인터페이스 전용 서명 INF

기존 바인딩만 문제라면 실제 하드웨어 ID 확인 후 제조사 제공 서명 패키지를 먼저 조사한다. 없으면 전용 INF와 카탈로그 서명·배포가 필요할 수 있다. 최초 설치에 관리자 권한과 유지비가 들고, MTP나 복합 장치 전체를 대체해야 한다면 채택하지 않는다. ROM 자체가 AOA를 지원하지 않으면 이 대안도 무효다.

### 구클로 실기 순서

1. `dist/RP6Probe.apk`를 RP6에서 일반 설치하고 열어 상태를 확인한다. 설치 출처 허용은 설치 후 다시 끈다. USB 디버깅은 끄고 RP6 Wi-Fi·BT도 끈다. 구클로에는 `dist/USBProbe.exe`만 쓰기 가능한 폴더에 복사한다. 자체 빌드한 미서명 진단 EXE이며 관리자 권한은 불필요하다.
2. 연결 전 EXE를 실행하고 Enter로 종료한다. 잠금 해제한 RP6를 데이터 케이블로 직결하고 다시 실행한다. 같은 폴더 `probe.log`의 전후 차이와 장치 관리자에서 VID/PID, MI, 서비스, 문제 코드를 확인한다. **RP6임이 확실하지 않거나 여러 기능 중 대상을 모르면 번호를 입력하지 않는다.** 변화가 없으면 케이블·포트·USB 역할부터 확인한다.
3. 확인된 RP6 항목 번호를 입력한다. `BINDING`이면 중단하고 해당 장치의 드라이버 공급자·INF 이름을 기록한다. `OPEN` 실패는 경로·권한·점유를 확인한다. 기존 WinUSB로 열 수 있는 초기 항목에서만 `RP6`를 입력해 전환한다. 51 응답 버전, 52 문자열, 53 결과를 기록한다. 53 직후 오류라도 재열거 여부를 별도로 확인한다.
4. Android에서 액세서리 앱 연결을 허용한다. EXE를 다시 실행하여 `VID_18D1&PID_2D00` 또는 `2D01`의 액세서리 기능(복합 장치면 `MI_00`, ADB 제외)을 선택한다. 새 항목이 없으면 전환 실패, 새 항목이 있지만 열리지 않으면 전환 후 바인딩/접근 문제다. `OUT` 후 `IN` 시간 초과(10초)는 앱 권한·열기·수신 로그와 대조한다.
5. PC가 ASCII `PING:` + 임의 32자리 소문자 16진수를 보내고 Android가 `PONG:` + 같은 값을 반환한다(각 37바이트, 줄바꿈 없음). PC의 `USB ROUNDTRIP PASS`와 앱 수신·송신 상태를 함께 기록한다. 케이블 분리 후 2~5를 다시 수행한다. 로그 공유 전 다른 USB 기기 이름은 지운다.

### 진행 및 중단

최초와 재연결 모두 새 값으로 성공해야 입력 단독 시험에 진입한다. 한 번의 성공은 처리량·지연·XInput·확장 화면의 증거가 아니다. 실패 시 마지막 성공 단계와 오류를 남기고 중단한다. 복구는 케이블 분리, 필요 시 RP6 재시작, 진단 앱 제거 및 EXE·로그 삭제다. 이 도구는 드라이버나 네트워크 설정을 변경하지 않는다.

개발 PC 재빌드(저장소 루트, Windows PowerShell):

```powershell
New-Item dist -ItemType Directory -Force | Out-Null
& "$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /platform:x64 /r:System.Management.dll /out:dist\USBProbe.exe windows\Probe.cs
.\dist\USBProbe.exe --selftest
.\dist\USBProbe.exe --list
.\android\build.ps1
```

## 8. 입력 단독 실험

현재 PC에서 디버깅 활성 상태로 AOA 2.0 전환 후 왕복 11회, Wi-Fi·BT를 끄고 재연결 후 권한 승인 뒤 10회 성공했다. 전환 전 ADB 서버 점유와 전환 후 삼성 복합 드라이버가 각각 장애였다. 이 PC에서는 Microsoft usb.inf와 액세서리 MI_00 전용 winusb.inf 및 인터페이스 GUID 등록으로 해결했다. 다른 PC의 OEM INF 번호는 다를 수 있다. 디버깅 없는 자동 진입은 미검증이다.

`.\windows\build.ps1`은 NuGet의 고정 버전 Nefarius.ViGEm.Client 1.21.256(MIT)을 이용한다. 지원 종료된 ViGEmBus가 이미 설치된 실험 PC용이며 드라이버 설치는 하지 않는다. 기존 0단계 ZIP 대신 새로 빌드한 `dist\RP6Probe.apk`와 `dist\RP6Pad.exe`, 같은 폴더의 클라이언트 DLL을 사용한다.

AOA 앱이 연결된 상태에서 `.\dist\RP6Pad.exe --pad` 실행. 시간 제한은 `--pad 30`처럼 초 단위로 지정한다. 종료는 Ctrl+C. 다른 USB 진단기를 동시에 실행하지 않는다. `dist\probe.log`에서 XInput으로 다시 읽은 누적 버튼 비트(전체 F3FF), LT/RT 최댓값과 중간값 유무, LX·LY·RX·RY 순서의 범위를 확인한다. LT와 RT를 한쪽씩 천천히 눌러 서로 바뀌거나 같이 움직이지 않는지 확인한다. 수치 일치만으로 물리 키 배치나 게임 호환성을 판정하지 않는다. 게임에서 조작하고 누른 채 분리해 중립 복귀도 확인한다.

## 9. 화면 단독 성능 시험

이 PC에 설치된 SudoVDA 0.2.1 제어 인터페이스로 1280×720 60Hz 모니터 한 대를 임시로 만든다. 가상 드라이버만 직접 사용하며 Apollo, Sunshine, 네트워크 전송을 사용하지 않는다. 설치된 DLL과 카탈로그의 로컬 서명 검사는 Valid였지만 게시자는 `sudovda@su.mk`이고 Win32_PnPSignedDriver의 IsSigned 값은 False였다. 다른 PC에 배포할 서명 드라이버로 확정하지 않는다.

- `.\dist\RP6Pad.exe --screen avc` : 새 확장 모니터만 Windows Graphics Capture로 캡처해 커서 포함 H.264로 전송한다. PATH의 FFmpeg에 gfxcapture와 Intel QSV가 필요하다. 현재 PC의 FFmpeg 8.1.2와 NVIDIA 드라이버는 NVENC API 버전이 맞지 않는다. AMD UMPC용 인코더는 별도 검증 대상이다.
- `--screen avc`는 가상 XInput 패드도 함께 만든다(3단계 통합). 영상 응답과 프레임 사이의 POLL 응답이 모두 패드 상태를 싣고 오므로 별도 패드 프로그램은 필요 없다. 로그의 `pad N/s`는 초당 XInput 갱신 횟수, `seen`은 XInput에서 되읽은 누적 버튼 비트다. 종료·오류 시 패드를 중립으로 돌린 뒤 제거한다.
- `.\dist\RP6Pad.exe --screen auto` : 상시 실행용. RP6가 없으면 기다리고, 일반 모드(18D1:4EE2, ADB 인터페이스)로 꽂히면 이 PC의 adb 프로세스를 종료한 뒤 액세서리 모드를 요청하고 화면·패드를 시작한다. 세션이 끝나면 패드 중립·가상 모니터 제거 후 다시 기다린다. 종료는 `--screen stop`. 꽂을 때마다 이 PC의 다른 ADB 작업이 끊기는 것은 사용자가 수용한 제약이다. USB 디버깅이 꺼져 있으면 진입하지 못한다.
- **결정(2026-12-17): RP6의 USB 디버깅을 상시 켜 두고 사용한다.** 2절의 "매번 USB 디버깅을 전제로 하지 않음"은 사용자가 철회했다(게임 전용 기기). 디버깅을 끄면 RP6는 MTP 단일 장치(18D1:4EE1, WUDFWpdMtp)로만 열거되어 액세서리 전환 요청을 보낼 WinUSB 인터페이스가 없다. 그 장치를 WinUSB로 바꾸는 대안은 시험하지 않았다.
- `.\windows\Autostart.ps1` : 로그인 시 `--screen auto`를 창 없이(conhost --headless) 실행하는 시작프로그램 바로가기를 만든다. 해제는 `-Remove`. 개발 PC에는 등록하지 않았고 재부팅 후 동작은 미검증이다.
- 리전고2 이전: `.\windows\Package.ps1`이 `dist\RP6ScreenPad.zip`을 만든다. 절차는 `docs/LegionGo2-Setup.md`, 점검·드라이버 연결은 `Setup.ps1`(`-Bind`). 인코더는 QSV→AMF→NVENC 순으로 실제 인코딩을 시험해 고른다(`RP6Pad.exe --encoder`). AMF·NVENC 인자는 실기 미검증.
- 주 용도는 보조 모니터이며 1080p는 선결 과제가 아니다(사용자 확인).
- 미니맵 돋보기: `windows/Minimap.cs` → `dist\RP6Minimap.exe`. 송신기와 별개인 프로그램으로, Windows Magnification API 컨트롤을 보조 화면 전체 크기의 창에 넣어 주 모니터의 선택 영역을 확대 표시한다. 확장 화면은 그대로 유지된다. 개발 PC에서 작업 표시줄 영역(400×60)을 지정해 RP6 실기 화면에 확대되어 나오는 것과 선택 화면이 뜨는 것을 확인했다. 선택 상자 조작, 버튼, 실제 게임은 미검증. 사용법은 `docs/LegionGo2-Setup.md` 6절.
- 영상 데이터는 64바이트의 배수로 끝나는 USB 쓰기를 피한다. AOA 수신 측이 짧은 패킷 없이는 읽기를 끝내지 못해 1,024바이트 프레임에서 응답이 멈췄던 문제의 수정이다.
- 가상 모니터는 항상 확장으로 추가된다. Windows에서 복제로 바꾸거나 주 모니터를 옮기면 송신기는 배치 변경으로 보고 종료한다(주 모니터 보호). 배치·배율 조정은 Windows 디스플레이 설정에서 한다.
- 브라우저 게임패드 테스터: 이 PC의 Chrome 158은 맨 앞 창도 가려진 창(visibilityState=hidden)으로 판정하는 경우가 있고, 그때는 패드가 0개로 보인다. `--disable-features=CalculateNativeWinOcclusion`으로 띄운 창에서는 RP6 패드와 버튼 입력이 잡혔다. Steam 종료는 영향이 없었다. 가상 모니터 유무와의 관계는 시험 결과가 일관되지 않아 원인 미확정이다. XInput을 직접 읽는 게임과는 무관하다. 통합 모드 로그는 버튼만 누적 기록하므로 스틱·LT/RT는 `--pad` 단독 시험으로 확인한다.
- `.\dist\RP6Pad.exe --screen` : GDI + JPEG 비교용이다. `--screen encoder 15`는 USB 없이 15초간 캡처·인코딩만 측정한다. 화면 종료는 송신 창에서 Ctrl+C. `--pad`와 동시에 실행하지 않는다.
- `.\windows\ScreenCheck.ps1 -Mode jpeg` 또는 `-Mode avc` : 동일한 움직이는 패턴으로 15초간 비교한다. `dist\screen.log`의 fps는 PC가 프레임 응답을 받은 빈도다. JPEG는 이미지 할당, AVC는 입력 수락 시점이므로 패널 표시 지연과 다르다. 실제 디코더 표시 콜백은 `adb logcat -s RP6AVC`로 별도 확인한다. 정지 화면에서는 새 프레임 수가 줄어들 수 있다.
