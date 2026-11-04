# 연습 씬의 프레임 설정

`GojoSpellHandsSparring`에서 F1/Esc → FRAME PACING 버튼 클릭.

| 표시 | 설정 | 의미 |
| --- | --- | --- |
| DISPLAY SYNC | vSync1 / target-1 | 기본. 모니터 동기화에 맞춤. 특정FPS 고정 보장 아님 |
| 60 FPS LIMIT | vSync0 / target60 | 최대60을 목표로 렌더링 |
| 120 FPS LIMIT | vSync0 / target120 | 최대120을 목표로 렌더링 |
| UNLIMITED | vSync0 / target-1 | 제한 없음. 비교 측정용으로 주로 사용 |

버튼은 위 순서로 순환한다. 일시정지 중 바꿔도 전투 시간은 그대로 멈춰 있다.
선택은 같은 실행/Play 세션의 라운드 재시작(일시정지 메뉴 또는 결과 후 R)에 유지되지만 프로그램 종료 후 저장하지 않는다.
원본30fps 모션 파일의 프레임수·재생 속도나 전투의 피해/주력 비용을 바꾸는 설정이 아니다.

PC에서 DISPLAY SYNC를 기본으로 둔 근거는 [Unity targetFrameRate 공식 문서](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/Application-targetFrameRate.html)다.
VSync가 켜져 있으면 숫자 targetFrameRate는 무시되므로 설정 두 개를 함께 관리한다.
컨트롤러를 끌 때 적용했던 쌍이 그대로면 이전 설정으로 함께 복원하고, 다른 코드가 하나라도 바꿨으면 외부 설정을 유지한다.

## 실제 확인한 범위

2026-10-27 RTX4060/Ryzen7500F의 표시된1920×1080 개발 실행 파일:
앞선 UI 빌드의 각1초정착+3초 구간에서 실제 메인카메라 콜백 약165/60/120/669회/초. 구간33ms 초과 로직 프레임0.
1024×768/1280×720/1920×1080에서 각각178개 QA 검사 통과, 관측 런타임 오류0. 첫 프레임 설정 단계의109개 기록은 별도로 보존한다.
보고서: `Docs/Validation/2026-10-27/GameplayLoop2/`.

카메라 콜백은 모니터가 실제 제시한 프레임이나 GPU 완료시간이 아니다.
모든PC에서 이 속도를 내거나 기존 렉이 해결됐다는 주장도 아니다. 노트북에서는 같은 실행 파일로 별도 측정해야 한다.
프레임 제한은 성능이 부족한PC를 목표FPS 이상으로 빠르게 만드는 기능이 아니다.

## 같은 실행 파일로 다시 검사

Unity 프로젝트 루트의 PowerShell에서:

```powershell
.\Tools\RunStandaloneGameplayQa.ps1
```

최근 성공한 로컬 Windows 개발 빌드만 실행한다.1920×1080→1280×720→1024×768을 한 창씩 표시하고,
새 Logs 폴더에 검사·카메라 렌더 측정·화면을 남긴 뒤 테스트 실행 파일이 종료된다.
게임을 사람 대신 자동 조작하는 opt-in QA이므로 실제 플레이 중인 창과 별개다. Unity Editor를 닫거나 설치하지 않는다.
