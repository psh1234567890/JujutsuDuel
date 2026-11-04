# 전투 효과음 적용 검증

- Editor193개: `Editor/CombatSfx.json`26, `EmpoweredHeavyPunch.json`79, `GojoTwoHit.json`45, `SpellAudio.json`43.
- 최종 실행 파일FHD334개: `Standalone/summary.json`, `1920x1080.json`, `1920x1080.log`. 세 효과음의0이 아닌 소스 DSP를 확인했다. 실제 청취 승인은 아니다.
- `setup.json`: 현재 씬에 저장된3클립과 백업 경로.
- `editing.json`: 원본/출력 해시, 자른 구간, 감쇠, 페이드와 PCM 측정값.
- `protected-hashes.json`: 원본 모델·강펀치FBX·모션·타격/콤보 코드 보존.
- `build.json`, `file-hashes.json`: 새 exe/DLL/씬 데이터/음원/코드의 실제 해시.
- `editor-final.json`, `scene-final.json`, `console-final.json`: 종료 상태.
- 첫 실패와 원시 자료는 `Logs/CombatSfx-20261030/`. [범위·실패 원인·미확인 사항](../../../Handoff/2026-10-30-CombatSfx.md).
