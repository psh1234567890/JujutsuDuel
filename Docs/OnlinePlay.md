# C++ 서버 온라인 대전 — 1~8단계 진행 중

기존 JujutsuDuel 프로젝트 안의 별도 `Assets/Scenes/OnlineDuel.unity`를 사용한다. 로컬 선택/AI 대전 씬과 모델·FBX·모션 원본은 유지한다.

현재 범위는 서버 한 개와 클라이언트 두 개의 접속, 서로 다른 ID와 캐릭터, 서버 권한 지상·공중 이동·조준·지연 처리, 기본 펀치·체력·승패·재시작, 무하한과 영역전연의 기본 서버 판정, 스쿠나의 근접 술식 팔이다. 첫 접속은 P1 고죠, 두 번째 접속은 P2 스쿠나다. 고죠의 아오는 서버 권한의 구체 생성, 발사, 충돌 피해와 지속 인력장으로 연결되어 있다(지형 충돌·입체 조준·사거리 조절 등 로컬 기능 일부는 별도 이식 필요). 고죠의 아카·무라사키, 스쿠나의 해, 간이영역·영역전개·마허라는 아직 온라인에 연결하지 않는다.

## 준비와 실행

프로젝트 루트에서 PowerShell로 실행한다. Windows x64, 설치된 최신 Visual Studio C++ 도구와 Windows SDK를 사용한다. 이번 환경에서는 Visual Studio 2026을 사용해 라이브러리와 서버의 MSVC 버전을 맞췄다. 설치된 2022도 도구 선택의 대안이며 스크립트가 새 버전을 설치하지는 않는다.

```powershell
# 최초에는 의존성을 다운로드/컴파일하므로 시간이 걸린다.
./Tools/BuildOnlineServer.ps1
```

의존성과 빌드 출력은 `Server/.deps`, `Server/vcpkg_installed`, `Server/build`에 둔다. 전역 도구/SDK 설치, vcpkg 전역 통합, 로그인 변경은 하지 않는다. 한글 경로가 vcpkg 하위 프로세스 환경에서 깨지는 문제 때문에 빌드 동안만 같은 Server 폴더에 `Q:` 별칭을 붙이고 finally에서 해제한다. 기존 Q:가 있으면 변경하지 않고 중단한다. 강제 종료로 별칭이 남은 경우 `subst`로 대상이 이 프로젝트의 Server인지 확인한 뒤 `subst Q: /D`로 별칭만 해제할 수 있다. 원본 폴더를 삭제하는 작업이 아니다.

네이티브 코드를 바꿔 DLL을 교체할 때 이미 온라인 플레이어나 Editor가 해당 DLL을 로드했다면, 해당 프로그램을 종료한 뒤 빌드해야 한다. 스크립트는 다른 프로그램을 임의 종료하지 않으며 같은 해시의 DLL은 다시 덮어쓰지 않는다.

Unity의 `Tools > JujutsuDuel > Online > Build Windows client`로 클라이언트를 만든다. 저장되지 않은 씬은 자동으로 덮어쓰지 않는다. 빌드에는 기존 세 로컬 씬과 온라인 씬이 포함되고 기존 Editor Build Settings의 씬 목록은 바꾸지 않는다. 빌드 위치는 `Logs/OnlinePhase12/build.json`에 기록된다.

CLI의 `script eval`로 임시 검사 코드를 실행한 뒤 Input System 빌드에서 `Illegal byte sequence`가 발생하면, 기존 `Tools > JujutsuDuel > Validation > Reload scripting domain for clean build`로 임시 어셈블리를 비운 뒤 빌드 메뉴를 실행한다. Unity나 패키지 재설치로 해결할 문제가 아니다.

서버 터미널에서:

```powershell
./Tools/StartOnlineServer.ps1
```

다른 PowerShell 창에서:

```powershell
./Tools/StartOnlineClient.ps1 -Count 2
```

