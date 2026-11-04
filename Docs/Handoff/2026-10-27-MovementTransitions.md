# 이동·대시와 펀치 연결

사용자가 승인한 범위: 걷기→펀치, 대시 중/종료 직후 입력, 펀치→걷기/대기의 연결을 확인하고 실제 결함만 수정.
현재 `Assets/Scenes/GojoSpellHandsSparring.unity`에만 새 표시를 opt-in한다. 원본모델/모션과 피해·주력/대시수치는 그대로다.

## 수정 전 직접 관측

`Logs/MovementTransitions-20261027/Baseline/observations.json`:

- 걷는 구간의 걷기 mix비중1 → 이동 중 잽접촉에서0. 그동안 캐릭터 root는 약1.74m 이동했다. 즉 전신 펀치가 걷기 다리를 완전히 덮어쓴다.
- 이동입력0의 마지막 대시 tick에서 이미 IsDashing=false라서 걷기비중이0→약0.015로 순간 생겼다. 대시비용은10으로 정상.
- 첫진단도구는 Play 진입의 일시적 import/domain reload를 기다려야 했고 GetInputWeight의 namespace확장메서드를 명시한뒤 실행했다. 실제 게임 결함과 분리한다.
- 초안진단은 WaitForEndOfFrame 사이에 motor를 tick해 화면과 playerloop 빈도가 다른 문제가 있었다. 매 playerloop의 yield null로 수정한 재관측을 위근거로 사용한다.

## 실제 변경

- `GojoTwoHitMotion.keepMovingLegs`: 현재 씬에서만 true. 이동하면서 타격할 때 걷기 원본으로 양다리를 blend한다. 정지타격은 기존 전신원본을 그대로 쓴다.
- 마스크는 runtime AvatarMask1개, 다리만 활성. 모델/Avatar/FBX에 저장하지 않는다. 몸 전체의 정면 방향 보정과 팔 가드는 유지한다.
- 이 avatar에서는 다리마스크가 골반 위치도 약8.7cm 바꾸는 것이 관측됐다. 고정 보정치를 넣지 않고 같은 프레임의 원래 전신 mix 골반 위치를 보존한 뒤 다리 pose만 적용한다.
- 이 때문에 이동타격의 다리 blend가 활성인 구간에서만 zero-time pose평가를2회 한다. 비활성/정지구간은1회. 추가 비용은 실행 파일의 이동 연타 구간에서 확인하며, 노트북 성능은 별도다.
- 같은프레임 masked/unmasked 비교에서 다리 자세는 달라지지만 양손·골반 위치 및 visual-root방향은 차이0으로 통과했다. 원래모션을 잘라내거나 팔만 돌리는 수정이 아니다.
- 걷기를 멈추면 숨은 걷기phase를 계속 흘려보내지 않는다. 전후진의 phase방향을 유지한다.
- `PlayerMotor.DashedThisTick` 읽기전용 플래그로 최종 clamped대시step도 정확하게 구분한다. 거리3m/시간0.18초/재사용0.8초/비용10, 이동5.5/회전1080 등 기존수치는 변경하지 않는다.
- 대시 중 다리 보조재생은 최대2배로 제한하며 실제 대시거리/시간을 바꾸지 않는다. 전용 대시·달리기·횡이동 클립을 추가한 것은 아니다.
- 새 입력 버퍼나 대시 취소 규칙을 만들지 않는다. 실제 같은프레임 Space+W+좌클릭, 대시종료직후 두번째 클릭이 기존 콤보규칙으로 동작함을 검사한다.
- 새 그래프/마스크는 disable 및 scene unload시 해제한다. 일시정지와 KO도 기존 정지경로를 유지한다.

## 보존/적용

시작 사본 `Backups/MovementTransitions-20261027-start/`에 기존 Motion/Motor 소스와 현재씬을 보존했다.
씬 적용직전 사본은 `Backups/MovementTransitions-20261027-233859-538719/`.
Editor API의 Undo/SaveScene만 사용했고 YAML직접편집은 하지 않았다. 기존 손·모델·원본clip 수정, 패키지·로그인·예산·Git push 없음.
검사뒤 dirtyflag가 남은 씬도 `Backups/SceneMemory-20261027-235512-4d7374/`에 인메모리사본을 보존하고 내용차이0을 확인한뒤 저장했다.

