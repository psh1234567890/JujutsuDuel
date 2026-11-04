# 펀치 템포 검증

현재 씬 `GojoSpellHandsSparring`의 기본 공격 속도만 조정했다. 상세 값과 근거는 [인수인계](../../../Handoff/2026-10-27-PunchTempo.md).

## Editor

| 파일 | 결과 | 범위 |
| --- | --- | --- |
| Editor/PunchTempo.json | 17/17 | 기존/신규 체인 실제 프레임 비교, 연속 소스 시간·원본 끝 자세, 진행 중 배율 수정 불변, 잘못된 배율 거절 |
| Editor/GojoTwoHit.json | 45/45 | 실제20/35피해·0/20주력, 합성 좌클릭·실제 뼈/그래프·KO·재시작 |
| Editor/GojoTwoHitEdges.json | 15/15 | 취소·비활성화/예약타·보유 술식/주력/속도 경계 |
| Editor/GojoTwoHitLifecycle.json | 28/28 | 실제 재로드8회와 이전 그래프·타격음 해제 |
| Editor/PunchFacing.json | 45/45 | 실제 접촉 프레임의 몸 전체 방향·정면 판정 |
| Editor/PracticeSession.json | 27/27 | 일시정지/재개·입력 누출·KO |
| Editor/GojoSpellHandsInput.json | 13/13 | 기존 Q/E/F·이동·대시 입력 |
| Editor/PracticeRestart.json | 14/14 | 새 라운드·중복 재시작 차단·설정 유지 |

8묶음204개, 실패0. 중복 실행을 합쳐 수를 늘리지 않았다.

`setup.json`은 실제 적용 전/후, 백업 위치, 원본 길이1.0333/0.8667초와30fps 메타데이터를 기록한다.
순수 설정 계산의2타 합계는1.520→1.066초, 실제 프레임 관측은1.526→1.073초다.
먼 표적을 사용해 명중 히트스톱을 제외한 scaled time 비교이며, 모니터 표시FPS 측정이나 사람의 조작감 승인 수치가 아니다.

## 빌드

`build.json`: `Build/Gameplay-20261027-20261027-214456-19b483/JujutsuDuel.exe`.
Unity6000.5.5f1/Windows64 Mono 개발 빌드, 성공/오류0/경고485,26.95초. 빌드 씬 순서 유지.
485개는 앞선 단계에서 분류한 기존 패키지 셰이더 경고다. 이번 작업에서 패키지 변경이나 경고 억제는 하지 않았다.

`native-1920x1080.json`과 `native-summary.json`: 표시된 FHD178/178, completed/passed=true, 런타임 오류0, 종료코드0.
일반2타의 실제40피해·주력0, 보유술식의펀치잠금·기존술식비용/피해, 상대/프레임선택, pause/resume·새라운드·KO재시작도통과했다.
이번 빌드에서는FHD만 다시검사했고, 이전UI빌드의720p/4:3결과를이번코드의통과로합치지않는다.

원본FBX·몸 전체 방향 보정·피해/비용·이동/대시 규칙은 유지했고, 새 모델/손수리/술식/멀티플레이는 추가하지 않았다.
