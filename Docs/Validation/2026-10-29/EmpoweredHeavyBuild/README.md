# 강화 오른손 포함 Windows 실행 검증

2026-10-29 / Unity6000.5.5f1 / Windows64 Mono Development / 이 PC의 실제 표시된 게임 창.

현재 실행 파일: `Build/EmpoweredHeavy-20261029-103600-fe54a9/JujutsuDuel.exe`.

`build.json`: Succeeded, 오류0, 경고485,27.15초,243842293bytes, buildSceneOrderChanged=false.

## 실제 검사

`Standalone/summary.json`, 해상도별 JSON/원시 로그를 보존한다.

| 창 크기 | 검사 | 실패 | 관리 런타임 관측 오류 | 종료코드 |
| --- | ---: | ---: | ---: | ---: |
| 1920×1080 | 312 | 0 | 0 | 0 |
| 1280×720 | 312 | 0 | 0 | 0 |
| 1024×768 | 312 | 0 | 0 | 0 |

모든 completed/passed=true. 같은312개 주장을 세 화면 크기에서 반복했으며936개 고유 게임플레이 시나리오는 아니다. 이전286개에 강화 오른손·재시작·캡처 등26개 주장을 추가했다.

신규 범위: 원본 강한 오른손 클립2초·2배/0.55접촉/1.4복귀 설정, 네 방향의 정면 오른손/전신 루트 회전, 오른손 표시, 주력20·단발·빗나감, 일시정지 중 자세·전투 시간 정지, 실제35피해와 접촉 시점, 전체 소스 복귀, 실제 씬 재로드 뒤 새 상태. 기존2타·시전·후속 표시·설정·UI glyph/rect·리셋 검사도 유지한다.

FHD 실제 타격 시간 약0.55061초 / 준비0.55초. 네 방향 정면 오차 약0.48/0.40/0.18/0.52도. 화면은 네 번 빗나간 강화20비용 뒤 한 번 실제 강화20비용을 써 주력900, 상대HP65인 시점이다.

공개 게임 API와 실제 프레임/물리/본 위치를 사용한다. 물리 마우스·키보드나 사람의 조작감 검사로 바꾸어 말하지 않는다. 정상 실행에는 QA가 설치되지 않으며 명시적 `--gameplay-qa-report=` 개발 인수에서만 자동 검사/종료한다.

## 실제 타격 화면

![FHD](heavy-contact-1920x1080.png)
![4대3](heavy-contact-1024x768.png)

추가 원시 캡처는 `Logs/EmpoweredHeavyBuild-20261029/QA-First/*-captures-*/`에 있다. 두 위 화면은 직접 열어 확인했다.

## 보존과 한계

`protected-hashes.json`: 씬·기본/강화 모션·판정 코드·임시 음향 코드·원본 모델/FBX9개가 시작과 같다. `file-hashes.json`: 새 실행 파일, 관리 DLL, level0와 이번 빌드/QA 도구의 SHA256. 공통 exe 런처 해시만으로 내용의 동일성/최신성을 판단하지 않는다.

빌드 경고485개는 해결/억제하지 않았다. 원시 플레이어 로그에 D3D12 info-queue 조회 실패와 종료 시 약0.6MB 네이티브 할당 진단이 남는다. 관리 로그 오류0은 모든 드라이버/네이티브 메시지 부재나 누수 없음의 보장이 아니다. 음향 장치 청취, 긴 대전, 노트북/학교PC, 흑섬, 새 모델, 온라인은 검사하지 않았다.

## 재실행

새 빌드를 만든 뒤 프로젝트 루트 PowerShell에서:

```powershell
.\Tools\RunStandaloneGameplayQa.ps1 -BuildReport 'Logs/EmpoweredHeavyBuild-20261029/latest-build.json' -ReportDirectory 'Logs/EmpoweredHeavyBuild-20261029/QA-Repeat'
```

항상 새 출력 폴더를 사용한다. Assets가 빌드보다 새로우면 검사기가 거절하므로 다시 빌드한다. 이 명령은 플레이용 런처가 아니라 자동 검증용이다.
