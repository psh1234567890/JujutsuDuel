# 고죠 기본 2타 — 실제 연습 대전 시험

2026-10-25 / Unity 6000.5.5f1 / URP 17.5.0 / Pipeline 0.9.0-exp.1.

## 실행

`Assets/Scenes/GojoTwoHitSparring.unity` → Play → Game 화면 클릭. 좌클릭 한 번은 2번 왼손 잽, 첫 공격 중 한 번 더 클릭하면 4번 오른손 스트레이트. 첫 잽 종료 후 0.20초의 추가 입력도 허용. 입력은 1회만 저장하고 2타 중 3타 예약·버튼 홀드 자동 연타는 없음.

일반 공격은 각 20 피해/주력 0. Shift+좌클릭은 강화 잽 한 번으로 35 피해/주력 20. 기존 이동·대시·술식·승패 후 R 재시작 유지. 상대는 기존 캡슐 연습 AI.

## 직접 확인

| 실제 Play 검사 | 통과 | 보관한 결과 |
| --- | ---: | --- |
| 새 2타 통합 | 45/45 | [two-hit-playtest.json](two-hit-playtest.json) |
| 야간 경계 상황 | 15/15 | [edge-playtest.json](edge-playtest.json) |
| 실제 씬 재시작 8회 | 28/28 | [lifecycle-playtest.json](lifecycle-playtest.json) |
| 기존 Prototype 기본 전투 | 27/27 | [legacy-combat-playtest.json](legacy-combat-playtest.json) |
| 기존 고죠 단발 표시/전투 | 37/37 | [legacy-gojo-animation-playtest.json](legacy-gojo-animation-playtest.json) |
| 기존 자동 연습 상대 | 28/28 | [practice-opponent-playtest.json](practice-opponent-playtest.json) |
| 여섯 펀치 비교 씬 | 31/31 | [six-punch-review.json](six-punch-review.json) |
| Windows 실행 파일, 그래픽 제외 | 14/14 | [standalone-smoke.json](standalone-smoke.json) |
| Windows 실행 파일, GPU 초기화 포함 | 14/14 | [standalone-gpu-smoke.json](standalone-gpu-smoke.json) |

추가 공통 전투 회귀(원래 Prototype 씬, 저장된 체력/주력 설정 유지): [주력 24/24](energy-playtest.json), [대시 31/31](dash-playtest.json), [피해 35/35](damage-playtest.json), [KO 취소 20/20](defeatstop-playtest.json), [대전 정지 17/17](duelstop-playtest.json), [재시작 21/21](duelrestart-playtest.json). 현재 저장된 Prototype의 주력 100과 Sparring/고죠 시험의 주력 1000을 혼동하지 않고 각 씬의 기존 설정에서 검사.

새 검사에서는 실제 프레임을 진행시키면서 단타·1회 예약·2타 각각의 피해·비용, 타격 전 무피해, 사거리·벽 차단, 술식 보유 중 공격 거부, 주력 부족, 비활성화/KO 시 예약 취소, 승패 정지와 R 재시작을 확인. 임시 Input System 마우스 이벤트를 실제 `PlayerInputReader`에 전달해 클릭 → 잽 → 다음 클릭 예약 → 스트레이트, 클릭을 계속 누르고 있어도 3타가 나오지 않음을 확인. 검사용 입력 장치는 끝나면 제거하고 원래 마우스 장치를 복원.

원본 길이는 잽 1.0333초 / 스트레이트 0.8667초. 전체 클립을 시험 속도 1.25배로 사용하며 원본은 자르지 않음. 접촉은 원본 분석의 약 48.33% / 53.33%를 사용해 현재 속도에서 약 0.3996초 / 0.3698초. 실제 피해 이벤트는 그 시점 이후 다음 게임 프레임에서 발생. [자세 분석](source-timing-analysis.json) · [씬 설정](setup.json).

