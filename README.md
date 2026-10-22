# JujutsuDuel — 이동·펀치·체력·주력 시제품

Unity **6000.5.5f1**, **3D URP** 프로젝트.

## 다른 PC에서 이어서 개발하기

1. GitHub Desktop에서 이 비공개 리포지토리를 Clone한다. 저장 위치는 OneDrive 밖의 로컬 폴더로 정한다.
2. Unity Hub에 복제한 `JujutsuDuel` 폴더를 추가하고 Unity **6000.5.5f1**로 연다. 첫 실행에는 패키지 다운로드와 리소스 재가져오기가 필요하다.
3. `Assets/Scenes/Prototype.unity`를 열어 Play한다. Codex의 Unity CLI/Pipeline 연결은 해당 PC에서 별도로 확인한다.
4. PC를 바꾸기 전에 씬과 파일을 저장하고 Commit → Push한다. 다른 PC에서는 Unity를 열기 전에 Fetch → Pull한다.

`Assets`와 `.meta`, `Packages`, `ProjectSettings`, `Tools`가 소스에 포함된다. `Library`, `Temp`, IDE 생성 파일, 로컬 로그와 백업은 제외한다. 검증 결과의 보관본은 `Docs/Validation/`에 있다.

## 실행과 조작

`Assets/Scenes/Prototype.unity`를 열고 Unity의 Play 버튼을 누른다.

- **WASD**: 카메라 기준 XZ 평면 이동
- **마우스**: 바닥 위 조준점을 향해 바라보기
- **마우스 왼쪽 클릭**: 기본 펀치. 더미 가까이에서 마우스로 더미 쪽을 바라보고 클릭한다.
- **왼쪽 또는 오른쪽 Shift + 왼쪽 클릭**: 주력을 사용하는 강화 펀치.
- 더미 체력 **100**, 펀치 피해 **20**: 5회 명중하면 격파. 모두 테스트용 임시값이다.
- 주력 **100**, 강화 비용 **20**, 강화 피해 **35**. 강화만 쓰면 3회 명중으로 더미를 격파한다. 이 수치와 키도 임시안이다.
- 청록색 캡슐: 플레이어 / 빨간색 캡슐: 고정 더미
- 흰색 표시: 정면 방향 / 연두색 표시: 조준점
- 카메라는 높은 후방 추적 시점의 임시안이다.

핵심 코드는 `Assets/Scripts/Prototype/`의 입력 처리, 캐릭터 이동, 카메라 추적, 펀치 판정, 더미 피격 반응, 체력, 주력과 각각의 HUD로 나뉜다. 캐릭터 모델은 `Player/Visual`을 교체해 적용할 수 있다. 원본 `SampleScene`은 보존했다.

## 기본 펀치

입력과 판정은 분리했다. `PlayerInputReader`가 클릭을 받아 `PunchAttack.TryPunch()`를 요청하고, 펀치 컴포넌트가 준비·명중·복귀를 처리한다. 클릭을 누르고 있어도 자동으로 반복하지 않으며, 준비·복귀 중 추가 클릭은 예약하지 않는다. 이동과 조준은 계속 가능하다.

- 테스트용 준비 시간 **0.12초**, 복귀 시간 **0.30초**. 확정 밸런스나 원작 수치가 아니다.
- 플레이어 앞 **0.95m**, 높이 **1.1m**의 중심에서 반지름 **0.55m**로 가까운 더미를 검사한다. 정면 방향과 중간 장애물도 확인한다.
- 한 번의 공격으로 같은 더미는 한 번만 맞는다. 실제 게임 화면에는 판정 구체를 표시하지 않는다. Unity에서 Player 선택 시 Scene 뷰의 Gizmo로만 범위를 볼 수 있다.
- 더미는 흰색으로 잠깐 번쩍이고 시각 메시만 뒤로 흔들렸다가 돌아온다. 충돌체와 공유 머티리얼은 유지한다.
- 기본 펀치에는 주력 비용이 없다. 피해가 적용된 경우에만 피격 횟수와 반응을 처리한다.
- 키 배치와 모든 수치는 조정 가능한 시제품 설정이다.

