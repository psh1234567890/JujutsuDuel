# 이동·대시와 펀치 연결 검증

현재 `GojoSpellHandsSparring` 씬만 이동타격 다리혼합을 활성화했다. 상세 구현·백업·범위는 [인수인계](../../../Handoff/2026-10-27-MovementTransitions.md).
10/27 시작 작업의 검사 완료 시각은10/28 00시대다. 아래 파일은 해당 실행의 사본이며 이전 빌드 결과와 합산하지 않는다.

## Editor

| 보고서 | 결과 | 범위 |
| --- | --- | --- |
| Editor/MovementTransitions.json | 20/20 | 실제 이동타격 뼈·다리혼합, 상체/골반/방향 보존, 최종 대시step, 실제 합성 W+Space+좌클릭, 복귀·pause·생명주기 |
| Editor/GojoTwoHit.json | 45/45 | 기존2타·피해·주력·입력 |
| Editor/PunchFacing.json | 45/45 | 몸 전체 방향과 정면 판정 |
| Editor/PracticeSession.json | 27/27 | pause/resume·입력 누출·KO |
| Editor/PunchTempo.json | 17/17 | 기존 빠른 템포와 원본clip 샘플링 |
| Editor/GojoSpellHandsInput.json | 13/13 | 기존 술식/이동/대시 입력 |
| Editor/GojoTwoHitLifecycle.json | 28/28 | 실제 씬재로드8회·그래프/음원 정리 |

7묶음195개, 실패0/관측오류0. 중복 실행은 개수에 포함하지 않는다.
정지타격의 다리혼합0, 이동접촉의 다리혼합1을 확인했다. 같은 source프레임에서 다리자세는 바뀌지만 양손·골반 위치/visual-root방향 차이는0이었다.
다리 layer가 active일 때만 원래 전신 골반 위치를 보존하기 위한 pose평가2회를 사용한다. 모델이나 손뼈를 바꿔 해결한 것이 아니다.

`baseline-observations.json`은 수정 전의 실제 전신펀치가 걷기다리를 덮어쓰는 관측, `setup.json`은 현재씬 opt-in과 백업 위치다.
`first-test-failed.json`(3개실패)과 `second-test-failed.json`(1개실패)도 보존했다. 관측도구의 tick시점/동일 source시각 문제를 고친 뒤에도 남았던 실제 골반8.7cm 변위를 수정하고 위 최종20/20을 얻었다. 실패를 통과로 다시 쓰거나 기준을 낮추지 않았다.

## Windows 실행 파일

`build.json`: `Build/Gameplay-20261027-20261027-235703-d4b91d/JujutsuDuel.exe`.
Unity6000.5.5f1/Windows64 Mono 개발 빌드. 성공/오류0/경고485,27.86초, 빌드씬 순서 불변. 경고를 숨기거나 패키지를 업데이트하지 않았다.

`native-1920x1080.json`/`native-summary.json`: 표시된FHD188/188, completed/passed=true, 런타임 오류0, 종료코드0.
이동 연타는 실제 motor/public combo API를 사용한 자동 구간이며 물리 키보드·마우스 사용자의 플레이가 아니다.3초/공격6회/다리혼합 최대1/주력1000을 확인한 뒤 실제 새라운드로 기존 검사를 계속했다.
일반2타40피해/주력0, 술식 보유·합성·발사, 기존 대전·프레임/상대선택·pause/restart도 통과했다.

| 같은 실행의 짧은 구간 | 카메라 callback/초 | 렌더간격 중앙값 | P95 | playerloop 33.333ms 초과 |
| --- | --- | --- | --- | --- |
| 무제한 대기10초 | 409.7 | 2.435ms | 3.258ms | 0 |
| 무제한 이동연타3초 | 397.6 | 2.502ms | 3.390ms | 0 |
| 60제한3초 | 60.0 | 16.670ms | 16.956ms | 0 |
| 120제한3초 | 120.0 | 8.332ms | 8.607ms | 0 |

PC는RTX4060/Ryzen5 7500F. CPU·GPU 개별 시간이 아니라 메인카메라의 렌더callback 간격이다.
모니터 표시FPS, 같은조건 A/B로 분리한 순수 추가비용, 노트북·장시간 대전의 성능을 보장하지 않는다.
최신 빌드로 재검사한 해상도는FHD만이다.

## 직접 본 범위와 한계

`moving-jab.png`와`native-moving-punch.png`는 실제Game 화면이다. 후자를 직접 열어 캐릭터·상대·HUD가 표시되는 것을 확인했다.
전체 동작이 항상 자연스럽다는 승인은 아니다. 원래 전진걷기클립을 쓰므로 횡이동·대시 전용 모션, 완벽한 발접지, 기존 손메시 변형은 남은 과제다.
새 모델·손수리·새 술식·흑섬·멀티플레이는 추가하지 않았다.