게임을 보통 실행해도 로컬 캐릭터 선택 화면의 **온라인 대전** 버튼으로 들어갈 수 있다. 온라인 화면에서 주소/포트를 입력하고 접속한다. WASD는 카메라 기준 지상 이동, 마우스는 지상 조준, 휠은 기존 3인칭 줌이다. 접속 종료 후 같은 창에서 재접속할 수 있다. 첫 접속자에게 고죠, 다음 접속자에게 스쿠나를 배정하므로 이 단계에는 별도 온라인 캐릭터 선택/준비 화면이 없다.

온라인 화면에서 **Space**는 고죠에게 상승, 스쿠나에게 공중 딛기이고 **Alt**를 누르면 하강한다. 고죠는 Space를 놓으면 체공하고, 스쿠나는 공중 딛기 뒤 낙하한다. 최대 높이는 5m다. **왼쪽 클릭**은 기본 펀치, 경기 종료 뒤 **R**은 재시작 준비다. 두 플레이어 모두 준비하면 체력과 위치가 초기화된 새 경기가 시작된다. 서버는 펀치 시작 뒤 7틱에 전방 2.1m, 약 120도 범위를 검사해 20 피해를 주고, 체력이 0이 되면 승패를 확정한다. 공중에서는 높이 차이도 사거리 판정에 포함한다. 펀치 간격은 최소 27틱이다. 클라이언트는 입력만 보내고 서버가 보낸 공격 번호·체력·결과로 모션과 화면을 갱신한다. 서로 다른 PC 사이의 지연 보정 공격 판정은 아직 없다.

**C**는 고죠의 무하한 또는 스쿠나의 영역전연을 켜고 끈다. 서버가 주력을 관리한다. 무하한은 활성화 비용 10과 재사용 대기 5초가 있고 지속시간 제한은 없다. 영역전연은 시작에 주력 2를 쓰고 0.2초마다 2를 써서 주력이 부족하면 끝난다. 기본 펀치는 무하한에 막히며, 영역전연을 켠 스쿠나가 1.8m 안에서 때리면 무하한을 우회한다. 현재 온라인에서는 활성 상태와 주력이 화면 정보 패널에 표시된다. 기존 로컬 전용 방어 이펙트는 온라인에 연결하지 않았다.

스쿠나의 **E**는 근접 술식 **팔**이다. 서버가 주력 25를 한 번 쓰고 11틱 뒤 전방의 상대 몸과 닿는지 계산해 명중 시 55 피해를 준다. 재사용 대기는 60틱이며 준비·후딜레이 중 펀치와 영역전연 시작을 제한한다. 무하한은 팔을 막고, 영역전연 중에는 팔을 사용할 수 없다. 온라인 판정은 캐릭터의 0.45m 반지름·2m 높이 캡슐과 근접 타격 구를 사용한다. 현재 온라인 맵에는 사이를 가리는 동적 장애물이 없으므로 로컬 `Physics` 판정의 모든 지형 상황을 재현하지는 않는다. 양쪽 클라이언트는 서버의 시전·명중 번호로 붉은 참격선을 표시한다. 로컬 전용 시전 모션은 아직 온라인에 연결하지 않았다.

고죠의 **Q**는 로컬과 같은 두 단계 아오다. 첫 입력에서 주력 25를 소모하고 푸른 구체를 손에 생성하며, 두 번째 입력에서 추가 비용 없이 발사한다. 온라인 서버는 구체를 초속 15m로 기본 사거리 12m까지 이동시키고, 스쿠나와 충돌하면 피해 40을 한 번 적용한다. 충돌 또는 사거리 종료 지점에는 3초간 지속하는 인력장이 생겨 반경 3m 안의 상대를 최대 초속 3m로 끌어당긴다. 스쿠나의 영역전연은 아오를 무조건 막지 않는다. 두 화면은 서버가 보내는 구체 위치와 상태를 바탕으로 구체와 인력장을 표시한다. 단, 로컬의 카메라 기반 입체 조준, 지형 충돌·시야 차폐, X 이동 연계, 아오·아카 융합은 아직 온라인에 이식되지 않았다.

