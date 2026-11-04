# 고죠 모델·모션 실행 안내

2026-10-24 PC 작업. Unity 6000.5.5f1 / URP 17.5.0 / Pipeline 0.9.0-exp.1.

## 손 추적 술식 시험 추가 (2026-10-25)

`Assets/Scenes/GojoSpellHandsSparring.unity`는 아래 2타 씬의 별도 복사본. 기존 Q/E/F의 생성·보유·발사·합성을 고죠 실제 양손 위치에 연결하고 임시 보유 자세·보유 조준 표시를 추가. 기존 피해·비용·원본 모션은 유지. [실행과 한계 안내](GojoSpellHandsGuide.md).

2026-10-27 후속: 현재 손 추적 씬만 펀치를 더 빠르게 조정했다. 기본1.6배, 스트레이트는그0.9배, 접촉뒤복귀는잽1.6배/스트레이트1.25배를추가적용한다. 원본소스는끝까지사용하고기존피해·주력은유지한다. 아래1.25배설명은옛 `GojoTwoHitSparring` 기준이다. [현재 펀치 템포/검증](Handoff/2026-10-27-PunchTempo.md).

## 기본 2타 실제 전투 시험 (2026-10-25)

**`Assets/Scenes/GojoTwoHitSparring.unity`를 열고 Play → Game 화면 클릭.** 기존 씬을 덮어쓰지 않은 별도 연습 대전.

- 좌클릭 한 번: **2번 왼손 잽**. 공격 중 한 번 더 클릭: **4번 오른손 스트레이트** 예약. 첫 잽 종료 후 0.20초 안에 눌러도 2타로 연결.
- 추가 입력은 한 번만 저장. 2타 중 클릭으로 3타를 예약하지 않으며 버튼을 누르고만 있어도 자동 연타하지 않음. 2타 종료 뒤 다시 클릭하면 새 잽부터 시작.
- 일반 공격은 각각 피해 20 / 주력 0. Shift+좌클릭은 강화 잽 한 번: 피해 35 / 주력 20. 강화 공격에는 후속 2타를 연결하지 않음.
- WASD·마우스 조준·Space 대시·Q/E/F/C 술식·승패 후 R은 기존 조작 유지. 상대는 기존 자동 접근·공격 캡슐이며 전용 피격 애니메이션은 아직 없음.
- 2·4번 원본의 **처음부터 끝까지** 사용. 속도는 시험값 **1.25배**이고 원본 파일은 수정하지 않음. `Player → Gojo Two Hit Combo → Playback Speed`에서 조절. Play 중 변경은 종료 시 복원.
- 재생 속도를 공격 도중 바꾸면 **다음 공격부터** 적용. 진행 중 공격은 시작 시 승인된 재생 속도·판정 시간을 함께 유지해 서로 어긋나지 않음. 2타 예약 후 속도를 바꾸면 아직 시작하지 않은 2타부터 새 값 적용.
- 접촉 기준은 원본 자세 분석에서 주먹이 앞으로 뻗은 시점: 잽 48.33%, 스트레이트 53.33%. 현재 속도에서는 시작 후 각각 약 0.400초 / 0.370초. 속도를 바꾸면 판정 시간도 함께 변경.
- 2·4번에서 승인한 왼팔 가드 보정을 새 표시 컴포넌트에서도 재사용. 비교 씬의 1·3·5·6번과 원본 FBX/Avatar는 그대로 유지.
- 명중 시 기존 상대 피격 반응 + 짧은 카메라 흔들림 + 약 0.035초 타격 정지 + 로컬 합성 임시 타격음. 다른 에셋/유료 API 없이 생성하며 최종 사운드 디자인은 아님.

실제 피해는 기존 `PunchAttack`의 몸 기준 구형 판정·전방 검사·벽 검사·중복 방지 사용. **주먹 메시와 상대 메시가 닿는 것을 물리적으로 검출하는 방식은 아니며**, 현재 타이밍·속도·카메라·가드 변형의 체감은 직접 확인할 것. 술식을 들고 있거나 KO/승패 정지 상태에서는 시작 불가. Root Motion은 계속 꺼져 있어 모션 파일이 캐릭터를 이중 이동시키지 않음.

야간 경계 점검에서 공격 취소/순간 비활성화 후 예약타가 살아나는 문제와 2타 종료의 잽 자세 재혼합을 수정. KO 때 보정된 왼손 위치가 한 번 튀던 현상도 수정. 이 확인은 실제 뼈 위치와 동작 상태 검사이며 모든 메시 관통이나 사람의 조작감을 보장하는 것은 아님.

