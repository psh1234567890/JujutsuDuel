# 세 시전 연출 Windows 실행 파일 검증

구현·경로·보존 사항은 [체크포인트](../../../Handoff/2026-10-28-SpellCastsBuild.md).

## 빌드

`build.json`: `Build/SpellCasts-20261028-155103-949345/JujutsuDuel.exe`.
Unity6000.5.5f1/Windows64 Mono 개발 빌드. 성공/오류0/경고485,27.38초, 현재 연습 씬1개, 빌드씬 순서 불변. 기존 빌드는 덮어쓰지 않았다.
새 QA 코드를 포함한 실제 Player 컴파일을 통과했다. Editor 스크립트 컴파일도 오류0/경고0이지만, 이것을 Player 빌드 경고0으로 바꾸어 표현하지 않는다.

## 표시된 실행 파일

| 보고서 | 결과 | errors | 종료코드 |
| --- | --- | --- | --- |
| Native/1920x1080.json | 224/224 | 0 | 0 |
| Native/1280x720.json | 224/224 | 0 | 0 |
| Native/1024x768.json | 224/224 | 0 | 0 |

세 실행 모두 completed/passed=true. 같은224개를 해상도별로 반복했으므로 고유672개로 세지 않는다. `native-fhd-summary.json`/`native-other-summary.json`에는 종료코드와 원본 경로가 있다. 원본은 `Logs/SpellCastsBuild-20261028/Native-FHD-First/`와 `Native-Other-Final/`.

검증 내용: 세 시전 opt-in, 생성/보유/즉시 발사/복귀, 합성 시 수렴 링2개와 정리, pause 단계·뼈 고정, 재로드 초기화, 기존 주력/피해·기본2타·이동타격, UI·프레임/상대 선택·라운드 재시작. 실제 Player 내부 public API를 사용하는 자동 검사다. 사람의 물리 키보드/마우스 플레이 승인을 뜻하지 않는다.

## 캡처

`native-1920x1080-casts-*.png`는 새 시전의 실제 네이티브 화면이다. `native-1024x768-murasaki-holding.png`도 실제4:3 창에서 촬영했다. FHD 및4:3의 캐릭터·술식·HUD가 표시되는 것을 직접 열어 확인했다. QA는 정상 플레이 카메라를 사용하며 관찰용 정면 카메라로 바꾸지 않았다.

원본 보고서의 `captures`에는 각 해상도의 전체 이미지 경로가 있다. 캡처 성공과 glyph 경계 확인을 전체 동작의 자연스러움·모든 메시 관통·정확한 손가락 수인 평가로 확대하지 않는다.

## 렌더 측정과 한계

원본의 `phases`는 무제한 대기/이동타격/양손/무라사키 보유와 네 프레임 모드의 카메라 callback·playerloop 간격을 기록한다. FHD 대기10초에서 카메라 callback 약354.9회/초, 중앙값2.917ms/P95 4.308ms, playerloop33.333ms 초과0. 같은 실행의60/120 제한은 각각약59.99/119.94회/초였다.

RTX4060/Ryzen5 7500F의 짧은 관측이며 모니터 표시FPS·GPU 시간·통제된 A/B 비교·동아리 노트북이나 장시간 대전의 성능 보증이 아니다. 오디오 장치 청취도 검사하지 않았다.

로그에는 D3D12 info queue 조회 실패 메시지가 남아 있지만 세 실행의 관측 런타임 오류는0이며 정상 종료했다. 빌드 경고485개도 해결했다고 주장하지 않는다.
최종 상태는 `editor-final.json`/`scene-final.json`/`console-final.json`, 소스·실행 파일 해시는 `file-hashes.json`이다. Play정지·background=false·씬dirty=false, Console 오류0/현재 경고40을 확인했다. 수집 버퍼의 누적 경고581은 현재 경고40과 별개다. 기준씬은 시작 사본과 동일하며 검사 게임 프로세스는 남아 있지 않다.

## 재실행

프로젝트 루트에서 새 출력 폴더를 지정한다:

```powershell
.\Tools\RunStandaloneGameplayQa.ps1 -Resolutions 1920x1080,1280x720,1024x768 -BuildReport 'Logs/SpellCastsBuild-20261028/latest-build.json' -ReportDirectory 'Logs/SpellCastsBuild-20261028/Native-Recheck-새이름'
```

이 명령은 자동 검사 뒤 게임창을 닫는다. 일반 플레이는 위 exe를 인수 없이 직접 실행한다. 소스가 빌드보다 새로워졌다면 검사 도구가 거부하므로 먼저 새 빌드를 만든다. 이전 보고서나 빌드는 덮어쓰지 않는다.