**Shift+휠 사거리 조절(v8)**: 고죠가 아오 구체를 손에 들고 있을 때만 사거리를 2m씩 바꿀 수 있다. 기본 12m, 최소 4m, 최대 20m이다. 선택한 거리는 구체 발사에 적용되고, 다음 아오 생성에도 유지된다. Shift+휠 중에는 온라인 카메라 줌을 억제한다. 스쿠나는 사거리를 변경할 수 없다. 이 기능은 서버의 검증된 입력값으로 처리한다.


**F6**은 상대 움직임 보간, **F7**은 내 이동 예측과 서버 재조정을 켜거나 끈다. **F8**은 추가 수신 지연을 0 → 100 → 200 → 0ms 순서로 바꾼다. 각 게임 창에서 따로 설정한다. 현재 설정과 마지막 위치 보정량은 화면 왼쪽 아래에 표시된다. 인공 지연은 이 클라이언트가 받은 **상태 메시지**의 처리만 늦춘다. 입력 전송과 RTT용 Ping/Pong은 늦추지 않으므로, 표시된 RTT는 인공 지연이나 화면 반응 시간을 포함하지 않는다. 커맨드라인에서는 `--online-latency=200`, `--online-no-interpolation`, `--online-no-prediction`으로 시작 상태를 지정할 수 있다.

두 창은 각자 포커스를 가진 동안에만 실제 키보드 입력을 보낸다. 포커스를 잃으면 이동 입력을 0으로 보낸다. 배경에서도 네트워크와 화면 갱신을 유지하며, 로컬 모드로 돌아갈 때 기존 배경 실행 설정을 복구한다. 서버를 멈추려면 해당 서버 터미널에서 Ctrl+C를 누른다.

## 같은 공유기의 두 PC

서버 PC의 사설 IPv4를 확인해 명시적으로 바인딩한다. 예:

```powershell
./Tools/StartOnlineServer.ps1 -BindAddress 192.168.0.10 -Port 27888
```

각 PC의 클라이언트에서 같은 주소/포트로 접속한다. 클라이언트 배포는 생성된 exe, Data, DLL 등 **빌드 폴더 전체**를 복사한다. 서버를 실행하지 않는 PC에는 C++ 빌드 도구나 서버 의존성 설치가 필요 없다.

서버와 두 PC 클라이언트는 같은 온라인 프로토콜 버전으로 빌드해야 한다. 사거리 변경 기능을 포함한 현재 프로토콜 버전은 8이므로 이전에 노트북으로 옮긴 v5, v6 또는 v7 클라이언트 빌드는 새 서버와 연결되지 않는다.

기본 바인딩은 127.0.0.1이다. 프로그램은 loopback/사설 IPv4만 허용하며 방화벽·공용 네트워크 허용·공유기 포트 설정을 자동 변경하지 않는다. LAN에서 차단되면 해당 서버 프로그램의 지정 UDP 포트와 사설 네트워크 규칙을 사람이 검토해야 한다. 공개 인터넷, 계정 인증, 매치메이킹, 클라우드 운영을 위한 서버가 아니다. 같은 PC 성공이 두 PC 성공을 의미하지 않는다.

## 구조와 공통 이동 규칙

