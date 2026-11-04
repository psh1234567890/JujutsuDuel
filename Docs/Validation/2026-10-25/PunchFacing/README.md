# 좌클릭 펀치 정면 보정 — 2026-10-25

이 문서는 **이전 팔 단독 보정의 역사 기록**이다. 방향 수치 검사는 통과했으나 사용자가 동작이 부자연스럽다고 지적했고, 이후 팔 단독 회전을 제거하고 전신 모델 루트 회전으로 대체했다. [현재 구현과 검사](../WholeBodyPunchFacing/README.md). 아래 성공 수치가 자연스러운 동작에 대한 사용자 승인을 뜻하지 않음.

## 원인과 변경

현재 고죠 2타 시제품의 타격 판정은 Player 정면을 사용하지만, 실제 손뼈의 어깨→손 수평 방향은 접촉 순간 잽 약47.5~48.4도, 스트레이트 약23.6~23.8도 옆을 향했다. 네 월드 방향에서 재현한 [수정 전 보고서](before.json).

`GojoTwoHitMotion.ApplyPunchFacing`에서 기존 모션/가드 보정을 평가한 뒤 공격 팔의 어깨 회전만 수평 보정. 타격 직전까지 부드럽게 적용하고 회수 중 원본으로 복귀한다. 팔 길이·팔꿈치 굽힘·손목의 로컬 자세·전신/가드 모션은 그대로 두며, 캐릭터 전체나 타격 판정의 방향을 옆으로 돌리지 않는다. KO에서는 마지막 보정 회전을 그대로 유지해 반복 보정으로 자세가 흘러가지 않게 한다. 모션 비활성 시 자체 보정도 복원한다.

원본 FBX/모션 클립/Avatar/컨트롤러/씬은 수정하지 않았다. PlayerInputReader, PlayerMotor, PunchAttack, GojoPunchReview도 변경하지 않았다. 기존 피해·주력·콤보·판정/벽 검사는 유지.

## 실제 Play 검증

| 묶음 | 최신 결과 | 보관본 |
| --- | ---: | --- |
| 방향/실제 좌클릭/KO | 28/28 | [facing-playtest.json](facing-playtest.json) |
| 손 추적 씬 기존 2타 | 45/45 | [two-hit-playtest.json](two-hit-playtest.json) |
| 원래 2타 씬 경계 조건 | 15/15 | [edges-playtest.json](edges-playtest.json) |
| 원래 2타 씬 8회 재시작 | 28/28 | [lifecycle-playtest.json](lifecycle-playtest.json) |
| 손 추적 술식 통합 | 40/40 | [spell-hands-playtest.json](spell-hands-playtest.json) |
| 실제 Q/E/F 입력 | 13/13 재시도 | [spell-input-playtest.json](spell-input-playtest.json) |

방향 검사에서는 정면/좌/뒤/우의 잽·스트레이트 8회, 대각선 네 방향 실제 마우스 좌클릭 잽 4회를 확인했다. 접촉 프레임의 수평 방향 편차는 12회 모두 float 측정값0도. 방향 기준은 현재 Player 정면이며 입력 원점/클립 길이·재생속도·공격 타이밍은 변경하지 않았다. KO 후 두 손 변위도 측정값0. 모든 프레임/모든 메시 관통까지 보장하는 검사는 아님.

최신 묶음의 검사 조건은 바꾸지 않았고 각 최신 보고서에서 실패0. 다만 모든 실행이 첫 회부터 통과한 것은 아님:

- 수정 전 새 방향 검사는 예상대로19개 중8개 실패했으며 이를 보존.
- 첫 회 회귀 실행에서 원래 2타 전용 경계 검사를 손 추적 씬에서 요청해 씬 전제조건으로 거부됨. 원래 씬을 열어15/15와28/28 재시작 검사 수행.
- Q/E/F 검사의 첫 회에는 Q가 아오를 생성하지 않아 주력1000, 이후 검사 코드가 없는 구체를 접근해 NullReferenceException 발생. [부분 실패 보고서](spell-input-first-attempt.json)와 [검사 예외](spell-input-first-error.json)를 보존. 원인은 확정하지 못했으며 사용자 입력 간섭/포커스 등으로 단정하지 않음.
- 게임 코드나 이 술식 입력 검사 코드를 바꾸지 않고 새 Play에서 재실행하여13/13, 해당 회차 오류0. Console의 과거 예외 전체가 없다는 뜻이 아님.

## 캡처

같은 임시 근접 카메라로 촬영한 실제 Game 화면. 카메라/상대 위치를 씬에 저장하지 않음.

| 수정 전 잽 | 수정 후 잽 |
| --- | --- |
| ![이전](before-jab.png) | ![이후](jab-contact.png) |

![수정 후 스트레이트](straight-contact.png)

## 재실행과 한계

`Assets/Scenes/GojoSpellHandsSparring.unity` → Play → Game 화면 클릭. 마우스로 바라볼 쪽을 정하고 좌클릭(잽), 공격 중 추가 클릭(스트레이트). 기존 Q/E/F와 강화 잽 그대로.

새 방향 검사는 프로젝트 루트에서 `Tools/RunPlayVerification.ps1 -Suites PunchFacing`. 경계/재시작 검사는 원래 GojoTwoHitSparring에서 실행한다.

[보존 비교](preservation.json)는 앞선 손 추적 작업 당시 확보한67개 파일을 기준으로 하며, 이번에 의도적으로 바꾼 GojoTwoHitMotion만 다르고 나머지66개 일치. 이 파일의 수정 직전 해시도 이번 작업에서 별도로 확인했다. Git HEAD와 같다는 주장은 아님. 손 추적 컴포넌트/새 씬은 이번 작업에서 변경하지 않았다.

게임 코드 변경은 표시용 GojoTwoHitMotion 한 파일. 새 검증 스크립트/검증 자료/안내 문서만 추가. 새 빌드·설치·로그인·유료 API·Git push 없음. 이번 작업은 펀치 방향 수정이며 이전에 제보된 지속 저프레임 문제 해결/FPS 측정까지 완료한 것은 아님.