## 주력과 강화 펀치

- 기본 펀치는 주력을 소모하지 않는다. 주력이 0이어도 사용할 수 있다.
- 강화 공격이 실제로 시작될 때 비용을 한 번 차감한다. 빗나가거나 벽에 막혀도 소모하며, 준비·복귀 중 거부된 추가 클릭에는 비용이 없다. 이번 시제품의 임시 규칙이다.
- 공격 시작 시 강화 여부와 피해량을 정한다. 이후 Shift를 누르거나 떼도 이미 시작한 공격의 종류는 바뀌지 않는다.
- 강화 중 주먹을 황금색으로 표시했다가 복귀 시 원래 색으로 돌린다. 화면 하단 주력바에 잔량을 표시한다.
- 주력이 부족하면 강화 요청을 거부하고 `NEED ENERGY`를 표시한다. 자동으로 일반 펀치로 바꾸지 않는다.
- 주력 회복·환불 규칙은 아직 설계하지 않았다. 자동 회복은 없고, Play를 다시 시작하면 체력과 주력이 모두 초기화된다.
- Play 시작 전 `CursedEnergy.maximumEnergy`, `PunchAttack.empoweredCost`, `PunchAttack.empoweredDamage`를 Inspector에서 조정할 수 있다.

## 체력과 격파

- Play를 시작하기 전에 `TargetDummy`의 `Health.maximumHealth`에서 최대 체력, `Player`의 `PunchAttack.damage`에서 피해량을 조정한다.
- 상단 uGUI HUD에 현재/최대 체력과 남은 비율을 표시한다. 체력 변경 이벤트로 갱신하며, 조준과 클릭을 가로채지 않는다.
- 체력 0에서는 `DEFEATED`를 표시하고 더미를 회색으로 바꾼다. 추가 공격으로 체력·피격 횟수·피격 반응이 변하지 않는다.
- 더미는 고정된 훈련 대상이며 충돌체는 유지한다. 자동 리스폰이나 라운드 규칙은 구현하지 않았다. Play를 멈추고 다시 시작하면 체력과 표시가 초기화된다.
- UI는 임시 구성이다. TextMeshPro 필수 리소스와 Liberation Sans 폰트의 출처·라이선스는 `Docs/ResourceSources.md`에 기록했다.

## 확인 결과

2026-10-23 주력 추가 후 합성 Input System 장치를 이용한 Play 모드 통합 검사 **65개 통과**:

- `Tools/VerifyCursedEnergy.cs` **24개**: 기본 무료·공격 시작 시 차감·Shift 변경 시 공격 유지·양쪽 Shift·다중 충돌체·연타·빗나감·벽 차단·정확한 잔량 소모·주력 부족·주력 0의 기본 펀치·UI·프레임 진행. 결과는 `Logs/Energy-playtest.json`에 생성한다.
- `Tools/VerifyPunch.cs` **26개**: 기존 체력·펀치 검사와 반복 기본 공격 뒤에도 주력 100 유지를 확인했다.
- `Tools/VerifyPrototype.cs` **15개**: 기존 이동·조준·카메라 검사와 Play 재시작 시 체력·주력 초기화를 확인했다.
- 최신 보관 결과: `Docs/Validation/2026-10-23/Energy/`의 JSON 3개와 강화·주력 부족 화면 PNG 2개.

주력/HUD 씬 연결 도구는 `Tools/AddCursedEnergy.cs`이며 기존 더미 HUD를 보존하면서 별도 주력 패널을 추가한다. 이미 설정되어 있으면 덮어쓰지 않고 중단한다. 주력 추가 직전의 미저장 UI 자동 갱신은 저장해 보존했고, 노트북의 `Backups/energy-20261023-001443/Prototype-before-energy.unity`에도 사본을 남겼다.

아래는 주력 추가 전 단계의 보관 기록이다.