왼손/오른손은 대기 자세가 섞인 시작 프레임이 아니라 타격 구간의 실제 어깨~손 도달거리로 확인. 2번은 왼손, 4번은 오른손이 뻗으며 거울 반전하지 않음. 승인된 2·4번 왼팔 가드 보정을 표시 단계에 재사용.

명중 시 기존 피격 반응과 짧은 카메라 흔들림, 약 0.035초 히트스톱, 로컬 합성 임시 타격음을 연결. 히트스톱 종료와 컴포넌트 비활성화 시 시간 배율 1로 복귀하는 것도 검사. 소리 재생 경로는 연결했지만 실제 스피커 출력 청취 검사는 하지 않음.

### 야간에 재현하고 고친 네 가지

1. `CancelAttack`과 PunchAttack의 같은 프레임 비활성화/재활성화가 예약 2타를 되살리던 문제: 자연 완료와 취소를 구분해 해결.
2. 공격 중 Inspector 속도를 바꾸면 모션만 새 속도가 되던 문제: 해당 공격의 속도와 판정 시간을 시작 시 함께 고정. 새 설정은 다음 공격부터 적용.
3. 2타를 마치고 대기로 섞이는 동안 이전 잽 포즈가 다시 섞이던 문제: 마지막 스트레이트를 유지하며 대기로 전환. 검사에서 이전 잽의 혼합 가중치 0 확인.
4. KO 때 왼팔 가드 보정이 한 번 풀리던 문제: 동작 시간은 멈추고 동결된 보정을 그대로 재적용. 재현 시 손 이동 약 0.1077m, 수정 후 동일 검사 0m.

[수정 전 재현 기록](edge-reproduction-before.json)에는 실패 6개가 있음. 그중 2개는 같은 취소 결함의 두 경로이고, 1개는 기존 술식/펀치 상호배제 규칙을 잘못 가정한 검사였음. 이 잘못된 검사는 기대값만 고쳤으며 술식 규칙은 변경하지 않음. 실제 결함은 위 네 가지이며 최신 경계 검사 15개는 모두 통과.

8회 재시작 검사에서는 이전 그래프가 무효화되고 새 모션/명중 효과/합성 임시 AudioClip이 각각 하나만 남는지, 히트스톱 중 승리 후 재시작해도 배율 1·체력 100·주력 1000·예약 없음으로 복원되는지 확인. 전체 프로세스 메모리 누수 검사나 장시간 안정성 보장은 아님.

### Windows 로컬 실행 파일

출력: `Build/GojoTwoHit-20261025-overnight/JujutsuDuelTwoHit.exe` (Git 제외 경로). 새 2타 씬 한 개를 명시한 Mono 개발 빌드이며 기존 EditorBuildSettings 순서는 변경하지 않음. [빌드 결과](standalone-build.json): 성공, 오류 0, 경고 **492**, 243,450,478 bytes, 약 172.83초. 경고 없는 빌드라고 해석하면 안 됨.

경고 표본에서 기존 `com.unity.ai.inference` 2.6.1의 `ConvGeneric.compute` 미지원 변형 메시지를 확인. 492개를 모두 같은 원인으로 단정하거나 패키지를 임의로 변경하지 않음. 이 게임 코드의 추론 사용 여부와 별개로 패키지 정리·배포 최적화는 추가 검토 사항.

동일 실행 파일을 `-batchmode -nographics`로 한 번, `-batchmode`로 한 번 숨겨서 실행. 두 실행 모두 14개 통과 후 종료코드 0. 후자는 Direct3D 12/NVIDIA RTX 4060 초기화도 로그에서 확인. 관찰기는 명시적 QA 인자가 있는 개발 빌드에서만 동작하며 일반 게임 실행과 릴리스 빌드에서는 켜지지 않음. 화면 시각 품질·스피커 청취·60FPS 검증은 아님. 두 실행의 14개 항목은 같은 검사를 서로 다른 실행 조건에서 확인한 것이므로 28개의 서로 다른 기능이라고 해석하지 않음.

### 실제 Game 화면

![왼손 잽 — 상대 HP 80](jab-game.png)

![2타 오른손 스트레이트 — 앞선 단타 포함 상대 HP 40](straight-game.png)