- C++ 서버와 Unity 네이티브 DLL은 같은 vcpkg 기준 커밋의 GameNetworkingSockets를 링크한다. Steam 계정과 Steam 서비스는 사용하지 않는다.
- `Server/vcpkg-overlays/gamenetworkingsockets`는 고정한 공식 포트에 `Protobuf_USE_STATIC_LIBS` 설정만 보완한다. 기본 OFF 값이 정적 protobuf에도 DLL import를 생성하는 실제 링크 오류를 해결한다. CMake에는 이미 준비한 설치 경로를 지정하고 의존성 자동 재설치는 끈다.
- `Server/src/transport.*`의 작은 C ABI만 C#에서 호출한다. Steam 내부 구조체를 C#에 복제하지 않아 바인딩의 구조체 크기·버전 불일치 위험을 줄였다.
- `Shared/online-rules.json`이 지상·공중 이동 속도, 공중 딛기·중력, 캐릭터 반경, 맵 크기, 회전 속도, 서버/상태 전송 주기의 원본이다. `Tools/SyncOnlineRules.ps1`이 양 언어 상수를 생성한다. 이동 식은 `Server/src/protocol.h`와 `OnlineProtocol.cs`에 대응하며 실제 입력/서버 결과를 대조한다.
- 지상 위치는 XZ 평면이며 Y=0이다. 이동 속도 5.5m/s, 대각선 정규화, 몸 반경 0.45m, 벽의 안쪽 경계 ±60m이므로 몸 중심 한계는 ±59.55m다. 플레이어끼리의 밀어내기·복잡한 지형·계단·동적 충돌은 없다.
- 서버가 60Hz에 플레이어별 최대 입력 한 개를 적용하고 20Hz로 상태를 전송한다. 화면 FPS와 구분한다. 클라이언트는 화면 FPS와 별도로 60Hz 입력을 수집하되 프레임당 따라잡기는 최대 네 개로 제한한다.
- 클라이언트는 입력 번호, 정규화 대상 X/Z 방향, 조준 yaw만 보낸다. 위치·deltaTime·임의의 클라이언트 시간으로 서버를 진행시키지 않는다.
- 미확인 입력을 최대 여덟 개씩 재전송한다. 서버는 연속된 새 번호만 받아 중복을 제거하고 틱당 하나만 적용한다. 클라이언트는 상태의 마지막 처리 입력 번호로 전송 대기열을 정리한다. 이것은 **입력 전달 확인**이며 화면 예측/재조정이 아니다.
- 상태에는 서버 틱, 각 플레이어의 ID·마지막 처리 입력·위치·회전·속도가 포함된다. 오래된 상태는 버린다. 서버 상태가 캐릭터 Transform을 최종 결정한다.
- 입력 큐 32개, 메시지 1024바이트, 입력 묶음 8개, 연결당 초당 메시지 180개 제한을 둔다. 유한값·입력 범위·길이·버전을 검사하고 슬롯 두 개를 초과하면 거절한다. 핸드셰이크 3초/응답 5초 제한을 둔다.
- 화면의 상대 캐릭터는 도착한 상태를 약 100ms 보관해 두 상태 사이를 보간한다. 새 상태가 없으면 마지막 상태에서 멈추며 위치를 외삽하지 않는다. F6을 끄면 최신 서버 상태를 그대로 그려 20Hz 갱신과 비교할 수 있다.
- 화면의 내 캐릭터는 새 입력을 즉시 공통 지상 이동 규칙으로 계산한다. 서버 상태에 포함된 마지막 처리 입력 번호까지 지우고, 남은 입력을 서버 위치에서 다시 적용해 재조정한다. F7을 끄면 최신 서버 위치만 그린다. 서버 상태·충돌 경계·승패 판단의 권한은 계속 서버에 있다.
- 추가 수신 지연으로 확인 응답이 늦어져도 뒤 입력이 막히지 않게, 미확인 입력을 8개씩 순환 재전송한다. 서버는 연속 번호만 받아 중복을 제거한다. 대기 입력 120개 제한과 접속 종료 시 정리도 유지한다.
- 접속 종료 시 서버 슬롯·대기 입력을 비운다. 남은 클라이언트는 다음 상태에서 사라진 플레이어를 숨긴다. 응답이 끊기면 클라이언트도 연결을 정리한다.

## 검증 자료

`Logs/OnlinePhase12`의 빌드 기록, `Logs/OnlinePhase3`의 지연 처리 검사 기록, `Logs/OnlinePhase4`의 기본 전투 검사 기록, `Logs/OnlinePhase5Air`의 공중 이동 검사 기록, `Logs/OnlinePhase5Defense`의 방어 판정 검사 기록, `Logs/OnlinePhase5Cleave`의 팔 검사 기록, `Logs/OnlinePhase6Ao`의 아오 검사 기록, 각 플레이어 검사 JSON, 필요한 경우 서버/클라이언트 CSV를 사용한다. `--online-probe`, `--online-trace`, `--online-capture`, `--online-verify-latency`, `--online-verify-air`, `--online-combat-probe`, `--online-defense-probe`, `--online-cleave-probe`, `--online-ao-probe`는 개발 빌드의 명시적 검사 옵션이며 일반 실행에는 입력 주입·자동 종료·좌표 파일 기록을 하지 않는다.

