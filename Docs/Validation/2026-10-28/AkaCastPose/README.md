# 아카 시전 자세 1차 검증

구현·한계·보존 경로는 [체크포인트](../../../Handoff/2026-10-28-AkaCastPose.md).

## 최종 위치 조정 뒤

| 보고서 | 결과 | 확인 범위 |
| --- | --- | --- |
| Editor/AkaCastPose.json | 41/41 | 실제 팔/손목/가슴, 생성·보유·즉시 발사·복귀, 이동·대시, pause/KO, 양손 독립, 같은 프레임 입력, opt-out, 해제/재활성화, 자원 거절, 실제 피해, 재로드9회 |
| Editor/AoCastPose.json | 31/31 | 기존 아오 표시·손목/가슴·우선순위·재로드 유지 |
| Editor/GojoSpellHands.json | 40/40 | 손 소켓·단위 배율·기존 피해·합성/보유·벽·재시작 |
| Editor/GojoSpellHandsInput.json | 13/13 | 실제 Input System Q/E/F/마우스 입력 경로 |

4묶음125개, completed=true/실패0/관측 오류0. 원본은 `Logs/AkaCastPose-20261028/FinalPoseTuned/`.

## 위치 조정 전의 추가 회귀 검사

같은 런타임 소스에서 실행했으며 이 뒤에는 현재 씬의 아카 보유/발사 위치만 조정했다. 아래5묶음은 최종 위치로 재실행한 결과가 아니다.

| 보고서 | 결과 |
| --- | --- |
| BeforeOffsetTune/GojoTwoHit.json | 45/45 |
| BeforeOffsetTune/MovementTransitions.json | 20/20 |
| BeforeOffsetTune/PunchFacing.json | 45/45 |
| BeforeOffsetTune/PracticeSession.json | 27/27 |
| BeforeOffsetTune/PracticeRestart.json | 14/14 |

추가151개, 실패0/관측 오류0. 원본 `Logs/AkaCastPose-20261028/Regression/`.
고유9묶음276개지만 중복 재실행이나 다른 시점의 빌드 결과는 더하지 않는다.

## 화면과 측정

- `aka-creating.png`/`aka-holding.png`/`aka-releasing.png`/`aka-recovering.png`/`dual-holding.png`: 최종 좌표에서 실제 Play Game 화면. 임시 정면 관찰 카메라를 썼고 종료 시 복원했다.
- 아카 손목의 실제 중지 방향과 전방 dot1, 손바닥과 안쪽 방향 dot1을 확인했다. 손가락 개별 연기/정확한 수인 확인은 아니다.
- 양손 보유의 가슴 회전 차이 약2.11도, 프레임별 비누적. 다른 손 생성/발사가 기존 손의 구체와 팔을 덮어쓰지 않음을 확인했다.
- 생성25/추가 발사0, 실제40피해1회와 기존 대시10 주력. 팔이 올라갈 때까지 발사를 지연시키지 않는다.
- `setup.json`/`tuning.json`은 씬 opt-in과 최종 저장 좌표 및 조정 전 사본 경로다.

Editor에서 API로 요청한 단계별 검사와 별도 Input System 입력 검사를 구분한다. 사람의 조작감 승인, 모든 메시 관통, 완전한 발접지, 노트북 FPS, 실제 스피커 청취, 새 실행 파일 검증은 하지 않았다. 모델·모션 FBX는 그대로다.

## 제외한 실행

첫 아카41개와 위치 조정 전 반복 검사는 중복 합산하지 않는다. Edit 모드 동적 평가의 문자열 변환 오류로 좌표 적용에 실패한 뒤 시작했다가 중단한 `FinalPose/` 결과 역시 제외한다. 컴파일된 메뉴로 좌표 적용을 확인하고 실행한 `FinalPoseTuned/`만 위 최종4묶음이다.

이번 시제품은 Editor Play 전용. 기존 exe에는 새 아오·아카 연출이 포함되지 않는다. 새 빌드·무라사키 새 모션·손 수리·새 모델·설치/업데이트·유료 API·온라인 배포·Git push는 없다.