이 화면은 검사를 위해 입력·상대 AI를 잠시 멈추고 가까이 배치한 **실제 Play 캡처**. 저장된 씬의 AI를 끄거나 캐릭터 위치를 저장한 것이 아님. 캡슐 외형과 카메라/HUD는 최종 디자인이 아님.

## 보존과 한계

- 원래 `Prototype`, `Sparring`, `GojoSparringPreview`, 이전 단발 표시 코드와 원본 FBX/메타 등 22개 파일의 이번 작업 전후 SHA-256 일치 확인. 사용자 캐릭터 선택·주력 1000 수정 보존.
- 빌드 과정의 Unity 자동 직렬화로 URP 기본 Volume/PC_RPAsset/GlobalSettings 및 PlayerSettings에도 변경이 기록됨. 수동 그래픽 품질 튜닝이나 패키지 업데이트는 아님. PC_RPAsset은 셰이더 사전 필터 필드, GlobalSettings는 런타임 설정 참조 목록, PlayerSettings는 Input Actions 사전 로드와 Standalone 배칭 기본값이 기록됨. 기본 Volume은 새 기본 필드와 기존에 비활성/0값인 Outline/OasisFog 참조 목록의 정리를 포함. 관련 서브에셋 데이터는 파일에 남아 있음. 이 생성 변경을 사용자 변경과 섞어 Git reset으로 버리거나 YAML로 재조작하지 않음.
- 새 씬·새 표시/콤보/명중 연출과 별도 잽 컨트롤러 추가. `PunchAttack`에는 공격별 시간 요청/취소 경로를, 입력 코드에는 새 컴포넌트가 있는 경우의 분기만 추가. 기존 피해량·비용·구형 범위·전방·벽·중복 검사 유지.
- 피해는 몸 기준 기존 구형 판정. 주먹 메시와 상대 메시의 충돌을 계산하는 것은 아니며 원본 포즈 분석을 이용해 시점을 맞춘 첫 시험.
- 재생 속도 1.25와 0.20초 입력 유예는 시험값. 모션 전환, 이동 중 발 미끄러짐, 가드 관통, 실제 플레이 감각은 수동 평가가 필요.
- 단발/콤보 핵심 경로와 Windows 개발 실행 파일을 검사했으나 모든 술식 조합의 망라 검사, 독립 실행 파일의 사람이 보는 전체 시각 점검, FPS 벤치마크, 오디오 장치 청취 검사는 하지 않음.
- 원본 모델·리깅·다운로드 파일은 수정하지 않음. 나머지 펀치 배정, 흑섬, 멀티플레이와 새 술식은 추가하지 않음. 유료 API·패키지 설치/업데이트·로그인 변경·Git push도 하지 않음.

## 재검사

새 2타 씬을 연 뒤 프로젝트 루트에서:

```powershell
.\Tools\RunPlayVerification.ps1 -Suites GojoTwoHit -UnityCli (Get-Command unity).Source
```

동일 새 씬에서 `-Suites GojoTwoHitEdges,GojoTwoHitLifecycle`로 경계·8회 재시작 검사를 실행할 수 있음. 정상 반환/중단 여부와 실제 보고서 결과를 함께 확인할 것.

기존 회귀 검사는 각각 Prototype에서 `Combat`, GojoSparringPreview에서 `GojoAnimation`. 여섯 비교는 GojoPunchReview에서 `Tools → JujutsuDuel → Gojo → 7 Run bounded six-punch verification`. 모두 제한된 1회 검사이며 계속 개발하는 자동 루프가 아님.

Windows 개발 빌드 검증은 이 작업에서 1회 빌드하고 같은 결과물을 서로 다른 두 실행 조건으로 검사. 재빌드는 기존 출력 폴더를 덮어쓰지 않도록 도우미가 거부하므로 재시도 시 새 출력 경로를 명시해 도우미를 검토해야 함. 단순히 이전 성공 보고서를 새 빌드의 결과로 재사용하면 안 됨.
