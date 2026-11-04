# 기존 고죠 손가락 시험 — 2026-10-25

후속 사용자 검토에서 2·3번 접힘이 불충분하다는 피드백을 받았다. 아래54개는 최초 기능 검사이며 시각적 품질 합격이 아니다. 후속 작업도 완전히 해결하지 못했으며 [수정 시도/미해결 기록](../GojoFingerCurlFix/README.md)을 우선한다.

## 결론과 범위

사용자 결정: 새 V2 대신 기존 `Gojo_Idle_Rigged.fbx`(65개 뼈)를 유지한다. 기존 손 추적 전투 씬은 `Assets/Scenes/GojoSpellHandsSparring.unity`이다. 새 모델과 그 시험 씬은 삭제하지 않았다.

이번 작업은 **V1 손가락 독립 제어·피부 변형의 가능성 확인**까지다. `GojoFingerReview`라는 새 독립 씬에서만 동작하며, 기존 FBX/Avatar/컨트롤러/전투 씬/전투 스크립트는 변경하지 않았다. 최종 수인이나 아오·아카·무라사키 시전 애니메이션을 완성한 것이 아니다.

## 보는 방법

`Assets/Scenes/GojoFingerReview.unity` → Play → Game 화면 클릭.

- 1: 기존 Idle 0.5초의 원래 손가락 모양
- 2: 손 쥐기 시험 프리셋
- 3: 검지·중지만 펴고 나머지 손가락 굽히기
- 4: 손 펼치기
- B: 확대 관찰 방향 반전

화면 버튼도 같은 기능이다. 양손을 나란히 확대한다. 바지가 손을 가리지 않도록 **시험 씬에서만 팔을 옆으로 벌려 고정**한다. 1번도 전신 Idle 재생이 아니라 원래 손가락 상태의 비교 기준이다. Play를 끄면 런타임 포즈는 사라진다. 빌드 목록에 이 씬을 추가하지 않았다.

## 실제 검사

[최종 Play 보고서](playtest.json): **54개 검사 통과, 해당 회차 런타임 오류 0**.

- 기존 FBX의 유효한 Humanoid 사용, 손가락 30개 제어 관절 매핑.
- 30개 각각 실제 스킨 가중치가 있음. 뼈 이름이나 renderer.bones 목록만 확인한 것이 아니다.
- 열 손가락 각각 3개 관절의 회전 변화와 해당 가중치 정점의 실제 BakeMesh 변형 확인.
- 검지·중지 펴기와 약지·소지 굽힘 유지 확인.
- 원래 포즈 복귀와 컴포넌트 비활성화 시 복원, 재활성화 시 핸들러 재생성 확인.
- 임시 Input System 키보드로 1/2/3/4/B 실제 입력 경로 확인하고 장치 제거/기존 장치 복원.
- 실제 Play 프레임 진행 확인. FPS/저프레임 해결 측정은 아님.

메시 변형 크기는 **베이크된 메시의 가장 긴 축 길이에 대한 비율**이다. FBX 축과 스케일 때문에 world Y 높이나 `TransformVector`를 중복 적용한 미터 값으로 해석하지 않는다. 초기 보고서에서 스케일을 중복 적용한 수치는 채택하지 않았으며 최종 보고서의 `fractionOfMeshExtent`를 사용한다.

## 시각적 한계 — 미해결

확대 캡처에서 독립 움직임은 확인된다. 하지만 **쥔 주먹의 실루엣, 엄지 위치, 일부 관절의 뭉침·늘어짐은 아직 어색**하다. 전체 손가락 관통 검사나 자연스러운 최종 수인을 통과했다는 뜻이 아니다. 자동 리깅의 손가락 축/배치·가중치 품질과 포즈 값을 추가로 조정해야 할 수 있다. 특히 이 시험 프리셋을 기존 펀치에 바로 덮어씌우지 않는다.

![양손 펼치기](open.png)

![손 쥐기 시험 - 추가 조정 필요](fist.png)

![검지·중지 펴기](two-fingers.png)

## 구현과 보존

새 파일: `Assets/Scripts/Prototype/GojoFingerReview.cs`, `Assets/Editor/GojoFingerReviewSetup.cs`, `Assets/Scenes/GojoFingerReview.unity`, `Tools/VerifyGojoFingers.cs`와 생성된 meta. 원래 Idle을 한 번 샘플링한 뒤 고정 기준 포즈를 유지하며 Unity Humanoid 근육 채널로 손가락을 조절한다. 화면 관찰용 팔 자세·카메라는 시험 전용이다.

Unity CLI 스킬에 따라 열려 있는 실제 Editor API로 씬을 생성하고 저장했다. YAML 직접 편집 없음. 6000.5.5f1/Pipeline 0.9.0-exp.1/CLI 1.0.0-beta.14 유지. 설치·업데이트·로그인 변경·유료 API·새 빌드·push 없음.

검증 시작 시 기존 자산/패키지/빌드 씬 목록 284개 파일의 해시를 확보했고 결과는 [보존 확인](preservation-result.json)에 기록한다. Git HEAD 대비 무변경이라는 뜻이 아니며, 원래의 미커밋 변경은 보존했다.

처음 검증 실행은 도우미의 오래된 CLI 기본 경로가 존재하지 않아 실행 전 중단됐다. 현재 `Get-Command unity` 경로를 명시해 재실행했다. Editor 밖 반복 eval의 `Illegal byte sequence` 오류도 있어 검증은 각 fresh Play의 첫 eval_file로 실행했다. 중간 첫 화면은 바지 가림/뷰포트 바깥 텍스트 잔상이 있어 관찰용 팔 배치와 배경 카메라로 수정했다.

참고: [Unity HumanPoseHandler](https://docs.unity.com/en-us/engine/6000.0/script-reference/unityengine/humanposehandler), [SetHumanPose](https://docs.unity.cn/6000.0/Documentation/ScriptReference/HumanPoseHandler.SetHumanPose.html), [BakeMesh](https://docs.unity3d.com/ja/6000.0/ScriptReference/SkinnedMeshRenderer.BakeMesh.html).

재검사: PowerShell에서 `Tools/RunPlayVerification.ps1 -Suites GojoFingers -UnityCli (Get-Command unity).Source`. 기존 전투와는 별개 시험이므로 전투 회귀 검사를 이번에 다시 돌렸다고 주장하지 않는다.