새 씬의 `GojoTwoHitCombo`는 공격 순서와 1회 예약, `GojoTwoHitMotion`은 전체 모션·걷기 혼합, `GojoImpactFeedback`은 명중 연출만 담당. 기존 씬에는 새 콤보 컴포넌트가 없어서 기존 단발 공격 경로를 계속 사용.

재검사: 새 씬을 연 뒤 아래 명령 실행. 결과는 `Logs/GojoTwoHit-playtest.json`, 실제 Game 캡처는 `Logs/GojoTwoHit/`.

```powershell
.\Tools\RunPlayVerification.ps1 -Suites GojoTwoHit -UnityCli (Get-Command unity).Source
```

[새 2타 시험의 확인 결과와 한계](Validation/2026-10-25/GojoTwoHit/README.md)

## 새 펀치 여섯 개 비교 (2026-10-25)

`Assets/Scenes/GojoPunchReview.unity`를 열고 Play → Game 화면 클릭.

| 키 | 네가 설명한 모션 | 전체 길이 | 다운로드 원본 |
| --- | --- | ---: | --- |
| 1 | 강한 오른손 펀치 | 2.00초 | `Cross Punch.fbx` |
| 2 | 왼손 잽 | 1.03초 | `Punching.fbx` |
| 3 | 오른손 훅 | 1.00초 | `Punching (1).fbx` |
| 4 | 오른손 스트레이트 | 0.87초 | `Punching (2).fbx` |
| 5 | 강한 오른손 훅 | 2.17초 | `Hook Punch.fbx` |
| 6 | 왼손 훅 | 1.90초 | `Hook.fbx` |

- Space: 선택한 모션 다시 재생. 0: 대기로 복귀.
- 2번 왼팔 보정 시험: `T`로 원본/보정 전환. 보정은 비교 씬의 2번에만 적용하며, 머리 가까이 오는 가드·복귀 구간에서 왼팔을 바깥쪽으로 이동. 팔이 멀리 뻗으면 보정은 빠짐. 원본 FBX나 실제 전투의 모션 배정은 변경하지 않음.
- 보정 강도: 같은 비교 도우미 Inspector의 `Jab Correction Strength`. 기본 1, 0은 보정 없음. `Jab Arm Correction` 체크로도 끌 수 있음. 최종 채택 전 비교용 설정이며 Play 중 바꾸면 종료 시 저장값으로 돌아감.
- 3번 오른손 훅도 왼손 가드만 별도로 보정. 3번을 선택한 상태의 `T`는 3번의 보정만 전환하므로 2번 설정은 유지. Inspector의 `Right Hook Guard Correction` / `Right Hook Guard Strength`로 조절하며 기본 강도는 1. 오른손 타격 자세·원본 파일·실제 전투 연결은 바꾸지 않음.
- 4번 오른손 스트레이트도 왼손 가드만 별도 보정. 4번 선택 후 `T`로 해당 보정만 전환. Inspector의 `Right Straight Guard Correction` / `Right Straight Guard Strength`에서 조절하며 기본 강도는 1. 2·3번의 기존 보정은 유지.
- 6번 왼손 훅은 타격 구간의 전방 도달거리만 추가 보정. `T`로 켜고 끈 다음 Space로 다시 재생해 비교. 시작·끝 가드는 같으므로 끝 자세에서 T만 눌러서는 차이가 보이지 않음. `Left Hook Reach Strength` 기본 1, 0은 보정 없음. 팔 길이는 유지하고 팔꿈치가 완전히 펴지지 않게 제한. 실제 게임의 판정 범위 변경은 아님.
- 기본 1배속, 원본 시작~끝 전체 재생. 자동으로 자르거나 콤보로 연결하지 않음. 끝 자세에서 멈춰 볼 수 있음.
- 비교 씬에서만 원본 루트 이동을 켜서 발을 내딛는 동작도 확인. 기존 전투 씬은 계속 Root Motion 꺼짐.
- 속도를 바꿔 보려면 Hierarchy의 `Six punches - keys 1 to 6, Space replay, 0 idle` 선택 → Inspector의 `Playback Speed` 변경. 1이 원래 속도. Play 중 변경은 종료하면 사라짐.
- 이름은 다운로드 순서와 네 설명을 기준으로 붙인 것. 동작 품질·왼손/오른손 용도는 직접 비교한 뒤 최종 확정.
- 다운로드 원본은 그대로 두고 `Assets/Art/Characters/Gojo/Punches/`에 정리된 이름으로 복사. 원본 FBX와 프로젝트 복사본의 SHA-256 일치 확인.

