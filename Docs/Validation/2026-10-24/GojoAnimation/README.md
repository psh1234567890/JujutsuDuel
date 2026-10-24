# 고죠 모델·모션 검증

2026-10-24, PC의 Unity 6000.5.5f1 / URP 17.5.0 / Pipeline 0.9.0-exp.1에서 확인.

## 최신 실행 결과

| 묶음 | 실제 사용 씬 | 검사 | 실패 |
| --- | --- | ---: | ---: |
| [GojoAnimation](GojoAnimation-playtest.json) | GojoSparringPreview | 35 | 0 |
| [Combat](Combat-playtest.json) | 기존 Prototype | 27 | 0 |
| [PracticeOpponent](PracticeOpponent-playtest.json) | 기존 Sparring | 28 | 0 |

이번 실행은 3개 묶음의 **90개 검사**. 앞서 실행한 중간 31개 결과나 과거 629/216개 기록을 중복 합산하지 않음. Unity Test Runner 테스트 개수가 아니라 실제 Editor Play에서 컴포넌트 호출/자동 입력과 관찰로 수행한 검사.

### 고죠 통합 검사

- 실제 Humanoid Avatar와 PlayableGraph 생성, 기존 CharacterController 1개와 모델 아래 추가 충돌체 0개.
- 대기 중 실제 위치가 밀리지 않음. 모터로 이동하면 Walk, 멈추면 Idle. 실제 무릎 뼈 위치가 변함.
- 기존 기본 공격 승인 후 Punch 표시, 실제 피해 20과 주력 무소모 유지.
- 콤보의 한 구간만 사용. 공격 종료 뒤 남은 콤보 시간 이상 기다려도 추가 피해가 생기지 않음.
- 강화 공격의 피해 35/비용 20 유지. 실제 오른손 뼈에 붙은 강화 표시가 켜졌다가 복귀/정지 시 꺼짐.
- 기존 대시 이동과 비용, 아오 보유 중 펀치 거부 유지.
- 표시 컴포넌트의 비활성화/재활성화 시 그래프 해제/재생성.
- 패배 시 자세 정지, 기존 결과 판정, 테스트 씬 재시작 뒤 체력 100·주력 1000·표시 컴포넌트 1개 복원.
- 살아 있는 고죠가 승리한 경우에도 결과 이후 자세 정지.
- 테스트 구간 새 런타임 오류 0개.

### 기존 전투 회귀 검사

Combat 27개는 원래 Prototype에서 실제 입력 처리와 합성 키보드/마우스를 사용. 명중/빗나감·벽·다중 충돌체·피격 표시·이동·체력 HUD·승리·주력 무소모를 확인.

PracticeOpponent 28개는 원래 Sparring에서 실제 AI Update와 모터·공격·충돌, 합성 플레이어 입력, 실제 R 씬 재시작 3회를 사용. 저장된 스쿠나 선택, 플레이어 주력 **1000**, 상대 주력 **100**을 기준으로 재시작 보존을 확인.

기존 AI 검사의 주력 100 고정 가정은 시작 시 저장된 최대 주력을 읽는 방식으로 바꿈. 테스트를 통과시키려고 게임의 사용자 주력 설정이나 비용을 되돌리지 않음.

## 모션 파일 검토

[가져오기 결과](import.json) / [클립 재생 검사와 자세 좌표](clip-review.json)

Idle 약 8.333초, Walk 약 1.033초, PunchCombo 약 2.2초. 모두 30FPS Humanoid 모션. Walk는 실제 반복 진행을 확인했고, Apply Root Motion을 끈 검토 모델의 루트 위치 변화는 0m.

![대기](idle.png)

![걷기](walk.png)

![콤보 원본 16개 시점 검토](punch-poses.png)

## 실제 Game 화면

아래는 콘셉트 이미지가 아니라 자동 Play 검사 중 Unity가 저장한 Game 화면. 검사 중 상대 HP·위치·주력은 단계별로 달라짐. 상대 캡슐과 테스트 전장/UI는 최종 아트가 아님.

![기본 펀치](normal-punch-game.png)

![강화 펀치](empowered-punch-game.png)

![고죠 연습 씬](sparring-game.png)

## 보존·한계

- 원래 Sparring/Prototype/CursedEnergy.cs는 작업 전 백업과 파일 해시 일치 확인. 사용자의 기존 변경을 포함한 상태 그대로 보존.
- PunchAttack은 읽기 전용 준비·복귀·경과 시간 속성만 추가. 피해·비용·판정 로직은 그대로.
- 게임 화면 FPS나 네트워크를 측정한 결과가 아님. 별도 Windows 실행 파일을 빌드/실행한 검증도 아님.
- 사람이 직접 평가한 조작감, 전용 횡이동/달리기/대시/피격/KO/술식 모션, 전체 전투 장면 최적화는 미확인.
- Console에는 기존 Unity AI 계정 접근 시간 초과 경고 등이 남을 수 있음. 이 작업에서는 해당 로그인·패키지·계정 설정을 변경하지 않음. 프로젝트 컴파일과 위 실제 재생 검사 오류는 별도로 확인.
- 검증 종료 뒤 Play를 끝내고, 임시 백그라운드 실행 override를 해제.

[실행 안내와 남은 작업](../../../GojoAnimationGuide.md)
