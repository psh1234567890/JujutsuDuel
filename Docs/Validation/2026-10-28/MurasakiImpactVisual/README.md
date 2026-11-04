# 무라사키 적중·소멸 검증

[구현·실행·보존 경로](../../../Handoff/2026-10-28-MurasakiImpactVisual.md).

## 최종 Editor 결과

| Editor 보고서 | 통과 |
| --- | ---: |
| MurasakiImpactVisual.json | 41/41 |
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

최종 고유13묶음426개 모두 completed=true/실패0/최종 세션 관측 오류0. 원본 전용41개는 `Logs/MurasakiImpactVisual-20261028/Final/`, 나머지385개는 같은 폴더의 `Regression/`이다. 첫 실행과 반복은 합산하지 않는다. Unity Test Runner 테스트 수·사람의 플레이 횟수·새 exe 검사 수는 아니다.

최초 실제 컴파일 오류0/경고0, 최종 `final-compile.json`은 up_to_date/오류0/경고0이다. `MurasakiSpell.cs`, 원본 모델/FBX/모션, 프리팹 게임 설정·공유 재질을 유지했다.

## 전용 검사에서 직접 관측

- 실제 합성/발사/피해: HP100→20·실피해80 한 번·주력1000→950. 표시를 꺼도 같은 값. 발사 추가 비용0.
- 실제 최대 비행거리20.0m 후 RangeLimit 종료1회. 비행 중 표시0, 종료 후 작은 링이 수축하고 만료된다. 최대거리/속도를 테스트에서 고쳐 만든 장면이 아니다.
- 벽 충돌과 무하한 차단은 피해0·작은 소멸1회·피해 링0. 손이 벽 너머z=-1.5m에 놓인 시험에서도 표시 중심은z=-3.28m로 몸 쪽이다. 기존 벽 검사에서 반환된 거리를 표시 좌표에만 사용한다.
- 실제 피해 링 중심은 종료 구체 중심과 일치하고 발사 방향 평면 오차는 약2.32e-8m였다. 발사 뒤 캐스터를 돌려도 따라 돌지 않는다. 정확한 메시 접촉점/법선 추정은 아니다.
- 치명타는 남은 체력50의 실제 피해 섬광으로 표시하고 짧게 만료한다. 캐스터 KO로 취소한 비행은 섬광/소멸 모두0이다.
- 실제 근접4연속 합성에서 고유 공격4개·피해320·주력200, 최대3슬롯·선9개·228꼭짓점. 물리 컴포넌트0/기존 재질 공유/슬롯 재사용을 확인했다. 상한은 FPS 측정이 아니다.
- pause에서 나이·꼭짓점 고정, 렌더 프레임은 진행. disable/opt-out/재구독/재활성화에서 효과 중복·과거 결과 재생 없음. 표시만 제거하면 소유 도형만 없어지고 이미 적용된 피해는 유지된다.
- 실제 씬 재로드11회에서 표시 풀0·체력100·주력1000으로 복원. 원격 아오+아카 합성은 기존 범위 공격1개를 만들고 직접 무라사키 효과는0이다.

## 실제 화면

`game-camera-hit.png`는 추적 카메라, `hit-closeup.png`는 임시 관찰 카메라의 실제 Play 화면이다. 발사 뒤 캐스터를 돌려도 효과가 종료 지점에 남는 시험이다. `wall-dissolve.png`는 실제 벽 충돌 후 피해 없는 소멸이다. 카메라는 검사 후 복원했다.

기본 선 기반 시제품이며 최종 원작 VFX·모든 카메라/벽/지형에서의 가독성·사용자 조작감 승인·노트북 성능을 뜻하지 않는다. 새 Windows 빌드는 만들지 않았다.

## 최초 실패도 보존

`first-failed.json`은 completed=true지만41개 중 opt-out 숨김 검사1개가 실패했다. 코루틴이 LateUpdate 이전에 표시 상태를 읽은 테스트 순서 문제였다. 다음 렌더 완료 후 검사하도록 도구만 수정했고 최종41개가 통과했다. 런타임 소스는 첫 컴파일 이후 수정하지 않았다. 첫 실행을 전체 통과로 세지 않는다.

## 최종 상태

`setup.json`: 현재씬만 opt-in, 씬 수정 직전 사본 보존. `scene-memory-snapshot.json`: 종료 전 메모리 사본을 남긴 뒤 저장씬과 줄 내용 차이0을 확인하고 현재씬만 저장했다.

`final-editor.json`/`final-scene.json`: Play 정지/background=false/씬1개·dirty=false·root8. `final-console.json`: 현재 오류0/경고1, 수집 버퍼 누적 오류1/경고672. 누적 오류1은 이전 작업의 진단 로깅 예외이며 이번 최종 검사 오류0과 구분한다.

기존 `Build/SpellCasts-20261028-155103-949345/JujutsuDuel.exe`는 이전 세 시전 자세만 포함하며, 이후 아오 인력 표시·아카 적중 표시·이번 무라사키 적중/소멸은 아직 포함하지 않는다. 원본·기존 사용자 변경·이전 빌드를 보존했다. 설치/업데이트·유료 API·Git push·공개 배포는 없다.
