# 실제 손 추적 아오·아카·무라사키 시험

2026-10-25 / Unity 6000.5.5f1 / URP 17.5.0 / 기존 2타 씬의 별도 복사본.

## 실행

`Assets/Scenes/GojoSpellHandsSparring.unity` → Play → Game 화면 클릭. Q/E로 왼손 아오/오른손 아카 생성·보유, 각각 키를 뗐다가 다시 누르면 발사. 두 재료 보유 중 F로 무라사키 합성·보유, F를 뗐다가 다시 누르면 발사. 기존 이동·대시·2타·강화 펀치·결과 후 R 유지. [실행/조절 안내](../../../GojoSpellHandsGuide.md).

## 구현과 보존

- 새 `GojoSpellHands`가 실제 손뼈의 위치를 추적해 기존 소켓을 갱신. 무라사키 소켓은 두 손의 중간에 전방 여유를 둠. 소켓은 Player 아래 단위 스케일을 유지해 FBX 가져오기 배율이 비행 구체를 줄이지 않게 함.
- 팔을 들어 보유하는 임시 두 뼈 IK와 부드러운 복귀. 전용 시전/발사/합성 애니메이션 클립을 만든 것은 아님. 펀치가 승인되면 임시 팔 포즈를 적용하지 않음.
- 보유 중에만 해당 색 조준 화살표. 수평 조준 방향과 손에 가까운 조준점의 전방 대체 조건까지 기존 발사 계산과 동일하게 맞춤.
- 근접 렌더 검토에서 기존 구체가 손과 얼굴을 많이 가려 보유 표시만 60%로 축소, 얇은 링 두 개 추가. 비행 첫 표시 프레임부터 원본 시각 크기 복원. 실제 충돌 반경·피해·속도·비용은 변경하지 않음.
- `HeldSpell`, `MurasakiSpell`, `SpellOrb`, 입력/펀치/기존 2타 표시와 원본 FBX/Avatar/술식 프리팹은 수정하지 않음. 원래 씬은 덮어쓰지 않고 새 씬만 빌드 씬 목록 끝에 추가.
- 비교용 67개 기존 파일의 작업 전 해시를 확보했고 최종 일치 결과는 [preservation.json](preservation.json)에 보관. 기존 Materials 경로도 새 변경 없음 확인.
- 검사 도우미 `VerifyGojoTwoHit.cs`는 같은 45개 검사를 새 복사본에서도 실행하도록 경로 허용/재시작 대상을 일반화. 기존 조건을 느슨하게 하지 않음. `VerifyAka.cs`는 기존 실패의 입력/프레임 진단 정보만 추가.

## 실제 Play 확인

| 묶음 | 최신 결과 | 보고서 |
| --- | ---: | --- |
| 새 손 추적·상태·비용·피해·벽·KO | 40/40 | [spell-hands-playtest.json](spell-hands-playtest.json) |
| 실제 키보드 Q/E/F·마우스 입력 | 13/13 | [spell-input-playtest.json](spell-input-playtest.json) |
| 새 손 추적 씬의 기존 2타 | 45/45 | [two-hit-in-spell-trial.json](two-hit-in-spell-trial.json) |
| 원래 2타 씬 | 45/45 | [two-hit-original-trial.json](two-hit-original-trial.json) |
| 원래 Prototype 아오 | 37/37 | [legacy-ao-playtest.json](legacy-ao-playtest.json) |
| 원래 Prototype 아카 | 36/36 재시도 | [legacy-aka-playtest.json](legacy-aka-playtest.json) |
| 원래 Prototype 무라사키 | 40/40 | [legacy-murasaki-playtest.json](legacy-murasaki-playtest.json) |

마지막 새 씬 검사는 보유 표시와 근거리 조준 보정까지 포함한 현재 코드로 실행. 보관 결과는 최신 회차이며 검사 항목 수는 서로 다른 기능 수나 모든 중간 재실행 수의 총합이 아님.

아오/아카 생성 각25, 발사 추가0, 무라사키 합성 추가0/발사 추가0, 피해40/40/80 유지 확인. 이동/회전/대시 중 손 추적 오차, 보유 시 비행 크기로 잘못 축소되지 않는지, 발사 후 부모 분리, 원본 비행 표시 크기 복귀, 벽을 건너 발사하지 않는지, KO 시 구체/조준 표시 정리와 손 자세 유지, 재시작 HP100/주력1000 복구 확인.

실제 Input System 임시 장치로 저장된 `PlayerInputReader`에 이벤트를 전달. Q/E/F를 누르고 있어도 자동 발사되지 않고, F가 Q/E와 동시에 들어오면 합성이 우선하며, 키를 뗐다 다시 누를 때 발사됨. 발사와 같은 프레임의 기본 펀치도 기존 규칙대로 승인되고 보유 자세가 펀치 팔을 덮어쓰지 않음을 확인. 임시 입력 장치는 검사 후 제거하고 원래 장치 선택 복원.

### 기존 아카 검사의 첫 회 실패

[첫 회 부분 보고서](aka-first-attempt.json): 처음 세 검사 중 `punch_recovery_rejects_aka_without_cost`가 실패했고 이후 heldAka가 없어 검사 코루틴에서 NullReferenceException 발생. 이 회차를 통과로 처리하지 않음. 당시 펀치 비공격 상태/주력100은 기록됐지만 원인은 확정하지 못함. 입력·프레임 변동 가능성은 추정일 뿐 확정 진단이 아님.

게임 코드는 바꾸지 않고 기존 검사에 reader 활성/선택 캐릭터/임시 입력 장치 선택/마우스 영역/프레임 시간 진단만 추가해 재실행. 재시도는 36/36 통과했고 해당 시점 Gojo reader 활성, 임시 장치 선택, 카메라 안 클릭, 펀치 경과 약0.015초/공격 중을 확인. 최초 실패와 [검사 예외 기록](aka-first-error.json)을 함께 보관하며 완전한 무변동 검사라고 주장하지 않음.

## 실제 Game 캡처

검사를 위한 임시 근접 카메라로 촬영. 카메라·상대 위치를 저장하거나 최종 게임 화면으로 확정한 것이 아님. 화면의 주력940은 두 재료50과 검사 중 대시10을 소비한 상태이며 합성 추가 비용이 생긴 것이 아님.

![왼손 아오 보유](ao-hold.png)

![양손 아오·아카 보유](dual-hold.png)

![무라사키 보유](murasaki-hold.png)

## 한계

현재는 임시 팔 보유 포즈와 기존 기본 구체/얇은 링. 최종 원작풍 이펙트, 손가락 연기, 모션 캡처 시전/합성/발사, 완전한 메시 관통 방지, 최종 카메라, FPS·메모리 벤치마크·실제 스피커 출력 청취를 완료한 것은 아님.

Editor 실제 플레이까지만 이번 코드로 검사했고 새 독립 실행 파일은 만들지 않음. 이전 2타 Windows 실행 파일에는 이 새 씬이 없음. 추가 에셋 구매·AI 유료 호출·설치/업데이트·로그인 변경·온라인/새 술식·Git push 없음.

재검사는 새 씬을 연 뒤 `Tools/RunPlayVerification.ps1`의 `GojoSpellHands`, `GojoSpellHandsInput`, `GojoTwoHit` 사용. 각 묶음은 새 Play 세션에서 한 번 실행. 원래 술식 묶음은 Prototype에서 실행하고, 저장된 사용자 Sukuna 선택을 Play에서만 Gojo 검사 구성으로 변경함.
