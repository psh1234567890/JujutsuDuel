# 2026-10-27 게임플레이 검증

대상: Unity6000.5.5f1, `Assets/Scenes/GojoSpellHandsSparring.unity`.
기존 고죠 모델/원본 모션 유지. 실제 키보드·마우스의 수동 조작감 평가와 네트워크 검증은 아님.

## 보관 결과

| 기록 | 결과 | 범위 |
| --- | --- | --- |
| HitReactionLifecycle.json | 20/20 | renderer 지연 연결, 피격 표현/구독/정리 |
| DuelCamera.json | 16/16 | 제한 프레이밍, 휠 줌, 합성 WASD/조준, 원래 카메라 경로 |
| SpellVisualFeedback.json | 71/71 | 공유 투명 잔상/발사 링, 비용/루트 보존, 정리 |
| GojoTwoHit.json | 45/45 | 잽→스트레이트, 주력/입력/상태 |
| GojoSpellHands.json | 40/40 | 실제 손 추적 보유·발사·합성·정리 |
| GojoSpellHandsInput.json | 13/13 | 합성 Q/E/F/이동/대시 입력 |
| PunchFacing.json | 45/45 | 몸 전체 방향 보정과 기존 판정 보존 |
| GameplayRepeat.json | 153/153 | public API 전투10회와 실제 씬 재로드10회 |
| PracticeSession.json | 27/27 | 합성 F1/Esc/버튼 클릭, 정지·재개/타격·유지비 경계/KO·R |
| standalone-visible-latest-vfx.json | 22/22 | 표시된 Windows 개발 실행 파일, 비용/피해/재시작·짧은 렌더 측정 |
| standalone-visible-final.json | 22/22 | UI/일시정지 코드 포함 최종 Windows 개발 빌드, 실제1920×1080 |
| standalone-visible-1024x768.json | 21/22 | 추가4:3 탐색. FHD고정 조건1개 실패, 나머지21개/오류0 |

앞의7묶음은250개, 반복검사는153개, 일시정지27개. 별도 런의 재검사를 합쳐 고유 검사 수를 부풀리지 않는다.
실행 파일의22개는 Editor검사와 별개다. 모든 보관 JSON은 검사 당시 로컬 Logs에서 복사한 결과다.

## 주의할 해석

- 첫 투명 아오 잔상의 청록색이 동일 코드 warm 재검사에서는 정상 파란색/투명 꼬리로 바뀐 것을 실제 PNG로 확인. 비동기 셰이더 첫 사용 임시 표시와 일치하지만 유일한 원인으로 단정하지 않는다.
- VFX 검사 자체는 적을 향해 쏘지 않는다. 피해값은 별도 전투검사와 실행 파일 검증으로 구분한다.
- 10회 반복은 한 개의 모션 그래프·고유 타격ID·활성 효과 정리를 확인했으며, 전체 힙 메모리 누수가 없다는 증명은 아니다.
- 실행 파일은1920×1080, RTX4060/Ryzen7500F, uncapped Mono 개발 빌드. 약405/395/398회의 실제 카메라 콜백을 관측했으나 모니터 표시FPS·GPU 완료 시간·노트북 결과는 아니다. 이전 새벽 약650 측정과 시스템 부하가 같지 않아 직접 A/B 비교하지 않는다.
- UI 전 `pre-ui-build.json`은 오류0/경고493, 현재 UI 포함 `latest-build.json`은 오류0/경고495. 다수는 패키지 compute shader variant 경고. 패키지 제거/설치/업데이트로 숨기지 않았고 모든 경고가 무해하다고 판정하지 않았다.
- 일시정지의27개 기능 검사는 Editor Play 기준이며, 합성 입력과 실제 EventSystem 이벤트 경로를 사용했다. UI 추가 후 기존250개/반복153개도 재통과했다.
- 최신 실행 파일: `Build/Gameplay-20261027-20261027-114126-3bdf44/JujutsuDuel.exe`. 최종 표시된1920×1080 창22/22 통과/오류0. 약657/652/652 카메라 콜백/초이며 시스템 부하가 다른 이전 런과 직접 A/B 비교하지 않는다.
- 추가1024×768은 FHD 전용 검사 조건1개 때문에 전체 passed=false를 그대로 보존했다. 실제 HUD 렌더에서 잘림·겹침은 없었지만4:3 전체 회귀/일시정지창 테스트 통과로 확대하지 않는다.

## 조작 안내와 일시정지

F1 또는 Esc로 일시정지/조작 안내를 열고, 같은 키 또는 Resume 버튼으로 같은 전투 상태에서 재개한다.
우하단 Q/E/F 상태가 생성/보유/발사 상태와 보유 중 펀치 차단을 표시한다. 기존 HP/주력 HUD와 원본 모델은 유지했다.

`PracticeControls/`의3장 PNG는 실제1920×1080 Game 렌더. 독립 검토에서 읽힘·겹침·잘림/C키 포함/보유 상태 구분 통과.
`standalone-1920x1080.png`는 최종 실행 파일의 실제 UI 포함 렌더다.
Time.timeScale·AudioListener.pause는 Unity 전역이므로 여러 additive 씬의 독립 정지는 지원한다고 주장하지 않는다.

## 보호한 원본

`Assets/Art/Characters/Gojo/Gojo_Idle_Rigged.fbx` SHA256:
`3CA63F294C348B7D04E35F99C386061DE5BB4BC0D8C3CC23E28A7081E2F61F04`

작업 전 씬/코드 및 UI추가 전 씬은 로컬 `Backups/`에 보존. 새 모델/손 수리/유료 API/멀티플레이/공개 배포/Git push 없음.