`Tools/CheckOnlineTraces.ps1`은 **같은 서버 틱과 플레이어 ID**가 존재하는 행만 비교한다. 이 값은 전달된 서버 상태의 일치 여부다. RTT는 왕복 메시지 시간이며 화면 반응 시간이나 실측 두 PC 성능을 뜻하지 않는다. 실제 수행 결과는 별도 검증 기록에서 확인한다.

`Tools/VerifyOnlineMovement.ps1 -ServerAddress <서버 PC의 사설 IPv4>`는 지정한 주소에 서버를 바인딩해 **이 PC에서 클라이언트 두 개**를 실행한다. `-VerifyAir`는 공중 이동까지 검사하고 `-Hidden`은 검사 창을 숨긴다. 주소 설정과 이 PC의 인터페이스 접속 확인용이며 실제 두 PC 검사는 별도다. 개발 빌드의 `--online-combat-synthetic-keys` 옵션은 `--online-combat-probe=<결과 JSON 경로>`와 함께 사용할 때 포커스된 창의 Unity Input System에 왼쪽 클릭·R 상태 이벤트를 넣는다. `--online-combat-manual-keys`는 같은 검사에서 자동 펀치·재시작을 끄고 사람이 두 창에서 입력할 때까지 기다린다. 일반 실행에는 적용되지 않는다.

[1~2단계 검증](Validation/2026-11-07/OnlinePhase12/README.md) · [3단계 지연 처리 검증](Validation/2026-11-07/OnlinePhase3/README.md) · [4단계 최소 전투 검증](Validation/2026-11-07/OnlinePhase4/README.md) · [5단계 공중 이동](Validation/2026-11-07/OnlinePhase5Air/README.md) · [5단계 방어](Validation/2026-11-07/OnlinePhase5Defense/README.md) · [5단계 팔](Validation/2026-11-07/OnlinePhase5Cleave/README.md) · [6단계 아오](Validation/2026-11-07/OnlinePhase6Ao/README.md) · [입력·사설 주소 후속 검사](Validation/2026-11-07/OnlineInputFollowup/README.md) · [실제 두 PC LAN 검증](Validation/2026-11-07/OnlineLan/README.md)


## Online Gojo Ao — protocol v7

The local baseline and remaining differences are recorded in
[Online Ao parity contract](OnlineAoParityContract.md).
Gojo Q creates a held orb for 25 energy; a second Q launches it for no
additional energy. The server owns the blue orb's position (15 m/s,
default 12 m), 40 contact damage, and the 3-second persistent 3 m
pull field (3 m/s). Domain Amplification is not universal Ao immunity.
Both clients render the sphere and field ring from authoritative state.

This port is a **verified staged parity subset**, NOT a complete recreation
of local physics: scene collision and line-of-sight, 3D camera aim,
wall occlusion, X-to-orb movement, and fusion with Aka are
not yet implemented online. Do not mix protocol v7 or earlier clients with v8.

See [v7 Ao implementation and actual test evidence](Validation/2026-11-08/OnlinePhase7Ao/README.md).

## Online Gojo Ao range selection -- protocol v8

Local `HeldSpell.TryAdjustRange` behavior has been implemented online. Shift+wheel while holding an Ao orb adjusts selected travel range by 2m per notch, clamped to 4..20m (default 12m), and the selected value persists across Ao shots until actor reset. Only P1 Gojo can issue range steps. A signed int8 `rangeSteps` byte is appended to every version-8 input command after `flags`; Gojo only accepts -3..+3 steps per input, while Sukuna must send 0. Server authoritative snapshots reuse `aoRemaining` during held phase to display the selected range to the Gojo HUD. The client suppresses camera zoom only during valid online Ao range selection; local camera behavior remains unchanged.

This is not local camera-aim or world-occlusion parity. Version 7 clients cannot connect to version 8 servers, even though the Ao snapshot record remains unchanged. See [online v8 range validation](Validation/2026-11-08/OnlinePhase8AoRange/README.md).
