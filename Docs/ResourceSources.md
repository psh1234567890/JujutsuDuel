# 리소스 출처

## 테스트 공간과 캐릭터 대체물

바닥·벽·그리드·캡슐·주먹은 Unity 기본 Primitive와 프로젝트의 씬 생성 도구로 구성했다. 색상 머티리얼은 프로젝트 안에서 만들었다.

아오의 대체 리소스도 `Tools/AddAo.cs`에서 Unity 기본 Sphere와 URP Unlit 머티리얼로 만들었다. 프리팹은 `Assets/Prefabs/Prototype/AoOrb.prefab`, 머티리얼은 `Assets/Materials/Prototype/Ao.mat`에 있다.

아카는 `Tools/AddAka.cs`에서 기존 아오의 기본 Sphere 구성을 복제하고 프로젝트 내부의 붉은 URP Unlit 머티리얼을 적용했다. 프리팹은 `Assets/Prefabs/Prototype/AkaOrb.prefab`, 머티리얼은 `Assets/Materials/Prototype/Aka.mat`이다. 외부 모델·텍스처·AI 생성 리소스는 추가하지 않았다.

무라사키도 `Tools/AddMurasaki.cs`에서 기존 기본 Sphere 구성을 복제하고 보라색 URP Unlit 머티리얼로 만들었다. 프리팹은 `Assets/Prefabs/Prototype/MurasakiOrb.prefab`, 머티리얼은 `Assets/Materials/Prototype/Murasaki.mat`이다. 외부·유료·AI 생성 리소스를 추가하지 않았다.

## TextMeshPro 필수 리소스

- 추가일: 2026-10-22~23
- 출처: 설치된 Unity uGUI 패키지 `com.unity.ugui` **2.5.0**의 `TMP Essential Resources.unitypackage`
- 추가 방법: `TMPro.TMP_PackageResourceImporter.ImportResources(true, false, false)`로 필수 리소스만 가져왔다.
- 보관 위치: `Assets/TextMesh Pro/`
- 사용: 더미 체력과 격파 상태의 텍스트 표시. 패키지 리소스의 이용 조건은 해당 Unity 패키지에 따른다.

## Liberation Sans

- 출처: 위 TextMeshPro 필수 리소스에 포함된 Liberation Sans 폰트와 SDF 에셋
- 저작권 표기: Google Corporation (2010), Red Hat, Inc. (2012)
- 라이선스: SIL Open Font License **1.1**
- 라이선스 원문: `Assets/TextMesh Pro/Fonts/LiberationSans - OFL.txt`
- 사용 에셋: `Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset`
- 폰트와 라이선스 원문을 `.meta` 파일과 함께 보관한다.