위 비교 씬 제작 당시에는 실제 전투에 여섯 모션을 배정하지 않았음. 이후 별도 `GojoTwoHitSparring`에만 2·4번을 연결했으며, 기존 `GojoSparringPreview`의 단발 표시와 모델·리깅은 유지. 흑섬은 아직 구현하지 않음.

[이번 검사 결과와 실제 자세 이미지](Validation/2026-10-25/GojoPunchReview/README.md): 비교 씬 31개·고죠 전투 37개 항목 통과. 모션의 체감·역할 배정은 직접 확인한 뒤 결정.

[2번 왼팔 보정 시험과 전후 비교](Validation/2026-10-25/GojoJabReview/README.md): 원본과 보정의 정면·사선·측면 비교. 기존 검사 통과는 메시 관통이 없다는 보장이 아니므로 별도 확인.

[3번 왼손 가드 보정과 전후 비교](Validation/2026-10-25/GojoHookReview/README.md): 오른손 훅 유지, 이전에 승인한 2번의 31개 자세 일치 확인.

[4번 왼손 가드 보정과 전후 비교](Validation/2026-10-25/GojoStraightReview/README.md): 오른손 스트레이트 유지, 기존 2·3번의 31개 자세씩 일치 확인.

[6번 왼손 훅 도달거리 보정과 전후 비교](Validation/2026-10-25/GojoLeftHookReview/README.md): 타격 구간만 보정하고 시작·끝 가드, 기존 2·3·4번 유지.

`GojoSparringPreview`에는 네가 승인한 값만 저장: 걷기 기준 속도 5.5, 혼합 시간 0.15초, 펀치 준비 0.18초·회복 0.45초. 실제 이동 속도는 기존 5.5 유지. 원래 `Sparring`/`Prototype`의 준비·회복 값은 변경하지 않음.

## 바로 실행

1. 이 `JujutsuDuel` 프로젝트를 Unity 6000.5.5f1로 열기.
2. Project 창에서 `Assets/Scenes/GojoSparringPreview.unity` 열기.
3. 상단 Play를 누르고 Game 화면 클릭.
4. WASD로 이동, 마우스로 조준, 좌클릭으로 기본 펀치, Shift+좌클릭으로 강화 펀치.
5. Space 대시와 Q/E/F/C는 기존 고죠 조작 그대로. 결과가 뜨면 R로 재시작.

이 씬은 **고죠 모델 전용 테스트 복사본**. 고죠/스쿠나 모델을 바꾸는 캐릭터 선택 UI는 아님. 상대는 기존 자동 접근·펀치 연습 상대이고 아직 캡슐 모습.

`GojoMotionReview.unity`는 조작용이 아니라 대기 → 걷기 → 원본 콤보를 검토하는 씬. Play하면 실제 동작 검사와 자세 이미지 생성이 한 번 실행됨.

## 보존한 것

- 원래 `Sparring.unity`, `Prototype.unity` 파일과 사용자 설정 보존.
- 원래 두 씬의 Player 캐릭터 선택은 Sukuna. `CursedEnergy.cs` 기본값 1000과 Sparring Player의 직렬화 값 1000도 유지.
- 원래 Prototype Player와 Sparring 연습 상대의 직렬화 주력 100은 변경하지 않음. 체력은 기존 100 그대로.
- 새 `GojoSparringPreview`에만 고죠 모델, 가까운 검토용 카메라, Gojo 선택을 연결. 기존 빌드 씬 목록의 순서는 유지하고 새 테스트 씬만 뒤에 추가.
- 다운로드 파일은 내용 변경 없이 이름만 정리. 원래 모델 폴더의 정적 FBX/텍스처도 보존.
- 설치, 패키지 업데이트, 로그인 변경, 유료 API 호출, 공개 배포는 하지 않음.

## 리소스와 실제 확인

| 받은 이름 | 정리한 이름 | 내용 |
| --- | --- | --- |
| 이름 변경된 Idle | `Gojo_Idle_Rigged.fbx` | 모델 + 65개 뼈 + 피부 연결 + 대기 모션 |
| `Walking.fbx` | `Gojo_Walk.fbx` | 같은 65개 뼈 이름, 모델 없는 모션 |
| `Punch Combo.fbx` | `Gojo_Punch.fbx` | 같은 65개 뼈 이름, 모델 없는 2.2초 콤보 |

