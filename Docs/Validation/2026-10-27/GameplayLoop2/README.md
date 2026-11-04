# 게임플레이 반복 개선2 검증

대상은 Unity6000.5.5f1의 `Assets/Scenes/GojoSpellHandsSparring.unity`다.
원본 V1 모델/모션을 유지한 로컬 연습 게임이며 새 스쿠나 모델·멀티플레이 검증은 아니다.

## 최신 실행 파일

`FinalNative/build.json`:

- `Build/Gameplay-20261027-20261027-174155-4fa287/JujutsuDuel.exe`
- Windows64 Mono 개발 빌드, 성공/오류0/경고485,19.22초.
- 빌드 씬 순서 변경 없음. 경고는 기존 `com.unity.ai.inference`2.6.1 패키지 셰이더에서 남은485개다. 억제/패키지 캐시 수정은 하지 않았다.

| 최신 보고서 | 결과 | 직접 확인한 범위 |
| --- | --- | --- |
| FinalNative/1920x1080.json | 178/178 | 실제 FHD, 아래 전투·설정·재시작·일시정지·UI 경계 |
| FinalNative/1280x720.json | 178/178 | 실제720p, 동일 경로 |
| FinalNative/1024x768.json | 178/178 | 실제4:3, 동일 경로 |

각각 completed/passed=true, 런타임 오류0. 고정FHD 조건을 지워 통과시킨 것이 아니라, 요청한 크기와 실제 Screen 크기를 비교한다.
기존109개 실행 파일 보고서는 폴더 최상위에 첫 프레임 설정 단계의 역사 자료로 남겨 두었다. 현재 AI 선택·연습 재시작까지 포함한 것은 `FinalNative/`다.

## 실행 파일에서 한 일

- 실제 켜진 연습AI: 고정표적에서 자율 이동/타격 없음 → 대전 복귀 유예 → 일반20피해 → 고정표적으로 예약타 취소.
- 고정표적/120제한 선택,HP80/주력950/아오·아카 보유 상태로 일시정지. 실제 설정된 `RESTART ROUND`의 callback 호출.
- 중복 로드·로드 중 재개 거절, 새 라운드1회/HP100/주력1000/이전 술식 소멸/120 및 고정표적 선택 유지. QA가 측정 목적으로 설정을 바꾸기 전에 유지 상태 검사.
- 기존 일반 잽→스트레이트2회 각20피해/주력0. 보유 중 펀치 거절, 아오·아카 각25소모, 합성 추가소모0, 무라사키80피해.
- 결과 후 기존 재시작도 실제 씬 로드. 일시정지는 시간·체력·주력·보유 자세를 유지하고 재개한다.
- 실제 활성 TMP 글리프/Rect/screen 경계와 캡처 검사. `paused-1920x1080.png`, `paused-1024x768.png`는 도구로 직접 열고 독립 시각 검토에서 잘림/버튼 겹침 없음을 확인한 최신 화면이다. 사람이 플레이해 승인한 기록은 아니다.

Native 검사에서 버튼 callback은 실제 UI에 연결된 listener를 호출한 것이다. 포인터 히트테스트는 아래 Editor 합성 입력 검사에서 별도로 확인했다. 물리 마우스/키보드의 사람 조작감 승인으로 확대하지 않는다.

## 최신 FHD의 짧은 렌더 측정

RTX4060/Ryzen7500F, 각1초 정착+3초 카메라 렌더 callback 측정.

| 설정 | callback/초 | 간격p95 | 33ms 초과 로직 프레임 |
| --- | ---: | ---: | ---: |
| DisplaySync | 165.00 | 6.33ms | 0 |
| 60 제한 | 60.00 | 16.93ms | 0 |
| 120 제한 | 119.98 | 8.60ms | 0 |
| Unlimited | 668.59 | 1.70ms | 0 |

모니터 실제 표시율/GPU 완료시간/오디오 장치/전력/온도/노트북 성능은 측정하지 않았다.
다른 시각에 했던 이전 측정과 직접 A/B 비교하거나 기존 렉의 원인·해결을 확정하지 않는다.

## Editor 검사

