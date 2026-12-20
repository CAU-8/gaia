# configs/reference — 실제 지구 비교 기준 파일

스튜디오의 **진짜 지구와 비교** 탭은 생성된 행성·유역 지표를 실제 지구 관측값과 동일한 격자 크기·수식으로 나란히 비교합니다. 실제 지구 원자료(약 4.5 GB)는 용량과 라이선스 문제로 Git에 커밋하지 않는 대신, 원자료를 한 번 읽어 분포·곡선·집계표만 추출한 소형 요약 파일을 이 폴더에 커밋해 둡니다. 덕분에 원자료를 내려받지 않은 팀원도 스튜디오 비교 탭을 바로 사용할 수 있습니다.

| 파일 | 담긴 데이터 | 재생성 명령 |
|---|---|---|
| `earth.json` | 실제 지구 데이터 7종의 분포·곡선·집계표 요약 (43 kB) | `uv run gaia earth-ref` |

## 직접 돌려 보기 (기준 파일 재생성)

```bash
uv run gaia earth-ref
```

- 사전 준비: 지구 원자료(`data/pilot/`, 그리고 AfriSAR 파생 결과 `data/derived/afrisar`, `data/derived/veg`)와 `data` 의존성 그룹(`uv sync --inexact --group data`)이 설치되어 있어야 합니다. 데이터 다운로드 방법은 [data/README.md](../../data/README.md)를 참고하세요.
- 정상 실행 확인: 마지막 줄에 `[지구 기준] 끝: 자료 7개 (…), 빠진 자료 없음, 43 kB, … s → …/configs/reference/earth.json`이 출력됩니다.
- 소요 시간 및 메모리: MacBook Air M3 기준 약 1분 35초, 피크 메모리 약 3.5 GB.
- 특정 데이터셋만 갱신하려면 `uv run gaia earth-ref --only glo90,octopus`처럼 지정합니다(나머지 항목은 기존 `earth.json` 값을 그대로 유지).

## 수정 시 주의사항

- `earth.json`은 `src/gaia_studio/earthref.py`가 생성하는 산출물이므로 수동으로 편집하지 않습니다.
- 히스토그램 구간 경계(`edges`)는 `src/gaia_studio/earthstats.py`의 상수와 정확히 일치해야 합니다. 구간 상수를 변경했다면 반드시 `earth.json`을 다시 생성해야 하며, 불일치 시 `tests/test_earth.py`의 `test_committed_reference_matches_code_bins` 테스트가 실패합니다.
- 새 프로필을 추가하거나 `profile.grid.l0_n_per_face` 해상도를 변경한 경우에도 해당 격자 크기의 지구 집계값을 추가하기 위해 파일을 재생성합니다.

## 출처 표기와 라이선스

`earth.json`은 원자료 자체가 아니라 집계 통계만 담고 있지만, 각 원자료의 출처 표기 의무와 이용 조건을 그대로 따릅니다(파일 내 `sources` 객체 및 스튜디오 비교 탭 하단에도 자동 표시).

- **Copernicus DEM GLO-90** 파생 통계(파일럿 유역 40곳의 경사·기복·고도 적분): 가공 산출물 의무 고지문 — *produced using Copernicus WorldDEM™-90 © DLR e.V. 2010-2014 and © Airbus Defence and Space GmbH 2014-2018 provided under COPERNICUS by the European Union and ESA; all rights reserved.*
- **OCTOPUS v2** 파생 통계(침식률 구간별 경사 집계): 라이선스 확인 전까지 보수적으로 **CC BY-NC-SA 4.0**(출처 표시·비상업·동일조건변경허락)으로 취급합니다([data/README.md](../../data/README.md) 참고).
- **Global Aridity Index v3.1:** 원자료 안내문의 비상업 이용 조건을 함께 표기합니다.
- **ETOPO 2022, CHELSA, RiverATLAS, AfriSAR:** 세부 학술 인용 정보는 [data/README.md](../../data/README.md)의 '출처 표기' 절을 따릅니다.
