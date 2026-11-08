# NGO Friends LAN: one-click updater

2026-11-08. 기존 C++ LAN v8의 Tools/StartLaptop.cmd와
Tools/UpdateAndPlayLaptop.ps1은 수정하지 않았다.
이 런처는 Unity Netcode for GameObjects(NGO) 시험판 전용이다.

## 최초 설치

비공개 NGO Release:
https://github.com/psh1234567890/JujutsuDuel/releases/tag/ngo-vfx-23ac677

JujutsuDuel_NGO_OneClick_Launcher.zip을 받아 압축을 풀면
StartNgoHost.cmd, StartNgoLaptop.cmd, UpdateAndPlayNgo.ps1,
NGO_OneClick_README.txt가 있다.

- 데스크톱: StartNgoHost.cmd 실행
- 노트북: StartNgoLaptop.cmd 실행
- 최초 노트북 실행: 현재 데스크톱의 사설 IPv4 입력
- 기본 포트: UDP 27890
- IP 변경 예: StartNgoLaptop.cmd -ServerAddress 172.30.1.81 -Port 27890
- 다른 포트: StartNgoHost.cmd -Port 27890

위 IP는 2026-11-08의 예시이며 변경될 수 있다.
모든 PC는 같은 NGO 시험 빌드를 실행해야 한다.

온라인 업데이트에는 GitHub CLI (gh)와 gh auth login이 필요하다.
저장소가 비공개이므로 계정에도 해당 저장소 읽기 권한이 있어야 한다.
친구에게 토큰이나 개인 인증정보를 보내지 않는다.
C++ v8의 자동 업데이트 채널과 NGO 시험판은 별도다.

## 설치 및 무결성

기본 설치 위치: %LOCALAPPDATA%\JujutsuDuel\NgoFriends

- Versions/<tag>: SHA-256 검증 완료된 게임 파일과 설치 영수증
- CurrentVersion.txt: 마지막으로 확인된 NGO 릴리스
- ServerAddress.txt, ServerPort.txt: 접속에 사용한 주소/포트
- Logs/: 클라이언트 및 호스트 실행 로그

1. GitHub의 최근 NGO (poc/vfx/beta/rc) 릴리스만 확인한다.
   정식 C++ LAN v8 태그(lan-v...)는 무시한다.
2. Release의 manifest.json과 SHA256.txt를 검사한다.
3. 새 ZIP이 필요하면 다운로드하고 SHA-256을 확인한다.
4. ZIP 항목의 경로 순회·심볼릭 링크·크기 제한을 확인한다.
5. GUID 임시 디렉터리에 해제하고 실행 파일 SHA-256까지 확인한다.
6. 검증된 버전별 폴더에 설치하여 다음 실행에는 캐시를 재사용한다.
7. 인터넷에서 릴리스 목록을 받지 못하면 이미 검증된 설치본으로
   대체한다. 최신 파일의 해시가 틀리면 설치를 중단한다.

-Offline: 설치된 버전만 검증하여 실행한다.
-NoLaunch: 업데이트/설치만 수행하고 실행하지 않는다.
게임이 이미 업데이트 설치 폴더에서 실행 중이면 중복 실행하지 않는다.
포트가 이미 사용 중이면 기존 호스트를 강제로 종료하지 않는다.
별도 코드 서명·온라인 계정 검증·NAT traversal은 제공하지 않는다.
외부 인터넷으로 UDP 포트를 공개하지 않는 LAN 시험용이다.

## 다음 릴리스 게시

각 NGO Release에 반드시 세 자산이 필요하다.

- JujutsuDuel_NGO_<Flavor>_<sha7>_Windows.zip
- manifest.json: 채널, 태그, Git commit, ZIP/EXE SHA-256
- SHA256.txt: ZIP SHA-256

추가로 친구 최초 설치용 JujutsuDuel_NGO_OneClick_Launcher.zip을 포함한다.
Tools/PublishNgoFriends.ps1이 이 규격을 생성한다.
기본은 로컬 패키징만 수행하며 -Upload 시에만 GitHub에 게시한다.
게시 시 기본적으로 8인 접속 회귀 테스트를 수행하고,
게임 코드·프리팹에 미커밋 변경이 있으면 거부한다.
Unity 빌드 자체의 생성과 신규 술식 실기기 테스트는 별도로 해야 한다.

예: powershell.exe -NoProfile -ExecutionPolicy Bypass -File
Tools/PublishNgoFriends.ps1 -BuildRoot Build/NgoPrototypeVfx -Flavor vfx -Port 27890 -Upload

## 실제 검증 (2026-11-08)

- Windows PowerShell 5.1 구문 오류 0개.
- 최신 NGO 릴리스 자동 탐색 / 실제 GitHub ZIP 다운로드 / 설치 성공.
- 동일 버전 재실행 캐시 적중 및 오프라인 설치본 검증 성공.
- EXE 변조 시 SHA-256 검증 실패를 확인하고 테스트 파일 복구.
- 임시 UDP 28190 포트에서 호스트 구동 후 해당 테스트 프로세스만 종료.
- 클라이언트 모드의 접속 IP 및 포트 저장 확인.
- 양쪽 CMD 진입점에서 오프라인 설치 확인 성공.
- 배포 런처 ZIP을 GitHub에서 다시 받아 해시 일치 및 압축 해제 확인.
- 구형 v8 스크립트와 실제 가동 중인 기존 NGO 서버는 미수정.

미검증: 다른 PC에 새 원클릭 런처 최초 설치, 새 빌드 릴리스
발행 후 자동 업그레이드, 실제 다인용 전투/VFX 성능.