`FinalEditor/`에 실제 로그 사본을 보관한다. 반복 실행을 합쳐 고유 검사 수를 늘리지 않는다.

| 묶음 | 검사 수 | 내용 |
| --- | ---: | --- |
| GojoTwoHit | 45 | 2타/주력/입력/상태 |
| GojoSpellHands | 40 | 손 추적·보유·합성·발사 |
| GojoSpellHandsInput | 13 | 합성 Q/E/F 및 이동·대시 입력 |
| PunchFacing | 45 | 몸 전체 정면 보정/판정 |
| DuelCamera | 16 | 상대 프레이밍·줌/기존 경로 |
| HitReactionLifecycle | 20 | renderer/알림 구독·정리 |
| SpellVisualFeedback | 71 | 잔상·발사 링·비용/루트 보존 |
| GameplayRepeat | 153 | 10회 전투와10회 실제 씬 재로드 |
| PracticeSession | 27 | 실제 합성 Esc/F1/버튼 클릭, 정지·재개/KO |
| FramePacing | 23 | 네 모드/설정 유지·복원/외부 override |
| OpponentOptions | 24 | 실제 합성 버튼/AI 프레임·예약타 취소 |
| PracticeRestart | 14 | 실제 합성 재시작 클릭·R/같은 프레임 중복 요청 |
| PracticeRestartUnavailable | 12 | 실제 buildIndex=-1 임시 씬의 실패 요청/피해 유지/재개/정리 |

별도 해상도 인수 파서 `QaResolution.json`23/23. 부분/중복/잘못된 인수는 거절한다.
예전 `Sparring`의 후속 회귀는 `LegacyPracticeOpponent.json`28/28, 실제 R 재로드3회다.
재시작의 독립 소스 검토도 완료했고 새 차단 결함은 발견하지 못했다. 실패분기는 실제로 미등록 임시 씬을 만들어 pause/Fighting조건을 충족한 요청2회가 모두false인지 확인했다. HP93/89와 피해수신이 유지되고 재개가 가능했으며, 실제 sceneLoaded0/임시객체0/원래기기·컨트롤러·씬/FBX해시 복원도 통과했다. 엔진 내부 예외·null반환을 강제로 유발한 검사는 아니다.
실제 FHD/4:3 화면과178개 보고서의 독립 읽기 전용 검토도 통과했다. '연습 재시작1회'는 해당 시나리오의 값이며, 전체 native검사에는 이후 KO재시작2건도 별도로 포함한다.

## 재현

현재 로컬 빌드가 Assets보다 오래되지 않았을 때 프로젝트 루트 PowerShell에서:

```powershell
.\Tools\RunStandaloneGameplayQa.ps1
```

표시된 실행 파일을 한 개씩 열어 새 `Logs/GameplayLoop2-20261027/Matrix-*`에 기록하고 자동 종료한다.
실행 파일은 로컬 `Build/` 안의 JujutsuDuel만 허용하며, 오래된 빌드/잘못된 경로/기존 출력 덮어쓰기를 거절한다.
종료코드도0이어야 한다. 이 조건을 추가한 뒤 FHD178/178·오류0·종료코드0의 실제 재실행으로 도구를 검증했다. `FinalNative/harness-exit-code-summary.json`.
검사 도구의 거절 조건은 `Tools/VerifyStandaloneQaGuards.ps1`로 별도7/7통과했다. 중복해상도/프로젝트밖빌드보고서/실패빌드/오류있는빌드/다른씬/오래된빌드의 실제 거절과 테스트실행파일 추가시작0을 확인했다. 기록은 `StandaloneQaGuards.json`. 테스트fixture만 새 Logs폴더에 만들고 원래 소스/빌드의 timestamp는 바꾸지 않았다.
Unity Editor 종료·설치·로그인·유료 API·Git push는 하지 않는다.

원본FBX SHA256: `3CA63F294C348B7D04E35F99C386061DE5BB4BC0D8C3CC23E28A7081E2F61F04`.
QualitySettings SHA256: `231535DCFDCDF9FE8EED24CD1D5891696CFF9CB526FBF80A463AE2D815065329`.
전후 동일. 기존 씬·원본파일과 관련 없는 사용자 변경을 삭제하거나 되돌리지 않았다.
