# 아오 잔류 인력 최대 범위 표시 검증

구현·범위·보존 경로는 [체크포인트](../../../Handoff/2026-10-28-AoPullFieldVisual.md).

## 최종 Editor 결과

| 보고서 | 통과 | 범위 |
| --- | ---: | --- |
| Editor/AoPullFieldVisual.json | 32/32 | 실제 필드/반경/인력 on-off/벽/수명/pause/원격 합성/KO/표시 수명/재로드4회 |
| Editor/MurasakiCastPose.json | 39/39 | 무라사키 시전·비용/피해·단계·정리 |
| Editor/AoCastPose.json | 31/31 | 아오 시전·손목/가슴·정리 |
| Editor/AkaCastPose.json | 41/41 | 아카 시전·양손 독립·정리 |
| Editor/GojoSpellHands.json | 40/40 | 손 소켓·기존 술식/합성·벽·실제 피해 |
| Editor/GojoSpellHandsInput.json | 13/13 | 실제 Input System Q/E/F/마우스 경로 |
| Editor/GojoTwoHit.json | 45/45 | 기존2타·피해/주력 |
| Editor/MovementTransitions.json | 20/20 | 이동타격·대시 경계 |
| Editor/PunchFacing.json | 45/45 | 전신 방향·정면 판정 |
| Editor/PracticeSession.json | 27/27 | 일시정지·입력·KO |
| Editor/PracticeRestart.json | 14/14 | 실제 라운드 재시작 |

최종 런타임 소스에서 고유11묶음347개, 모두 completed=true/실패0/관측 오류0. 컴파일 오류0/경고0.
원본은 `Logs/AoPullFieldVisual-20261028/Final/`. 전용32개는 게임 카메라 캡처를 추가한 `FinalGameCamera/` 재실행 사본을 보관했다. 동일32개 반복 실행을 더하지 않는다.
Unity Test Runner 수·사람의 플레이 횟수·새 실행 파일 검증 수가 아니다.

## 직접 확인한 값

- 실제 반경3m/인력속도3m/s/잔류3초 설정. 명중 HP100→60, 주력1000→975, 발사 추가0.
- 외곽64개 점의 반경 오차 최대약2.38e-7m, 바닥y=0.035m 오차0.
- 같은 실제 대상의0.16초 흡인 이동은 표시 on 약0.48m/off 약0.48m였다. 표시를 끄는 것이 실제 인력을 바꾸지 않는다.
- 벽 뒤 대상의 거리는1.8m→1.8m로 유지됐다. 큰 링은 최대 수평 도달 반경이며 대상 조건·벽 시야·수직 탐색 등 기존 예외를 제거하지 않는다.
- 캐스터 이동/회전에도 필드·링은 월드에 고정. 원격 합성/만료/KO에서 표시를 숨긴다. 컴포넌트만 제거해도 실제 필드는 유지된다.
- 선4개/총118개 꼭짓점, 물리 컴포넌트0, 공유 재질 유지, 반복 opt-out/reenable에서도 추가 선이 쌓이지 않는다.
- 실제 재로드4회 뒤 체력100/주력1000/표시 오브젝트0으로 복원. 프리팹 게임 설정과 공유 재질 JSON은 전후 동일하다.

Renderer/꼭짓점 상한은 FPS 측정이 아니다. 이전 빌드의 성능 수치를 이 새 표시의 성능으로 재사용하지 않는다.

## 실제 화면과 한계

`game-camera-field.png`는 게임 추적 카메라를 활성화한 실제 Play 화면. `active-field.png`는 임시 관찰 카메라, `after-remote-fusion.png`는 실제 합성 소비 후의 화면이다. 이 둘의 시점을 최종 카메라 변경으로 혼동하지 않는다. 캡처 뒤 원래 카메라 상태를 복원했다.

현재 평평한 연습장의 바닥 투영이며 경사/복층 지형 자동 추종, 모든 카메라 가독성, 최종 이펙트 완성, 사용자 시인성 승인, 노트북 FPS는 미확인이다. 손/메시/원본 FBX와 모션은 그대로다.

## 완료되지 않은 첫 실행도 보존

`first-incomplete.json`은26개 항목이 통과했으나 completed=false다. KO 뒤에도 일시정지 메뉴 재시작을 요청한 테스트 전제 오류로 중단됐다. 기존 전투 중/승패 후 재시작 경로를 구분하도록 도구만 수정하고 벽 검사를 추가해32개를 완료했다. 게임 규칙을 바꾸거나 첫 실행을 전체 통과로 다시 쓰지 않았다.

## 적용 범위

현재씬 컴포넌트만 opt-in, 프리팹/공유 재질 수정 없음. `setup.json`에 실제 씬 설정과 수정 전 사본 경로를 기록했다. 씬은 메모리 사본과 내용차이0을 확인한 뒤 저장하고 Play/background를 정지 상태로 남겼다. 최종 상태 JSON 참고.
최종 상태의 Console 오류0/현재 경고1과 수집 버퍼 누적 경고608을 구분한다. 컴파일 자체는 오류0/경고0이다. 현재씬1개·dirty=false·root8을 확인했다.

Editor 전용이다. 기존 `Build/SpellCasts-20261028-155103-949345/JujutsuDuel.exe`에는 세 시전 연출은 있지만 이 새 인력 링은 없다. 새 빌드·모델·프리팹 변경·설치/업데이트·유료 호출·Git push는 하지 않았다.
