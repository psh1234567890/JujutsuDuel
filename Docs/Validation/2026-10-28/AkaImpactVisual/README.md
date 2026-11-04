# 아카 적중 피드백 검증

[구현·보존·실행 안내](../../../Handoff/2026-10-28-AkaImpactVisual.md).

## 최종 결과

| Editor 보고서 | 통과 |
| --- | ---: |
| AkaImpactVisual.json | 38/38 |
| AoPullFieldVisual.json | 32/32 |
| MurasakiCastPose.json | 39/39 |
| AoCastPose.json | 31/31 |
| AkaCastPose.json | 41/41 |
| GojoSpellHands.json | 40/40 |
| GojoSpellHandsInput.json | 13/13 |
| GojoTwoHit.json | 45/45 |
| MovementTransitions.json | 20/20 |
| PunchFacing.json | 45/45 |
| PracticeSession.json | 27/27 |
| PracticeRestart.json | 14/14 |

고유12묶음385개, 모두 completed=true/실패0/최종 세션 관측 오류0. Unity Test Runner 테스트 수·사람의 플레이 횟수·실행 파일 검증 수는 아니다. 원본 최종 보고서는 `Logs/AkaImpactVisual-20261028/`의 Regression/Final/InputDiagnostics2/RestartRetry에 나뉘어 있다. 동일 검사를 반복한 수는 더하지 않았다. 최종 컴파일 오류0/경고0.

전용38개는 실제 구체 생성·발사·충돌·피해·CombatMotion을 사용했다. 적중 이벤트를 임의 주입하지 않았다. 표시 on/off의 실제 밀림약3m/3m, 벽에 막힌 밀림약0.03m/표시약0.03m, 치명타 실피해30/넉백 없음, 실제4연속 적중의160피해/100주력/최대3슬롯/6선/105꼭짓점을 확인했다. 실제 씬 재로드11회를 거쳤다.

`game-camera-hit.png`는 추적 카메라의 실제 Play 화면이다. 검사 중 캐스터를 옆으로 돌려도 밀림 방향이 유지되는 장면이다. `impact-closeup.png`는 일시적인 관찰 카메라 화면이다. `lethal-ring.png`는 실제 KO 직후이며 기존 승리 UI가 중앙 일부를 가린다. 카메라는 검사 뒤 복원했다. 최종 시인성 승인이나 완성형 VFX 증거로 해석하지 않는다.

## 실패/재시도도 보존

- `first-incomplete.json`: 초반7항목은 통과했지만 방어 fixture 참조 단계에서 중단됐다. 기존 방어 컴포넌트 조회/재사용을 먼저 하도록 도구만 수정했다. 최초 실행을 완료로 세지 않는다.
- `punch-first-failed.json`:37개 중 모의 클릭4개가 누락됐다. 누름 상태를 두 일반 업데이트에 걸치도록 검사 도구를 보완한 최종45개에서는 네 방향 모두 실제 클릭1회·합성 마우스 현재 장치·화면 안·UI 차단 없음·실제 접촉 자세를 확인했다. 게임 입력/펀치 코드는 바꾸지 않았다.
- 입력 진단 중 Rect 전체를 JSON에 넣어 Vector2.normalized 순환 참조 로깅 예외가1회 발생했다. Rect의 x/y/width/height 스칼라만 쓰도록 고쳤다. 그 실행은 보고서를 남기지 못해 완료로 세지 않았다. Console 누적 오류1과 각 최종 Play 세션 오류0을 구분한다.
- `restart-first-failed.json`: 모의 메뉴 클릭 콜백0/재로드0으로3항목 실패했다. 게임/검사 소스 수정 없는 별도 재실행에서는 실제 메뉴 클릭과 R 경로의 두 재로드가 모두 통과했다. 첫 실패 원인은 확정되지 않았으며 검사 재현성이 완전히 해결됐다고 주장하지 않는다.

## 범위와 최종 상태

현재씬 컴포넌트만 opt-in. `SpellOrb`는 기존 처리 결과 관찰 알림만 추가했다. 원본 모델/FBX/모션과 프리팹 게임 설정·공유 재질을 유지했다. 선/꼭짓점 상한은 실제 FPS 측정이 아니며 기존 실행 파일 성능을 이번 표시의 성능으로 재사용하지 않는다.

`setup.json`에 씬 설정 직전 사본을 기록했다. `scene-memory-snapshot.json`의 마지막 메모리 사본과 저장씬의 줄 내용 차이0을 확인한 뒤 저장했다. `final-editor.json`/`final-scene.json`: Play 정지/background=false/씬1개·dirty=false·root8. `final-console.json`: 현재 오류0/경고1, 수집 버퍼 누적 오류1/경고645.

Editor만 확인했다. 이전 SpellCasts exe에는 이번 아카 적중 표시와 직전 아오 인력 표시가 아직 없다. 새 빌드·노트북 성능·모든 시야/벽 조건·사람의 조작감 승인은 미확인이다.