## 검사

| 묶음 | 결과 |
| --- | --- |
| MovementTransitions | 20/20 |
| GojoTwoHit | 45/45 |
| PunchFacing | 45/45 |
| PracticeSession | 27/27 |
| PunchTempo | 17/17 |
| GojoSpellHandsInput | 13/13 |
| GojoTwoHitLifecycle | 28/28 |

7묶음195개, 실패0. 실제 motor/bone프레임·합성 Space/W/좌클릭·pause·8회 실제재로드를 포함한다. 모터튜닝/펀치1.6기준값도 unchanged검사.
첫 검사20개 중3개실패: 프레임관측의 motor tick 공백1건, 실제골반변화1건, 동일pose재평가설정1건이었다.
관측타이밍과 동일source시각을 고친2차는 골반변화1개만 남았고, 위보존방식을 적용한3차가20/20이다. 실패보고서도 Logs의 first-test-failed/second-test-failed.json에 보존했다.
Editor 컴파일 오류0/경고0. 새 실행 파일 검사까지 완료했으며 아래에 별도로 구분한다.

## 실행 파일 확인 — 2026-10-28 00시대

`Build/Gameplay-20261027-20261027-235703-d4b91d/JujutsuDuel.exe`.
Unity6000.5.5f1/Windows64 Mono 개발 빌드, 성공/오류0/경고485,27.86초. 빌드 씬 순서는 바꾸지 않았다.
Editor의 동적 검사 assembly가 남지 않도록 씬 메모리 사본과 내용차이0을 확인한 뒤 scripting domain만 안전하게 재로드하고 빌드했다. 에디터 재설치·업데이트·강제 종료는 하지 않았다.

표시된1920×1080 실행 파일에서188/188, 런타임 오류0, completed/passed=true, 종료코드0.
새 이동연타 구간은 실제 motor와 공개 combo API로 원형 이동하며3초 동안6번의 기본공격을 시작했다. 최대 다리혼합1/주력1000 유지, 이후 실제 씬재시작으로 상태를 초기화한 뒤 기존 대전·술식·일시정지·재시작 검사를 계속했다.

- 이동연타:1193회 메인카메라 렌더 callback/3.0007초, 약397.6회/초, 간격 중앙값2.502ms/P95 3.390ms.
- 이 구간 playerloop의33.333ms 초과 프레임0. 새 다리혼합과 같은프레임 pose2회 평가가 실제로 활성인 상태다.
- 같은 실행의 무제한 대기는 약409.7회/초,60/120제한은 각각 약60.0/120.0회/초로 관측했다.
- RTX4060/Ryzen5 7500F PC의 짧은 개발 빌드 측정이다. 모니터에 표시된 FPS, 순수 다리레이어 비용의 A/B 측정, 노트북/장시간 성능 보장이 아니다. 최신 빌드는FHD만 다시 검사했다.

실제 `native-moving-punch.png`를 열어 캐릭터·상대·HUD가 렌더되는 것을 확인했다. 정지화면만으로 전체 모션의 자연스러움을 승인하지 않는다.
검사 원본 `Logs/MovementTransitions-20261027/Native/`, 보존본 [검증 자료](../Validation/2026-10-27/MovementTransitions/README.md).
최종 Editor는 Play정지/runInBackground=false, 기준씬1개/dirty=false/root8이며 이 검사가 띄운 실행 파일은 정상종료했다.

## 한계와 다음

이동 중 발이 정지하는 원인은 줄였지만 완벽한 발접지/메시관통방지나 사람의 자연스러움 승인을 뜻하지 않는다.
기존 전진걷기클립을 재사용하므로 횡이동·대시 전용 모션의 품질은 별도 과제다.
다음은 실제 플레이 피드백을 받은 뒤 아오·아카 생성/보유/발사 및 무라사키 합성 자세·연출을 다듬는 후보이며 아직 시작하지 않는다.

API근거: [AnimationLayerMixerPlayable](https://docs.unity.com/en-us/engine/6000.5/script-reference/unityengine/animations/animationlayermixerplayable), [AvatarMask.SetHumanoidBodyPartActive](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/AvatarMask.SetHumanoidBodyPartActive.html).
8.7cm 현상은 해당 avatar에서 직접 관측한 값이며 모든 Unity avatar의 일반적인 버그로 단정하지 않는다.