프로젝트 리소스 위치: `Assets/Art/Characters/Gojo/`.

- Idle: 약 8.333초, 30FPS, 반복.
- Walk: 약 1.033초, 30FPS, 반복.
- PunchCombo: 약 2.2초, 30FPS, 원본 전체는 비반복.
- 모두 Humanoid 모션으로 가져오기 성공. Walk/Punch는 모델의 Avatar를 참조해 재사용.
- 모델은 삼각형 500,000개, 스킨 렌더러 1개. 머티리얼은 원본 Albedo를 사용한 URP Lit 첫 설정이며 최종 PBR 조정은 아님.
- 에디터에서 실제 프레임과 뼈 움직임, 걷기 반복 진행을 확인. 이것은 성능 벤치마크나 안정적 60FPS 보장과는 다름.

## 전투와 모션의 연결

이 절은 기존 `GojoSparringPreview`의 단발 표시 설명. `GojoMotionPresenter`는 화면 표현만 담당. 실제 위치 이동은 기존 `PlayerMotor`, 명중·피해·주력은 기존 `PunchAttack` 담당. 새 2타 씬은 위 절 참고.

```text
PlayerMotor의 실제 이동 → 대기 / 걷기 모션 혼합
PunchAttack의 승인된 공격 → 오른손 단발 구간 재생
기존 공격 준비 종료       → 해당 구간의 타격 자세
기존 복귀 종료            → 대기 / 걷기로 복귀
기존 승패 정지            → 현재 시각 자세도 정지
```

- 캐릭터 Animator의 Apply Root Motion은 끔. 걷기 파일의 이동을 추출하고 적용하지 않아 게임 코드의 이동과 이중으로 이동하지 않음.
- 펀치 원본은 콤보. 원본 파일 자체를 자르거나 덮어쓰지 않고, 0.75~1.066667초의 오른손 타격 구간만 표시. 접촉 기준은 약 0.866667초.
- 이 구간을 테스트 씬의 준비·복귀 시간에 맞춰 평가. 콤보의 나머지 타격은 재생하지 않고 피해도 추가하지 않음.
- 최초 모션 연결 때는 `PunchAttack`에 준비·복귀·경과 시간 읽기 속성을 추가. 이후 2타 시험용으로 공격별 시간 요청과 취소 경로도 추가했으며, 기존 `TryPunch`는 기존 직렬화 시간을 계속 사용. 공격 판정·비용·피해량·범위·벽 검사 로직은 유지.
- 강화 시 실제 오른손 뼈를 따라가는 작은 금색 표시를 켜고, 복귀·정지·비활성화 시 끔. 충돌체는 없음.
- 원래 캡슐용 손과 방향 표시 렌더러는 새 고죠 씬에서만 숨김. 기존 위치 참조와 전투 구성은 삭제하지 않음.

## 아직 남은 부분

- 원본 걷기 한 개를 이동에 재사용. 뒤로는 역재생하고 옆 이동에도 같은 모션을 사용하므로 전용 스트레이프 동작이 아님.
- 기존 이동 속도 5.5m/s에 맞춰 걷기 재생 속도를 조절하지만, 달리기 클립이 없어 빠른 걷기 느낌이나 발 미끄러짐은 수동 평가가 필요.
- 대시·피격·KO·아오/아카 보유·무라사키 합성/발사 전용 동작은 아직 없음. 승패가 나면 새 KO 모션 대신 현재 자세를 멈춤.
- 위 단발 preview의 술식 위치는 기존 앵커 그대로. 이후 별도 `GojoSpellHandsSparring`에만 아오/아카 손 추적과 무라사키 양손 중간 소켓을 추가했으며, 손가락 연기와 최종 시전 모션은 아직 없음.
- 손가락·어깨·헐렁한 바지의 자동 스키닝 품질은 강한 동작에서 추가 검토 필요. Humanoid 유효 판정은 완벽한 변형 품질의 보장이 아님.
- 삼각형 50만 원본을 그대로 시험. 두 캐릭터와 이펙트가 함께 나오는 완성 장면의 FPS, 메모리, 최적화는 미확인.
- 이 카메라·UI·연습 상대 외형은 최종 게임 사양이 아님. 온라인·영역·마허라 등으로 범위를 확대하지 않음.
- 원작 캐릭터의 공개 배포 권한은 확인되지 않았으며 이번 작업은 로컬/비공개 프로젝트 작업.

