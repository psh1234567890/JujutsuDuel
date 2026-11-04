# 고죠 V2 리타게팅 시험 — 2026-10-25

## 현재 결과

새 `Gojo_v2_Idle_Rigged.fbx`를 별도 폴더/씬으로 가져왔다. **새 Idle + 기존 Walk/잽/스트레이트 재사용은 실제 Play에서 확인.** 기존 모델/씬을 교체하거나 원본 모션을 덮어쓰지 않았다.

실행: `Assets/Scenes/GojoV2RetargetSparring.unity` → Play → Game 화면 클릭. 기존 WASD/마우스/대시/좌클릭 2타/Shift 강화/고죠 Q/E/F/R 유지. 새 씬 안에는 V1 모델을 비활성으로 보존했고 V2만 활성이다.

## 손가락 제한 — 미해결

이번 새 다운로드는 **원본 FBX 기준 33관절**, 기존 다운로드는65관절이다. 새 파일에 있는 손가락 이름은 양손 Index1~4뿐이며, Index4는 끝단이다. Humanoid에서 매핑되는 손가락 관절은 양손 검지3마디씩 **6개**이고 스킨에도 이6개가 연결된다. 엄지/중지/약지/소지를 독립 조작할 뼈는 이 파일에 없다.

따라서 기본 전투 동작이 재생된다는 것과 정교한 손가락 수인을 만들 수 있다는 것은 다르다. V2 리깅 검사의 전체30손가락 관절 기준 두 항목은 실제로 실패했다. 이 기준을6으로 낮추거나 모두 통과한 것으로 처리하지 않았다. 원인이 Mixamo의 LOD 선택/자동 리깅 결과/내보내기 중 무엇인지는 확정하지 않았다. 앞선 UI에는65가 표시됐지만 실제 파일이33인 만큼, 손가락 연출 전에는 별도 확인이 필요하다.

## 파일과 변경 범위

- 다운로드 원본 유지: `C:\Users\USER\Downloads\Gojo_v2_Idle_Rigged.fbx`.
- 동아리 보관본: `C:\Users\USER\Desktop\01_학교_입시_오늘끝_묶음\생기부\outputs\동아리\동아리 게임\02_Mixamo_다운로드\고죠_v2\Gojo_v2_Idle_Rigged.fbx`.
- Unity 자산: `Assets/Art/Characters/GojoV2/`. 세 FBX 사본 SHA256은 동일하며 [setup.json](setup.json)에 기록.
- 새 모델 고유4K albedo를 URP Lit에 연결. 기존과 같은 smoothness0.25/metallic0. 최종 PBR/노멀/거칠기 조절은 아님.
- 자체 Humanoid Avatar 유효, 새 Idle은30fps/약8.33초. 기존 Walk/02_LeftJab/04_RightStraight와 컨트롤러를 공유하며 이들의 Avatar/가져오기 설정은 수정하지 않음.
- 새 씬에서 기존 모션/승인된 가드 보정/전신 방향/손 추적/강화 표시를 V2 뼈에 연결. 기존 씬은 저장 변경하지 않음.
- 게임 런타임 스크립트 변경 없음. 새 Editor 설정 도우미와 검증 파일 추가. 검증 도우미3개는 V2 씬 경로 허용/재시작 대상 일반화. 기존2타 검사에서 비활성 보존된 V1의 옛 표시 컴포넌트도 찾도록 includeInactive만 추가.
- 작업 시작 때 확보한 기존 Assets/패키지 **272개 파일 SHA256 모두 일치**. [기준 목록](preservation-before.json), [보존 결과](preservation-result.json).
- 새 씬만 빌드 목록 마지막에 추가. 새 실행 파일 빌드/설치/업데이트/로그인/유료 API/push 없음.

## 실제 확인

| 묶음 | 결과 | 자료 |
| --- | ---: | --- |
| V2 Avatar/리타게팅/표시/관절 검사 | 15중13 통과, 손가락 기준2 미달 | [rig-playtest.json](rig-playtest.json) |
| 실제 변형 메시 바닥 위치 | 1/1 | [ground-probe.json](ground-probe.json) |
| 전신 방향/실제 좌클릭/복귀/KO | 45/45 | [facing-playtest.json](facing-playtest.json) |
| 기존2타 전투 회귀 | 45/45 | [two-hit-playtest.json](two-hit-playtest.json) |
| 손 추적 술식/피해/비용/벽/KO/재시작 | 40/40 | [spell-hands-playtest.json](spell-hands-playtest.json) |
| 실제 Q/E/F 입력 | 13/13 | [spell-input-playtest.json](spell-input-playtest.json) |

바닥 메시의 최저점은 y약0.03815, Player y약0.04로 차이 약1.85mm. 사진의 그림자 간격만 보고 추가로 모델을 내리지 않았다. 발목 뼈 피벗과 신발 바닥은 같은 지점이 아니며, 실제 변형 메시를 BakeMesh로 확인했다. 추가 높이 보정은 없음.

### 중간 실패도 보존

- 새 씬/자산 생성 뒤 설정 보고서 JSON에 Vector3를 그대로 넣어 normalized 순환 참조 예외 발생. 씬 생성은 끝난 상태였고 보고서만 실패. x/y/z 숫자로 수정하고 기존 씬을 재작성하지 않고 보고서 생성.
- 기존2타 검사의 첫 회는4개 확인 후 비활성 V1 아래의 옛 표시 컴포넌트를 찾지 못해 검사 코드에서 NullReferenceException. [부분 보고서](two-hit-first-attempt.json) 보존. 비활성 오브젝트도 포함해 조회하도록 검증 코드만 수정한 뒤45/45 통과. 게임 코드 수정 없음.
- 손가락2항목 실패는 실제 자산의 기능 제한이며 미해결. 최신 각 기본 전투/입력 회차는 새 런타임 오류0이지만 Console 과거 기록이 없다는 뜻은 아님.

## 실제 Game 캡처

검사용 임시 근접 카메라. 카메라/상대 위치는 씬에 저장하지 않았다.

![V2 대기](v2-idle.png)

![기존 걷기 모션을 재사용한 V2](v2-walk.png)

![기존 잽 모션을 재사용한 V2](v2-jab.png)

![기존 스트레이트 모션을 재사용한 V2](v2-straight.png)

## 남은 확인

사용자가 전신 움직임/손/옷 변형을 직접 확인해야 하며 모든 메시 관통이나 주관적 자연스러움을 통과한 것은 아님. 세밀한 손가락 수인 리깅은 미완. 모델은 여전히50만 삼각형(가져온 정점310,861개)이라 경량화/저프레임 해결을 완료한 것이 아니다.

재검사: 새 V2 씬에서 `Tools/RunPlayVerification.ps1 -Suites GojoV2Retarget,PunchFacing,GojoTwoHit,GojoSpellHands,GojoSpellHandsInput`. 첫 묶음은 손가락2기준 때문에 실패 종료하므로 나머지 기본 전투 묶음은 별도로 실행할 것. 이를 숨기려고 조건을 낮추지 않음.