2026-10-22~23 체력 추가 후 합성 Input System 장치를 이용한 Play 모드 통합 검증 **39개 통과**:

- 펀치·체력·HUD **25개**: 기존 거리·방향·벽·연타·중복 판정에 실제 피해를 함께 검사하고, 체력바 갱신·5회 명중 격파·격파 후 입력 거부·초과 피해의 0 제한을 확인했다.
- 이동·조준·카메라·Play 재시작 초기화 **14개**: 기존 13개와 체력 100 복구를 확인했다.
- 최신 보관 결과: `Docs/Validation/2026-10-23/Combat-playtest.json`, `Prototype-playtest.json`
- 체력 감소·격파 화면: 같은 폴더의 `Combat-partial.png`, `Combat-defeated.png`
- 실행 도구: `Tools/VerifyPunch.cs` → `Logs/Combat-playtest.json`, `Tools/VerifyPrototype.cs` → `Logs/Prototype-playtest.json`. 각각 새 Play 모드의 첫 `eval_file` 평가로 실행한다.
- 체력과 HUD 씬 연결 도구: `Tools/AddDummyHealth.cs`. 설정이 이미 있으면 덮어쓰지 않고 중단한다.

아래는 체력 추가 전 단계의 보관 기록이다.

2026-10-22 플레이 모드에서 합성 Input System 키보드·마우스를 이용한 통합 검증 **13개 통과**. 네 방향·대각선 이동, 입력 해제, 벽·더미 충돌, 조준, 카메라 추적, 바닥 접촉, 프레임 진행, 씬 참조를 확인했다. 펀치 추가 후에도 13개를 다시 실행해 모두 통과했다.

- 보관 결과: `Docs/Validation/2026-10-22/Prototype-playtest.json` (재검증 시 `Logs/Prototype-playtest.json`에 기록)
- 화면: `Assets/Screenshots/Prototype.png`
- 검증 스크립트: `Tools/VerifyPrototype.cs` — Play 모드에서 Pipeline의 `eval_file`로 실행
- 씬 생성 스크립트: `Tools/CreatePrototype.cs` — 기존 Prototype이 있으면 덮어쓰지 않고 중단

같은 날 펀치 통합 검증 **16개 통과**. 클릭·준비 시간, 정면 명중과 번쩍임·반동, 복귀 중 입력 거부, 누른 채 유지, 다음 클릭, 거리 밖·뒤·옆 빗나감, 여러 충돌체의 중복 피격 방지, 벽 차단, 트리거 제외, 공격 중 이동, 비활성화, 프레임 진행을 확인했다.

- 보관 결과: `Docs/Validation/2026-10-22/Punch-playtest.json` (재검증 시 `Logs/Punch-playtest.json`에 기록)
- 피격 순간 화면: `Docs/Validation/2026-10-22/Punch-hit.png`
- 당시 검증 스크립트: `Tools/VerifyPunch.cs` — 현재는 체력·격파 검사까지 확장했다.
- 씬 연결 스크립트: `Tools/AddPrototypePunch.cs` — 이미 펀치가 있으면 덮어쓰지 않고 중단
- 수정 전 씬·입력 스크립트·README는 기존 노트북의 `Backups/punch-20261022-160047/`에 보존했다. 로컬 백업은 Git 업로드 대상에서 제외한다.

현재 Pipeline 0.9.0-exp.1에서는 연속 동적 C# 평가 시 문자열 변환 오류가 관찰됐다. 동적 평가 후 Editor의 QuickInstaller에서도 같은 계열의 어셈블리 조회 예외가 반복됐다. 검증 스크립트는 도메인을 새로 불러온 Play 모드에서 첫 평가로 실행했다. 게임의 일반적인 Play 실행은 해당 평가 명령을 사용하지 않는다.

실제 키보드·마우스의 수동 조작감 평가는 별도다. 주력 회복 규칙·캐릭터 술식·온라인 대전·실제 캐릭터 모델·실행 파일 빌드는 아직 구현하거나 검증하지 않았다.
