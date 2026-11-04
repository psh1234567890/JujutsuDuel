# 기본 펀치 템포 조정

사용자 요청: 기본 펀치가 느림. 1.6배속부터 시험하고 잽→스트레이트의 복귀 대기를 줄이되 몸이 튀지 않게 연결.
대상은 `Assets/Scenes/GojoSpellHandsSparring.unity` 하나이며, 옛 비교/학습 씬과 원본 FBX는 보존한다.

## 실제 변경

- 현재 씬의 `GojoTwoHitCombo`: 기본속도1.6, 스트레이트속도배율0.9, 잽복귀배율1.6, 스트레이트복귀배율1.25.
- 접촉 전에는 타격 속도, 접촉 뒤에는 별도 복귀 속도로 원본 소스 시간을 연속 샘플링한다. 접촉 자세에서 두 구간이 만난다.
- 원본 클립의 시작/끝을 잘라내거나 팔만 회전시키지 않는다. 기존 몸 전체 방향 보정·피해 판정·원본 모션은 유지한다.
- 일반20피해/주력0, 강화35피해/주력20, 예약1타·자동연타없음, 보유술식·KO거절, 대시·이동 규칙은 그대로다.
- 각 공격 시작 때 타격/복귀 속도를 함께 고정한다. 진행 중 Inspector 값이 바뀌어도 현재 모션과 판정이 어긋나지 않고 다음 공격부터 적용한다.
- 새 배율 필드 기본값은 모두1. 따라서 현재 씬이 아닌 기존1.25배 비교 씬은 기존 동작을 유지한다.
- 적용은 live Editor API의 Undo/SaveScene으로만 했다. 씬 YAML 직접 편집 없음.
- 설정 변경 전 사본: `Backups/PunchTempo-20261027-213825-f69f95/GojoSpellHandsSparring.unity`.
- 설정·원본클립 메타데이터 기록: `Logs/PunchTempo-20261027/setup.json`.

## 시간

| 구간 | 변경 전 | 변경 후 |
| --- | ---: | ---: |
| 잽 접촉까지 | 0.400초 | 0.312초 |
| 잽 복귀 | 0.427초 | 0.209초 |
| 잽 전체 | 0.827초 | 0.521초 |
| 스트레이트 접촉까지 | 0.370초 | 0.321초 |
| 스트레이트 복귀 | 0.324초 | 0.225초 |
| 스트레이트 전체 | 0.693초 | 0.546초 |

실제 프레임 진행으로 같은 컴포넌트에서 비교한 빗나간2타: 기존1.526초 → 새1.073초(약30% 단축).
이는 히트스톱을 제외하려고 먼 표적에 빗맞힌 조건의 scaled combat 시간이다. 명중 시 짧은 타격정지는 그대로이고, 모니터 표시FPS나 사람의 조작감 승인 수치는 아니다.

## 검사와 한계

- 컴파일 오류0/경고0.
- `PunchTempo`:17/17. 실제 baseline/tuned 체인, 원본 끝까지의 연속·단조 소스 시간, 판정시간과 실제 체인 길이, 공격 중 설정변경 불변, NaN/Infinity/0/음수/overflow배율 거절, 복원 확인.
- `GojoTwoHit`:45/45. 실제 피해/주력·좌클릭 입력·뼈 움직임·KO·재시작.
- `GojoTwoHitEdges`:15/15. 취소/짧은 비활성화·보유/주력·속도 변경 경계.
- `GojoTwoHitLifecycle`:28/28. 실제 씬 재로드8회, 기존 그래프/임시 타격음 정리.
- `PunchFacing`:45/45, `PracticeSession`:27/27, `GojoSpellHandsInput`:13/13, `PracticeRestart`:14/14. 총8묶음204개, 실패0.
- 새 Windows Mono 개발 빌드 `Build/Gameplay-20261027-20261027-214456-19b483/JujutsuDuel.exe` 성공/오류0/기존 패키지 경고485/26.95초, 빌드 씬 순서 유지.
- 표시된 FHD 실행 파일178/178, 런타임 오류0/종료코드0. 2타 각20피해/주력0, 아오·아카·무라사키, 고정표적/프레임설정, 일시정지/재시작도 통과.
- 현재 펀치 빌드는 FHD만 다시 검사했다. 앞선 UI 빌드의 세해상도 결과와 섞지 않는다. [보관 결과](../Validation/2026-10-27/PunchTempo/README.md).

옛 edge/lifecycle 검사는 원래2타 씬만 허용해 첫 호출이 setup 단계에서 거절됐다. 같은 컴포넌트를 쓰는 현재 씬도 명시적으로 허용하고 재검사했다. 게임 실패나 통과 횟수로 합산하지 않는다.
검사 뒤 씬에 dirty표시가 남아 `Backups/SceneMemory-20261027-214409-5f7ed8/Scene-memory.unity`에 현재메모리를 먼저 보존했다. 저장된씬과 내용차이가0임을확인한뒤 Editor API로저장했고, 임시eval assembly를비우는 scripting domain reload후빌드했다. 처음dirty상태에서요청한cleanreload메뉴는precondition이거절해실행하지않았다.

## 조절 위치

Play 전 `Player → Gojo Two Hit Combo`.
`Playback Speed`는 기준 속도, `Straight Speed Multiplier`는 스트레이트 상대속도,
`Jab/Straight Recovery Multiplier`는 접촉 뒤 복귀 속도다. 현재보다 더 빠르게/느리게 느껴지는지는 직접 플레이 피드백으로 결정한다.

## 보호한 원본

- Gojo_Idle_Rigged.fbx: `3CA63F294C348B7D04E35F99C386061DE5BB4BC0D8C3CC23E28A7081E2F61F04`
- 02_LeftJab.fbx: `49160115924F3C13230DAD53C5DB88294AD0B1C56FC2F9E6BF02F2B7367DFF9A`
- 04_RightStraight.fbx: `BF8997BC194A006A35C464DA1C7F9EB1DD24CBD9BC3F78C34A9E5D3BFBD55AC5`

새 모델/손수리/새 술식/멀티플레이/설치·업데이트/로그인·유료API/Git push는 하지 않는다.

## 종료 상태

21:48 KST 직접확인: Play stopped/compiling=false/Run In Background override=false.
현재씬1개/active/dirty=false/루트8개, 테스트실행파일프로세스없음. 원본모델·잽·스트레이트의위SHA256은최종에도동일하다.
실제접촉시점PNG2장도도구로열어확인해보관했다. 연속소스타임·기존방향검사와는별개이며발접지·전신메시품질이나사람의조작감을완전히승인한것은아니다.
이번변경은펀치템포까지다. 다음후보는사용자속도피드백을받고이동/대시→공격전환을다듬는것이다.