## 다시 검사하기

Editor 메뉴 `Tools → JujutsuDuel → Gojo`:

1. `1 Import and build motion review`: 이미 있는 리소스는 보존하고 로컬 다운로드를 처음 가져오는 도우미.
2. `2 Run bounded motion review`: 저장된 검토 씬에서 제한된 1회 재생 검사. 종료 뒤 Play를 끝냄.
3. `3 Build Gojo sparring test`: 기존 Sparring을 별도 씬으로 복사. 이미 만든 테스트 씬은 다시 복제하지 않고 열기.
4. `4 Clean placeholders and bind empowered fist`: 고죠 테스트 씬의 표시만 정리.
5. `5 Save approved preview tuning`: 열린 고죠 전투 테스트 씬에 위의 승인된 네 값 저장. 다른 씬을 저장하지 않음.
6. `6 Import six punches and build comparison`: 여섯 펀치 전체 길이 가져오기와 별도 비교 씬 준비. 기존 파일이 원본과 다르면 덮어쓰지 않고 중단.
7. `7 Run bounded six-punch verification`: 비교 씬에서 여섯 모션을 각각 1배속·처음~끝까지 1회 검사하고 Play 종료. 결과와 실제 자세 렌더는 `Logs/GojoPunchReview/`.
8. `8 Enable isolated jab correction trial`: 비교 씬에 2번 전용 시험 보정 설정 저장. 원본 모델·리깅·모션 파일은 보존.
9. `9 Verify jab correction trial`: 31개 원본 자세의 보정 전후, 복원·다른 모션 비영향, 실제 1배속 전체 재생을 검사. 한 번 실행하고 Play 종료. `Logs/GojoJabReview/`에 결과 저장.
10. `10 Enable isolated hook guard trial`: 비교 씬에 3번 왼손 가드 보정 저장. 2번의 설정은 유지.
11. `11 Verify hook guard trial`: 3번 전후 자세와 오른팔 비영향, 원본 복원, 이전 2번 자세의 유지 및 실제 재생 검사. 결과는 `Logs/GojoHookReview/`.
12. `12 Enable isolated straight guard trial`: 비교 씬에 4번 왼손 가드 보정 저장. 2·3번 설정 유지.
13. `13 Verify straight guard trial`: 4번 전후 자세, 오른팔 비영향, 원본 복원, 기존 2·3번 유지와 실제 전체 재생 검사. 결과는 `Logs/GojoStraightReview/`.
14. `14 Analyze original left hook reach`: 6번 원본의 61개 자세와 주먹 전방거리·팔꿈치 각도 분석. 보정을 적용하지 않은 분석 기록.
15. `15 Enable isolated left hook reach trial`: 비교 씬에 6번 전방 도달거리 보정 저장. 2·3·4번 설정 유지.
16. `16 Verify left hook reach trial`: 6번의 도달거리 증가·팔꿈치 굽힘·시작/끝 원본 유지·다른 모션 유지·실제 전체 재생 검사. 결과는 `Logs/GojoLeftHookReview/`.

실제 게임 통합 검사:

```powershell
# 먼저 GojoSparringPreview를 열기
.\Tools\RunPlayVerification.ps1 -Suites GojoAnimation -UnityCli (Get-Command unity).Source
```

원래 Prototype에서는 `Combat`, 원래 Sparring에서는 `PracticeOpponent` 묶음을 실행. 도우미는 새 Play 세션의 첫 평가로 검사하고 종료 뒤 임시 백그라운드 실행 설정을 복원.

최신 CLI가 도메인 재로드 중 `Running managed callbacks` 같은 진행창을 즉시 오류로 반환해, 알려진 로딩 상태만 최대 45초 재시도하도록 보완. 로그인·오류 확인 등 다른 대화상자를 자동으로 닫지는 않음.

기존 AI 검사에 남아 있던 주력 100 가정은 저장된 양쪽 최대 주력을 시작할 때 읽어 비교하도록 수정. 피해·대시/무한 비용을 느슨하게 만든 것이 아니라, 사용자 주력 1000 설정을 게임 쪽에서 되돌리지 않고 재시작 보존을 검사하기 위한 변경.

[검증 결과와 실제 화면](Validation/2026-10-24/GojoAnimation/README.md)
