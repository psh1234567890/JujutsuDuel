# 무라사키 1차 시전 연출 검증

구현·한계·보존 경로는 [체크포인트](../../../Handoff/2026-10-28-MurasakiCastPose.md).

## 최종 Editor Play 결과

| 보고서 | 통과 | 범위 |
| --- | ---: | --- |
| Editor/MurasakiCastPose.json | 39/39 | 합성·양손·손목 보간·링 수렴·보유·즉시 발사·복귀·비용/피해·pause/KO·우선순위·opt-out·재로드7회 |
| Editor/AoCastPose.json | 31/31 | 기존 아오 시전·손목/가슴·수치·정리 |
| Editor/AkaCastPose.json | 41/41 | 기존 아카·양손 독립·수치·정리 |
| Editor/GojoSpellHands.json | 40/40 | 기존 소켓·보유/합성/발사·벽·실제 피해 |
| Editor/GojoSpellHandsInput.json | 13/13 | 실제 Input System 입력 Q/E/F/마우스 |
| Editor/GojoTwoHit.json | 45/45 | 잽→스트레이트·콤보·피해/주력 |
| Editor/MovementTransitions.json | 20/20 | 이동타격·대시 경계 |
| Editor/PunchFacing.json | 45/45 | 몸 전체 방향·정면 판정 |
| Editor/PracticeSession.json | 27/27 | 일시정지·재개·입력·KO |
| Editor/PracticeRestart.json | 14/14 | 실제 라운드 재시작 |

최종 손목 보간 소스에서 고유10묶음315개 통과, 모두 completed=true/실패0/관측 런타임 오류0. 컴파일 오류0/경고0.
최종 Unity Console 오류0이며 기존 Account API 접근30초 초과 경고1개는 남는다. Pipeline 버퍼의 누적 경고 수76은 반복 계정 경고 및 이미 Edit 모드라는 안내 등을 포함하며 현재 Console 경고 수1과 별개다. 로그인 변경은 하지 않았다.
원본은 `Logs/MurasakiCastPose-20261028/Final/`. 첫36개 및 손목 보간 전 회귀 결과는 중복 합산하지 않는다.
Unity Test Runner 실행 수, 사람의 대전 횟수, 새 빌드 검증 수를 뜻하지 않는다.

## 직접 측정한 것

- 기존 재료 각25주력, 합성/발사 추가0. 실제 무라사키 명중은 HP100→20/피해 알림1회/유효 공격ID, 주력950을 유지했다.
- 합성 약0.061초에서 이전 손목과의 차이가 왼손약14도/오른손약10.8도. 보유 손가락 축의 위쪽 dot1이며 손바닥은 서로 안쪽을 향한다. 개별 손가락 수인 검사가 아니다.
- 두 수렴 링과 중심 간 거리의 합 약0.580m→0.121m. 링2개는 시각용으로 충돌체가 없고, 보유/발사/취소/disable/KO에서 제거된다.
- 보유 손 간격 약0.65m→0.31m, 가슴 회전 약1도로 비누적. actor root는 시전 연출이 직접 이동·회전시키지 않는다.
- 실제 씬 재로드7회에서 체력100/주력1000/중립 표시/임시 링0으로 복원했다.

## 화면과 한계

`murasaki-fusing.png`/`murasaki-holding.png`/`murasaki-releasing.png`/`murasaki-recovering.png`는 최종 소스의 실제 Play Game 캡처다. 임시 관찰용 카메라로 촬영하고 종료 때 원래 상태를 복원했다.

단계 검사는 public API로 요청한 실제 Play/뼈 관측이며 별도 입력 묶음은 Input System 이벤트를 사용한다. 모든 메시 관통, 완전한 발접지, 영상 전체 자연스러움, 실제 사용자의 조작감 승인, 노트북 FPS, 스피커 청취를 확인한 것은 아니다. 원본 모델·모션·손가락/리깅은 그대로다.

이번 시제품은 Editor 전용. 기존 exe에 새 아오·아카·무라사키 연출이 포함되지 않는다. 새 모델·손 수리·패키지 설치/업데이트·유료 API·새 빌드·멀티플레이·공개 배포·Git push는 없다.

## 안전 종료

`setup.json`은 씬 opt-in과 수정 전 사본 경로다. 최종 상태는 `editor-final.json`/`scene-final.json`/`console-final.json`에 보관한다. 검사 후 남은 dirty 씬은 메모리 사본과 내용차이0을 확인하고 현재씬만 저장했다. Play는 정지하고 background 실행은 원래 꺼짐 상태로 복원했다.
